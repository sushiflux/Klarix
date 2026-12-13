<#
  Shared helpers for start.ps1 and scripts\backup\restore-db.ps1; the dev environment runs natively and its data is the SQLite file .data\backend\klarix.db. Windows PowerShell 5.1 compatible.
  Console output is German and ASCII-only.
#>

$script:RootDir = Split-Path -Parent $PSScriptRoot
# Scratch or test stacks use their own Compose project name; KLARIX_COMPOSE_PROJECT overrides the default
# (FLUXO_COMPOSE_PROJECT is its legacy name and is still read when only the old one is set).
$script:ProjectName = if ($env:KLARIX_COMPOSE_PROJECT) { $env:KLARIX_COMPOSE_PROJECT } elseif ($env:FLUXO_COMPOSE_PROJECT) { $env:FLUXO_COMPOSE_PROJECT } else { 'klarix' }

# The fixed dev port block of this project (5320-5329), assigned once and never decided at start: a taken port stops the start
# unless -Ausweichport asks for the next free ports for one run. 5323 stays unused.
$script:RegisteredPorts = [ordered]@{
    frontend      = 5320
    backend       = 5321
    postgres      = 5322
    caddy         = 5324
    'caddy-https' = 5325
}
# Ports of this run (registered ones unless a remembered alternative-port run is still active)
$script:Ports = [ordered]@{}
foreach ($key in $script:RegisteredPorts.Keys) { $script:Ports[$key] = $script:RegisteredPorts[$key] }

# Environment variable per port; docker-compose.yml, vite.config.ts and the Caddyfile read these
$script:PortVariables = @{
    frontend      = 'KLARIX_FRONTEND_PORT'
    backend       = 'KLARIX_BACKEND_PORT'
    postgres      = 'KLARIX_POSTGRES_PORT'
    caddy         = 'KLARIX_CADDY_PORT'
    'caddy-https' = 'KLARIX_CADDY_HTTPS_PORT'
}

function Write-Step([string]$Message) { Write-Host "-> $Message" -ForegroundColor Cyan }
function Write-Ok([string]$Message) { Write-Host "   $Message" -ForegroundColor Green }
function Write-Warn([string]$Message) { Write-Host "   $Message" -ForegroundColor Yellow }

function Get-RunDir { return (Join-Path $script:RootDir '.run') }
function Get-LogDir { return (Join-Path $script:RootDir '.logs') }
function Get-SecretsDir { return (Join-Path $script:RootDir '.secrets') }
function Get-BackupDir { return (Join-Path $script:RootDir '.backups\auto') }
# Demo mode (start.ps1 -Demo): its own data and backup folders, so the normal dev data in .data\backend is never touched
$script:DemoMode = $false
function Get-DataDir {
    if ($script:DemoMode) { return (Join-Path $script:RootDir '.data\demo') }
    return (Join-Path $script:RootDir '.data\backend')
}
function Get-EnvFile { return (Join-Path $script:RootDir '.env') }

# Runs a native program; PowerShell 5.1 wraps native stderr lines in error records, which "Stop" would turn into terminating
# errors even for harmless progress output - so the exit code is the only success signal.
function Invoke-Native([string]$Exe, [string[]]$Arguments, [switch]$AllowFail, [switch]$Quiet) {
    # A program that is not installed (Docker is optional in the dev environment) is "not available", not a crash of the script
    if (-not (Get-Command $Exe -ErrorAction SilentlyContinue)) {
        if ($AllowFail) { return 127 }
        throw "$Exe wurde nicht gefunden (nicht installiert oder nicht im PATH)."
    }
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        if ($Quiet) { & $Exe @Arguments 2>&1 | Out-Null }
        else { & $Exe @Arguments 2>&1 | ForEach-Object { "$_" } | Write-Host }
        $code = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previous }
    if ($code -ne 0 -and -not $AllowFail) { throw "$Exe $($Arguments -join ' ') ist fehlgeschlagen (Exit Code $code)." }
    return $code
}

# Same, but returns the output lines (standard output only)
function Get-NativeOutput([string]$Exe, [string[]]$Arguments) {
    if (-not (Get-Command $Exe -ErrorAction SilentlyContinue)) { return @() }
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { return @(& $Exe @Arguments 2>$null | ForEach-Object { "$_" }) }
    finally { $ErrorActionPreference = $previous }
}

function Invoke-Compose([string[]]$Arguments, [switch]$AllowFail) {
    $all = @('compose', '-p', $script:ProjectName) + $Arguments
    return (Invoke-Native 'docker' $all -AllowFail:$AllowFail)
}

function Test-DockerRunning {
    $code = Invoke-Native 'docker' @('info') -AllowFail -Quiet
    return ($code -eq 0)
}

# Wires up the tracked git hooks (version.txt, changelog stamping, private-folder backup) in this clone. Idempotent, runs on every start.
function Initialize-GitHooks {
    if (-not (Test-Path -LiteralPath (Join-Path $script:RootDir '.git'))) { return }
    Invoke-Native 'git' @('-C', $script:RootDir, 'config', 'core.hooksPath', 'scripts/git-hooks') -Quiet -AllowFail | Out-Null
}

# ---------------------------------------------------------------------------------------------------------------------------------
# .env (non-secret settings only)
# ---------------------------------------------------------------------------------------------------------------------------------

function Get-EnvValue([string]$Key, [string]$Default = '') {
    $file = Get-EnvFile
    if (-not (Test-Path -LiteralPath $file)) { return $Default }
    $line = Get-Content -LiteralPath $file | Where-Object { $_ -match "^\s*$Key\s*=" } | Select-Object -First 1
    if (-not $line) { return $Default }
    return (($line -split '=', 2)[1]).Trim()
}

