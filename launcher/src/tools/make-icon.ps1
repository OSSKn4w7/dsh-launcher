Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'

function New-RoundRectPath([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
  $p = New-Object System.Drawing.Drawing2D.GraphicsPath
  $d = $r * 2
  $p.AddArc($x, $y, $d, $d, 180, 90)
  $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
  $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
  $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
  $p.CloseFigure()
  return $p
}

$size = 256
$bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
$g.Clear([System.Drawing.Color]::Transparent)

$path = New-RoundRectPath 0 0 255 255 58
$rect = New-Object System.Drawing.Rectangle(0, 0, $size, $size)
$brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, [System.Drawing.Color]::FromArgb(255, 74, 147, 255), [System.Drawing.Color]::FromArgb(255, 27, 73, 196), 45.0)
$g.FillPath($brush, $path)
$brush.Dispose()

# subtle inner highlight border
$hlPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(46, 255, 255, 255), 4)
$hlPath = New-RoundRectPath 11 11 233 233 49
$g.DrawPath($hlPen, $hlPath)
$hlPen.Dispose(); $hlPath.Dispose()

# terminal prompt >_
$font = New-Object System.Drawing.Font('Consolas', 98, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
$sf = New-Object System.Drawing.StringFormat
$sf.Alignment = [System.Drawing.StringAlignment]::Center
$sf.LineAlignment = [System.Drawing.StringAlignment]::Center
$text = '>_'
$layout = New-Object System.Drawing.RectangleF(0, -14, $size, $size)
$shadowBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(80, 10, 30, 90))
$shadowLayout = New-Object System.Drawing.RectangleF(3, -9, $size, $size)
$g.DrawString($text, $font, $shadowBrush, $shadowLayout, $sf)
$whiteBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
$g.DrawString($text, $font, $whiteBrush, $layout, $sf)
$whiteBrush.Dispose(); $shadowBrush.Dispose(); $font.Dispose(); $sf.Dispose(); $path.Dispose(); $g.Dispose()

$outDir = Join-Path $PSScriptRoot '..\DSHLauncher\Assets' | Resolve-Path | Select-Object -ExpandProperty Path
New-Item -ItemType Directory -Force $outDir | Out-Null
$bmp.Save((Join-Path $outDir 'app-preview.png'), [System.Drawing.Imaging.ImageFormat]::Png)

$sizes = @(256, 128, 64, 48, 32, 16)
$pngs = @()
foreach ($s in $sizes) {
  $b = New-Object System.Drawing.Bitmap($s, $s, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $gg = [System.Drawing.Graphics]::FromImage($b)
  $gg.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
  $gg.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
  $gg.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
  $gg.Clear([System.Drawing.Color]::Transparent)
  $gg.DrawImage($bmp, 0, 0, $s, $s)
  $gg.Dispose()
  $ms = New-Object System.IO.MemoryStream
  $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
  $pngs += ,$ms.ToArray()
  $ms.Dispose(); $b.Dispose()
}
$bmp.Dispose()

$icoPath = Join-Path $outDir 'app.ico'
$fs = [System.IO.File]::Create($icoPath)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
  $s = $sizes[$i]
  $wByte = if ($s -eq 256) { 0 } else { $s }
  $hByte = if ($s -eq 256) { 0 } else { $s }
  $bw.Write([byte]$wByte); $bw.Write([byte]$hByte); $bw.Write([byte]0); $bw.Write([byte]0)
  $bw.Write([uint16]1); $bw.Write([uint16]32)
  $bw.Write([uint32]$pngs[$i].Length); $bw.Write([uint32]$offset)
  $offset += $pngs[$i].Length
}
foreach ($p in $pngs) { $bw.Write($p) }
$bw.Flush(); $bw.Dispose(); $fs.Dispose()
"ICO written: $icoPath ($(Get-Item $icoPath).Length bytes)"
