# Makes the installer artwork from the app mark (docs/brand/logo/final): dark rose side panel and the small corner mark.
# Usage: powershell -ExecutionPolicy Bypass -File tools\installer\Make-InstallerArt.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$mark = [System.Drawing.Image]::FromFile((Join-Path $root 'src\LotusSound.App\Assets\LotusSoundMark.png'))
$out = Join-Path $PSScriptRoot 'art'
New-Item -ItemType Directory -Force $out | Out-Null

function New-Art([int]$w, [int]$h, [string]$file, [bool]$panel) {
    $bmp = New-Object System.Drawing.Bitmap $w, $h
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.InterpolationMode = 'HighQualityBicubic'
    if ($panel) {
        $rect = New-Object System.Drawing.Rectangle 0, 0, $w, $h
        $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, ([System.Drawing.Color]::FromArgb(255, 42, 16, 30)), ([System.Drawing.Color]::FromArgb(255, 14, 10, 13)), 90
        $g.FillRectangle($brush, $rect)
        $glow = New-Object System.Drawing.Drawing2D.GraphicsPath
        $glow.AddEllipse([int](-$w * 0.4), [int]($h * 0.12), [int]($w * 1.8), [int]($w * 1.4))
        $pgb = New-Object System.Drawing.Drawing2D.PathGradientBrush $glow
        $pgb.CenterColor = [System.Drawing.Color]::FromArgb(90, 224, 64, 138); $pgb.SurroundColors = @([System.Drawing.Color]::FromArgb(0, 224, 64, 138))
        $g.FillPath($pgb, $glow)
        $size = [int]($w * 0.72)
        $g.DrawImage($mark, [int](($w - $size) / 2), [int]($h * 0.24), $size, $size)
    } else {
        $g.Clear([System.Drawing.Color]::Transparent)
        $g.DrawImage($mark, 0, 0, $w, $h)
    }
    $bmp.Save((Join-Path $out $file), [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
}

foreach ($s in @(@(100, 1.0), @(150, 1.5), @(200, 2.0), @(250, 2.5))) {
    New-Art ([int](164 * $s[1])) ([int](314 * $s[1])) "wizard-$($s[0]).png" $true
    New-Art ([int](55 * $s[1])) ([int](55 * $s[1])) "small-$($s[0]).png" $false
}
$mark.Dispose()
Write-Output "Art in $out"
