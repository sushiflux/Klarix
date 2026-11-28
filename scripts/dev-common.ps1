<#
  Shared helpers for start.ps1 and scripts\backup\restore-db.ps1. Windows PowerShell 5.1 compatible.
  Console output is German and ASCII-only.
#>

$script:RootDir = Split-Path -Parent $PSScriptRoot
# Scratch or test stacks use their own Compose project name (skill rule); KLARIX_COMPOSE_PROJECT overrides the default
# (FLUXO_COMPOSE_PROJECT is its legacy name and is still read when only the old one is set).
$script:ProjectName = if ($env:KLARIX_COMPOSE_PROJECT) { $env:KLARIX_COMPOSE_PROJECT } elseif ($env:FLUXO_COMPOSE_PROJECT) { $env:FLUXO_COMPOSE_PROJECT } else { 'klarix' }
# Legacy: before the rename the dev stack ran as Compose project "fluxo" (containers fluxo-*). Only the real stack (default project name)
# takes over from it; a scratch stack with its own name never touches it. KLARIX_LEGACY_COMPOSE_PROJECT lets a test name a throwaway
# "old" project instead.
$script:LegacyProjectName = if ($env:KLARIX_LEGACY_COMPOSE_PROJECT) { $env:KLARIX_LEGACY_COMPOSE_PROJECT } elseif ($script:ProjectName -eq 'klarix') { 'fluxo' } else { '' }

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
function Get-DataDir { return (Join-Path $script:RootDir '.data\backend') }
function Get-EnvFile { return (Join-Path $script:RootDir '.env') }

# Runs a native program; PowerShell 5.1 wraps native stderr lines in error records, which "Stop" would turn into terminating
# errors even for harmless progress output - so the exit code is the only success signal.
function Invoke-Native([string]$Exe, [string[]]$Arguments, [switch]$AllowFail, [switch]$Quiet) {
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

# PostgreSQL is the only database. An old .env (or environment) that still names another provider stops the start with a clear message
# instead of silently running on PostgreSQL; the backend refuses the same values by itself.
function Assert-PostgresOnly {
    foreach ($source in @(@{ Name = '.env'; Value = (Get-EnvValue 'DB_PROVIDER') }, @{ Name = 'Umgebungsvariable'; Value = $env:DB_PROVIDER })) {
        $value = "$($source.Value)".Trim()
        if ($value -and $value -notmatch '^(?i)(postgres|postgresql)$') {
            if ($value -match '^(?i)(mssql|sqlserver)$') {
                throw "DB_PROVIDER=$value ($($source.Name)): SQL Server wird nicht mehr unterstuetzt, Klarix laeuft nur mit PostgreSQL. Die Zeile DB_PROVIDER aus der $($source.Name) entfernen (oder auf postgres setzen); Daten aus SQL Server vorher nach PostgreSQL uebertragen."
            }
            throw "DB_PROVIDER=$value ($($source.Name)) ist kein gueltiger Wert. Klarix laeuft nur mit PostgreSQL: die Zeile DB_PROVIDER entfernen (oder auf postgres setzen)."
        }
    }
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
function Get-BackendEnvironment {
    # The default stays "fluxo": existing dev volumes were created with it, and a missing key must find them (new clones get POSTGRES_DB from .env.example)
    $db = Get-EnvValue 'POSTGRES_DB' 'fluxo'
    return [ordered]@{
        # Production on purpose: the local setup behaves exactly like a customer's (no dev-only roles or seeds)
        ASPNETCORE_ENVIRONMENT                 = 'Production'
        DATA_PATH                              = (Get-DataDir)
        KLARIX_CHANNEL                         = 'dev'
        DB_HOST                                = '127.0.0.1'
        DB_PORT                                = "$($script:Ports['postgres'])"
        DB_NAME                                = $db
        DB_USER                                = (Get-EnvValue 'POSTGRES_USER' 'flux')
        DB_PASSWORD                            = (Get-Secret 'postgres_password')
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
    }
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
# Database backups
# ---------------------------------------------------------------------------------------------------------------------------------

# Triggers one more backup right before a stop or restart (best effort: a missing or busy sidecar never blocks the stop)
function Invoke-PreStopBackup {
    $running = @(Get-NativeOutput 'docker' @('compose', '-p', $script:ProjectName, 'ps', '--format', '{{.Service}}'))
    if ($running -contains 'postgres-backup') {
        Write-Step "Letzte Datenbank-Sicherung vor dem Beenden (postgres-backup)..."
        $null = Invoke-Native 'docker' @('compose', '-p', $script:ProjectName, 'exec', '-T', 'postgres-backup', 'sh', '/tmp/postgres-backup.sh', 'once') -AllowFail
    }
}

# Legacy: takes over from a dev stack that still runs under the former Compose project name ("fluxo", containers fluxo-*). Two PostgreSQL
# processes on one data folder do damage, and both stacks use the same volume (its name keeps the old product name), so the old
# containers must be gone before the first container of the new project starts. Order: one more database backup from the old backup
# sidecar (if it runs), then "down" of the old project - never with -v, so no volume is touched - then a check that nothing is left.
function Stop-LegacyComposeProject {
    $legacy = $script:LegacyProjectName
    if (-not $legacy -or $legacy -eq $script:ProjectName) { return }
    $containers = @(Get-NativeOutput 'docker' @('ps', '-a', '--filter', "label=com.docker.compose.project=$legacy", '--format', '{{.Names}}') | Where-Object { $_ })
    if ($containers.Count -eq 0) { return }
    Write-Step "Es laufen noch Container des fruehreren Compose-Projekts '$legacy' ($($containers -join ', ')). Sie werden vor dem Start abgeloest (Daten und Volumes bleiben)."

    $sidecar = @(Get-NativeOutput 'docker' @('ps', '--filter', "label=com.docker.compose.project=$legacy", '--filter', 'label=com.docker.compose.service=postgres-backup', '--format', '{{.Names}}') | Where-Object { $_ }) | Select-Object -First 1
    if ($sidecar) {
        Write-Step "Letzte Datenbank-Sicherung vor dem Beenden ($sidecar)..."
        $code = Invoke-Native 'docker' @('exec', $sidecar, 'sh', '/tmp/postgres-backup.sh', 'once') -AllowFail
        if ($code -ne 0) {
            throw "Die Sicherung im alten Container $sidecar ist fehlgeschlagen (Exit Code $code). Die alten Container laufen weiter, es wurde nichts beendet. Bitte erst die Ursache pruefen oder selbst sichern (Ablage: .backups\auto\postgres), dann die Container des Projekts '$legacy' mit docker compose -p $legacy down beenden."
        }
    }
    else { Write-Warn "Kein laufender Backup-Dienst im alten Projekt - es gibt keine frische Sicherung vor dem Beenden." }

    $null = Invoke-Native 'docker' @('compose', '-p', $legacy, '--profile', 'caddy', 'down', '--remove-orphans', '--timeout', '120')
    $left = @(Get-NativeOutput 'docker' @('ps', '-a', '--filter', "label=com.docker.compose.project=$legacy", '--format', '{{.Names}}') | Where-Object { $_ })
    if ($left.Count -gt 0) { throw "Container des alten Projekts '$legacy' sind noch da: $($left -join ', '). Bitte mit docker rm -f beenden (Volumes bleiben) und .\start.ps1 erneut ausfuehren." }
    Write-Ok "Das alte Projekt '$legacy' ist beendet. Die Daten im Volume sind unveraendert."
}
