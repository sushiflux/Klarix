<#
  Runs the end-to-end tests of the Klarix Windows program in its real window (tests\e2e-desktop) with one command: builds the program folder
  (no installer, nothing is installed), starts it once per spec with its own temporary data folder, drives it through the WebView2 DevTools
  connection and removes everything again.

    .\scripts\test-desktop-e2e.ps1                      # build, then all specs
    .\scripts\test-desktop-e2e.ps1 -SkipBuild           # reuse the program folder of the last run
    .\scripts\test-desktop-e2e.ps1 -Exe D:\x\Klarix.exe # test a program folder you built yourself (must be a build with the inactive test window)
    .\scripts\test-desktop-e2e.ps1 06-close.spec.ts     # one spec: whatever is no parameter of this script goes to Playwright

  Safety: the window opens on a monitor that is not the main one, can never be activated and has no taskbar button; a read-only watcher
  records the foreground window and fails the run if the program ever takes it. The program uses its own data folder in the temp folder, never
  %LOCALAPPDATA%\SushiFlux. Nothing here runs a Setup.exe, installs, opens a browser or touches the clipboard. Without a second monitor nothing starts.

  Needs: Windows 11 with the WebView2 runtime, Node.js 24 or newer, the .NET SDK (for the build). Windows PowerShell 5.1 compatible.
  Console output is German and ASCII-only.
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [switch]$SkipBuild,
    [string]$Exe = '',
    [string]$OutputRoot = '',
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$PlaywrightArgs
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$suite = Join-Path $root 'tests\e2e-desktop'
$frontend = Join-Path $root 'frontend'

function Fail([string]$Message) {
    Write-Host "Fehler: $Message" -ForegroundColor Red
    exit 1
}

foreach ($tool in @('node', 'npm')) {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) { Fail "$tool wurde nicht gefunden." }
}

if (-not $Exe) {
    if (-not $OutputRoot) { $OutputRoot = Join-Path $root 'artifacts\desktop-e2e' }
    $Exe = Join-Path $OutputRoot 'publish\Klarix.exe'

    if (-not $SkipBuild) {
        if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { Fail 'dotnet wurde nicht gefunden.' }
        # The web UI must be current: rebuild it when a source file is newer than the last build (or there is none)
        $dist = Join-Path $frontend 'dist\index.html'
        $stale = -not (Test-Path $dist)
        if (-not $stale) {
            $built = (Get-Item $dist).LastWriteTime
            $newest = Get-ChildItem -Path (Join-Path $frontend 'src'), (Join-Path $frontend 'public') -Recurse -File -ErrorAction SilentlyContinue |
                Where-Object { $_.FullName -notmatch '\\public\\handbuch\\' } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
            $stale = $newest -and $newest.LastWriteTime -gt $built
        }
        $buildArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $root 'deploy\windows_desktop\build.ps1'),
            '-OutputRoot', $OutputRoot, '-NoPack', '-Tag', $(if ($env:E2E_DESKTOP_TAG) { $env:E2E_DESKTOP_TAG } else { 'v2026.12.14.0.1-nightly' }))
        if (-not $stale) { $buildArgs += '-SkipFrontend' }
        # A nightly-channel build (not packed, never published): a build without a channel is a developer build, whose Updates card says
        # "development version" instead of "this copy is not installed"
        Write-Host $(if ($stale) { '-> Programm bauen (mit Frontend-Build, nicht gepackt)' } else { '-> Programm bauen (Frontend ist aktuell, nicht gepackt)' }) -ForegroundColor Cyan
        & powershell.exe @buildArgs
        if ($LASTEXITCODE -ne 0) { Fail 'Der Bau des Programms ist fehlgeschlagen.' }
    }
}
if (-not (Test-Path $Exe)) { Fail "Programm nicht gefunden: $Exe (ohne -SkipBuild wird es gebaut)." }

if (-not (Test-Path (Join-Path $suite 'node_modules'))) {
    Write-Host '-> npm ci in tests\e2e-desktop' -ForegroundColor Cyan
    Push-Location $suite; try { & npm ci; if ($LASTEXITCODE -ne 0) { Fail 'npm ci (tests\e2e-desktop) ist fehlgeschlagen.' } } finally { Pop-Location }
}

$env:E2E_DESKTOP_EXE = (Resolve-Path $Exe).Path
Write-Host '-> Desktop-E2E startet (Programmfenster auf dem zweiten Bildschirm, ohne Fokus)' -ForegroundColor Cyan
Push-Location $suite
try {
    $argsList = @('playwright', 'test')
    if ($PlaywrightArgs) { $argsList += $PlaywrightArgs }
    & npx @argsList
    $code = $LASTEXITCODE
}
finally { Pop-Location }

if ($code -ne 0) { Write-Host "Desktop-E2E: Fehler (Exit Code $code)." -ForegroundColor Red }
else { Write-Host 'Desktop-E2E: alle Tests bestanden.' -ForegroundColor Green }
exit $code
