<#
  Klarix dev environment - start, stop, restart, status, logs. The one local environment is Dev and it runs natively: the backend
  (dotnet watch) and the frontend (Vite, HTTPS via mkcert) are background processes without a window. Docker is not needed for it;
  it is only used for the optional Caddy entry (-Caddy).

  The data is one SQLite file, .data\backend\klarix.db (nothing to start, nothing to configure). The backend makes its own backups
  (SQLite backup function, every copy checked) into .backups\auto\sqlite; restore with scripts\backup\restore-db.ps1.
  A leftover DB_PROVIDER=mssql in .env stops the start with a clear message.

  A dev folder from the time of the PostgreSQL based version (.data\backend with keys, but no klarix.db) is never turned into an empty
  database by accident: the start stops and says so. One deliberate .\start.ps1 -NeueDatenbank starts with an empty database; the old
  PostgreSQL data stays unchanged in its Docker volume (fluxo-pgdata-pg19), which Klarix never deletes.

  .\start.ps1                  start (default): secrets, backend, frontend; prints the URLs
  .\start.ps1 stop             stops backend, frontend and containers (data and volumes stay)
  .\start.ps1 restart          stop and start again
  .\start.ps1 status           processes, containers, database file, newest backup
  .\start.ps1 logs [-Follow]   tail of the backend/frontend logs (.logs\) and the container logs
  .\start.ps1 -NeueDatenbank   once, for an old dev folder without klarix.db: start with a new, empty database
  .\start.ps1 -Caddy           additionally start Caddy (https://klarix.localhost:5325) and trust its local CA (needs Docker)
  .\start.ps1 -Ausweichport    only after a port conflict: use the next free ports for this one run
  .\start.ps1 -Demo           demo for live presentations: own data folder .data\demo (own backups in .backups\demo), filled once with invented data
                              through the app's API (scripts\demo\seed-demo.mjs); the normal dev data in .data\backend is never touched. Sign-in as
                              "admin" (display name Mia Berger; also jonas and lena, same password). The password is the one stored in
                              .secrets\demo-zugang.txt (git-ignored, outside .data\demo so -DemoNeu keeps it): generated once at the first fill and
                              shown then, afterwards reused; you may edit the line "Passwort:" (at least 8 characters, checked before anything is
                              deleted) or delete the file for a new one. A later -Demo start reuses the filled demo.
  .\start.ps1 -DemoNeu        like -Demo, but deletes the demo data first and fills it again (fresh state).
  -DemoPasswort <Passwort>    with -Demo/-DemoNeu: explicit override of the stored password for this fill (not printed, not written to the file). It only
                              applies when the demo is filled, so on an already filled demo use -DemoNeu -DemoPasswort. It may also come from the
                              environment variable KLARIX_DEMO_PASSWORD (removed from the environment at once). Other actions for the demo:
                              .\start.ps1 stop | status -Demo | logs -Demo | restart -Demo (stop works without the switch). Demo and normal dev share
                              ports 5320/5321, so only one of them runs at a time; starting the other one replaces the running one.
  Demo.cmd                    (repository root, double-click, no input) the one-click demo: runs a fresh -DemoNeu with the stored password, opens the
                              app in the default browser and stops the demo when Enter is pressed (scripts\demo\demo.ps1; closing the window instead
                              leaves the demo running, stop it with .\start.ps1 stop).

  Ports are the fixed block 5320-5329 (frontend 5320, backend 5321, PostgreSQL 5322 only for the old data volume, Caddy 5324/5325; 5323
  stays unused). A port held by this project's own process or container is taken over; a foreign program stops the start with its name,
  PID and path. The script never opens a window or a browser - it prints the URLs.
#>
param(
    [Parameter(Position = 0)]
    [ValidateSet('start', 'stop', 'restart', 'status', 'logs')]
    [string]$Action = 'start',

    [switch]$Ausweichport,
    [switch]$Caddy,
    [switch]$Follow,
    [switch]$NeueDatenbank,
    [switch]$Demo,
    [switch]$DemoNeu,
    [string]$DemoPasswort = ''
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'scripts\dev-common.ps1')
Set-Location $script:RootDir

# Demo mode: from here on the data and backup folders are the demo ones (see Get-DataDir in dev-common.ps1)
if ($DemoNeu) { $Demo = $true }
if ($Demo) { $script:DemoMode = $true }

# The one-click launcher (Demo.cmd) hands the password over in the environment variable KLARIX_DEMO_PASSWORD instead of the command line. It is
# taken over here and removed from the environment at once, so the backend and Vite started below never carry it.
if (-not $DemoPasswort -and $env:KLARIX_DEMO_PASSWORD) { $DemoPasswort = $env:KLARIX_DEMO_PASSWORD }
Remove-Item Env:\KLARIX_DEMO_PASSWORD -ErrorAction SilentlyContinue

# The demo password, decided and checked first: nothing is deleted or started when it is refused. Only a fill needs it (a fresh demo, or a demo
# folder whose setup never completed); an explicit -DemoPasswort wins over the stored one (.secrets\demo-zugang.txt, created once, see dev-common.ps1).
$demoPassword = ''
$script:DemoPasswordCreated = $false
$script:DemoPasswordShown = ''
if ($DemoPasswort -and -not $Demo) { Write-Host "-DemoPasswort gehoert zu -Demo oder -DemoNeu (z. B. .\start.ps1 -DemoNeu -DemoPasswort <Passwort>)." -ForegroundColor Yellow; exit 1 }
if ($Demo) {
    $needsFill = $DemoNeu -or -not (Test-Path -LiteralPath (Get-DatabaseFile)) -or (Test-Path -LiteralPath (Join-Path (Get-DataDir) 'setup-code.txt'))
    try {
        if ($DemoPasswort) {
            $problem = @(Get-DemoPasswordProblem $DemoPasswort)
            if ($problem.Count -gt 0) { throw $problem[0] }
            $demoPassword = $DemoPasswort
        }
        elseif ($needsFill) {
            $stored = Get-DemoStoredPassword
            $demoPassword = $stored.Password
            $script:DemoPasswordCreated = $stored.Created
            $script:DemoPasswordShown = if ($stored.Created) { $stored.Password } else { '' }
        }
    }
    catch {
        Write-Host ""
        Write-Host $_.Exception.Message -ForegroundColor Yellow
        Write-Host "Es wurde nichts geloescht und nichts gestartet." -ForegroundColor Yellow
        Write-Host ""
        exit 1
    }
}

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
    if ($Demo) {
        Write-Host "  Datenbank: .data\demo\klarix.db (DEMO, SQLite) - die normalen Dev-Daten in .data\backend bleiben unberuehrt" -ForegroundColor Magenta
        Write-Host "  Zugang:    Benutzer admin (auch jonas, lena), dasselbe Passwort; es steht in $(Get-DemoCredentialsFile) (bei -DemoPasswort: das dabei angegebene)"
        if ($script:DemoPasswordCreated) { Write-Host "  Neues Demo-Passwort erzeugt und dort gespeichert: $($script:DemoPasswordShown)  (nur dieses eine Mal hier angezeigt)" -ForegroundColor Magenta }
    }
    else { Write-Host "  Datenbank: .data\backend\klarix.db (SQLite, kein Server noetig)" }
    if ($Caddy) { Write-Host "  Caddy:     https://klarix.localhost:$($script:Ports['caddy-https'])  (HTTP $($script:Ports['caddy']) leitet um)" }
    if (Test-AlternativePorts) {
        Write-Host "  ACHTUNG: Dieser Lauf nutzt Ausweichports. Der naechste normale Start nutzt wieder $($script:RegisteredPorts['frontend'])/$($script:RegisteredPorts['backend'])." -ForegroundColor Magenta
    }
    Write-Host "  Logs:      .\start.ps1 logs      Status: .\start.ps1 status      Beenden: .\start.ps1 stop"
    if ($Demo) { Write-Host "  Backups:   .backups\demo\sqlite (macht das Backend selbst)" }
    else { Write-Host "  Backups:   .backups\auto\sqlite (macht das Backend selbst; Wiederherstellen: scripts\backup\restore-db.ps1)" }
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

# Stops the native processes and, when Docker runs, the containers of this project (Caddy, and the old PostgreSQL container of the
# one-time data move). Containers are removed, never a volume: the data of every volume stays.
function Stop-DevStack {
    Stop-DevProcess 'frontend'
    Stop-DevProcess 'backend'
    if (Test-DockerRunning) {
        Write-Step "Stoppe die Container (Volumes und Daten bleiben erhalten)..."
        $null = Invoke-Native 'docker' @('compose', '-p', $script:ProjectName, '--profile', 'caddy', '--profile', 'postgres-import', 'down', '--remove-orphans') -AllowFail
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
            Invoke-Compose @('--profile', 'caddy', 'ps') | Out-Null
        }
        else { Write-Host "  [docker] laeuft nicht (wird nur fuer -Caddy gebraucht)" -ForegroundColor DarkGray }
        $db = Get-DatabaseFile
        if (Test-Path -LiteralPath $db) { Write-Host ("  [datenbank] {0} ({1:N0} Bytes)" -f $db, (Get-Item -LiteralPath $db).Length) }
        else { Write-Host "  [datenbank] noch keine klarix.db (entsteht beim ersten Start)" -ForegroundColor DarkGray }
        $newest = @(Get-DevBackups) | Select-Object -First 1
        if ($newest) { Write-Host ("  [backup/sqlite] neueste Sicherung: {0}\{1} ({2})" -f $newest.Folder, $newest.Name, $newest.Time) }
        else { Write-Host "  [backup/sqlite] noch keine Sicherung (die erste entsteht kurz nach dem Start)" -ForegroundColor DarkGray }
        Write-Host ""
        exit 0
    }
    'logs' {
        Show-LogTail 'backend'
        Show-LogTail 'frontend'
        if (Test-DockerRunning) {
            Write-Host "=== Container ===" -ForegroundColor Cyan
            if ($Follow) { Invoke-Compose @('--profile', 'caddy', 'logs', '-f', '--tail', '40') -AllowFail | Out-Null }
            else { Invoke-Compose @('--profile', 'caddy', 'logs', '--tail', '40') -AllowFail | Out-Null }
        }
        exit 0
    }
}

