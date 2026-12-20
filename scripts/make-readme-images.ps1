# Makes the pictures the README and the GitHub page use, in docs/assets:
#   amisona-icon.png        the app icon, 256 px
#   download-button.png     the "Download for Windows" button
#   app-dark.png, app-light.png              the main window (from tools/Amisona.Render)
#   first-run-dark.png, first-run-light.png  the first-run page (from tools/Amisona.Render)
#   social-preview.png      1280 x 640, for the repository's social preview
# The window pictures come only from the Render tool, which draws made-up device names off the screen. Never put a
# picture of a real, running copy here: real device names often hold a person's name.
# Run from the repo root: powershell -NoProfile -ExecutionPolicy Bypass -File scripts/make-readme-images.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path $PSScriptRoot -Parent
$assets = Join-Path $root 'docs\assets'
New-Item -ItemType Directory -Force $assets | Out-Null

function New-Color([int]$alpha, [string]$hex) {
    $value = [Convert]::ToInt32($hex.TrimStart('#'), 16)
    [System.Drawing.Color]::FromArgb($alpha, ($value -shr 16) -band 255, ($value -shr 8) -band 255, $value -band 255)
}

function New-Canvas([int]$width, [int]$height) {
    $bitmap = New-Object System.Drawing.Bitmap -ArgumentList $width, $height, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $graphics.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $graphics.Clear([System.Drawing.Color]::Transparent)
    return $bitmap, $graphics
}

function New-RoundedPath([single]$x, [single]$y, [single]$width, [single]$height, [single]$radius) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $radius
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $width - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $width - $d, $y + $height - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $height - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return , $path
}

# The icon's two circles, as scripts/make-icons.ps1 draws them, inside a square of the given size.
function Add-Icon($graphics, [single]$x, [single]$y, [single]$size) {
    $radius = $size * 0.30
    $top = $y + $size / 2.0 - $radius
    $lefts = @(($x + $size * 0.36 - $radius), ($x + $size * 0.64 - $radius))
    $colors = @((New-Color 255 '#D9573A'), (New-Color 230 '#E39B45'))
    for ($i = 0; $i -lt 2; $i++) {
        $brush = New-Object System.Drawing.SolidBrush -ArgumentList $colors[$i]
        $graphics.FillEllipse($brush, [single]$lefts[$i], [single]$top, [single](2 * $radius), [single](2 * $radius))
        $brush.Dispose()
    }
}

function Save-Png($bitmap, [string]$name) {
    $path = Join-Path $assets $name
    $bitmap.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
    "  $name"
}

