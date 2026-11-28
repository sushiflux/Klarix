<#
  Klarix dev environment - start, stop, restart, status, logs. The one local environment is Dev and it runs natively: the backend
  (dotnet watch) and the frontend (Vite, HTTPS via mkcert) are background processes without a window; only what cannot run
  natively lives in Docker (PostgreSQL with its backup sidecar, optionally Caddy).

  PostgreSQL is the only database. A leftover DB_PROVIDER=mssql in .env stops the start with a clear message. The first start after the
  move to PostgreSQL 19 transfers the data of the old PostgreSQL 18 volume once (scripts\backup\upgrade-postgres.ps1); the old volume stays.

  .\start.ps1                  start (default): secrets, databases, backend, frontend; prints the URLs
  .\start.ps1 stop             last database backups, then stops backend, frontend and containers (volumes and data stay)
  .\start.ps1 restart          stop and start again
  .\start.ps1 status           processes, containers, newest backups
  .\start.ps1 logs [-Follow]   tail of the backend/frontend logs (.logs\) and the container logs
  .\start.ps1 -Caddy           additionally start Caddy (https://klarix.localhost:5325) and trust its local CA
  .\start.ps1 -Ausweichport    only after a port conflict: use the next free ports for this one run

  Ports are the fixed block 5320-5329 (frontend 5320, backend 5321, PostgreSQL 5322, Caddy 5324/5325; 5323 stays unused). A port held by
  this project's own process or container is taken over; a foreign program stops the start with its name, PID and path. The script
  never opens a window or a browser - it prints the URLs.
#>
param(
    [Parameter(Position = 0)]
    [ValidateSet('start', 'stop', 'restart', 'status', 'logs')]
    [string]$Action = 'start',

    [switch]$Ausweichport,
    [switch]$Caddy,
    [switch]$Follow
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'scripts\dev-common.ps1')
Set-Location $script:RootDir

Initialize-GitHooks

function Get-DisplayVersion {
    $file = Join-Path $script:RootDir 'version.txt'
    if (-not (Test-Path -LiteralPath $file)) { return '(keine version.txt)' }
    $lines = @(Get-Content -LiteralPath $file)
    $id = if ($lines.Count -gt 1 -and $lines[1].Trim()) { $lines[1].Trim() } else { $lines[0].Trim() }
    return "$id (</>)"
}

function Show-Urls {
    $front = $script:Ports['frontend']
    Write-Host ""
    Write-Host "Klarix $(Get-DisplayVersion)" -ForegroundColor Green
    Write-Host "  App:       https://localhost:$front  oder  https://klarix.localhost:$front"
    Write-Host "  API:       http://127.0.0.1:$($script:Ports['backend'])  (Health: /api/health)"
    Write-Host "  PostgreSQL 127.0.0.1:$($script:Ports['postgres'])"
    if ($Caddy) { Write-Host "  Caddy:     https://klarix.localhost:$($script:Ports['caddy-https'])  (HTTP $($script:Ports['caddy']) leitet um)" }
    if (Test-AlternativePorts) {
        Write-Host "  ACHTUNG: Dieser Lauf nutzt Ausweichports. Der naechste normale Start nutzt wieder $($script:RegisteredPorts['frontend'])/$($script:RegisteredPorts['backend'])." -ForegroundColor Magenta
    }
    Write-Host "  Logs:      .\start.ps1 logs      Status: .\start.ps1 status      Beenden: .\start.ps1 stop"
    Write-Host "  Backups:   .backups\auto\postgres (Wiederherstellen: scripts\backup\restore-db.ps1)"
}

# Trusts Caddy's local CA (only with -Caddy). Windows may show one confirmation dialog the first time.
function Install-CaddyRootCertificate {
    $tempCert = Join-Path $env:TEMP "klarix-caddy-root-$PID.crt"
    try {
        $code = Invoke-Native 'docker' @('compose', '-p', $script:ProjectName, 'cp', 'caddy:/data/caddy/pki/authorities/local/root.crt', $tempCert) -AllowFail -Quiet
        if ($code -ne 0 -or -not (Test-Path -LiteralPath $tempCert)) {
            Write-Warn "Das Caddy-Zertifikat konnte noch nicht gelesen werden - die Browser-Warnung ggf. spaeter mit .\start.ps1 -Caddy beheben."
            return
        }
        $cert = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($tempCert)
        if (Get-ChildItem Cert:\CurrentUser\Root | Where-Object { $_.Thumbprint -eq $cert.Thumbprint }) { return }
        Write-Step "Importiere das lokale Caddy-Zertifikat in den Windows-Zertifikatspeicher (nur aktueller Benutzer). Windows fragt dabei einmalig nach."
        $null = Invoke-Native 'certutil.exe' @('-user', '-addstore', '-f', 'ROOT', $tempCert) -AllowFail -Quiet
    }
    finally { Remove-Item -LiteralPath $tempCert -ErrorAction SilentlyContinue }
}

function Stop-DevStack {
    $docker = Test-DockerRunning
    if ($docker) { Invoke-PreStopBackup; Stop-LegacyComposeProject }
    Stop-DevProcess 'frontend'
    Stop-DevProcess 'backend'
    if ($docker) {
        Write-Step "Stoppe die Container (Volumes und Datenbank-Daten bleiben erhalten)..."
        $null = Invoke-Native 'docker' @('compose', '-p', $script:ProjectName, '--profile', 'caddy', 'down', '--remove-orphans') -AllowFail
    }
    Clear-PortState
}

# Port state of an alternative-port run, so stop/status/logs find it
Use-RememberedPorts

if ($Action -eq 'restart') {
    Stop-DevStack
    Reset-RegisteredPorts
    $Action = 'start'
}

switch ($Action) {
    'stop' {
        Write-Step "Beende die Klarix-Entwicklungsumgebung..."
        Stop-DevStack
        Write-Ok "Beendet. Die Daten bleiben erhalten."
        exit 0
    }
    'status' {
        Write-Host ""
        Write-Host "Klarix $(Get-DisplayVersion)" -ForegroundColor Cyan
        foreach ($name in @('frontend', 'backend')) {
            $port = $script:Ports[$name]
            $owner = Get-PortOwner $port
            if (-not $owner) { Write-Host "  [$name] Port $($port): nicht aktiv" -ForegroundColor DarkGray }
            elseif (Test-OwnDevProcess $name $owner) { Write-Host "  [$name] Port $($port): AKTIV (PID $($owner.ProcessId), $($owner.Name))" -ForegroundColor Green }
            else { Write-Host "  [$name] Port $($port): belegt durch FREMDES Programm $($owner.Name) (PID $($owner.ProcessId))" -ForegroundColor Yellow }
        }
        if (Test-DockerRunning) {
            Invoke-Compose @('ps', '--all') | Out-Null
        }
        else { Write-Warn "Docker laeuft nicht - Container-Status nicht verfuegbar." }
        $newest = Get-ChildItem -LiteralPath (Join-Path (Get-BackupDir) 'postgres\recent') -File -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -notlike '.tmp-*' } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if ($newest) { Write-Host ("  [backup/postgres] neueste Sicherung: {0} ({1})" -f $newest.Name, $newest.LastWriteTime) }
        else { Write-Host "  [backup/postgres] noch keine Sicherung" -ForegroundColor DarkGray }
        Write-Host ""
        exit 0
    }
    'logs' {
        Show-LogTail 'backend'
        Show-LogTail 'frontend'
        if (Test-DockerRunning) {
            Write-Host "=== Container ===" -ForegroundColor Cyan
            if ($Follow) { Invoke-Compose @('logs', '-f', '--tail', '40') -AllowFail | Out-Null }
            else { Invoke-Compose @('logs', '--tail', '40') -AllowFail | Out-Null }
        }
        exit 0
    }
}

