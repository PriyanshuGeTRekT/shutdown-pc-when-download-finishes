# Generates src\SleepWhenDone.ico (multi-size, PNG-compressed entries) and docs\icon.png
# using only GDI+ (System.Drawing). Run:  powershell -ExecutionPolicy Bypass -File tools\make_icon.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent $PSScriptRoot

function New-RoundRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}
function C([int]$a, [int]$r, [int]$g, [int]$b) { [System.Drawing.Color]::FromArgb($a, $r, $g, $b) }
function P([single]$x, [single]$y) { New-Object System.Drawing.PointF($x, $y) }

function New-IconBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'
    $k = $size / 256.0
    $g.ScaleTransform($k, $k)
    $small = $size -le 24

    # background tile
    $pad = if ($small) { 2 } else { 10 }
    $bg = New-RoundRect $pad $pad (256 - 2 * $pad) (256 - 2 * $pad) 56
    $bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush((P 0 0), (P 0 256), (C 255 40 44 84), (C 255 16 18 31))
    $g.FillPath($bgBrush, $bg)
    if ($size -ge 32) { $g.DrawPath((New-Object System.Drawing.Pen((C 255 74 82 140), 3)), $bg) }

    # stars
    if (-not $small) {
        $sb = New-Object System.Drawing.SolidBrush((C 200 200 210 255))
        $g.FillEllipse($sb, 196, 50, 10, 10)
        $g.FillEllipse($sb, 214, 92, 7, 7)
        $g.FillEllipse($sb, 176, 84, 6, 6)
    }

    # crescent moon: big disc minus offset disc
    $mx = if ($small) { 22 } else { 34 }; $my = if ($small) { 20 } else { 32 }; $md = if ($small) { 150 } else { 132 }
    $moon = New-Object System.Drawing.Drawing2D.GraphicsPath
    $moon.AddEllipse([single]$mx, [single]$my, [single]$md, [single]$md)
    $cut = New-Object System.Drawing.Drawing2D.GraphicsPath
    $cut.AddEllipse([single]($mx + $md * 0.36), [single]($my - $md * 0.16), [single]($md * 0.92), [single]($md * 0.92))
    $reg = New-Object System.Drawing.Region($moon)
    $reg.Exclude($cut)
    $moonBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush((P $mx $my), (P ($mx + $md) ($my + $md)), (C 255 196 181 253), (C 255 129 140 248))
    $g.FillRegion($moonBrush, $reg)

    # download arrow + tray (cyan), bottom right
    $w = if ($small) { 30 } else { 22 }
    $pen = New-Object System.Drawing.Pen((C 255 34 211 238), $w)
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'; $pen.LineJoin = 'Round'
    $ax = if ($small) { 168 } else { 168 }
    $top = if ($small) { 92 } else { 100 }
    $outline = New-Object System.Drawing.Pen((C 255 22 24 44), ($w + 26))
    $outline.StartCap = 'Round'; $outline.EndCap = 'Round'; $outline.LineJoin = 'Round'
    foreach ($pp in @($outline, $pen)) {
        $g.DrawLine($pp, $ax, $top, $ax, $top + 70)
        $g.DrawLines($pp, [System.Drawing.PointF[]]@((P ($ax - 32) ($top + 40)), (P $ax ($top + 72)), (P ($ax + 32) ($top + 40))))
        $g.DrawLines($pp, [System.Drawing.PointF[]]@((P ($ax - 46) ($top + 86)), (P ($ax - 46) ($top + 104)), (P ($ax + 46) ($top + 104)), (P ($ax + 46) ($top + 86))))
    }
    $g.Dispose()
    return $bmp
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$pngs = @()
foreach ($s in $sizes) {
    $b = New-IconBitmap $s
    $ms = New-Object System.IO.MemoryStream
    $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngs += , $ms.ToArray()
    if ($s -eq 256) { $b.Save((Join-Path $root 'docs\icon.png'), [System.Drawing.Imaging.ImageFormat]::Png) }
    $b.Dispose()
}

$out = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($out)
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $len = $pngs[$i].Length
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s }))); $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$len); $bw.Write([UInt32]$offset)
    $offset += $len
}
foreach ($p in $pngs) { $bw.Write($p) }
$bw.Flush()
[System.IO.File]::WriteAllBytes((Join-Path $root 'src\SleepWhenDone.ico'), $out.ToArray())
"icon written: $($sizes -join ', ')"