'Drawing the window with tools/Amisona.Render ...'
$renders = Join-Path ([System.IO.Path]::GetTempPath()) ('amisona-readme-renders-' + [Guid]::NewGuid().ToString('N'))
try {
    # From the repo root, so that global.json picks the SDK wherever the script was started from.
    Push-Location $root
    try {
        $output = dotnet run --project (Join-Path $root 'tools\Amisona.Render') -c Release -- $renders
        if ($LASTEXITCODE -ne 0) {
            $output | ForEach-Object { "$_" }
            throw "The Render tool failed with exit code $LASTEXITCODE."
        }
    }
    finally {
        Pop-Location
    }

    'Writing docs/assets:'
    foreach ($pair in @(
            @('readme-dark-default.png', 'app-dark.png'),
            @('readme-light-default.png', 'app-light.png'),
            @('first-run-dark-default.png', 'first-run-dark.png'),
            @('first-run-light-default.png', 'first-run-light.png'))) {
        $from = Join-Path $renders $pair[0]
        if (-not (Test-Path $from)) {
            throw "The Render tool didn't write $($pair[0])."
        }

        Copy-Item $from (Join-Path $assets $pair[1]) -Force
        "  $($pair[1])"
    }

    # The main window's picture has two outputs, so the bottom of the window is empty: cut it off below "Add output".
    # 764 px fits the "readme" screen of tools/Amisona.Render as it is now; look at the picture after changing either.
    foreach ($name in 'app-dark.png', 'app-light.png') {
        $path = Join-Path $assets $name
        $whole = [System.Drawing.Image]::FromFile($path)
        $height = [Math]::Min($whole.Height, 764)
        $cut = New-Object System.Drawing.Bitmap -ArgumentList $whole.Width, $height, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $graphics = [System.Drawing.Graphics]::FromImage($cut)
        $graphics.DrawImage($whole, (New-Object System.Drawing.Rectangle 0, 0, $whole.Width, $height), (New-Object System.Drawing.Rectangle 0, 0, $whole.Width, $height), [System.Drawing.GraphicsUnit]::Pixel)
        $graphics.Dispose()
        $whole.Dispose()
        $cut.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
        $cut.Dispose()
    }

    # The icon.
    $bitmap, $graphics = New-Canvas 256 256
    Add-Icon $graphics 0 0 256
    $graphics.Dispose()
    Save-Png $bitmap 'amisona-icon.png'

    # The download button, drawn at twice the size the README shows it (360 x 80), so it stays sharp.
    $bitmap, $graphics = New-Canvas 720 160
    $pill = New-RoundedPath 0 0 720 160 80
    $fill = New-Object System.Drawing.SolidBrush -ArgumentList (New-Color 255 '#A8432A')
    $graphics.FillPath($fill, $pill)
    $white = New-Object System.Drawing.SolidBrush -ArgumentList (New-Color 255 '#FFFFFF')
    $pen = New-Object System.Drawing.Pen -ArgumentList (New-Color 255 '#FFFFFF'), 9
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    # A down arrow over a tray.
    $graphics.DrawLine($pen, 96, 44, 96, 96)
    $graphics.DrawLines($pen, [System.Drawing.PointF[]]@((New-Object System.Drawing.PointF 72, 74), (New-Object System.Drawing.PointF 96, 98), (New-Object System.Drawing.PointF 120, 74)))
    $graphics.DrawLine($pen, 68, 120, 124, 120)
    $font = New-Object System.Drawing.Font -ArgumentList 'Segoe UI Semibold', 40, ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
    $format = New-Object System.Drawing.StringFormat
    $format.LineAlignment = [System.Drawing.StringAlignment]::Center
    $graphics.DrawString('Download for Windows', $font, $white, (New-Object System.Drawing.RectangleF 156, 0, 560, 156), $format)
    $font.Dispose(); $pen.Dispose(); $fill.Dispose(); $white.Dispose(); $pill.Dispose(); $graphics.Dispose()
    Save-Png $bitmap 'download-button.png'

    # The social preview: the name and the short line on the left, the window on the right.
    $bitmap, $graphics = New-Canvas 1280 640
    $graphics.Clear((New-Color 255 '#180C0C'))
    foreach ($field in @(
            @('#D9573A', 0.50, 180, 120, 620),
            @('#8E2F66', 0.55, 1160, 600, 640),
            @('#E39B45', 0.32, 760, -40, 520))) {
        $glow = New-Object System.Drawing.Drawing2D.GraphicsPath
        $glow.AddEllipse([single]($field[2] - $field[4]), [single]($field[3] - $field[4]), [single](2 * $field[4]), [single](2 * $field[4]))
        $brush = New-Object System.Drawing.Drawing2D.PathGradientBrush -ArgumentList $glow
        $brush.CenterColor = New-Color ([int](255 * $field[1])) $field[0]
        $brush.SurroundColors = @((New-Color 0 $field[0]))
        $graphics.FillPath($brush, $glow)
        $brush.Dispose(); $glow.Dispose()
    }

    $shot = [System.Drawing.Image]::FromFile((Join-Path $assets 'app-dark.png'))
    $shotHeight = 480
    $shotWidth = [int]($shot.Width * $shotHeight / $shot.Height)
    $shotX = 1280 - 56 - $shotWidth
    $frame = New-RoundedPath $shotX 80 $shotWidth $shotHeight 18
    $graphics.SetClip($frame)
    $graphics.DrawImage($shot, $shotX, 80, $shotWidth, $shotHeight)
    $graphics.ResetClip()
    $edge = New-Object System.Drawing.Pen -ArgumentList (New-Color 60 '#FFE2D6'), 2
    $graphics.DrawPath($edge, $frame)
    $edge.Dispose(); $frame.Dispose(); $shot.Dispose()

    Add-Icon $graphics 48 150 150
    $light = New-Object System.Drawing.SolidBrush -ArgumentList (New-Color 255 '#FBF3EF')
    $soft = New-Object System.Drawing.SolidBrush -ArgumentList (New-Color 255 '#E3CDC5')
    $title = New-Object System.Drawing.Font -ArgumentList 'Segoe UI Semibold', 84, ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
    $line = New-Object System.Drawing.Font -ArgumentList 'Segoe UI', 34, ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
    $small = New-Object System.Drawing.Font -ArgumentList 'Segoe UI', 26, ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
    $graphics.DrawString('Amisona', $title, $light, 56, 290)
    $graphics.DrawString("Play your PC's sound on several headphones and speakers at once.", $line, $soft, (New-Object System.Drawing.RectangleF 62, 400, ($shotX - 62 - 40), 150))
    $graphics.DrawString('Free and open source, for Windows', $small, $soft, 62, 556)
    $title.Dispose(); $line.Dispose(); $small.Dispose(); $light.Dispose(); $soft.Dispose(); $graphics.Dispose()
    Save-Png $bitmap 'social-preview.png'
}
finally {
    if (Test-Path $renders) {
        Remove-Item -Recurse -Force $renders
    }
}
