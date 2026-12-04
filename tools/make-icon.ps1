# Draws the Featherstart icon (a single feather on a pine-green tile) and writes assets\app.ico + assets\icon-256.png.
# Small sizes are drawn without the vane notches so they stay crisp.
Add-Type -AssemblyName System.Drawing
$root = Split-Path $PSScriptRoot -Parent
$assets = Join-Path $root 'assets'
New-Item -ItemType Directory -Force $assets | Out-Null

$pine  = [System.Drawing.ColorTranslator]::FromHtml('#1F6F5C')
$cream = [System.Drawing.ColorTranslator]::FromHtml('#F7F4EC')

function New-Rounded([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    $p
}

function Draw-Icon([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = $size / 256.0
    $g.ScaleTransform($s, $s)

    # Tile
    $inset = if ($size -le 20) { 8 } else { 14 }
    $tile = New-Rounded $inset $inset (256 - 2 * $inset) (256 - 2 * $inset) 52
    $g.FillPath((New-Object System.Drawing.SolidBrush $pine), $tile)

    # Feather, drawn upright around the origin and then tilted 40 degrees to the right
    $g.TranslateTransform(128, 132)
    $g.RotateTransform(40)
    $detail = $size -ge 40

    $vane = New-Object System.Drawing.Drawing2D.GraphicsPath
    $vane.AddBezier(0, -104,  -30, -80,  -44, -10,  -8, 62)     # left edge, tip to base
    $vane.AddLine(-8, 62, 8, 62)
    $vane.AddBezier(8, 62,  38, -6,  30, -78,  0, -104)         # right edge, base back to tip
    $vane.CloseFigure()
    $g.FillPath((New-Object System.Drawing.SolidBrush $cream), $vane)

    $bg = New-Object System.Drawing.SolidBrush $pine
    if ($detail) {
        # Two notches where the barbs split, one on each side, at different heights
        $g.FillPolygon($bg, [System.Drawing.PointF[]]@(
            (New-Object System.Drawing.PointF -40, -22), (New-Object System.Drawing.PointF -12, -6), (New-Object System.Drawing.PointF -40, -8)))
        $g.FillPolygon($bg, [System.Drawing.PointF[]]@(
            (New-Object System.Drawing.PointF 36, 8), (New-Object System.Drawing.PointF 10, 26), (New-Object System.Drawing.PointF 34, 22)))
    }

    # Rachis (shaft) inside the vane, then the bare quill below it
    $shaftW = if ($size -le 24) { 12 } elseif ($size -le 48) { 8 } else { 6 }
    $shaft = New-Object System.Drawing.Pen $pine, $shaftW
    $shaft.StartCap = 'Round'; $shaft.EndCap = 'Flat'
    $g.DrawLine($shaft, 0, -80, 0, 62)
    $quill = New-Object System.Drawing.Pen $cream, ([Math]::Max(10, $shaftW + 4))
    $quill.StartCap = 'Flat'; $quill.EndCap = 'Round'
    $g.DrawLine($quill, 0, 60, 0, 100)

    $g.Dispose()
    $bmp
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$pngs = @()
foreach ($sz in $sizes) {
    $b = Draw-Icon $sz
    $ms = New-Object System.IO.MemoryStream
    $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    if ($sz -eq 256) { $b.Save((Join-Path $assets 'icon-256.png'), [System.Drawing.Imaging.ImageFormat]::Png) }
    $b.Dispose()
    $pngs += , $ms.ToArray()
}

# ICO container with PNG-compressed frames
$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $out
$w.Write([UInt16]0); $w.Write([UInt16]1); $w.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]; $data = $pngs[$i]
    $dim = if ($sz -ge 256) { 0 } else { $sz }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([UInt16]1); $w.Write([UInt16]32)
    $w.Write([UInt32]$data.Length); $w.Write([UInt32]$offset)
    $offset += $data.Length
}
foreach ($data in $pngs) { $w.Write($data) }
$w.Flush()
[System.IO.File]::WriteAllBytes((Join-Path $assets 'app.ico'), $out.ToArray())
"Wrote $(Join-Path $assets 'app.ico')"
