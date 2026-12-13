<#
  One-click demo for live presentations (started by Demo.cmd in the repository root; nothing to type). Windows PowerShell 5.1 compatible,
  console output German and ASCII-only like the other dev scripts.

  Flow: runs the equivalent of .\start.ps1 -DemoNeu (a fresh demo; the old demo state is deleted), prints address, user name and where the
  password is, opens the app in the default browser and waits. Enter stops the demo (.\start.ps1 stop). Closing the window instead leaves the
  demo running. Every error is shown and waits for Enter, so the message can be read before the window closes.

  The password is not asked for: start.ps1 uses the one stored in .secrets\demo-zugang.txt (git-ignored, outside .data\demo; generated and
  shown at the first run, afterwards reused; the owner may edit it). The demo data is invented and lives in .data\demo; the normal dev data
  in .data\backend is never touched.

  -DryRun   checks that everything is in place and prints the steps; starts nothing
  -NoBrowser  does not open the browser (everything else as usual: waits for Enter, then stops the demo)
  -Test     for automated tests only: no browser, no waiting for Enter, no pause on errors; the demo keeps running (stop: .\start.ps1 stop)
#>
param(
    [switch]$DryRun,
    [switch]$NoBrowser,
    [switch]$Test
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\dev-common.ps1')

$startScript = Join-Path $script:RootDir 'start.ps1'
$appUrl = "https://localhost:$($script:RegisteredPorts['frontend'])"

function Wait-Enter([string]$Prompt) {
    if ($Test) { return }
    [void](Read-Host $Prompt)
}

try {
    if (-not (Test-Path -LiteralPath $startScript)) { throw "start.ps1 wurde nicht gefunden ($startScript)." }
    if (-not (Test-Path -LiteralPath (Join-Path $script:RootDir 'scripts\demo\seed-demo.mjs'))) { throw "scripts\demo\seed-demo.mjs wurde nicht gefunden." }

    Write-Host ""
    Write-Host "Klarix - Demo mit erfundenen Daten" -ForegroundColor Cyan
    Write-Host "Jeder Start beginnt mit einem frischen Demo-Stand (der alte wird geloescht). Die normalen Dev-Daten bleiben unberuehrt."
    Write-Host ""

    if ($DryRun) {
        Write-Step "Trockenlauf: start.ps1 und seed-demo.mjs sind da. Es wuerde .\start.ps1 -DemoNeu laufen, $appUrl geoeffnet und auf Enter gewartet."
        Write-Step "Das Demo-Passwort kaeme aus $(Get-DemoCredentialsFile) ($(if (Test-Path -LiteralPath (Get-DemoCredentialsFile)) { 'vorhanden' } else { 'noch nicht vorhanden, wuerde einmalig erzeugt' }))."
        exit 0
    }

    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $startScript -DemoNeu
    if ($LASTEXITCODE -ne 0) { throw "Der Demo-Start ist fehlgeschlagen (Exit Code $LASTEXITCODE). Die Meldung steht weiter oben." }

    Write-Host ""
    Write-Host "Die Demo laeuft." -ForegroundColor Green
    Write-Host "  Adresse:   $appUrl"
    Write-Host "  Benutzer:  admin  (auch jonas und lena, dasselbe Passwort)"
    Write-Host "  Passwort:  steht in $(Get-DemoCredentialsFile)"
    Write-Host ""
    if (-not $Test -and -not $NoBrowser) { Start-Process $appUrl }
    Write-Host "Das Fenster offen lassen, solange die Demo laufen soll. Wird es stattdessen geschlossen, laeuft die Demo weiter;"
    Write-Host "beenden dann mit:  .\start.ps1 stop"
    Write-Host ""
    if ($Test) { Write-Host "(Testmodus: kein Browser, kein Warten auf Enter, die Demo laeuft weiter.)"; exit 0 }
    Wait-Enter "Die Demo laeuft. Enter druecken zum Beenden"

    Write-Step "Beende die Demo..."
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $startScript stop
    Write-Ok "Die Demo ist beendet."
    exit 0
}
catch {
    Write-Host ""
    Write-Host "Fehler: $($_.Exception.Message)" -ForegroundColor Red
    Write-Host ""
    Wait-Enter "Enter druecken zum Schliessen"
    exit 1
}