# ----------------------------------------------------------------------------------------------------------------------
# start
# ----------------------------------------------------------------------------------------------------------------------

if (-not (Test-DockerRunning)) {
    throw "Docker laeuft nicht. Bitte Docker Desktop starten (die Datenbank laeuft in einem Container) und .\start.ps1 erneut ausfuehren."
}

# A run on alternative ports is ended first (own processes only), then the registered ports apply again
if (Test-AlternativePorts) {
    Stop-DevProcess 'frontend'
    Stop-DevProcess 'backend'
    Reset-RegisteredPorts
}
Clear-PortState

Initialize-EnvFile
Assert-PostgresOnly
Initialize-Secrets
foreach ($dir in @((Get-RunDir), (Get-LogDir), (Get-DataDir), (Join-Path (Get-BackupDir) 'postgres'))) {
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
}

# Legacy: a dev stack that still runs under the former Compose project name "fluxo" (containers fluxo-*, same database volume) is backed up and
# ended first: two PostgreSQL processes on one data folder do damage. Volumes and data stay.
Stop-LegacyComposeProject

# Containers of the former all-container setup (backend and frontend ran in Docker) are removed once; their volumes stay.
foreach ($legacyContainer in @('fluxo-backend-1', 'fluxo-frontend-1')) {
    $null = Invoke-Native 'docker' @('rm', '-f', $legacyContainer) -AllowFail -Quiet
}
if (-not $Caddy) { $null = Invoke-Native 'docker' @('rm', '-f', "$($script:ProjectName)-caddy-1") -AllowFail -Quiet }