function Initialize-EnvFile {
    $file = Get-EnvFile
    if (-not (Test-Path -LiteralPath $file)) {
        Write-Step "Keine .env gefunden - lege sie aus .env.example an (nur Einstellungen, keine Secrets)."
        Copy-Item -LiteralPath (Join-Path $script:RootDir '.env.example') -Destination $file
    }
}

# Klarix keeps its data in the SQLite file klarix.db (in the dev data folder), so there is no database setting. DB_PROVIDER is only read
# to refuse what can no longer work: an old .env (or environment) naming SQL Server, or a value nobody understands, stops the start with the
# same line the backend prints (the backend refuses the same values by itself). "sqlite" and the old values "postgres" and "postgresql"
# pass (the backend notes once that an old PostgreSQL value is ignored).
function Assert-DbProvider {
    foreach ($source in @(@{ Name = '.env'; Value = (Get-EnvValue 'DB_PROVIDER') }, @{ Name = 'Umgebungsvariable'; Value = $env:DB_PROVIDER })) {
        $value = "$($source.Value)".Trim()
        if (-not $value -or $value -match '^(?i)(sqlite|postgres|postgresql)$') { continue }
        # Shown like in the backend: control characters replaced by "?", cut to 40 characters
        $shown = -join ($value.ToCharArray() | ForEach-Object { if ([char]::IsControl($_)) { '?' } else { $_ } })
        if ($shown.Length -gt 40) { $shown = $shown.Substring(0, 40) + '...' }
        $where = 'Klarix speichert seine Daten in der SQLite-Datei klarix.db im Datenordner; DB_PROVIDER entfernen.'
        if ($value -match '^(?i)(mssql|sqlserver)$') {
            throw "Start abgebrochen: SQL Server wird nicht mehr unterstuetzt (DB_PROVIDER=$shown). $where (Quelle: $($source.Name))"
        }
        throw "Start abgebrochen: DB_PROVIDER=$shown ist kein gueltiger Wert. $where (Quelle: $($source.Name))"
    }
}

# ---------------------------------------------------------------------------------------------------------------------------------
# The dev database: .data\backend\klarix.db (SQLite)
# ---------------------------------------------------------------------------------------------------------------------------------

function Get-DatabaseFile { return (Join-Path (Get-DataDir) 'klarix.db') }
function Get-DatabaseMarkerFile { return (Join-Path (Get-DataDir) 'klarix-database.json') }

# The backend never starts with an empty database next to the traces of an earlier installation (its start refuses a data folder whose database is gone,
# even when keys or a marker are left): it would look as if all data were gone. Checking it here gives the way forward in one clear message instead of a line in
# .logs\backend.err.log after a long wait. A dev folder that was used with the former PostgreSQL based version has the data-protection
# keys (keys\key-*.xml) but no klarix.db: it needs one deliberate decision, .\start.ps1 -NeueDatenbank.
# Returns the lines of the message, or nothing when the start may go on.
function Get-DevDatabaseProblem([switch]$NewDatabase) {
    if (Test-Path -LiteralPath (Get-DatabaseFile)) { return @() }
    $dataDir = Get-DataDir
    if (Test-Path -LiteralPath (Get-DatabaseMarkerFile)) {
        return @(
            "Start abgebrochen: Die Datenbankdatei $(Get-DatabaseFile) fehlt,",
            "obwohl klarix-database.json zeigt, dass in diesem Datenordner schon eine Datenbank war.",
            "Klarix legt dann keine leere Datenbank an. Zwei Wege:",
            "  - Eine Sicherung zurueckspielen:  .\scripts\backup\restore-db.ps1   (zeigt die Sicherungen; dann -File <Name> oder -Neueste)",
            "  - Bewusst neu anfangen: die Datei klarix-database.json im Datenordner loeschen und .\start.ps1 erneut ausfuehren."
        )
    }
    if ($NewDatabase) { return @() }
    $trace = $null
    $keys = Join-Path $dataDir 'keys'
    if (Test-Path -LiteralPath $keys) {
        $key = Get-ChildItem -LiteralPath $keys -Filter 'key-*.xml' -File -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($key) { $trace = "keys\$($key.Name)" }
    }
    if (-not $trace) {
        foreach ($name in @('klarix_secrets.env', 'fluxo_secrets.env')) {
            if (Test-Path -LiteralPath (Join-Path $dataDir $name)) { $trace = $name; break }
        }
    }
    if (-not $trace) { return @() }
    return @(
        "Start abgebrochen: Im Datenordner $dataDir liegt eine fruehere Entwicklungsumgebung ($trace),",
        "aber noch keine klarix.db. Klarix startet nie von selbst mit einer leeren Datenbank: alle bisherigen Dev-Daten",
        "waeren auf einmal unsichtbar.",
        "Die Dev-Umgebung uebernimmt die alten Daten nicht mehr automatisch. Die bisherige PostgreSQL-Datenbank bleibt",
        "unveraendert im Docker-Volume fluxo-pgdata-pg19 (dieses Skript loescht oder aendert ein Volume nie).",
        "",
        "Einmal bewusst mit einer neuen, leeren Datenbank anfangen:    .\start.ps1 -NeueDatenbank",
        "Danach genuegt .\start.ps1 (klarix.db und klarix-database.json sind dann angelegt). Der alte Ordner keys\ bleibt, wie er ist."
    )
}

# ---------------------------------------------------------------------------------------------------------------------------------
# Secrets (.secrets\, git-ignored): random values from the cryptographic generator, generated once, never overwritten
# ---------------------------------------------------------------------------------------------------------------------------------

