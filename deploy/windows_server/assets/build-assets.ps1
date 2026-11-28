<#
.SYNOPSIS
    Renders the installer branding (wizard images and icon) from branding/ with a headless browser.
.DESCRIPTION
    Output: wizard-large-*.bmp, wizard-small-*.bmp, klarix.ico in this folder. The results are committed,
    run this script only when the logo changes. Nothing opens a window (headless Edge/Chrome).
#>
param(
    [string] $Browser = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$template = (Resolve-Path (Join-Path $here '..\..\..\branding\vorlagen\installer-wizard.html')).Path
$tmp = Join-Path $env:TEMP ('klarix-assets-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmp | Out-Null

if (-not $Browser) {
    $candidates = @(
        "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe",
        "${env:ProgramFiles}\Google\Chrome\Application\chrome.exe",
        "${env:ProgramFiles}\BraveSoftware\Brave-Browser\Application\brave.exe"
    )
    $Browser = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $Browser) { throw 'No Chromium based browser found. Pass -Browser <path to msedge.exe/chrome.exe>.' }

function Render([string] $mode, [int] $w, [int] $h, [string] $out) {
    $url = ([uri]$template).AbsoluteUri + "?mode=$mode&w=$w&h=$h"
    $profile = Join-Path $tmp ('profile-' + [guid]::NewGuid().ToString('N'))
    $raw = Join-Path $tmp ('raw-' + [guid]::NewGuid().ToString('N') + '.png')
    # Browsers enforce a minimum window size, so render a big window and crop the stage (top left corner).
    $browserArgs = @('--headless=new', '--disable-gpu', '--hide-scrollbars', '--no-first-run', "--user-data-dir=$profile",
        '--window-size=1280,1400', '--force-device-scale-factor=1', "--screenshot=$raw")
    if ($mode -eq 'icon') { $browserArgs += '--default-background-color=00000000' }
    $browserArgs += $url
    Start-Process -FilePath $Browser -ArgumentList $browserArgs -Wait -WindowStyle Hidden
    if (-not (Test-Path $raw)) { throw "Rendering $mode ${w}x${h} failed" }
    $img = [System.Drawing.Bitmap]::FromFile($raw)
    try {
        $crop = $img.Clone((New-Object System.Drawing.Rectangle(0, 0, $w, $h)), [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $crop.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
        $crop.Dispose()
    } finally { $img.Dispose() }
}

function ToBmp([string] $png, [string] $bmp) {
    $img = [System.Drawing.Image]::FromFile($png)
    try {
        # flatten onto white, the wizard images have no transparency
        $flat = New-Object System.Drawing.Bitmap($img.Width, $img.Height, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
        $g = [System.Drawing.Graphics]::FromImage($flat)
        $g.Clear([System.Drawing.Color]::White)
        $g.DrawImage($img, 0, 0, $img.Width, $img.Height)
        $g.Dispose()
        $flat.Save($bmp, [System.Drawing.Imaging.ImageFormat]::Bmp)
        $flat.Dispose()
    } finally { $img.Dispose() }
}

foreach ($s in @(@(164, 314), @(328, 628))) {
    $png = Join-Path $tmp "large-$($s[0]).png"
    Render 'large' $s[0] $s[1] $png
    ToBmp $png (Join-Path $here "wizard-large-$($s[0])x$($s[1]).bmp")
}
foreach ($s in @(55, 110)) {
    $png = Join-Path $tmp "small-$s.png"
    Render 'small' $s $s $png
    ToBmp $png (Join-Path $here "wizard-small-${s}x${s}.bmp")
}

# Icon: PNG compressed entries (16, 32, 48, 256), valid for Windows Vista and later.
$sizes = 16, 32, 48, 256
$pngs = foreach ($s in $sizes) {
    $p = Join-Path $tmp "icon-$s.png"
    Render 'icon' $s $s $p
    ,[IO.File]::ReadAllBytes($p)
}
$ms = New-Object IO.MemoryStream
$bw = New-Object IO.BinaryWriter($ms)
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s }))); $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$pngs[$i].Length); $bw.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($b in $pngs) { $bw.Write($b) }
$bw.Flush()
[IO.File]::WriteAllBytes((Join-Path $here 'klarix.ico'), $ms.ToArray())

Remove-Item -Recurse -Force $tmp
Get-ChildItem $here -Include *.bmp, *.ico -Recurse | ForEach-Object { '{0,-32} {1,8} bytes' -f $_.Name, $_.Length }
