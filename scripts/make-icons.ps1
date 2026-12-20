# Draws the app icons and saves them as .ico files with PNG images from 16 to 256 px:
#   Amisona.ico      two filled circles (orange and amber, from the app's Ember colours): the exe, the window,
#                    the tray while sharing
#   Amisona-off.ico  two grey outlines: the tray while sharing is off
# Run from the repo root: powershell -NoProfile -ExecutionPolicy Bypass -File scripts/make-icons.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-IconPng([int]$size, [bool]$filled) {
    $bitmap = New-Object System.Drawing.Bitmap -ArgumentList $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $graphics.Clear([System.Drawing.Color]::Transparent)
        $radius = $size * 0.30
        $top = $size / 2.0 - $radius
        $lefts = @(($size * 0.36 - $radius), ($size * 0.64 - $radius))
        if ($filled) {
            $colors = @(
                [System.Drawing.Color]::FromArgb(255, 0xD9, 0x57, 0x3A),
                [System.Drawing.Color]::FromArgb(230, 0xE3, 0x9B, 0x45))
            for ($i = 0; $i -lt 2; $i++) {
                $brush = New-Object System.Drawing.SolidBrush -ArgumentList $colors[$i]
                $graphics.FillEllipse($brush, [float]$lefts[$i], [float]$top, [float](2 * $radius), [float](2 * $radius))
                $brush.Dispose()
            }
        }
        else {
            $width = [Math]::Max(1.0, $size / 16.0)
            $pen = New-Object System.Drawing.Pen -ArgumentList ([System.Drawing.Color]::FromArgb(255, 0x8A, 0x8A, 0x8A)), ([float]$width)
            foreach ($left in $lefts) {
                $graphics.DrawEllipse($pen, [float]$left, [float]$top, [float](2 * $radius), [float](2 * $radius))
            }
            $pen.Dispose()
        }
    }
    finally {
        $graphics.Dispose()
    }

    $stream = New-Object System.IO.MemoryStream
    $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
    return , $stream.ToArray()
}

# An .ico file: a 6-byte header, a 16-byte entry per image, then the images (PNG is allowed since Windows Vista).
function Write-Icon([string]$path, [bool]$filled) {
    $sizes = @(16, 20, 24, 32, 48, 64, 256)
    $images = @($sizes | ForEach-Object { , (New-IconPng $_ $filled) })
    $file = New-Object System.IO.MemoryStream
    $writer = New-Object System.IO.BinaryWriter -ArgumentList $file
    $writer.Write([UInt16]0)
    $writer.Write([UInt16]1)
    $writer.Write([UInt16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $side = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] } # 0 means 256
        $writer.Write([byte]$side)
        $writer.Write([byte]$side)
        $writer.Write([byte]0) # no palette
        $writer.Write([byte]0)
        $writer.Write([UInt16]1) # colour planes
        $writer.Write([UInt16]32) # bits per pixel
        $writer.Write([UInt32]$images[$i].Length)
        $writer.Write([UInt32]$offset)
        $offset += $images[$i].Length
    }
    foreach ($image in $images) {
        $writer.Write([byte[]]$image)
    }
    $writer.Flush()
    [System.IO.File]::WriteAllBytes($path, $file.ToArray())
    $writer.Dispose()
}

$assets = Join-Path $PSScriptRoot '..\src\Amisona.App\Assets'
New-Item -ItemType Directory -Force $assets | Out-Null
Write-Icon (Join-Path $assets 'Amisona.ico') $true
Write-Icon (Join-Path $assets 'Amisona-off.ico') $false
'icons written'
