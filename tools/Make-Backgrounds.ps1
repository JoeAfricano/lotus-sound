# Draws one themed background per tab (Assets\Background-<tab>.png), each about what the tab does:
#   home        sound rings leaving a speaker cone          connections  cables and jack plugs from a rear panel
#   sound       equalizer curves over spectrum bars          help         a lotus over Japanese waves (seigaiha)
#   settings    knobs, a toggle and circuit traces
# Same dark base and rose glows everywhere; the art sits on the right/bottom and fades towards the content.
# Rose/pink only, never purple. Run again to change them.
param([string]$Folder = (Join-Path $PSScriptRoot "..\src\LotusSound.App\Assets"))
Add-Type -AssemblyName System.Drawing
$w = 1920; $h = 1080
$rose = @(232, 87, 143)

function New-Canvas {
    $script:bmp = New-Object System.Drawing.Bitmap $w, $h
    $script:g = [System.Drawing.Graphics]::FromImage($script:bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::FromArgb(255, 13, 12, 14))
    Add-Glow 1650 -120 950 60 232 87 143
    Add-Glow 80 1200 820 34 224 64 138
}
function Add-Glow($cx, $cy, $r, $alpha, $red, $green, $blue) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddEllipse($cx - $r, $cy - $r, 2 * $r, 2 * $r)
    $brush = New-Object System.Drawing.Drawing2D.PathGradientBrush $path
    $brush.CenterColor = [System.Drawing.Color]::FromArgb($alpha, $red, $green, $blue)
    $brush.SurroundColors = @([System.Drawing.Color]::FromArgb(0, $red, $green, $blue))
    $g.FillPath($brush, $path)
}
# Strength of the art at (x, y): full at the bottom-right corner, nothing towards the middle-left where the cards are.
function Fade($x, $y, $max = 1.0) {
    $d = [Math]::Sqrt([Math]::Pow(($w - $x) / $w, 2) * 1.2 + [Math]::Pow(($h - $y) / $h, 2))
    return [Math]::Max(0, [Math]::Min(1, $max * (1 - $d / 0.85)))
}
function Pen($alpha, $width = 1.4) { New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb([int][Math]::Max(0, [Math]::Min(255, $alpha)), $rose[0], $rose[1], $rose[2])), $width }
function Fill($alpha) { New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb([int][Math]::Max(0, [Math]::Min(255, $alpha)), $rose[0], $rose[1], $rose[2])) }
function Save($name) {
    Add-Glow 1900 1080 520 18 232 87 143
    $file = Join-Path $Folder "Background-$name.png"
    $bmp.Save($file, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
    Write-Output "Saved $file"
}

# ---- Início: a speaker cone at the corner sending out sound rings ----
New-Canvas
$cx = 1760; $cy = 900
for ($i = 1; $i -le 22; $i++) {
    $r = 60 + $i * 42
    $a = 70 * (1 - $i / 24)
    $dash = if ($i % 3 -eq 0) { 2.4 } else { 1.2 }
    $g.DrawArc((Pen $a $dash), $cx - $r, $cy - $r, 2 * $r, 2 * $r, 150, 140)
}
foreach ($r in 26, 48, 70) { $g.DrawEllipse((Pen 90 2), $cx - $r, $cy - $r, 2 * $r, 2 * $r) }
$g.FillEllipse((Fill 60), $cx - 14, $cy - 14, 28, 28)
Save "home"

# ---- Conexões: a rear panel of jacks with cables curling out of it ----
New-Canvas
$jx = 1700; $jy = 560
for ($j = 0; $j -lt 6; $j++) {
    $x = $jx + ($j % 2) * 90; $y = $jy + [Math]::Floor($j / 2) * 110
    foreach ($r in 30, 20) { $g.DrawEllipse((Pen (80 - $r) 2), $x - $r, $y - $r, 2 * $r, 2 * $r) }
    $g.FillEllipse((Fill 50), $x - 9, $y - 9, 18, 18)
}
$g.DrawRectangle((Pen 40 1.5), $jx - 70, $jy - 70, 230, 360)
$rng = New-Object System.Random 4
for ($c = 0; $c -lt 4; $c++) {
    $sx = $jx + ($c % 2) * 90; $sy = $jy + [Math]::Floor($c / 2) * 110
    $ex = 900 + $c * 140; $ey = 1100
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $p.AddBezier([single]($sx - 30), [single]$sy, [single]($sx - 300 - $c * 60), [single]($sy - 80 + $c * 30), [single]($ex + 200), [single]($ey - 420 + $rng.Next(120)), [single]$ex, [single]$ey)
    $g.DrawPath((Pen (44 - $c * 6) 5), $p)
    $g.DrawPath((Pen 18 13), $p)
}
# A loose 3.5 mm plug lying in front of the panel.
$g.TranslateTransform(1380, 860); $g.RotateTransform(-28)
$g.DrawRectangle((Pen 60 1.6), -90, -11, 90, 22)
$g.DrawRectangle((Pen 60 1.6), 0, -6, 70, 12)
foreach ($t in 24, 48) { $g.DrawLine((Pen 60 1.6), $t, -6, $t, 6) }
$g.ResetTransform()
Save "connections"

# ---- Som: spectrum bars at the bottom with equalizer curves flowing over them ----
New-Canvas
$bars = 64; $bw = 1920 / $bars
for ($b = 0; $b -lt $bars; $b++) {
    $x = $b * $bw
    $height = 90 + 260 * [Math]::Abs([Math]::Sin($b * 0.23) * [Math]::Cos($b * 0.07)) + 40 * [Math]::Sin($b * 1.7)
    $a = 46 * (Fade ($x + $bw / 2) 1080 1.25)
    if ($a -lt 1) { continue }
    # Each bar fades upwards, like the live spectrum in the app (drawn in slices: simple and exact).
    $slices = 24
    for ($s = 0; $s -lt $slices; $s++) {
        $top = 1080 - $height + $height * $s / $slices
        $g.FillRectangle((Fill ($a * (0.15 + 0.85 * $s / $slices))), [single]($x + 3), [single]$top, [single]($bw - 6), [single]($height / $slices + 0.5))
    }
}
foreach ($k in 0..4) {
    $pts = @()
    for ($x = 0; $x -le 1920; $x += 12) {
        $y = 640 + $k * 38 - 120 * [Math]::Exp(-[Math]::Pow(($x - 1500 + $k * 70) / 260, 2)) + 70 * [Math]::Exp(-[Math]::Pow(($x - 1050) / 200, 2)) - 30 * [Math]::Sin($x / 300 + $k)
        $pts += New-Object System.Drawing.PointF $x, $y
    }
    for ($i = 1; $i -lt $pts.Count; $i++) {
        $a = (95 - $k * 16) * (Fade $pts[$i].X $pts[$i].Y 1.3)
        if ($a -lt 2) { continue }
        $g.DrawLine((Pen $a (2.6 - $k * 0.35)), $pts[$i - 1], $pts[$i])
    }
}
foreach ($dot in @(@(1380, 528), @(1050, 710), @(1720, 640))) { $g.DrawEllipse((Pen 110 3), $dot[0] - 9, $dot[1] - 9, 18, 18) }
Save "sound"

# ---- Ajuda: a lotus over seigaiha waves ----
New-Canvas
$layer = New-Object System.Drawing.Bitmap $w, $h
$lg = [System.Drawing.Graphics]::FromImage($layer)
$lg.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$clear = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(0, 0, 0, 0))
$r = 56
for ($row = 0; $row -lt 24; $row++) {
    $y = $h - 300 + $row * ($r / 2)
    $offset = if ($row % 2) { $r } else { 0 }
    for ($x = -$r + $offset; $x -lt $w + $r; $x += 2 * $r) {
        $a = 52 * (Fade $x $y 1.2)
        if ($a -le 1) { continue }
        for ($k = 4; $k -ge 1; $k--) {
            $rr = $r * $k / 4
            $lg.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
            $lg.FillPie($clear, $x - $rr, $y - $rr, 2 * $rr, 2 * $rr, 180, 180)
            $lg.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceOver
            $lg.DrawArc((Pen $a), $x - $rr, $y - $rr, 2 * $rr, 2 * $rr, 180, 180)
        }
    }
}
$g.DrawImage($layer, 0, 0); $lg.Dispose(); $layer.Dispose()
# Lotus: petals as rotated ellipses around a base point.
$lx = 1620; $ly = 760
foreach ($p in @(@(0, 190, 70), @(-28, 170, 62), @(28, 170, 62), @(-58, 140, 54), @(58, 140, 54), @(-86, 110, 46), @(86, 110, 46))) {
    $g.TranslateTransform($lx, $ly); $g.RotateTransform($p[0])
    $g.FillEllipse((Fill 14), -$p[2] / 2, -$p[1], $p[2], $p[1])
    $g.DrawEllipse((Pen 85 1.8), -$p[2] / 2, -$p[1], $p[2], $p[1])
    $g.ResetTransform()
}
$g.DrawArc((Pen 60 1.6), $lx - 170, $ly - 30, 340, 70, 0, 180)
Save "help"

