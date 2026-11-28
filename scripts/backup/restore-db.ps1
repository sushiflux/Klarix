<#
  Restores the Klarix dev database from a PostgreSQL custom-format dump made by the backup sidecar in docker-compose.yml
  (scripts/backup/postgres-backup.sh) or by hand.

  .\scripts\backup\restore-db.ps1                          newest backup in .backups\auto\postgres\recent
  .\scripts\backup\restore-db.ps1 -File <path>             a specific backup (also from daily\ or a manual one)
  .\scripts\backup\restore-db.ps1 -Yes                     without the confirmation prompt

  Steps: safety backup of the current state -> stop the backend -> recreate the database -> restore -> start the backend again (it
  applies missing migrations itself, so an older backup is lifted to the current schema) -> row counts before and after.
#>
param(
    [string]$File,
    [switch]$Yes
)

$ErrorActionPreference = 'Stop'
. (Join-Path (Split-Path -Parent $PSScriptRoot) 'dev-common.ps1')
Set-Location $script:RootDir

Assert-PostgresOnly
$dbName = Get-EnvValue 'POSTGRES_DB' 'fluxo'
$dbUser = Get-EnvValue 'POSTGRES_USER' 'flux'

if (-not (Test-DockerRunning)) { throw "Docker laeuft nicht. Bitte Docker Desktop starten." }

if (-not $File) {
    $latest = Get-ChildItem -LiteralPath (Join-Path (Get-BackupDir) 'postgres\recent') -Filter '*.dump' -File -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -notlike '.tmp-*' } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $latest) { throw "Keine Sicherung in .backups\auto\postgres\recent gefunden - mit -File <pfad> eine angeben." }
    $File = $latest.FullName
}
if (-not (Test-Path -LiteralPath $File)) { throw "Datei nicht gefunden: $File" }
$File = (Resolve-Path -LiteralPath $File).Path
$item = Get-Item -LiteralPath $File

Write-Host "Wiederherstellung (PostgreSQL) aus: $File" -ForegroundColor Cyan
Write-Host ("  {0:N0} Bytes, Stand {1}" -f $item.Length, $item.LastWriteTime)
Write-Host "  Ziel: Datenbank '$dbName' (wird komplett ersetzt)" -ForegroundColor Yellow
if (-not $Yes) {
    $answer = Read-Host "Fortfahren? Der aktuelle Stand wird vorher noch einmal gesichert (j/N)"
    if ($answer -notmatch '^(j|ja|y|yes)$') { Write-Host "Abgebrochen."; exit 1 }
}

# --- container names -------------------------------------------------------------------------------------------------------
$service = 'postgres'
$sidecar = 'postgres-backup'
$container = (Get-NativeOutput 'docker' @('compose', '-p', $script:ProjectName, 'ps', '-q', $service) | Select-Object -First 1)
if (-not $container) {
    Write-Step "Die Datenbank laeuft nicht - starte sie..."
    $null = Invoke-Compose @('up', '-d', '--wait', $service)
    $container = (Get-NativeOutput 'docker' @('compose', '-p', $script:ProjectName, 'ps', '-q', $service) | Select-Object -First 1)
}
if (-not $container) { throw "Container '$service' nicht gefunden (Projekt '$($script:ProjectName)')." }

# SQL goes in through stdin: Windows PowerShell 5.1 strips the inner quotes of native-command arguments.
function Invoke-DbSql([string]$Sql, [string]$Database = 'postgres') {
    $out = $Sql | & docker exec -i $container psql -U $dbUser -d $Database -t -A -v ON_ERROR_STOP=1 2>&1
    if ($LASTEXITCODE -ne 0) { throw "Datenbank-Befehl fehlgeschlagen: $(($out | Out-String).Trim())" }
    return ($out | Out-String).Trim()
}

function Get-RowCounts {
    try {
        $sql = "SELECT table_name || E'\t' || (xpath('/row/c/text()', query_to_xml(format('select count(*) as c from %I.%I', table_schema, table_name), false, true, '')))[1]::text FROM information_schema.tables WHERE table_schema='public' AND table_type='BASE TABLE' ORDER BY 1;"
        return (Invoke-DbSql $sql $dbName)
    }
    catch { return '(Datenbank noch nicht vorhanden oder nicht lesbar)' }
}

Write-Step "Zeilenzahlen vor der Wiederherstellung:"
$before = Get-RowCounts
Write-Host $before

# --- safety backup of the current state ---------------------------------------------------------------------------------------
$sidecarId = (Get-NativeOutput 'docker' @('compose', '-p', $script:ProjectName, 'ps', '-q', $sidecar) | Select-Object -First 1)
if ($sidecarId) {
    Write-Step "Sichere den aktuellen Stand vor dem Ueberschreiben..."
    $null = Invoke-Native 'docker' @('exec', $sidecarId, 'sh', '/tmp/postgres-backup.sh', 'once') -AllowFail
}
else {
    Write-Warn "Kein laufender Backup-Dienst ($sidecar) - der aktuelle Stand wird NICHT vorab gesichert."
    if (-not $Yes) {
        $answer = Read-Host "Trotzdem fortfahren? (j/N)"
        if ($answer -notmatch '^(j|ja|y|yes)$') { Write-Host "Abgebrochen."; exit 1 }
    }
}

# --- stop the backend --------------------------------------------------------------------------------------------------------
$backendWasRunning = [bool](Get-PortOwner $script:Ports['backend'])
if ($backendWasRunning) { Stop-DevProcess 'backend' }

# --- recreate and restore --------------------------------------------------------------------------------------------------------
Write-Step "Kopiere die Sicherung in den Container..."
# Binary-safe through cmd's redirection (PowerShell pipelines would re-encode the bytes)
& cmd.exe /d /c "docker exec -i $container sh -c ""cat > /tmp/restore.dump"" < ""$File""" | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Die Sicherung konnte nicht in den Container kopiert werden." }

Write-Step "Lege die Datenbank '$dbName' neu an..."
$null = Invoke-DbSql ('DROP DATABASE IF EXISTS "{0}" WITH (FORCE)' -f $dbName)
$null = Invoke-DbSql ('CREATE DATABASE "{0}"' -f $dbName)

Write-Step "Spiele die Sicherung ein..."
# pg_restore exits non-zero for harmless notices too; the row counts below are the real check
$null = Invoke-Native 'docker' @('exec', $container, 'pg_restore', '-U', $dbUser, '-d', $dbName, '--no-owner', '--no-privileges', '/tmp/restore.dump') -AllowFail
$null = Invoke-Native 'docker' @('exec', $container, 'rm', '-f', '/tmp/restore.dump') -AllowFail -Quiet

Write-Host ""
Write-Step "Zeilenzahlen nach der Wiederherstellung:"
Write-Host (Get-RowCounts)

if ($backendWasRunning) {
    Write-Step "Starte das Backend wieder (wendet fehlende Migrationen an)..."
    Set-PortEnvironment
    Start-DevBackend
}
Write-Ok "Fertig."
