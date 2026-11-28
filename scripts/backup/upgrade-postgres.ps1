<#
  One-time move of the dev database to a new PostgreSQL major version (default: 18 -> 19). The data directory of one major cannot be used by the
  next, so the data goes over as a logical dump and the old volume stays untouched as a rollback copy; nothing is ever deleted that existed before.

  .\scripts\backup\upgrade-postgres.ps1               do the move now (refuses when a foreign container uses the old volume)
  .\scripts\backup\upgrade-postgres.ps1 -IfNeeded     only when the old volume exists and the new one does not (start.ps1 calls it this way)

  Steps: stop this project's containers that use the old volume -> start the OLD image on the old volume (read-write like any normal start, the
  data is not changed) -> fingerprint (row counts, sequence values, content hash per table) -> pg_dump --format=custom per database, verified with pg_restore --list and a SHA-256
  of the file on the host (.backups\auto\postgres\upgrade-pg<old>-to-pg<new>-<time>\) -> start the NEW image on a NEW volume -> pg_restore ->
  row counts, sequence values and a content hash per table must match exactly. Any difference or error removes only the new, half-filled volume this run created and stops; the old
  volume and the dump stay. On success the old volume is kept, its name and the dump folder are printed.

  Parameters exist so that a scratch test can run with volumes, containers and a secret of its own (never the real dev volumes).
#>
param(
    [string]$OldVolume = 'fluxo-pgdata-pg18',
    [string]$NewVolume = $(if ($env:KLARIX_PG_VOLUME) { $env:KLARIX_PG_VOLUME } elseif ($env:FLUXO_PG_VOLUME) { $env:FLUXO_PG_VOLUME } else { 'fluxo-pgdata-pg19' }),
    [string]$OldImage = 'postgres:18',
    [string]$NewImage = 'postgres:19',
    [string]$SecretFile,
    [string]$User,
    [string]$DumpBase,
    [string]$ContainerPrefix = 'klarix-pgupgrade',
    [switch]$IfNeeded
)

$ErrorActionPreference = 'Stop'
. (Join-Path (Split-Path -Parent $PSScriptRoot) 'dev-common.ps1')
Set-Location $script:RootDir

if (-not $SecretFile) { $SecretFile = Get-SecretFile 'postgres_password' }
if (-not $User) { $User = Get-EnvValue 'POSTGRES_USER' 'flux' }
$mainDb = Get-EnvValue 'POSTGRES_DB' 'fluxo'
if (-not $DumpBase) { $DumpBase = Join-Path (Get-BackupDir) 'postgres' }
$oldMajor = ($OldImage -replace '^[^:]*:(\d+).*$', '$1')
$newMajor = ($NewImage -replace '^[^:]*:(\d+).*$', '$1')

function Test-VolumeExists([string]$Name) {
    return ((Invoke-Native 'docker' @('volume', 'inspect', $Name) -AllowFail -Quiet) -eq 0)
}

$oldExists = Test-VolumeExists $OldVolume
$newExists = Test-VolumeExists $NewVolume
if ($IfNeeded -and (-not $oldExists -or $newExists)) { exit 0 }
if (-not $oldExists) { throw "Das alte Volume '$OldVolume' existiert nicht - es gibt nichts zu uebertragen." }
if ($newExists) { throw "Das neue Volume '$NewVolume' existiert schon. Es wird nie ueberschrieben; wenn es leer sein soll, bitte selbst pruefen und entfernen." }
if (-not (Test-Path -LiteralPath $SecretFile)) { throw "Das Datenbank-Passwort ($SecretFile) fehlt - der Upgrade braucht genau das Passwort, mit dem das alte Volume angelegt wurde." }
$SecretFile = (Resolve-Path -LiteralPath $SecretFile).Path

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$dumpDir = Join-Path $DumpBase "upgrade-pg$oldMajor-to-pg$newMajor-$stamp"
$oldName = "$ContainerPrefix-old-$PID"
$newName = "$ContainerPrefix-new-$PID"

Write-Host ""
Write-Host "PostgreSQL-Upgrade $oldMajor -> $newMajor (einmalig)" -ForegroundColor Cyan
Write-Host "  altes Volume : $OldVolume (bleibt unveraendert erhalten)"
Write-Host "  neues Volume : $NewVolume (wird neu angelegt)"
Write-Host "  Sicherung    : $dumpDir"