$services = @('frontend', 'backend', 'postgres')
if ($Caddy) { $services += @('caddy', 'caddy-https') }
Resolve-DevPorts $services -Ausweichport:$Ausweichport
if (Test-AlternativePorts) { Write-PortState }
Set-PortEnvironment

Write-Host ""
Write-Host "Klarix - Entwicklungsumgebung wird gestartet..." -ForegroundColor Cyan

$composeArgs = @()
$upServices = @('postgres', 'postgres-backup')
if ($Caddy) { $composeArgs += @('--profile', 'caddy'); $upServices += 'caddy' }
# The data directory of one PostgreSQL major cannot be used by the next: the first start with a new major moves the data of the old volume
# over once (dump, restore, everything compared). The old volume is kept. A failed move stops the start; nothing is lost.
Write-Step "Pruefe, ob die Datenbank auf die neue PostgreSQL-Hauptversion uebertragen werden muss..."
$null = Invoke-Native 'powershell.exe' @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $script:RootDir 'scripts\backup\upgrade-postgres.ps1'), '-IfNeeded')
Write-Step "Starte PostgreSQL mit seinem Backup-Dienst (Docker)..."
$null = Invoke-Compose ($composeArgs + @('up', '-d', '--wait', '--remove-orphans') + $upServices)
Write-Ok "Die Datenbank laeuft und ist bereit. Die erste Sicherung entsteht automatisch."

Start-DevBackend
Start-DevFrontend

Write-Step "Warte auf das Backend (der erste Start kompiliert zuerst)..."
if (-not (Test-HttpEndpoint "http://127.0.0.1:$($script:Ports['backend'])/api/health" -TimeoutSeconds 240)) {
    Show-LogTail 'backend'
    throw "Das Backend antwortet nicht auf /api/health. Details: .\start.ps1 logs"
}
Write-Ok "Backend laeuft."

Write-Step "Warte auf das Frontend. Beim allerersten Start installiert mkcert die lokale Zertifizierungsstelle, Windows fragt dabei einmalig nach."
if (-not (Test-HttpEndpoint "https://localhost:$($script:Ports['frontend'])/" -TimeoutSeconds 180 -IgnoreCertificateErrors)) {
    Show-LogTail 'frontend'
    throw "Das Frontend antwortet nicht. Details: .\start.ps1 logs"
}
Write-Ok "Frontend laeuft."

if ($Caddy) { Install-CaddyRootCertificate }

Show-Urls
