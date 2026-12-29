param(
    [Parameter(Mandatory = $true)]
    [string]$OutDir
)
$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

function New-RoundedRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $d = $r * 2
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function Fill-Circle([System.Drawing.Graphics]$g, [float]$cx, [float]$cy, [float]$r, [string]$hex) {
    $b = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml($hex))
    $g.FillEllipse($b, $cx - $r, $cy - $r, $r * 2, $r * 2)
    $b.Dispose()
}

function Fill-Oval([System.Drawing.Graphics]$g, [float]$cx, [float]$cy, [float]$rx, [float]$ry, [string]$hex) {
    $b = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml($hex))
    $g.FillEllipse($b, $cx - $rx, $cy - $ry, $rx * 2, $ry * 2)
    $b.Dispose()
}

function Draw-OptionC([System.Drawing.Graphics]$g, [float]$x, [float]$y, [float]$size) {
    $state = $g.Save()
    $g.TranslateTransform($x, $y)
    $g.ScaleTransform($size / 64.0, $size / 64.0)

    # Crisp white rounded square badge
    $bgPath = New-RoundedRect 2 2 60 60 14
    $bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml("#FFFFFF"))
    $g.FillPath($bgBrush, $bgPath)
    $bgBrush.Dispose()
    $borderPen = New-Object System.Drawing.Pen([System.Drawing.ColorTranslator]::FromHtml("#CBD5E1"), 2.0)
    $g.DrawPath($borderPen, $bgPath)
    $borderPen.Dispose()
    $bgPath.Dispose()

    # Red collar bar + gold tag dot
    $collar = New-RoundedRect 16 47.5 32 7.0 3.5
    $cBrush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml("#E53935"))
    $g.FillPath($cBrush, $collar)
    $cBrush.Dispose()
    $collar.Dispose()
    Fill-Circle $g 32.0 51.0 2.6 "#FDE047"

    # Bold black Oreo poodle ears + head
    Fill-Oval $g 15.8 31.5 7.2 12.5 "#111827"
    Fill-Oval $g 48.2 31.5 7.2 12.5 "#111827"
    Fill-Circle $g 32.0 26.5 15.2 "#111827"
    Fill-Circle $g 25.0 15.5 6.0 "#111827"
    Fill-Circle $g 32.0 13.5 6.6 "#111827"
    Fill-Circle $g 39.0 15.5 6.0 "#111827"

    # Crisp white muzzle & expressive eyes
    Fill-Oval $g 32.0 36.8 9.2 7.2 "#FFFFFF"
    Fill-Circle $g 25.8 25.8 3.2 "#FFFFFF"
    Fill-Circle $g 38.2 25.8 3.2 "#FFFFFF"
    Fill-Circle $g 25.8 25.8 1.8 "#111827"
    Fill-Circle $g 38.2 25.8 1.8 "#111827"
    Fill-Oval $g 32.0 33.8 3.6 2.6 "#111827"
    Fill-Circle $g 31.0 33.0 0.9 "#FFFFFF"

    $g.Restore($state)
}

function Save-SquareAsset([string]$fileName, [int]$size, [float]$padRatio = 0.08) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)
    $pad = $size * $padRatio
    Draw-OptionC $g $pad $pad ($size - ($pad * 2))
    $g.Dispose()
    $path = Join-Path $OutDir $fileName
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    Write-Host "Generated $path (${size}x${size})"
}

function Save-WideAsset([string]$fileName, [int]$w, [int]$h) {
    $bmp = New-Object System.Drawing.Bitmap($w, $h, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::ClearTypeGridFit
    $g.Clear([System.Drawing.ColorTranslator]::FromHtml("#FFFFFF"))

    $iconSize = 96
    $ix = 42
    $iy = ($h - $iconSize) / 2.0
    Draw-OptionC $g $ix $iy $iconSize

    $titleFont = New-Object System.Drawing.Font("Segoe UI", 22, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $subFont = New-Object System.Drawing.Font("Segoe UI", 12, [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
    $titleBrush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml("#111827"))
    $subBrush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml("#475569"))

    $g.DrawString("SnipDog", $titleFont, $titleBrush, 152, 48)
    $g.DrawString("Scroll Capture + OCR", $subFont, $subBrush, 154, 79)

    $titleFont.Dispose()
    $subFont.Dispose()
    $titleBrush.Dispose()
    $subBrush.Dispose()
    $g.Dispose()

    $path = Join-Path $OutDir $fileName
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    Write-Host "Generated $path (${w}x${h})"
}

Save-SquareAsset "StoreLogo.png" 50 0.06
Save-SquareAsset "Square44x44Logo.png" 44 0.04
Save-SquareAsset "Square150x150Logo.png" 150 0.14
Save-WideAsset   "Wide310x150Logo.png" 310 150
Save-SquareAsset "StoreIcon300.png" 300 0.06
