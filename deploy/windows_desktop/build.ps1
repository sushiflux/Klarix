<#
.SYNOPSIS
    Builds the Windows program (Klarix.exe) and packs it into the Velopack release files.
.DESCRIPTION
    Steps: web UI (frontend build incl. the HTML manual) -> self-contained publish of the host (desktop/Klarix.Desktop, win-x64, the
    server and the UI inside) -> checks of the publish folder (no SqlClient/Azure parts, native SQLite, shipped files, libfintx
    unchanged) -> optional self test (Klarix.exe --smoke) -> manifest of the publish folder (hash of every file) -> vpk pack -> the
    five release files.

    One call does all of it. The release workflow splits it into two jobs, so that npm, NuGet, MSBuild and the self test never run on the
    machine that knows the signing certificate:
        build.ps1 -Tag <tag> -Smoke -NoPack                                   everything up to the manifest, no secrets
        build.ps1 -Tag <tag> -PackOnly -ManifestHash <hash> -ReleaseNotes ... takes over <OutputRoot>\publish and publish-manifest.json,
                                                                              checks them, signs and packs
    The cut lies before "vpk pack" and not between packing and signing: vpk signs the files of the package before it compresses them and
    the setup after it has put the package into it, so nothing can be signed afterwards without packing again.

    Release files (folder <OutputRoot>\release, exactly these):
        Klarix-Setup-<tag>.exe             the installer (Velopack's Setup.exe, renamed)
        Klarix-Setup-<tag>.exe.sha256      "<sha256>  <file name>"
        Klarix-<pack>-<channel>-full.nupkg the full update package
        releases.<channel>.json            the update feed Velopack reads
        build-result.json                  tag, channel, pack version, setup name (read by the release gate)

    The tag decides channel and version (node .github/scripts/desktop-release.ts pack-version): v2026.12.20 -> channel "release",
    pack version 2026.12.20; v2026.12.14.0.123-nightly -> channel "nightly", pack version 2026.12.14-alpha.0.123. Without -Tag this
    is a local build for manual tests: channel "dev", version from version.txt, no channel metadata in the program.

    Signing: when the environment holds SIGN_PFX_BASE64 and SIGN_PFX_PASSWORD, vpk signs the programs and libraries of the package that
    have no valid signature yet, Update.exe and the setup.
    Without a certificate a nightly build only warns; a release build stops unless ALLOW_UNSIGNED is "true" (repository variable
    ALLOW_UNSIGNED_INSTALLER, set on purpose).

    Nothing here installs or starts the packed program. Needs: .NET SDK (the version of the repository), Node.js, the dotnet tool
    "vpk" from .config/dotnet-tools.json (version pinned there, content hash pinned below as $VpkContentHash). -PackOnly needs no npm.
.PARAMETER Tag
    Release tag (vYYYY.M.C or vYYYY.M.C.P.L-nightly). Omitted: local build.
.PARAMETER OutputRoot
    Where publish, pack output and release files go. Default: <repository>\artifacts\desktop (ignored by git).
.PARAMETER ReleaseNotes
    Markdown file with the notes of this version (embedded into the package and the feed).
.PARAMETER FrontendDist
    The built web UI (default <repository>\frontend\dist). With -SkipFrontend it must exist already.
.PARAMETER SkipFrontend
    Do not run the frontend build; use FrontendDist as it is.
.PARAMETER NoPack
    Stop after publish, checks (and the self test with -Smoke) and the manifest: no vpk, no release files.
.PARAMETER PackOnly
    Start at the manifest: check the existing publish folder of an earlier -NoPack run (same -Tag, same -OutputRoot) against it, sign and
    pack. Nothing is built.
.PARAMETER ManifestHash
    Only with -PackOnly: SHA-256 of publish-manifest.json as the -NoPack run printed it. A manifest with another hash is refused.
.PARAMETER Smoke
    Run "Klarix.exe --smoke" on the publish folder (no window, own temporary data folder) and require exit code 0.
#>
[CmdletBinding()]
param(
    [string] $Tag = '',
    [string] $OutputRoot = '',
    [string] $ReleaseNotes = '',
    [string] $FrontendDist = '',
    [switch] $SkipFrontend,
    [switch] $NoPack,
    [switch] $PackOnly,
    [string] $ManifestHash = '',
    [switch] $Smoke
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ($PackOnly -and ($NoPack -or $Smoke -or $SkipFrontend -or $FrontendDist)) { throw '-PackOnly builds nothing: it cannot be combined with -NoPack, -Smoke, -SkipFrontend or -FrontendDist.' }
# An empty hash (for example a job output that was never set) must not switch the check off.
if ($PSBoundParameters.ContainsKey('ManifestHash') -and (-not $PackOnly -or $ManifestHash -notmatch '^[0-9a-f]{64}$')) {
    throw '-ManifestHash needs -PackOnly and the SHA-256 of publish-manifest.json (64 lower-case hexadecimal digits).'
}

# The signing secrets are taken out of the environment before anything else runs, so no child process inherits them: not npm (install
# scripts of every package), not MSBuild and its package tasks, not the self test. Only vpk gets them, as arguments (step 5).
$signPfxBase64 = $env:SIGN_PFX_BASE64
$signPfxPassword = $env:SIGN_PFX_PASSWORD
Remove-Item -Path Env:\SIGN_PFX_BASE64, Env:\SIGN_PFX_PASSWORD -ErrorAction SilentlyContinue

# ---- fixed names (the contract with the program and the update feed) --------------------------------------------------------------
$PackId = 'Klarix'
$PackTitle = 'Klarix'
$PackAuthors = 'SushiFlux'
$MainExe = 'Klarix.exe'
# Groups the window under the pinned shortcut with its icon; the program sets the same id (desktop/Klarix.Desktop/Brand.cs).
$AppUserModelId = 'SushiFlux.Klarix'
$Runtime = 'win-x64'
# NuGet's content hash of the vpk package in the version of .config/dotnet-tools.json. vpk gets the signing certificate, and tool packages
# are not covered by the lock files. With a new version: "contentHash" in <NuGet packages>\vpk\<version>\.nupkg.metadata after
# "dotnet tool restore".
$VpkContentHash = 'UKmsuWXbh8fJYrer5Td615x4AviJP138EcUKc+uqMbE6YjwbGYrdQT+vt2qXp/bHH5Uwi+JG91F2HSX85NKGNA=='

$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if (-not $OutputRoot) { $OutputRoot = Join-Path $repo 'artifacts\desktop' }
$OutputRoot = [IO.Path]::GetFullPath($OutputRoot)
$publishDir = Join-Path $OutputRoot 'publish'
$manifest = Join-Path $OutputRoot 'publish-manifest.json'
$packDir = Join-Path $OutputRoot 'out'
$releaseDir = Join-Path $OutputRoot 'release'
$icon = Join-Path $PSScriptRoot 'Assets\klarix.ico'
$splash = Join-Path $PSScriptRoot 'Assets\splash.png'
$helper = Join-Path $repo '.github\scripts\desktop-release.ts'
$handover = Join-Path $repo '.github\scripts\desktop-handover.ts'
$contentCheck = Join-Path $repo '.github\scripts\check-publish-output.ts'
$project = Join-Path $repo 'desktop\Klarix.Desktop\Klarix.Desktop.csproj'

function Step([string] $text) { Write-Host "==> $text" }

function Assert-Exit([string] $what) {
    if ($LASTEXITCODE -ne 0) { throw "$what failed (exit code $LASTEXITCODE)" }
}

function Get-NuGetPackagesRoot {
    $root = ((& dotnet nuget locals global-packages -l) -join '') -replace '^.*global-packages:\s*', ''
    Assert-Exit 'dotnet nuget locals'
    return $root.Trim()
}

function Get-Sha256([string] $file) { (Get-FileHash -Algorithm SHA256 -LiteralPath $file).Hash.ToLowerInvariant() }

function Write-Utf8([string] $path, [string] $text) {
    [IO.File]::WriteAllText($path, $text, (New-Object System.Text.UTF8Encoding($false)))
}

# Refuse to write into the repository's source folders by accident: the output must not be inside a tracked folder other than artifacts.
if ($OutputRoot.StartsWith($repo, [StringComparison]::OrdinalIgnoreCase) -and -not $OutputRoot.StartsWith((Join-Path $repo 'artifacts'), [StringComparison]::OrdinalIgnoreCase)) {
    throw "OutputRoot $OutputRoot is inside the repository but not under artifacts\: refused (it is not ignored by git)."
}

# ---- 0. channel and version -------------------------------------------------------------------------------------------------------
Step 'Channel and version'
Push-Location $repo
try {
    if ($Tag) { $json = & node $helper pack-version $Tag } else { $json = & node $helper pack-version --local (Join-Path $repo 'version.txt') }
    Assert-Exit 'desktop-release.ts pack-version'
} finally { Pop-Location }
$info = ($json -join "`n") | ConvertFrom-Json
$channel = $info.channel            # nightly | release | dev
$packVersion = $info.packVersion
$packageChannel = $info.packageChannel
Write-Host "tag $($info.tag), channel $channel, pack version $packVersion"

if (-not $PackOnly) {
# ==== build half: steps 1 to 4 (not indented; ends before step 5) ====================================================================

# ---- 1. frontend -------------------------------------------------------------------------------------------------------------------
if (-not $FrontendDist) { $FrontendDist = Join-Path $repo 'frontend\dist' }
$FrontendDist = [IO.Path]::GetFullPath($FrontendDist)
if (-not $SkipFrontend) {
    Step 'Frontend build (web UI and HTML manual)'
    Push-Location (Join-Path $repo 'frontend')
    try {
        & npm ci
        Assert-Exit 'npm ci'
        # The prebuild step generates the HTML manual (frontend/public/handbuch, not in git) from docs/handbuch.
        # The web UI shows its channel in error reports and picks the crash page by it (vite.config.ts reads KLARIX_CHANNEL).
        $previousChannel = $env:KLARIX_CHANNEL
        $env:KLARIX_CHANNEL = $channel
        try {
            & npm run build
            Assert-Exit 'npm run build'
        } finally { $env:KLARIX_CHANNEL = $previousChannel }
    } finally { Pop-Location }
}
foreach ($page in 'index.html', 'handbuch\de\index.html', 'handbuch\en\index.html') {
    if (-not (Test-Path -LiteralPath (Join-Path $FrontendDist $page))) { throw "$FrontendDist\$page is missing (web UI or HTML manual not built)" }
}

# ---- 2. publish --------------------------------------------------------------------------------------------------------------------
Step 'Publish (self-contained, win-x64)'
foreach ($old in $publishDir, $manifest, $packDir, $releaseDir) {
    if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old -Recurse -Force }
}
New-Item -ItemType Directory -Force -Path $publishDir | Out-Null

# No single-file, no trimming, no ReadyToRun: libfintx (LGPL-3.0) must stay separate, unmodified DLLs; EF Core and ML.NET use reflection.
$publishArgs = @(
    'publish', $project, '-c', 'Release', '-r', $Runtime, '--self-contained', 'true',
    '-p:DebugType=none', "-p:KlarixFrontendDist=$FrontendDist", '-warnaserror', '-o', $publishDir
)
if ($channel -ne 'dev') { $publishArgs += "-p:KlarixChannel=$channel" }
& dotnet @publishArgs
Assert-Exit 'dotnet publish'

# ---- 3. checks of the publish folder -----------------------------------------------------------------------------------------------
Step 'Checks of the publish folder'
Push-Location $repo
try {
    & node $contentCheck $publishDir '--require-sqlite=windows'
    Assert-Exit 'publish output check (SqlClient/Azure parts, debug symbols, environment and key files, native SQLite)'
} finally { Pop-Location }

# The apphost of the server project is a second, unwanted way to start the server edition with default settings. The program loads
# Klarix.Api.dll as a library; the exe is not needed and not shipped.
foreach ($name in 'Klarix.Api.exe') {
    $extra = Join-Path $publishDir $name
    if (Test-Path -LiteralPath $extra) { Remove-Item -LiteralPath $extra -Force; Write-Host "removed $name (apphost of the server project, not needed)" }
}

$mustShip = @(
    'Klarix.exe', 'Klarix.dll', 'Klarix.Api.dll', 'Velopack.dll', 'version.txt', 'CHANGELOG.md', 'CHANGELOG.beta.md', 'CHANGELOG.nightly.md',
    'LICENSE', 'NOTICE', 'THIRD-PARTY-NOTICES.md', 'wwwroot\index.html', 'wwwroot\handbuch\de\index.html', 'wwwroot\handbuch\en\index.html',
    'e_sqlite3.dll', 'WebView2Loader.dll'
)
$missing = @($mustShip | Where-Object { -not (Test-Path -LiteralPath (Join-Path $publishDir $_)) })
if ($missing.Count -gt 0) { throw "The publish folder lacks: $($missing -join ', ')" }

# libfintx (LGPL-3.0) travels as the unmodified NuGet assemblies: every DLL of the publish folder must equal a file of the package.
$packagesRoot = Get-NuGetPackagesRoot
foreach ($dll in 'libfintx.FinTS.dll', 'libfintx.Globals.dll', 'libfintx.Logger.dll', 'libfintx.Sepa.dll', 'libfintx.Swift.dll') {
    $shipped = Join-Path $publishDir $dll
    if (-not (Test-Path -LiteralPath $shipped)) { throw "$dll is not in the publish folder (libfintx must be shipped as separate files)" }
    $id = [IO.Path]::GetFileNameWithoutExtension($dll).ToLowerInvariant()
    $hash = Get-Sha256 $shipped
    $same = @(Get-ChildItem -LiteralPath (Join-Path $packagesRoot $id) -Recurse -Filter $dll -File -ErrorAction SilentlyContinue |
        Where-Object { (Get-Sha256 $_.FullName) -eq $hash })
    if ($same.Count -eq 0) { throw "$dll in the publish folder is not byte-identical to the file in the NuGet package (libfintx must stay unmodified)" }
}
Write-Host 'libfintx assemblies are byte-identical to the NuGet packages.'

# The self-contained publish carries the .NET and ASP.NET Core runtime: the MIT licence of .NET and the third-party notices of the native parts
# of both runtime packs (zlib, brotli, ...) travel with it, in the folder "licenses" next to the program.
$deps = Get-Content -LiteralPath (Join-Path $publishDir 'Klarix.deps.json') -Raw | ConvertFrom-Json
$licenseDir = Join-Path $publishDir 'licenses'
New-Item -ItemType Directory -Force -Path $licenseDir | Out-Null
foreach ($pack in @(
        @{ Id = 'Microsoft.NETCore.App.Runtime.win-x64'; Notices = 'dotnet-runtime-THIRD-PARTY-NOTICES.TXT'; License = 'dotnet-LICENSE.TXT' },
        @{ Id = 'Microsoft.AspNetCore.App.Runtime.win-x64'; Notices = 'aspnetcore-runtime-THIRD-PARTY-NOTICES.TXT'; License = $null })) {
    $key = @($deps.libraries.PSObject.Properties.Name | Where-Object { $_ -like "runtimepack.$($pack.Id)/*" })
    if ($key.Count -ne 1) { throw "Klarix.deps.json names $($key.Count) runtime packs for $($pack.Id), expected one" }
    $packFolder = Join-Path $packagesRoot (Join-Path $pack.Id.ToLowerInvariant() ($key[0] -replace '^.*/', ''))
    $noticesSource = Join-Path $packFolder 'THIRD-PARTY-NOTICES.TXT'
    if (-not (Test-Path -LiteralPath $noticesSource)) { throw "$noticesSource is missing: the runtime's third-party notices cannot be shipped" }
    Copy-Item -LiteralPath $noticesSource -Destination (Join-Path $licenseDir $pack.Notices)
    if ($pack.License) {
        $licenseSource = Join-Path $packFolder 'LICENSE.TXT'
        if (-not (Test-Path -LiteralPath $licenseSource)) { throw "$licenseSource is missing: the licence of .NET cannot be shipped" }
        Copy-Item -LiteralPath $licenseSource -Destination (Join-Path $licenseDir $pack.License)
    }
}
Write-Host 'Licence and third-party notices of the .NET runtime are in licenses\.'

# ---- 4. self test ------------------------------------------------------------------------------------------------------------------
if ($Smoke) {
    Step 'Self test (Klarix.exe --smoke, no window)'
    $smokeData = Join-Path ([IO.Path]::GetTempPath()) ("klarix-smoke-" + [Guid]::NewGuid().ToString('N'))
    $smokeOut = Join-Path ([IO.Path]::GetTempPath()) ("klarix-smoke-" + [Guid]::NewGuid().ToString('N') + '.out.txt')
    $smokeErr = $smokeOut -replace '\.out\.txt$', '.err.txt'
    $previous = $env:KLARIX_DESKTOP_DATA_DIR
    try {
        # An own data folder: the self test never touches %LOCALAPPDATA%\SushiFlux\Klarix.
        $env:KLARIX_DESKTOP_DATA_DIR = $smokeData
        $process = Start-Process -FilePath (Join-Path $publishDir $MainExe) -ArgumentList '--smoke' -WorkingDirectory $publishDir `
            -RedirectStandardOutput $smokeOut -RedirectStandardError $smokeErr -WindowStyle Hidden -PassThru
        # Reading the handle keeps the exit code available after the process has ended (Start-Process -PassThru without -Wait).
        $null = $process.Handle
        if (-not $process.WaitForExit(240000)) {
            $process.Kill()
            throw 'Klarix.exe --smoke did not finish within 240 s'
        }
        $process.WaitForExit()
        # The program writes in the console code page of the machine (OEM).
        if (Test-Path -LiteralPath $smokeOut) { Get-Content -LiteralPath $smokeOut -Encoding Oem | ForEach-Object { Write-Host $_ } }
        if ((Test-Path -LiteralPath $smokeErr) -and (Get-Item -LiteralPath $smokeErr).Length -gt 0) { Get-Content -LiteralPath $smokeErr -Encoding Oem | ForEach-Object { Write-Host "stderr: $_" } }
        if ($process.ExitCode -ne 0) { throw "Klarix.exe --smoke failed (exit code $($process.ExitCode))" }
        if (-not (Test-Path -LiteralPath $smokeOut) -or (Get-Item -LiteralPath $smokeOut).Length -eq 0) { throw 'Klarix.exe --smoke printed nothing: the result cannot be checked' }
    } finally {
        $env:KLARIX_DESKTOP_DATA_DIR = $previous
        if ($null -eq $previous) { Remove-Item Env:\KLARIX_DESKTOP_DATA_DIR -ErrorAction SilentlyContinue }
        foreach ($p in $smokeData, $smokeOut, $smokeErr) { if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Recurse -Force -ErrorAction SilentlyContinue } }
    }
}

# The last step of the build half: what was built and tested, file by file with its hash. From here on the publish folder does not change.
Step 'Manifest of the publish folder'
$ManifestHash = & node $handover write $publishDir $manifest $info.tag
Assert-Exit 'manifest of the publish folder'
Write-Host "publish-manifest.json has SHA-256 $ManifestHash"

if ($NoPack) {
    Step 'Done (-NoPack): publish folder checked, nothing packed'
    Write-Host $publishDir
    return
}
}
# ==== end of the build half ==========================================================================================================

# ---- 5. hand-over and code signing guard -------------------------------------------------------------------------------------------
Step 'Check of the handed-over publish folder'
foreach ($needed in $publishDir, $manifest) {
    if (-not (Test-Path -LiteralPath $needed)) { throw "$needed is missing: run build.ps1 -NoPack with the same -Tag and -OutputRoot first" }
}
$verifyArgs = @('verify', $publishDir, $manifest, $info.tag)
if ($ManifestHash) { $verifyArgs += $ManifestHash }
& node $handover @verifyArgs
Assert-Exit 'check of the publish folder against its manifest'
foreach ($old in $packDir, $releaseDir) {
    if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old -Recurse -Force }
}

if ($signPfxBase64) {
    Write-Host 'The Windows program will be code signed.'
} elseif ($channel -eq 'release' -and $env:ALLOW_UNSIGNED -ne 'true') {
    throw 'Release build without a code signing certificate. Set the secrets WINDOWS_SIGN_PFX_BASE64 and WINDOWS_SIGN_PFX_PASSWORD, or set the repository variable ALLOW_UNSIGNED_INSTALLER=true on purpose.'
} else {
    Write-Host '::warning::The Windows program is NOT code signed (no certificate configured). Windows SmartScreen will warn.'
}

# ---- 6. vpk pack -------------------------------------------------------------------------------------------------------------------
Step "vpk pack ($PackId $packVersion, channel $packageChannel)"
New-Item -ItemType Directory -Force -Path $packDir | Out-Null
$pfx = $null
Push-Location $repo
try {
    & dotnet tool restore
    Assert-Exit 'dotnet tool restore'
    $vpkVersion = (Get-Content -LiteralPath (Join-Path $repo '.config\dotnet-tools.json') -Raw | ConvertFrom-Json).tools.vpk.version
    $vpkMetadata = Join-Path (Get-NuGetPackagesRoot) "vpk\$vpkVersion\.nupkg.metadata"
    $vpkHash = (Get-Content -LiteralPath $vpkMetadata -Raw | ConvertFrom-Json).contentHash
    if ($vpkHash -cne $VpkContentHash) {
        throw "The package vpk $vpkVersion has the content hash $vpkHash, expected $VpkContentHash (`$VpkContentHash in build.ps1, raise it together with the version)."
    }

    # The certificate is on disk only while vpk runs.
    $signArgs = @()
    if ($signPfxBase64) {
        $pfx = Join-Path ([IO.Path]::GetTempPath()) ("klarix-sign-" + [Guid]::NewGuid().ToString('N') + '.pfx')
        [IO.File]::WriteAllBytes($pfx, [Convert]::FromBase64String($signPfxBase64))
        # vpk signs with its own signtool.
        $signArgs = @('--signParams', "/f `"$pfx`" /p `"$signPfxPassword`" /fd sha256 /tr http://timestamp.digicert.com /td sha256")
        # libfintx (LGPL) ships unmodified, as NOTICE says: a signature would change its DLLs.
        $signArgs += @('--signExclude', '\\libfintx\.[^\\]+\.dll$')
    }

    # Full packages only (no deltas), no portable zip (the setup is the one way to install), per-user install without administrator rights
    # (Velopack's default), shortcuts on the desktop and in the start menu.
    $vpkArgs = @(
        'tool', 'run', 'vpk', '--', 'pack',
        '--packId', $PackId, '--packTitle', $PackTitle, '--packAuthors', $PackAuthors, '--packVersion', $packVersion,
        '--packDir', $publishDir, '--mainExe', $MainExe, '--icon', $icon,
        '--channel', $packageChannel, '--runtime', $Runtime, '--noPortable', '--delta', 'None',
        '--shortcuts', 'Desktop,StartMenuRoot', '--aumid', $AppUserModelId, '--outputDir', $packDir
    )
    if (Test-Path -LiteralPath $splash) { $vpkArgs += @('--splashImage', $splash) }
    if ($ReleaseNotes) { $vpkArgs += @('--releaseNotes', (Resolve-Path -LiteralPath $ReleaseNotes).Path) }
    $vpkArgs += $signArgs
    & dotnet @vpkArgs
    Assert-Exit 'vpk pack'
} finally {
    Pop-Location
    if ($pfx -and (Test-Path -LiteralPath $pfx)) { Remove-Item -LiteralPath $pfx -Force }
}

# ---- 7. release files --------------------------------------------------------------------------------------------------------------
Step 'Release files'
New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null

function Get-One([string] $folder, [string] $name) {
    $path = Join-Path $folder $name
    if (-not (Test-Path -LiteralPath $path)) {
        throw "vpk did not produce $name. Found: $((Get-ChildItem -LiteralPath $folder -File | ForEach-Object { $_.Name }) -join ', ')"
    }
    return $path
}

$setupSource = Get-One $packDir "$PackId-$packageChannel-Setup.exe"
$nupkgSource = Get-One $packDir $info.fullPackage
$feedSource = Get-One $packDir $info.feed

# The finished package, not only the folder it was made from: vpk adds files of its own.
& node $contentCheck $nupkgSource '--require-sqlite=windows'
Assert-Exit 'content check of the update package'

$setupTarget = Join-Path $releaseDir $info.setup
Copy-Item -LiteralPath $setupSource -Destination $setupTarget
Copy-Item -LiteralPath $nupkgSource -Destination (Join-Path $releaseDir $info.fullPackage)
Copy-Item -LiteralPath $feedSource -Destination (Join-Path $releaseDir $info.feed)

$setupHash = Get-Sha256 $setupTarget
Write-Utf8 (Join-Path $releaseDir ($info.setup + '.sha256')) "$setupHash  $($info.setup)`n"

$result = [ordered]@{ tag = $info.tag; channel = $channel; packVersion = $packVersion; setup = $info.setup }
Write-Utf8 (Join-Path $releaseDir 'build-result.json') (($result | ConvertTo-Json) + "`n")

# The same gate the release job runs before anything is published.
Push-Location $repo
try {
    if ($Tag) { & node $helper check $releaseDir $info.tag } else { & node $helper check $releaseDir $info.tag --local }
    Assert-Exit 'release file check'
} finally { Pop-Location }

Get-ChildItem -LiteralPath $releaseDir -File | ForEach-Object { Write-Host ('{0,12:N0}  {1}' -f $_.Length, $_.Name) }
Write-Host "Release files: $releaseDir"