# Hardening like the compose service: only the capabilities the image's entrypoint needs
function Get-RunArgs([string]$Name, [string]$Image, [string]$Volume, [string]$Db) {
    return @(
        'run', '-d', '--name', $Name,
        '-e', "POSTGRES_DB=$Db", '-e', "POSTGRES_USER=$User", '-e', 'POSTGRES_PASSWORD_FILE=/run/secrets/postgres_password',
        '--mount', "type=bind,source=$SecretFile,target=/run/secrets/postgres_password,readonly",
        '-v', "${Volume}:/var/lib/postgresql",
        '--security-opt', 'no-new-privileges:true', '--cap-drop', 'ALL',
        '--cap-add', 'CHOWN', '--cap-add', 'DAC_OVERRIDE', '--cap-add', 'FOWNER', '--cap-add', 'SETGID', '--cap-add', 'SETUID',
        '--read-only', '--tmpfs', '/tmp', '--tmpfs', '/run/postgresql',
        $Image
    )
}

# SQL goes in through stdin (Windows PowerShell 5.1 strips inner quotes of native arguments); the local socket needs no password
function Invoke-PgSql([string]$Container, [string]$Database, [string]$Sql) {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { $out = $Sql | & docker exec -i $Container psql -U $User -d $Database -t -A -v ON_ERROR_STOP=1 2>&1 }
    finally { $ErrorActionPreference = $previous }
    if ($LASTEXITCODE -ne 0) { throw "Datenbank-Befehl fehlgeschlagen: $(($out | Out-String).Trim())" }
    return (($out | ForEach-Object { "$_" }) -join "`n").Trim()
}

# Container logs of PostgreSQL go to stderr, so both streams are read (Get-NativeOutput drops stderr)
function Get-ContainerLog([string]$Container) {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { return ((& docker logs $Container 2>&1 | ForEach-Object { "$_" }) -join "`n") }
    finally { $ErrorActionPreference = $previous }
}

function Wait-PostgresReady([string]$Container, [int]$TimeoutSeconds = 180) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        $running = (Get-NativeOutput 'docker' @('inspect', '-f', '{{.State.Running}}', $Container) | Select-Object -First 1)
        if ($running -ne 'true') { throw "Der Container '$Container' ist beendet: $((Get-NativeOutput 'docker' @('logs', '--tail', '20', $Container)) -join ' | ')" }
        # A fresh volume: the entrypoint first runs a temporary server (socket only); only after "init process complete" the final server listens on TCP
        $logs = Get-ContainerLog $Container
        $fresh = $logs -match 'PostgreSQL init process complete'
        $initializing = $logs -match 'initdb: ' -or $logs -match 'running bootstrap script'
        if ($fresh -or -not $initializing) {
            $code = Invoke-Native 'docker' @('exec', $Container, 'pg_isready', '-h', '127.0.0.1', '-U', $User) -AllowFail -Quiet
            if ($code -eq 0) { return }
        }
        Start-Sleep -Seconds 2
    }
    throw "Der Container '$Container' wurde nicht rechtzeitig bereit."
}

function Get-DatabaseList([string]$Container) {
    $sql = "SELECT datname FROM pg_database WHERE NOT datistemplate AND datname <> 'postgres' ORDER BY 1;"
    return @((Invoke-PgSql $Container 'postgres' $sql) -split "`n" | Where-Object { $_ })
}

