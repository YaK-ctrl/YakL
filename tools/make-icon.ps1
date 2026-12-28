# Draws the icon, an anchor whose top is the letter Y: src\app.ico and the picture for the README. Run it only when the picture changes
Add-Type -AssemblyName System.Drawing
function Get-Icon([int]$s) {
  $b = New-Object Drawing.Bitmap $s, $s; $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'; $k = $s / 256.0
  $c = '#23262e', '#0e0f13', '#f4f2ed' | ForEach-Object { [Drawing.ColorTranslator]::FromHtml($_) }
  $p = New-Object Drawing.Drawing2D.GraphicsPath; $r = 112 * $k; $w = $s - $r
  $p.AddArc(0, 0, $r, $r, 180, 90); $p.AddArc($w, 0, $r, $r, 270, 90); $p.AddArc($w, $w, $r, $r, 0, 90); $p.AddArc(0, $w, $r, $r, 90, 90); $p.CloseFigure()
  $bg = New-Object Drawing.Drawing2D.LinearGradientBrush (New-Object Drawing.PointF 0, (-1)), (New-Object Drawing.PointF 0, ($s + 1)), $c[0], $c[1]; $g.FillPath($bg, $p)
  $line = if ($s -le 16) { 27 } elseif ($s -le 24) { 23 } elseif ($s -le 32) { 21 } elseif ($s -le 48) { 18 } else { 16 }   # the smaller the picture, the bolder
  $pen = New-Object Drawing.Pen $c[2], ([float]($line * $k)); $pen.StartCap = 'Round'; $pen.EndCap = 'Round'; $pen.LineJoin = 'Round'
  function At($x, $y) { New-Object Drawing.PointF ([float]($x * $k)), ([float]($y * $k)) }
  $g.DrawLines($pen, [Drawing.PointF[]]((At 86 44), (At 128 100), (At 170 44)))
  $g.DrawLine($pen, (At 128 100), (At 128 210))
  $g.DrawBeziers($pen, [Drawing.PointF[]]((At 50 148), (At 54 188), (At 88 210), (At 128 210), (At 168 210), (At 202 188), (At 206 148)))
  $m = New-Object IO.MemoryStream; $b.Save($m, [Drawing.Imaging.ImageFormat]::Png); $g.Dispose(); $b.Dispose(); , $m.ToArray()
}
$root = Split-Path $PSScriptRoot
$sizes = 16, 20, 24, 32, 40, 48, 64, 256; $pngs = @(); foreach ($s in $sizes) { $pngs += , (Get-Icon $s) }
$o = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $o; $w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$sizes.Count); $at = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) { $d = [byte]($sizes[$i] % 256); $w.Write($d); $w.Write($d); $w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]32); $w.Write([int]$pngs[$i].Length); $w.Write([int]$at); $at += $pngs[$i].Length }
foreach ($x in $pngs) { $w.Write([byte[]]$x) }
[IO.File]::WriteAllBytes("$root\src\app.ico", $o.ToArray())
[IO.File]::WriteAllBytes("$root\docs\images\icon.png", (Get-Icon 256))