function New-RandomBytes([int]$Count) {
    $bytes = New-Object byte[] $Count
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    return , $bytes
}

# URL-safe token without padding: 43 characters for 32 bytes
function New-RandomToken([int]$Bytes = 32) {
    return ([Convert]::ToBase64String((New-RandomBytes $Bytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_'))
}

function Get-SecretFile([string]$Name) { return (Join-Path (Get-SecretsDir) $Name) }

function Get-Secret([string]$Name) {
    $file = Get-SecretFile $Name
    if (-not (Test-Path -LiteralPath $file)) { throw "Secret '$Name' fehlt in .secrets\ - bitte .\start.ps1 ausfuehren, das erzeugt es." }
    return ([System.IO.File]::ReadAllText($file)).Trim()
}

function Write-SecretFile([string]$Name, [string]$Value) {
    # ASCII without BOM and without a trailing newline: the containers read the file content as the value
    [System.IO.File]::WriteAllText((Get-SecretFile $Name), $Value, (New-Object System.Text.ASCIIEncoding))
}

# Only the current user may read the secrets folder (the Windows counterpart of chmod 700/600); best effort
function Protect-SecretsDir {
    $dir = Get-SecretsDir
    $user = "$env:USERDOMAIN\$env:USERNAME"
    Invoke-Native 'icacls.exe' @($dir, '/inheritance:r', '/grant:r', "${user}:(OI)(CI)F") -AllowFail -Quiet | Out-Null
}

# Takes over values from an older .env (before the secrets moved to .secrets\): the existing database volumes were initialised with
# those passwords, and the encryption key protects stored bank credentials - generating new ones would lock the data out.
function Import-LegacySecrets {
    $map = [ordered]@{
        POSTGRES_PASSWORD = 'postgres_password'
        JWT_SECRET        = 'jwt_secret'
        ENCRYPTION_KEY    = 'encryption_key'
    }
    foreach ($key in $map.Keys) {
        $target = Get-SecretFile $map[$key]
        if (Test-Path -LiteralPath $target) { continue }
        $value = Get-EnvValue $key
        if ($value -and $value -notmatch '^CHANGE_ME') {
            Write-SecretFile $map[$key] $value
            Write-Warn "$key aus der alten .env nach .secrets\$($map[$key]) uebernommen (bestehende Datenbank-Volumes und gespeicherte Bankdaten brauchen genau diesen Wert). Die Zeile in .env kann geloescht werden."
        }
    }
}

function Initialize-Secrets {
    $dir = Get-SecretsDir
    if (-not (Test-Path -LiteralPath $dir)) {
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
        Protect-SecretsDir
    }
    Import-LegacySecrets
    $generated = @()
    $defs = [ordered]@{
        # Only the optional "postgres-import" container of docker-compose.yml reads this one (an existing dev volume was created with it)
        postgres_password = { New-RandomToken 32 }
        jwt_secret        = { New-RandomToken 48 }
        encryption_key    = { New-RandomToken 48 }
    }
    foreach ($name in $defs.Keys) {
        if (Test-Path -LiteralPath (Get-SecretFile $name)) { continue }
        Write-SecretFile $name (& $defs[$name])
        $generated += $name
    }
    if ($generated.Count -gt 0) {
        Write-Ok "Zufaellige Secrets erzeugt: $($generated -join ', ') (Ordner .secrets\, nicht im Repository)."
    }
}

# ---------------------------------------------------------------------------------------------------------------------------------
# Ports: fixed block, no silent fallback
# ---------------------------------------------------------------------------------------------------------------------------------

function Get-PortOwner([int]$Port) {
    $conn = Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $conn) { return $null }
    $ownerId = [int]$conn.OwningProcess
    $info = Get-CimInstance Win32_Process -Filter "ProcessId=$ownerId" -ErrorAction SilentlyContinue
    $name = if ($info) { $info.Name } else { "PID $ownerId" }
    $path = if ($info -and $info.ExecutablePath) { $info.ExecutablePath } else { '(Pfad nicht lesbar)' }
    $cmd = if ($info -and $info.CommandLine) { $info.CommandLine } else { '' }
    return [pscustomobject]@{ ProcessId = $ownerId; Name = $name; Path = $path; CommandLine = $cmd }
}

# True when the port is published by one of this project's own containers
function Test-OwnContainerPort([int]$Port) {
    $lines = Get-NativeOutput 'docker' @('ps', '--filter', "label=com.docker.compose.project=$($script:ProjectName)", '--format', '{{.Ports}}')
    foreach ($line in $lines) { if ($line -match "[:\]]$Port->") { return $true } }
    return $false
}

# True when the listener is this project's own dev process: Vite from frontend\ or the backend from backend\
function Test-OwnDevProcess([string]$Service, $Owner) {
    if (-not $Owner) { return $false }
    $haystack = "$($Owner.Path) $($Owner.CommandLine)"
    if ($Service -eq 'frontend') {
        $dir = (Join-Path $script:RootDir 'frontend') + '\'
        return ($Owner.Name -like 'node*' -and $haystack -like "*$dir*")
    }
    if ($Service -eq 'backend') {
        $dir = (Join-Path $script:RootDir 'backend') + '\'
        # dotnet.exe (dotnet run/watch) or, since .NET 11, the apphost Klarix.Api.exe started from backend\bin\...; a process that is
        # still running from before the rename is the Legacy apphost Fluxo.Api.exe
        return (($Owner.Name -like 'dotnet*' -or $Owner.Name -like 'Klarix.Api*' -or $Owner.Name -like 'Fluxo.Api*') -and $haystack -like "*$dir*")
    }
    return $false
}

function Stop-ProcessTree([int]$ProcessId) {
    $null = & taskkill.exe /PID $ProcessId /T /F 2>&1
}

function Stop-OwnPortProcess([string]$Service, [int]$Port, $Owner) {
    Write-Step "Beende eigenen Klarix-Prozess auf Port $Port ($Service`: $($Owner.Name), PID $($Owner.ProcessId))..."
    Stop-ProcessTree $Owner.ProcessId
    $deadline = (Get-Date).AddSeconds(15)
    while ((Get-Date) -lt $deadline -and (Get-PortOwner $Port)) { Start-Sleep -Milliseconds 300 }
    if (Get-PortOwner $Port) { throw "Port $Port ($Service) wurde nach dem Beenden nicht frei. Bitte den Prozess mit PID $($Owner.ProcessId) pruefen." }
}

function Get-NextFreePort([int]$From, [int[]]$Skip) {
    for ($port = $From + 1; $port -le $From + 500; $port++) {
        # The rest of the own block (5326-5329) belongs to the test setup
        if ($port -ge 5320 -and $port -le 5329) { continue }
        if ($Skip -contains $port) { continue }
        if (Get-PortOwner $port) { continue }
        return $port
    }
    throw "Kein freier Ausweichport oberhalb von $From gefunden."
}

# The ports of an alternative-port run are remembered so that status, stop and logs find that run
function Get-PortStateFile { return (Join-Path (Get-RunDir) 'dev-ports.json') }

function Read-PortState {
    $file = Get-PortStateFile
    if (-not (Test-Path -LiteralPath $file)) { return $null }
    try { return (Get-Content -LiteralPath $file -Raw | ConvertFrom-Json) } catch { return $null }
}

function Write-PortState {
    $file = Get-PortStateFile
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $file) | Out-Null
    $state = @{}
    foreach ($key in $script:Ports.Keys) { $state[$key] = $script:Ports[$key] }
    [System.IO.File]::WriteAllText($file, ($state | ConvertTo-Json -Compress), (New-Object System.Text.ASCIIEncoding))
}

function Clear-PortState { Remove-Item -LiteralPath (Get-PortStateFile) -Force -ErrorAction SilentlyContinue }

# Applies the ports of the last run (when it was an alternative-port run) to $script:Ports
function Use-RememberedPorts {
    $state = Read-PortState
    if (-not $state) { return }
    foreach ($key in @($script:Ports.Keys)) {
        if ($state.PSObject.Properties.Name -contains $key) { $script:Ports[$key] = [int]$state.$key }
    }
}

function Reset-RegisteredPorts {
    foreach ($key in $script:RegisteredPorts.Keys) { $script:Ports[$key] = $script:RegisteredPorts[$key] }
}

function Test-AlternativePorts {
    foreach ($key in $script:RegisteredPorts.Keys) { if ($script:Ports[$key] -ne $script:RegisteredPorts[$key]) { return $true } }
    return $false
}

# The compose file, Vite and the Caddyfile get the ports of this run through the environment
function Set-PortEnvironment {
    foreach ($key in $script:Ports.Keys) { Set-Item -Path "Env:$($script:PortVariables[$key])" -Value "$($script:Ports[$key])" }
}

# Decides the ports of this start from the registered block:
#  - own process or container on a port: stopped / kept, the same port is used again
#  - foreign program: hard stop naming program, PID and path, the next free port and the ready command with -Ausweichport;
#    with -Ausweichport the next free port is used for this run only (the registered ports are never changed)
function Resolve-DevPorts([string[]]$Services, [switch]$Ausweichport) {
    $conflicts = @()
    foreach ($name in $Services) {
        $port = $script:Ports[$name]
        $owner = Get-PortOwner $port
        if (-not $owner) { continue }
        if ($name -eq 'frontend' -or $name -eq 'backend') {
            if (Test-OwnDevProcess $name $owner) { Stop-OwnPortProcess $name $port $owner; continue }
        }
        elseif (Test-OwnContainerPort $port) { continue }
        $conflicts += [pscustomobject]@{ Service = $name; Port = $port; Owner = $owner; Alternative = 0 }
    }
    if ($conflicts.Count -eq 0) { return }

    $taken = @($script:Ports.Values)
    foreach ($conflict in $conflicts) {
        $next = Get-NextFreePort $conflict.Port $taken
        $taken += $next
        $conflict.Alternative = $next
    }

    if (-not $Ausweichport) {
        $lines = @()
        foreach ($conflict in $conflicts) {
            $lines += "Port $($conflict.Port) ($($conflict.Service)) ist von einem fremden Programm belegt: $($conflict.Owner.Name), PID $($conflict.Owner.ProcessId), Pfad $($conflict.Owner.Path)."
            $lines += "  Naechster freier Port: $($conflict.Alternative)."
        }
        $lines += "Das fremde Programm wird nicht beendet. Mit freien Ausweichports nur fuer diesen Lauf starten: .\start.ps1 -Ausweichport"
        throw ($lines -join [Environment]::NewLine)
    }

    foreach ($conflict in $conflicts) {
        Write-Warn "Port $($conflict.Port) ($($conflict.Service)) ist durch $($conflict.Owner.Name) (PID $($conflict.Owner.ProcessId)) belegt - dieser Lauf nutzt stattdessen Port $($conflict.Alternative)."
        $script:Ports[$conflict.Service] = $conflict.Alternative
    }
}

# ---------------------------------------------------------------------------------------------------------------------------------
# Native dev processes (backend: dotnet watch, frontend: Vite) - hidden, logged to .logs\, never a window or a browser
# ---------------------------------------------------------------------------------------------------------------------------------

function Get-PidFile { return (Join-Path (Get-RunDir) 'dev-pids.json') }

function Read-Pids {
    $file = Get-PidFile
    if (-not (Test-Path -LiteralPath $file)) { return @{} }
    try {
        $obj = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
        $result = @{}
        foreach ($p in $obj.PSObject.Properties) { $result[$p.Name] = [int]$p.Value }
        return $result
    }
    catch { return @{} }
}

function Write-Pids([hashtable]$Pids) {
    New-Item -ItemType Directory -Force -Path (Get-RunDir) | Out-Null
    [System.IO.File]::WriteAllText((Get-PidFile), ($Pids | ConvertTo-Json -Compress), (New-Object System.Text.ASCIIEncoding))
}

function Test-ProcessAlive([int]$ProcessId) {
    return [bool](Get-Process -Id $ProcessId -ErrorAction SilentlyContinue)
}

# Environment of the native backend. Secrets reach the process only through its environment (never its command line).
# $script:NewDatabase (set by start.ps1 -NeueDatenbank) hands KLARIX_NEW_DATABASE=1 to this one start.
$script:NewDatabase = $false
function Get-BackendEnvironment {
    $vars = [ordered]@{
        # Production on purpose: the local setup behaves exactly like a customer's (no dev-only roles or seeds)
        ASPNETCORE_ENVIRONMENT                 = 'Production'
        DATA_PATH                              = (Get-DataDir)
        # The backend's own backups (SQLite backup function, every copy checked): .backups\auto\sqlite\auto\recent and friends. On the host
        # on purpose, never inside the data folder: deleting .data\ must not take the backups with it.
        BACKUP_PATH                            = (Get-SqliteBackupDir)
        BACKUP_INTERVAL_HOURS                  = (Get-EnvValue 'BACKUP_INTERVAL_HOURS' '6')
        KLARIX_CHANNEL                         = 'dev'
        Jwt__Secret                            = (Get-Secret 'jwt_secret')
        Jwt__Issuer                            = 'klarix-api'
        Jwt__Audience                          = 'klarix-ui'
        Encryption__Key                        = (Get-Secret 'encryption_key')
        # Hosts: localhost, klarix.localhost (and the former fluxo.localhost) and IPs are always allowed by the backend, so ALLOWED_HOSTS stays empty here.
        # Caddy (-Caddy) reaches the native backend through host.docker.internal, so the backend sees the Docker Desktop network as the
        # source address; only these private ranges may set X-Forwarded-*. Override with TRUSTED_PROXIES in .env when the backend log
        # line "X-Forwarded-Header von ... ignoriert" names another address. Vite's proxy comes from loopback, which is always trusted.
        TRUSTED_PROXIES                        = (Get-EnvValue 'TRUSTED_PROXIES' '192.168.65.0/24,172.16.0.0/12')
        # dotnet watch never opens a browser and never waits for a key press (rude edits restart the app)
        DOTNET_WATCH_SUPPRESS_LAUNCH_BROWSER   = '1'
        DOTNET_WATCH_SUPPRESS_BROWSER_REFRESH  = '1'
        DOTNET_WATCH_RESTART_ON_RUDE_EDIT      = '1'
        DOTNET_NOLOGO                          = '1'
        DOTNET_CLI_TELEMETRY_OPTOUT            = '1'
        # Settings of the one-time move from PostgreSQL that a shell may still carry: an empty value removes the variable for the child.
        # A stray DB_HOST would otherwise make the first start of a new dev database read from some PostgreSQL server.
        DB_HOST                                = ''
        DB_PORT                                = ''
        DB_NAME                                = ''
        DB_USER                                = ''
        DB_PASSWORD                            = ''
        DB_PASSWORD_FILE                       = ''
        KLARIX_POSTGRES_REIMPORT               = ''
        KLARIX_SECRETS_CREATED                 = ''
        # Only -NeueDatenbank sets it (one deliberate start with an empty database next to an old data folder)
        KLARIX_NEW_DATABASE                    = $(if ($script:NewDatabase) { '1' } else { '' })
    }
    return $vars
}

function Get-FrontendEnvironment {
    return [ordered]@{
        KLARIX_FRONTEND_PORT = "$($script:Ports['frontend'])"
        KLARIX_BACKEND_PORT  = "$($script:Ports['backend'])"
        KLARIX_CHANNEL      = 'dev'
        # Vite never opens a browser
        BROWSER             = 'none'
    }
}

# Starts a hidden background process with the given environment and log files. The environment is set on this PowerShell process only
# for the moment of the start (the child inherits it) and restored afterwards.
function Start-DevProcess([string]$Name, [string]$FilePath, [string[]]$Arguments, [string]$WorkingDirectory, [System.Collections.IDictionary]$Environment) {
    New-Item -ItemType Directory -Force -Path (Get-LogDir) | Out-Null
    $out = Join-Path (Get-LogDir) "$Name.log"
    $err = Join-Path (Get-LogDir) "$Name.err.log"
    $saved = @{}
    foreach ($key in $Environment.Keys) {
        $saved[$key] = [Environment]::GetEnvironmentVariable($key, 'Process')
        [Environment]::SetEnvironmentVariable($key, [string]$Environment[$key], 'Process')
    }
    try {
        $proc = Start-Process -FilePath $FilePath -ArgumentList $Arguments -WorkingDirectory $WorkingDirectory -WindowStyle Hidden `
            -RedirectStandardOutput $out -RedirectStandardError $err -PassThru
    }
    finally {
        foreach ($key in $saved.Keys) { [Environment]::SetEnvironmentVariable($key, $saved[$key], 'Process') }
    }
    $pids = Read-Pids
    $pids[$Name] = $proc.Id
    Write-Pids $pids
    return $proc
}

function Start-DevBackend {
    Write-Step "Starte Backend (dotnet watch) im Hintergrund auf http://127.0.0.1:$($script:Ports['backend'])..."
    $dotnetArgs = @('watch', '--non-interactive', 'run', '--no-launch-profile', '--project', 'backend', '--urls', "http://127.0.0.1:$($script:Ports['backend'])")
    $null = Start-DevProcess 'backend' 'dotnet.exe' $dotnetArgs $script:RootDir (Get-BackendEnvironment)
}

# Runs one of the backend's one-off commands ("restore <file>", "import") with the environment of the dev backend: same data folder, same
# backup folder, same keys. The environment of this PowerShell process is restored afterwards. Returns the exit code of the command.
function Invoke-DevBackendCommand([string[]]$CommandArguments) {
    $vars = Get-BackendEnvironment
    $saved = @{}
    foreach ($key in $vars.Keys) {
        $saved[$key] = [Environment]::GetEnvironmentVariable($key, 'Process')
        [Environment]::SetEnvironmentVariable($key, [string]$vars[$key], 'Process')
    }
    try { return (Invoke-Native 'dotnet.exe' (@('run', '--no-launch-profile', '--project', 'backend', '--') + $CommandArguments) -AllowFail) }
    finally {
        foreach ($key in $saved.Keys) { [Environment]::SetEnvironmentVariable($key, $saved[$key], 'Process') }
    }
}

function Start-DevFrontend {
    $frontendDir = Join-Path $script:RootDir 'frontend'
    # "marked" and the Inter font files generate the HTML manual (npm run dev runs docs:web first, see frontend/package.json); an older
    # node_modules folder without them is installed again.
    $manualTools = @('marked', '@fontsource/inter') | ForEach-Object { Join-Path (Join-Path $frontendDir 'node_modules') $_ }
    if (($manualTools | Where-Object { -not (Test-Path -LiteralPath $_) }).Count -gt 0) {
        Write-Step "Installiere die Frontend-Pakete (npm ci)..."
        Push-Location $frontendDir
        try { Invoke-Native 'npm.cmd' @('ci') | Out-Null } finally { Pop-Location }
    }
    Write-Step "Starte Frontend (Vite, HTTPS mit mkcert; erzeugt vorher das HTML-Handbuch unter /handbuch/) im Hintergrund auf Port $($script:Ports['frontend'])..."
    $null = Start-DevProcess 'frontend' 'cmd.exe' @('/d', '/c', 'npm.cmd run dev') $frontendDir (Get-FrontendEnvironment)
}

# Stops the recorded process trees (npm/dotnet wrappers and their children) and anything of this project still listening on its ports
function Stop-DevProcess([string]$Name) {
    $pids = Read-Pids
    if ($pids.ContainsKey($Name)) {
        $id = $pids[$Name]
        if (Test-ProcessAlive $id) { Write-Step "Beende $Name (PID $id mit allen Unterprozessen)..."; Stop-ProcessTree $id }
        $pids.Remove($Name)
        Write-Pids $pids
    }
    # A listener of this project that is not (or no longer) in the PID file, e.g. after a crashed script
    $port = $script:Ports[$Name]
    $owner = Get-PortOwner $port
    if ($owner -and (Test-OwnDevProcess $Name $owner)) { Stop-OwnPortProcess $Name $port $owner }
    elseif ($owner) { Write-Warn "Port $port ($Name) gehoert dem fremden Programm $($owner.Name) (PID $($owner.ProcessId), $($owner.Path)) und wird nicht beendet." }
}

# Compiled certificate callback: a PowerShell scriptblock cannot be used as ServicePointManager callback because it is invoked on
# a thread without a runspace. Certificate errors are accepted ONLY for loopback hosts (localhost, *.localhost, 127.0.0.1, ::1).
if (-not ('Klarix.DevCertCheck' -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.Net;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

namespace Klarix {
    public static class DevCertCheck {
        public static readonly RemoteCertificateValidationCallback Callback = Validate;

        private static bool Validate(object sender, X509Certificate certificate, X509Chain chain, SslPolicyErrors errors) {
            if (errors == SslPolicyErrors.None) { return true; }
            WebRequest request = sender as WebRequest;
            if (request == null || request.RequestUri == null) { return false; }
            string host = request.RequestUri.Host;
            if (host.StartsWith("[") && host.EndsWith("]")) { host = host.Substring(1, host.Length - 2); }
            if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)) { return true; }
            if (host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)) { return true; }
            IPAddress address;
            return IPAddress.TryParse(host, out address) && IPAddress.IsLoopback(address);
        }
    }
}
"@
}

function Test-HttpEndpoint([string]$Url, [int]$TimeoutSeconds = 30, [switch]$IgnoreCertificateErrors) {
    # Windows PowerShell 5.1 has no -SkipCertificateCheck: the certificate callback is relaxed only for this check, and only for loopback hosts
    $previous = $null
    if ($IgnoreCertificateErrors) {
        $previous = [System.Net.ServicePointManager]::ServerCertificateValidationCallback
        [System.Net.ServicePointManager]::ServerCertificateValidationCallback = [Klarix.DevCertCheck]::Callback
    }
    try {
        $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
        while ((Get-Date) -lt $deadline) {
            try {
                $response = Invoke-WebRequest -Uri $Url -UseBasicParsing -TimeoutSec 5
                if ($response.StatusCode -ge 200 -and $response.StatusCode -lt 500) { return $true }
            }
            catch { Start-Sleep -Seconds 2 }
        }
        return $false
    }
    finally {
        if ($IgnoreCertificateErrors) { [System.Net.ServicePointManager]::ServerCertificateValidationCallback = $previous }
    }
}

# Waits until the backend answers on /api/health. A refusal of the backend ("Start abgebrochen: ...", for example a database problem) is
# reported at once with its own line instead of after the whole timeout: dotnet watch keeps running after the application ended.
function Wait-DevBackend([int]$TimeoutSeconds = 240) {
    $url = "http://127.0.0.1:$($script:Ports['backend'])/api/health"
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        if (Test-HttpEndpoint $url -TimeoutSeconds 2) { return $true }
        foreach ($suffix in @('.log', '.err.log')) {
            $file = Join-Path (Get-LogDir) "backend$suffix"
            if (-not (Test-Path -LiteralPath $file)) { continue }
            $hit = Select-String -LiteralPath $file -Pattern 'Start abgebrochen:' -SimpleMatch -ErrorAction SilentlyContinue | Select-Object -Last 1
            if ($hit) { throw "Das Backend hat den Start abgebrochen:$([Environment]::NewLine)$($hit.Line.Trim())" }
        }
    }
    return $false
}

function Show-LogTail([string]$Name, [int]$Lines = 30) {
    foreach ($suffix in @('.log', '.err.log')) {
        $file = Join-Path (Get-LogDir) "$Name$suffix"
        if ((Test-Path -LiteralPath $file) -and (Get-Item -LiteralPath $file).Length -gt 0) {
            Write-Host "=== $Name$suffix (letzte $Lines Zeilen) ===" -ForegroundColor Cyan
            Get-Content -LiteralPath $file -Tail $Lines
        }
    }
}

# ---------------------------------------------------------------------------------------------------------------------------------
# Database backups: made by the backend itself (SQLite backup function), see BACKUP_PATH in Get-BackendEnvironment
# ---------------------------------------------------------------------------------------------------------------------------------

# Root of the backend's backups: auto\recent, auto\daily, before-migration, manual and before-restore below it (names klarix-*.db)
function Get-SqliteBackupDir {
    if ($script:DemoMode) { return (Join-Path $script:RootDir '.backups\demo\sqlite') }
    return (Join-Path (Get-BackupDir) 'sqlite')
}

# All backups of the dev database, newest first: objects with Folder (the subfolder kind), Name, Path, Length and Time
function Get-DevBackups {
    $root = Get-SqliteBackupDir
    $found = @()
    foreach ($sub in @('auto\recent', 'auto\daily', 'before-migration', 'manual', 'before-restore')) {
        $dir = Join-Path $root $sub
        if (-not (Test-Path -LiteralPath $dir)) { continue }
        foreach ($file in (Get-ChildItem -LiteralPath $dir -Filter '*.db' -File -ErrorAction SilentlyContinue)) {
            if ($file.Name -like '.tmp-*' -or $file.Name -like '*.tmp') { continue }
            $found += [pscustomobject]@{ Folder = $sub; Name = $file.Name; Path = $file.FullName; Length = $file.Length; Time = $file.LastWriteTime }
        }
    }
    return @($found | Sort-Object Time -Descending)
}

# ---------------------------------------------------------------------------------------------------------------------------------
# Demo data (start.ps1 -Demo / -DemoNeu): a separate demo database filled with invented data for live demos
# ---------------------------------------------------------------------------------------------------------------------------------

# The demo password lives in a git-ignored file in .secrets\ (never in the repository, never in code or docs) and NOT in .data\demo, so -DemoNeu,
# which deletes the demo data, does not delete it. It is plain text on purpose: the owner reads it from there and may replace it with their own.
function Get-DemoCredentialsFile { return (Join-Path (Get-SecretsDir) 'demo-zugang.txt') }

# Index 0..($Count-1) from the cryptographic generator without modulo bias (bytes above the largest multiple of $Count are dropped)
function Get-RandomIndex([int]$Count) {
    $limit = 256 - (256 % $Count)
    while ($true) {
        $b = (New-RandomBytes 1)[0]
        if ($b -lt $limit) { return ($b % $Count) }
    }
}

# A readable, easy to type password that meets the app's rules: two pronounceable words (consonant-vowel syllables, the first capitalised),
# a hyphen and four digits, e.g. "Tavomi-kerusa-4827" in shape. About 50 bits, 18 characters, upper case and digit included.
function New-DemoPassword {
    $consonants = 'bdfgklmnprstvz'.ToCharArray()
    $vowels = 'aeiou'.ToCharArray()
    $word = {
        $letters = for ($i = 0; $i -lt 3; $i++) { $consonants[(Get-RandomIndex $consonants.Count)]; $vowels[(Get-RandomIndex $vowels.Count)] }
        -join $letters
    }
    $first = & $word
    $second = & $word
    $digits = -join (1..4 | ForEach-Object { Get-RandomIndex 10 })
    return ($first.Substring(0, 1).ToUpper() + $first.Substring(1) + '-' + $second + '-' + $digits)
}

# The stored demo password: read from the file (validated against the app's rules, so an edited weak password gives a clear message) or, when
# the file is missing, generated and written once. Returns Password and Created. Throws a German message when the file is unusable.
function Get-DemoStoredPassword {
    $file = Get-DemoCredentialsFile
    if (Test-Path -LiteralPath $file) {
        $line = @(Get-Content -LiteralPath $file -Encoding UTF8 | Where-Object { $_ -match '^\s*Passwort\s*:\s*\S' }) | Select-Object -First 1
        if (-not $line) { throw "In $file steht keine Zeile 'Passwort: ...'. Die Zeile ergaenzen oder die Datei loeschen (dann wird ein neues Passwort erzeugt)." }
        $password = ($line -replace '^\s*Passwort\s*:\s*', '').TrimEnd()
        $problem = @(Get-DemoPasswordProblem $password)
        if ($problem.Count -gt 0) { throw "$($problem[0]) Es steht in $file; dort ein anderes Passwort eintragen oder die Datei loeschen (dann wird ein neues erzeugt)." }
        return [pscustomobject]@{ Password = $password; Created = $false }
    }
    $dir = Get-SecretsDir
    if (-not (Test-Path -LiteralPath $dir)) {
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
        Protect-SecretsDir
    }
    $password = New-DemoPassword
    $text = @(
        'Klarix Demo-Zugang (nur auf diesem Rechner, nicht im Repository; alle Demo-Daten sind erfunden)',
        '',
        'Benutzer: admin',
        'Benutzer: jonas',
        'Benutzer: lena',
        "Passwort: $password",
        '',
        'Das Passwort gilt fuer alle drei Benutzer und wird bei jedem frischen Demo-Start verwendet (.\start.ps1 -DemoNeu oder Demo.cmd).',
        'Es darf geaendert werden (mindestens 8 Zeichen); die Datei loeschen erzeugt ein neues. Nur die Zeile "Passwort:" wird gelesen.',
        ''
    ) -join [Environment]::NewLine
    [System.IO.File]::WriteAllText($file, $text, (New-Object System.Text.UTF8Encoding($false)))
    return [pscustomobject]@{ Password = $password; Created = $true }
}

# Deletes the demo data and the demo backups (and nothing else): both paths are fixed below the repository, and a folder that is
# not exactly there is never touched. The backend must be stopped before (it holds the lock file of the data folder).
function Remove-DemoData {
    foreach ($relative in @('.data\demo', '.backups\demo')) {
        $path = Join-Path $script:RootDir $relative
        if (-not (Test-Path -LiteralPath $path)) { continue }
        $resolved = (Resolve-Path -LiteralPath $path).Path
        if ($resolved -ne [System.IO.Path]::GetFullPath($path).TrimEnd('\')) { throw "Demo-Ordner wird nicht geloescht (unerwarteter Pfad): $resolved" }
        Write-Step "Loesche den alten Demo-Stand ($relative)..."
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}

# Checks a demo password (the stored one, or one given with start.ps1 -DemoPasswort) against the app's password rules, before anything is deleted or started.
# A fresh demo database has the default policy (AppSettingsService: minimum length 8 = MinPasswordLengthFloor, no upper case or digit required,
# FieldRules.PasswordMaxLength 128); the seed script checks the live rules of the instance again (GET /api/auth/rules) before it creates anything.
# Returns the line of the message, or nothing when the password is fine. Used by start.ps1 and by scripts\demo\demo.ps1.
function Get-DemoPasswordProblem([string]$Password) {
    $minLength = 8
    $maxLength = 128
    $problems = @()
    if ($Password.Length -lt $minLength) { $problems += "mindestens $minLength Zeichen (das gewaehlte Passwort hat $($Password.Length))" }
    if ($Password.Length -gt $maxLength) { $problems += "hoechstens $maxLength Zeichen (das gewaehlte Passwort hat $($Password.Length))" }
    if ($problems.Count -eq 0) { return @() }
    return @("Das gewaehlte Demo-Passwort erfuellt die Regeln der App nicht: $($problems -join '; ').")
}

# Fills the (empty) demo backend through its API, see scripts\demo\seed-demo.mjs. A backend that already has users is left alone.
# The demo password reaches the seed script only through its environment (KLARIX_DEMO_PASSWORD, never the command line) and is removed from
# this process again afterwards. Without one (not expected from start.ps1) the seed script generates a random password and prints it once.
function Invoke-DemoSeed([string]$Password = '') {
    if (-not (Get-Command node -ErrorAction SilentlyContinue)) { throw "Node.js wurde nicht gefunden (wird zum Fuellen der Demo gebraucht)." }
    Write-Step "Fuelle die Demo mit erfundenen Daten (nur ueber die API, die Buchungen direkt in die Demo-Datenbank)..."
    $seedArgs = @(
        (Join-Path $script:RootDir 'scripts\demo\seed-demo.mjs'),
        '--api', "http://127.0.0.1:$($script:Ports['backend'])",
        '--data', (Get-DataDir),
        '--url', "https://localhost:$($script:Ports['frontend'])"
    )
    $previous = [Environment]::GetEnvironmentVariable('KLARIX_DEMO_PASSWORD', 'Process')
    try {
        [Environment]::SetEnvironmentVariable('KLARIX_DEMO_PASSWORD', $(if ($Password) { $Password } else { $null }), 'Process')
        $code = Invoke-Native 'node' $seedArgs -AllowFail
    }
    finally { [Environment]::SetEnvironmentVariable('KLARIX_DEMO_PASSWORD', $previous, 'Process') }
    if ($code -eq 10) {
        if ($Password) {
            Write-Warn "Die Demo war schon gefuellt: das mit -DemoPasswort gewaehlte Passwort gilt nur beim Fuellen und wurde NICHT gesetzt. Fuer einen frischen Stand mit diesem Passwort: .\start.ps1 -DemoNeu -DemoPasswort <Passwort>"
        }
        else { Write-Warn "Die Demo war schon gefuellt (Benutzer admin, Passwort in $(Get-DemoCredentialsFile)). Frischer Stand: .\start.ps1 -DemoNeu" }
        # Exit code 10 only means "already filled": reset it, otherwise start.ps1 (which ends without an explicit exit) reports it as its own exit code.
        $global:LASTEXITCODE = 0
    }
    elseif ($code -ne 0) { throw "Das Fuellen der Demo ist fehlgeschlagen (Exit Code $code). Details oben; neu anfangen mit .\start.ps1 -DemoNeu" }
}