# One line per table (row count), per sequence (last value) and per table (hash of the whole content): what the move must reproduce exactly.
# The content lines come from \gexec (one generated SELECT per table); every value is compared as text, so the same server settings
# (the image defaults) on both sides are assumed; the order inside a table is fixed with COLLATE "C" so that a different locale of the new image cannot change the hash.
function Get-Fingerprint([string]$Container, [string]$Database) {
    $sql = @"
SELECT 'T ' || table_schema || '.' || table_name || chr(9) || (xpath('/row/c/text()', query_to_xml(format('select count(*) as c from %I.%I', table_schema, table_name), false, true, '')))[1]::text
FROM information_schema.tables WHERE table_schema NOT IN ('pg_catalog', 'information_schema') AND table_type = 'BASE TABLE'
UNION ALL
SELECT 'S ' || schemaname || '.' || sequencename || chr(9) || coalesce(last_value::text, '-') FROM pg_sequences
ORDER BY 1;
SELECT format('SELECT %L || chr(9) || md5(coalesce(string_agg(t::text, chr(10) ORDER BY t::text COLLATE "C"), %L)) FROM %I.%I t', 'H ' || table_schema || '.' || table_name, '', table_schema, table_name)
FROM information_schema.tables WHERE table_schema NOT IN ('pg_catalog', 'information_schema') AND table_type = 'BASE TABLE'
ORDER BY table_schema, table_name
\gexec
"@
    return (Invoke-PgSql $Container $Database $sql)
}

