# Draws assets/notch.ico (and notch-icon.png): a dark tile with a notch and three status dots.
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$assets = Join-Path $root 'assets'
New-Item -ItemType Directory -Force -Path $assets | Out-Null

function RoundRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
  $p = New-Object System.Drawing.Drawing2D.GraphicsPath
  $d = $r * 2
  $p.AddArc($x, $y, $d, $d, 180, 90)
  $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
  $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
  $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
  $p.CloseFigure()
  return $p
}

$S = 1024
$bmp = New-Object System.Drawing.Bitmap($S, $S, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
$g.Clear([System.Drawing.Color]::Transparent)

# tile
$tile = RoundRect 28 28 968 968 224
$rect = New-Object System.Drawing.RectangleF(28, 28, 968, 968)
$lg = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, [System.Drawing.Color]::FromArgb(255, 32, 32, 44), [System.Drawing.Color]::FromArgb(255, 6, 6, 9), 90.0)
$g.FillPath($lg, $tile)
$lg.Dispose()

# everything below stays inside the tile
$clip = $g.Clip
$g.SetClip($tile, [System.Drawing.Drawing2D.CombineMode]::Intersect)

# soft violet/teal glow above the notch
for ($i = 16; $i -ge 1; $i--) {
  $a = [int](1 + (16 - $i) * 0.45)
  $brush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb($a, 150, 120, 255))
  $g.FillEllipse($brush, 250 - $i * 4, 150 - $i * 3, 524 + $i * 8, 210 + $i * 6)
  $brush.Dispose()
}

# inner top highlight
$shine = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
  (New-Object System.Drawing.RectangleF(160, 30, 704, 26)),
  [System.Drawing.Color]::FromArgb(80, 255, 255, 255),
  [System.Drawing.Color]::FromArgb(0, 255, 255, 255), 90.0)
$g.FillRectangle($shine, 210, 34, 604, 8)
$shine.Dispose()

# notch pill hanging from the top edge
$px1 = 240; $px2 = 784; $py = 28; $ph = 170; $pr = 80
$pill = New-Object System.Drawing.Drawing2D.GraphicsPath
$pill.AddLine($px1, $py, $px2, $py)
$pill.AddLine($px2, $py, $px2, $py + $ph - $pr)
$pill.AddArc($px2 - $pr * 2, $py + $ph - $pr * 2, $pr * 2, $pr * 2, 0, 90)
$pill.AddLine($px1 + $pr, $py + $ph, $px1 + $pr, $py + $ph)
$pill.AddArc($px1, $py + $ph - $pr * 2, $pr * 2, $pr * 2, 90, 90)
$pill.AddLine($px1, $py + $ph - $pr, $px1, $py)
$pill.CloseFigure()
$g.FillPath((New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 7, 7, 11))), $pill)

# gradient rim around the sides and bottom (not along the top edge)
$rim = New-Object System.Drawing.Drawing2D.GraphicsPath
$rim.AddLine($px1, $py, $px1, $py + $ph - $pr)
$rim.AddArc($px1, $py + $ph - $pr * 2, $pr * 2, $pr * 2, 180, -90)
$rim.AddLine($px1 + $pr, $py + $ph, $px2 - $pr, $py + $ph)
$rim.AddArc($px2 - $pr * 2, $py + $ph - $pr * 2, $pr * 2, $pr * 2, 90, -90)
$rim.AddLine($px2, $py + $ph - $pr, $px2, $py)
$ringRect = New-Object System.Drawing.RectangleF($px1, ($py + 40), ($px2 - $px1), $ph)
$ring = New-Object System.Drawing.Drawing2D.LinearGradientBrush($ringRect, [System.Drawing.Color]::FromArgb(255, 152, 122, 255), [System.Drawing.Color]::FromArgb(255, 72, 220, 190), 0.0)
$pen = New-Object System.Drawing.Pen($ring, 8)
$pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
$pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
$g.DrawPath($pen, $rim)
$pen.Dispose(); $ring.Dispose()

# three status dots with a soft halo
$dots = @(
  @{ x = 416; c = [System.Drawing.Color]::FromArgb(255, 88, 196, 255) },
  @{ x = 512; c = [System.Drawing.Color]::FromArgb(255, 255, 184, 77) },
  @{ x = 608; c = [System.Drawing.Color]::FromArgb(255, 69, 212, 131) }
)
$cy = 585; $r = 27
foreach ($d in $dots) {
  for ($h = 3; $h -ge 1; $h--) {
    $halo = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(7, $d.c.R, $d.c.G, $d.c.B))
    $g.FillEllipse($halo, $d.x - $r - $h * 7, $cy - $r - $h * 7, ($r + $h * 7) * 2, ($r + $h * 7) * 2)
    $halo.Dispose()
  }
  $g.FillEllipse((New-Object System.Drawing.SolidBrush($d.c)), $d.x - $r, $cy - $r, $r * 2, $r * 2)
}

# a quiet line under the dots (the "panel")
$linePen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(36, 255, 255, 255), 9)
$g.DrawLine($linePen, 396, 715, 628, 715)
$linePen.Dispose()

$g.Clip = $clip

# thin border
$border = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(26, 255, 255, 255), 4)
$g.DrawPath($border, $tile)
$border.Dispose()

$g.Dispose()
$png = Join-Path $assets 'notch-icon.png'
$bmp.Save($png, [System.Drawing.Imaging.ImageFormat]::Png)

# pack a multi-size .ico (PNG-compressed entries)
$sizes = 16, 24, 32, 48, 64, 128, 256
$blobs = @()
foreach ($s in $sizes) {
  $small = New-Object System.Drawing.Bitmap($s, $s, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $sg = [System.Drawing.Graphics]::FromImage($small)
  $sg.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
  $sg.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
  $sg.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
  $sg.DrawImage($bmp, 0, 0, $s, $s)
  $sg.Dispose()
  $ms = New-Object System.IO.MemoryStream
  $small.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
  $blobs += ,$ms.ToArray()
  $small.Dispose(); $ms.Dispose()
}
$bmp.Dispose()

$ico = Join-Path $assets 'notch.ico'
$fs = [System.IO.File]::Create($ico)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
  $s = $sizes[$i]
  $dim = if ($s -ge 256) { 0 } else { $s }
  $bw.Write([Byte]$dim); $bw.Write([Byte]$dim)
  $bw.Write([Byte]0); $bw.Write([Byte]0)
  $bw.Write([UInt16]1); $bw.Write([UInt16]32)
  $bw.Write([UInt32]$blobs[$i].Length)
  $bw.Write([UInt32]$offset)
  $offset += $blobs[$i].Length
}
foreach ($b in $blobs) { $bw.Write($b) }
$bw.Close(); $fs.Close()
Write-Output "icon: $ico"
