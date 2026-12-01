<#
  Runs the end-to-end suite (tests\e2e) with one command: builds the frontend and the Release backend, starts a throwaway PostgreSQL, a fresh data
  folder and the Playwright server (official Docker image), runs every test and removes everything again.

    .\scripts\test-e2e.ps1                       # the whole suite
    .\scripts\test-e2e.ps1 -SkipBuild            # reuse the build of the last run
    .\scripts\test-e2e.ps1 update-demo.spec.ts   # one spec: whatever is no parameter of this script goes to Playwright
    .\scripts\test-e2e.ps1 -- --grep "layout"    # the same with "--" in front (a narrowed run: main phase, in visible mode then the container phase for the specs that need it)
    .\scripts\test-e2e.ps1 -SkipBuild update-demo.spec.ts --grep "hint"
    .\scripts\test-e2e.ps1 -Workers 2
    .\scripts\test-e2e.ps1 -Headless             # browser headless in the Playwright container (what CI does)
    .\scripts\test-e2e.ps1 -SlowMo 300           # visible browser, 300 ms after every action so steps can be followed

  Browser: on a Windows desktop with a second monitor all tests run one after another in ONE real Chromium window on that monitor (it never takes
  the focus; a guard watches the foreground and stops the run if the run would change it; specs that cannot share the window run headless at the end). With only one monitor, or with -Headless, the headless browser of the
  Playwright container runs. -Visible insists on the visible browser and refuses to start where that is not safe. Details: tests\e2e\README.md.

  Needs: Docker, Node.js 24 or newer and the .NET SDK. Ports (127.0.0.1 only): 5326 backend, 5327 reverse proxy / frontend, 5328 Playwright server.
  Windows PowerShell 5.1 compatible. Console output is German and ASCII-only.
#>
# PositionalBinding off: otherwise the first free argument (a spec file, or "--") is taken for the first parameter ($Workers) in Windows PowerShell 5.1
[CmdletBinding(PositionalBinding = $false)]
param(
    [switch]$SkipBuild,
    [switch]$Headless,
    [switch]$Visible,
    [int]$SlowMo = 0,
    [int]$Workers = 0,
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$PlaywrightArgs
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$e2e = Join-Path $root 'tests\e2e'

function Fail([string]$Message) {
    Write-Host "Fehler: $Message" -ForegroundColor Red
    exit 1
}

foreach ($tool in @('docker', 'node', 'npm', 'dotnet')) {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) { Fail "$tool wurde nicht gefunden." }
}
& docker info *> $null
if ($LASTEXITCODE -ne 0) { Fail 'Docker laeuft nicht. Bitte Docker Desktop starten.' }

# Dependencies of the frontend (the build needs them) and of the suite itself
if (-not (Test-Path (Join-Path $root 'frontend\node_modules'))) {
    Write-Host '-> npm ci im Frontend' -ForegroundColor Cyan
    Push-Location (Join-Path $root 'frontend'); try { & npm ci; if ($LASTEXITCODE -ne 0) { Fail 'npm ci (frontend) ist fehlgeschlagen.' } } finally { Pop-Location }
}
if (-not (Test-Path (Join-Path $e2e 'node_modules'))) {
    Write-Host '-> npm ci in tests\e2e' -ForegroundColor Cyan
    Push-Location $e2e; try { & npm ci; if ($LASTEXITCODE -ne 0) { Fail 'npm ci (tests\e2e) ist fehlgeschlagen.' } } finally { Pop-Location }
}

if ($SkipBuild) { $env:E2E_SKIP_BUILD = '1' } else { Remove-Item Env:\E2E_SKIP_BUILD -ErrorAction SilentlyContinue }
if ($Workers -gt 0) { $env:E2E_WORKERS = "$Workers" }
if ($Headless -and $Visible) { Fail '-Headless und -Visible schliessen sich aus.' }
if ($Headless) { $env:E2E_HEADLESS = '1' } else { Remove-Item Env:E2E_HEADLESS -ErrorAction SilentlyContinue }
if ($Visible) { $env:E2E_VISIBLE = '1' } else { Remove-Item Env:E2E_VISIBLE -ErrorAction SilentlyContinue }
if ($SlowMo -gt 0) { $env:E2E_SLOWMO = "$SlowMo" } else { Remove-Item Env:E2E_SLOWMO -ErrorAction SilentlyContinue }

Write-Host '-> E2E-Suite startet (Build, frischer Stack, Browser, Tests, Aufraeumen)' -ForegroundColor Cyan
Push-Location $e2e
try {
    $argsList = @('scripts/run.ts')
    if ($PlaywrightArgs) { $argsList += $PlaywrightArgs }
    & node @argsList
    $code = $LASTEXITCODE
}
finally { Pop-Location }

if ($code -ne 0) { Write-Host "E2E-Suite: Fehler (Exit Code $code). Bericht: tests\e2e\.run\report\index.html" -ForegroundColor Red }
else { Write-Host 'E2E-Suite: alle Tests bestanden.' -ForegroundColor Green }
exit $code
