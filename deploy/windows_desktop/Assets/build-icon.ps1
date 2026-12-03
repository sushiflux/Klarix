<#
.SYNOPSIS
    Renders klarix.ico (the program icon) from the brand sign in branding/.
.DESCRIPTION
    Sizes: 16, 20, 24, 32, 40, 48, 64 and 256 px (the sizes Windows asks for at 100 %, 125 %, 150 %, 175 % and 200 % scale for the
    window, the taskbar and the Start menu). PNG compressed entries, valid for Windows Vista and later. Sizes up to 64 px are
    rendered from icon.png (the mark centred on a square canvas) with a small margin; 16 and 32 px use the hand-fitted favicon files.
    The result is committed, run this script only when the logo changes. Nothing opens a window.
#>
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$branding = (Resolve-Path (Join-Path $here '..\..\..\branding')).Path
$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$ready = @{ 16 = 'favicon-16.png'; 32 = 'favicon-32.png'; 48 = 'favicon-48.png'; 64 = 'favicon-64.png' }

function Render([string] $sourceFile, [int] $size, [double] $margin) {
    $src = [System.Drawing.Image]::FromFile($sourceFile)
    try {
        $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.Clear([System.Drawing.Color]::Transparent)
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $inner = $size * (1 - 2 * $margin)
        $g.DrawImage($src, [single]($size * $margin), [single]($size * $margin), [single]$inner, [single]$inner)
        $g.Dispose()
        $ms = New-Object IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
        return ,$ms.ToArray()
    } finally { $src.Dispose() }
}

$pngs = foreach ($s in $sizes) {
    if ($ready.ContainsKey($s) -and $s -le 64) {
        # the favicon files are the mark on a square canvas at exactly this size
        ,[IO.File]::ReadAllBytes((Join-Path $branding $ready[$s]))
    } else {
        $margin = if ($s -ge 256) { 0.02 } else { 0.03 }
        ,(Render (Join-Path $branding "icon.png") $s $margin)
    }
}

$ms = New-Object IO.MemoryStream
$bw = New-Object IO.BinaryWriter($ms)
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $dim = if ($s -ge 256) { 0 } else { $s }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim)
    $bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$pngs[$i].Length); $bw.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($b in $pngs) { $bw.Write($b) }
$bw.Flush()
$out = Join-Path $here 'klarix.ico'
[IO.File]::WriteAllBytes($out, $ms.ToArray())
'{0}: {1} bytes, sizes {2}' -f $out, (Get-Item $out).Length, ($sizes -join ', ')