$newVolumeCreatedHere = $false
$success = $false
try {
    # --- 1. Foreign or own containers on the old volume -------------------------------------------------------------------
    foreach ($id in @(Get-NativeOutput 'docker' @('ps', '-q', '--filter', "volume=$OldVolume") | Where-Object { $_ })) {
        # JSON instead of a Go template with quotes: Windows PowerShell 5.1 strips inner quotes of native arguments
        $labels = (Get-NativeOutput 'docker' @('inspect', '-f', '{{json .Config.Labels}}', $id) | Select-Object -First 1) | ConvertFrom-Json
        $project = $labels.'com.docker.compose.project'
        $label = (Get-NativeOutput 'docker' @('inspect', '-f', '{{.Name}}', $id) | Select-Object -First 1)
        # Legacy: containers of the former Compose project name ("fluxo") belong to this project, too
        if ($project -ne $script:ProjectName -and (-not $script:LegacyProjectName -or $project -ne $script:LegacyProjectName)) {
            throw "Der Container $label (Projekt '$project') benutzt das alte Volume '$OldVolume' und gehoert nicht zu diesem Projekt ('$($script:ProjectName)'). Bitte erst selbst beenden - zwei PostgreSQL-Prozesse auf einem Datenordner richten Schaden an."
        }
        Write-Step "Stoppe den Container $label (benutzt das alte Volume, Daten bleiben erhalten)..."
        $null = Invoke-Native 'docker' @('stop', '-t', '120', $id)
    }
    $null = Invoke-Native 'docker' @('rm', '-f', $oldName, $newName) -AllowFail -Quiet

    # --- 2. Old server: counts and dumps ----------------------------------------------------------------------------------
    New-Item -ItemType Directory -Force -Path $dumpDir | Out-Null
    Write-Step "Starte $OldImage auf dem alten Volume..."
    $null = Invoke-Native 'docker' (Get-RunArgs $oldName $OldImage $OldVolume $mainDb)
    Wait-PostgresReady $oldName
    $databases = @(Get-DatabaseList $oldName)
    if ($databases.Count -eq 0) { throw "Im alten Volume wurde keine Datenbank gefunden." }
    Write-Ok ("Datenbanken im alten Cluster: " + ($databases -join ', '))

    $before = @{}
    $files = @{}
    foreach ($db in $databases) {
        $before[$db] = Get-Fingerprint $oldName $db
        $rows = @($before[$db] -split "`n" | Where-Object { $_ -like 'T *' }).Count
        Write-Step "Sichere '$db' ($rows Tabellen)..."
        $null = Invoke-Native 'docker' @('exec', $oldName, 'pg_dump', '-U', $User, '-d', $db, '--no-owner', '--format=custom', '--file=/tmp/upgrade.dump')
        $null = Invoke-Native 'docker' @('exec', $oldName, 'sh', '-c', 'pg_restore --list /tmp/upgrade.dump > /dev/null')
        $remoteHash = ((Get-NativeOutput 'docker' @('exec', $oldName, 'sha256sum', '/tmp/upgrade.dump') | Select-Object -First 1) -split '\s+')[0]
        $file = Join-Path $dumpDir "$db.dump"
        # Binary-safe through cmd's redirection (PowerShell pipelines would re-encode the bytes)
        & cmd.exe /d /c "docker exec $oldName cat /tmp/upgrade.dump > ""$file""" | Out-Null
        if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $file)) { throw "Die Sicherung von '$db' konnte nicht auf den Host kopiert werden." }
        $localHash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLower()
        if ($localHash -ne $remoteHash) { throw "Die Sicherung von '$db' ist auf dem Weg zum Host beschaedigt worden (SHA-256 weicht ab)." }
        $null = Invoke-Native 'docker' @('exec', $oldName, 'rm', '-f', '/tmp/upgrade.dump') -AllowFail -Quiet
        $files[$db] = $file
        Write-Ok ("{0}: {1:N0} Bytes, SHA-256 {2}" -f (Split-Path -Leaf $file), (Get-Item -LiteralPath $file).Length, $localHash)
    }
    Write-Step "Stoppe den alten Server sauber..."
    $null = Invoke-Native 'docker' @('stop', '-t', '120', $oldName)
    $null = Invoke-Native 'docker' @('rm', '-f', $oldName) -Quiet

    # --- 3. New server: restore and compare -------------------------------------------------------------------------------
    Write-Step "Starte $NewImage auf dem neuen Volume '$NewVolume'..."
    $newVolumeCreatedHere = $true
    $null = Invoke-Native 'docker' (Get-RunArgs $newName $NewImage $NewVolume $mainDb)
    Wait-PostgresReady $newName
    foreach ($db in $databases) {
        $exists = Invoke-PgSql $newName 'postgres' "SELECT count(*) FROM pg_database WHERE datname = '$db';"
        if ($exists -eq '0') { $null = Invoke-PgSql $newName 'postgres' ('CREATE DATABASE "{0}"' -f $db) }
        Write-Step "Spiele '$db' ein..."
        & cmd.exe /d /c "docker exec -i $newName sh -c ""cat > /tmp/upgrade.dump"" < ""$($files[$db])""" | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Die Sicherung von '$db' konnte nicht in den neuen Container kopiert werden." }
        $null = Invoke-Native 'docker' @('exec', $newName, 'pg_restore', '-U', $User, '-d', $db, '--no-owner', '--no-privileges', '--exit-on-error', '/tmp/upgrade.dump')
        $null = Invoke-Native 'docker' @('exec', $newName, 'rm', '-f', '/tmp/upgrade.dump') -AllowFail -Quiet
        $after = Get-Fingerprint $newName $db
        if ($after -ne $before[$db]) {
            $left = @($before[$db] -split "`n")
            $right = @($after -split "`n")
            $diff = Compare-Object $left $right | ForEach-Object { "$($_.SideIndicator) $($_.InputObject)" }
            throw "Nach dem Einspielen weichen Zeilenzahlen, Sequenzwerte oder Inhalte von '$db' ab:`n$($diff -join "`n")"
        }
        Write-Ok "'$db': Zeilenzahlen, Sequenzen und Inhalt (Hash je Tabelle) stimmen mit dem alten Stand ueberein."
        Write-Host ($before[$db] -replace "`t", '  ')
    }
    Write-Step "Stoppe den neuen Server sauber..."
    $null = Invoke-Native 'docker' @('stop', '-t', '120', $newName)
    $null = Invoke-Native 'docker' @('rm', '-f', $newName) -Quiet
    $success = $true
}
finally {
    $null = Invoke-Native 'docker' @('rm', '-f', $oldName, $newName) -AllowFail -Quiet
    if (-not $success -and $newVolumeCreatedHere -and (Test-VolumeExists $NewVolume)) {
        # Only the new volume this very run created, filled halfway from a copy: removed so that the next start tries again instead of using it
        Write-Warn "Der Upgrade ist fehlgeschlagen. Das halb gefuellte NEUE Volume '$NewVolume' (von diesem Lauf angelegt) wird entfernt; das alte Volume '$OldVolume' und die Sicherung bleiben."
        $null = Invoke-Native 'docker' @('volume', 'rm', $NewVolume) -AllowFail -Quiet
    }
}

Write-Host ""
Write-Ok "PostgreSQL-Upgrade abgeschlossen."
Write-Host "  Altes Volume (Rueckfallkopie, unveraendert): $OldVolume"
Write-Host "  Sicherungen                                : $dumpDir"
Write-Host "  Neues Volume                               : $NewVolume"
Write-Host "  Das alte Volume kann spaeter von Hand entfernt werden: docker volume rm $OldVolume"
