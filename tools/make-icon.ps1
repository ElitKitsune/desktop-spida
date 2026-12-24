# Generates Assets\spider.ico (multi-size, PNG-compressed entries) procedurally.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$assets = Join-Path $root 'Assets'
New-Item -ItemType Directory -Force $assets | Out-Null

function New-SpiderPng([int]$s) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)
    $k = $s / 32.0
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 30, 24, 22)), ([Math]::Max(1.0, 1.8 * $k))
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
    $cx = 16 * $k; $cy = 14 * $k
    foreach ($side in -1, 1) {
        foreach ($i in 0..3) {
            $a = (-55 + $i * 35) * [Math]::PI / 180
            $kx = $cx + $side * [Math]::Cos($a) * 8 * $k
            $ky = $cy + [Math]::Sin($a) * 8 * $k - 3 * $k
            $fx = $cx + $side * [Math]::Cos($a) * 15 * $k
            $fy = $cy + [Math]::Sin($a) * 15 * $k + 2 * $k
            $g.DrawLine($pen, [float]$cx, [float]$cy, [float]$kx, [float]$ky)
            $g.DrawLine($pen, [float]$kx, [float]$ky, [float]$fx, [float]$fy)
        }
    }
    $body = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 45, 34, 30))
    $abd = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 70, 50, 40))
    $g.FillEllipse($abd, [float](10 * $k), [float](15 * $k), [float](12 * $k), [float](14 * $k))
    $g.FillEllipse($body, [float](11.5 * $k), [float](8 * $k), [float](9 * $k), [float](9 * $k))
    $mark = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 220, 140, 60))
    $g.FillEllipse($mark, [float](14.5 * $k), [float](19 * $k), [float](3 * $k), [float](5 * $k))
    $eye = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
    $g.FillEllipse($eye, [float](13.5 * $k), [float](9.5 * $k), [float](2 * $k), [float](2 * $k))
    $g.FillEllipse($eye, [float](16.5 * $k), [float](9.5 * $k), [float](2 * $k), [float](2 * $k))
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return , $ms.ToArray()
}

$sizes = 16, 24, 32, 48, 64, 256
$pngs = @(); foreach ($s in $sizes) { $pngs += , (New-SpiderPng $s) }
$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $out
$w.Write([UInt16]0); $w.Write([UInt16]1); $w.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $d = $pngs[$i]
    $b = if ($s -ge 256) { 0 } else { $s }
    $w.Write([byte]$b); $w.Write([byte]$b); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([UInt16]1); $w.Write([UInt16]32)
    $w.Write([UInt32]$d.Length); $w.Write([UInt32]$offset)
    $offset += $d.Length
}
foreach ($d in $pngs) { $w.Write($d) }
$w.Flush()
[System.IO.File]::WriteAllBytes((Join-Path $assets 'spider.ico'), $out.ToArray())
Write-Output "Icon written"