# ---- Configurações: knobs with ticks, a toggle and circuit traces ----
New-Canvas
$rng = New-Object System.Random 11
for ($t = 0; $t -lt 26; $t++) {
    $x = 1080 + $rng.Next(840); $y = 420 + $rng.Next(660)
    $len1 = 60 + $rng.Next(160); $len2 = 40 + $rng.Next(120)
    $a = 55 * (Fade $x $y 1.3)
    if ($a -lt 3) { continue }
    $pen = Pen $a 1.6
    $g.DrawLine($pen, $x, $y, $x + $len1, $y)
    $g.DrawLine($pen, $x + $len1, $y, $x + $len1 + $len2 * 0.7, $y - $len2 * 0.7)
    $g.DrawEllipse($pen, $x - 5, $y - 5, 10, 10)
    $g.FillEllipse((Fill ($a * 1.4)), $x + $len1 + $len2 * 0.7 - 4, $y - $len2 * 0.7 - 4, 8, 8)
}
foreach ($k in @(@(1500, 760, 90, 220), @(1760, 600, 62, 120), @(1720, 900, 50, 300))) {
    $kx = $k[0]; $ky = $k[1]; $kr = $k[2]
    $g.DrawEllipse((Pen 90 2.2), $kx - $kr, $ky - $kr, 2 * $kr, 2 * $kr)
    $g.DrawArc((Pen 120 4), $kx - $kr - 16, $ky - $kr - 16, 2 * $kr + 32, 2 * $kr + 32, 135, $k[3])
    for ($i = 0; $i -le 10; $i++) {
        $ang = (135 + 27 * $i) * [Math]::PI / 180
        $g.DrawLine((Pen 60 1.4), $kx + [Math]::Cos($ang) * ($kr + 24), $ky + [Math]::Sin($ang) * ($kr + 24), $kx + [Math]::Cos($ang) * ($kr + 34), $ky + [Math]::Sin($ang) * ($kr + 34))
    }
    $ang = (135 + $k[3]) * [Math]::PI / 180
    $g.DrawLine((Pen 130 3), $kx, $ky, $kx + [Math]::Cos($ang) * ($kr - 12), $ky + [Math]::Sin($ang) * ($kr - 12))
}
$tp = New-Object System.Drawing.Drawing2D.GraphicsPath
$tp.AddArc(1300, 960, 60, 60, 90, 180); $tp.AddArc(1380, 960, 60, 60, 270, 180); $tp.CloseFigure()
$g.DrawPath((Pen 90 2), $tp)
$g.FillEllipse((Fill 110), 1388, 968, 44, 44)
Save "settings"