# ----------------------------------------------------------------------------------------------------------------------
# start
# ----------------------------------------------------------------------------------------------------------------------

# Docker is not part of the dev environment any more: only the optional Caddy entry needs it.
$dockerRuns = $false
if ($Caddy) {
    $dockerRuns = Test-DockerRunning
    if (-not $dockerRuns) { throw "Docker laeuft nicht. Fuer -Caddy muss Docker Desktop laufen; ohne -Caddy braucht die Entwicklungsumgebung kein Docker." }
}

# A run on alternative ports is ended first (own processes only), then the registered ports apply again
if (Test-AlternativePorts) {
    Stop-DevProcess 'frontend'
    Stop-DevProcess 'backend'
    Reset-RegisteredPorts
}
Clear-PortState

# A fresh demo: the running dev processes are stopped (own processes only) and the demo data is deleted before anything starts
if ($DemoNeu) {
    Stop-DevProcess 'frontend'
    Stop-DevProcess 'backend'
    Remove-DemoData
}

Initialize-EnvFile
Assert-DbProvider
Initialize-Secrets
foreach ($dir in @((Get-RunDir), (Get-LogDir), (Get-DataDir), (Get-SqliteBackupDir))) {
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
}

# The database: no empty start next to the traces of an old dev folder (see the header). Stops here with the way forward.
if ($NeueDatenbank -and (Test-Path -LiteralPath (Get-DatabaseFile))) {
    Write-Warn "Es gibt schon eine klarix.db ($(Get-DatabaseFile)); -NeueDatenbank hat keine Wirkung, die vorhandene Datenbank wird weiterverwendet."
}
$databaseProblem = @(Get-DevDatabaseProblem -NewDatabase:$NeueDatenbank)
if ($databaseProblem.Count -gt 0) {
    Write-Host ""
    foreach ($line in $databaseProblem) { Write-Host $line -ForegroundColor Yellow }
    Write-Host ""
    exit 1
}
$script:NewDatabase = [bool]$NeueDatenbank
if ($script:NewDatabase -and -not (Test-Path -LiteralPath (Get-DatabaseFile))) {
    Write-Step "Neue, leere Datenbank (-NeueDatenbank): der Datenordner $(Get-DataDir) wird nicht geleert, die PostgreSQL-Daten im Docker-Volume bleiben unveraendert."
}

# A stale Caddy container of an earlier run is removed when this run goes without Caddy (only when Docker happens to run)
if (-not $Caddy -and (Test-DockerRunning)) { $null = Invoke-Native 'docker' @('rm', '-f', "$($script:ProjectName)-caddy-1") -AllowFail -Quiet }

$services = @('frontend', 'backend')
if ($Caddy) { $services += @('caddy', 'caddy-https') }
Resolve-DevPorts $services -Ausweichport:$Ausweichport
if (Test-AlternativePorts) { Write-PortState }
Set-PortEnvironment

Write-Host ""
Write-Host "Klarix - Entwicklungsumgebung wird gestartet..." -ForegroundColor Cyan

if ($Caddy) {
    Write-Step "Starte Caddy (Docker)..."
    $null = Invoke-Compose @('--profile', 'caddy', 'up', '-d', '--wait', '--remove-orphans', 'caddy')
}

Start-DevBackend
Start-DevFrontend

Write-Step "Warte auf das Backend (der erste Start kompiliert zuerst)..."
if (-not (Wait-DevBackend 240)) {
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
if ($Demo) { Invoke-DemoSeed -Password $demoPassword }

Show-Urls
