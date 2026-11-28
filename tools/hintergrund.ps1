# Zeichnet das Hintergrundbild der App: grüne und rote Lichtbahnen auf Schwarz, ohne Text und ohne fremdes Bildmaterial.
# Alles entsteht aus den Formeln hier; fester Startwert, also immer dasselbe Bild.
# Aufruf: powershell -NoProfile -STA -ExecutionPolicy Bypass -File tools\hintergrund.ps1 [Zieldatei.png]
param([string]$Out = (Join-Path (Split-Path $PSScriptRoot) 'app\hintergrund.png'))
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase
$W = 1920; $H = 1080
$rnd = New-Object Random 7

function Brush($r, $g, $b, $a) { $x = New-Object Windows.Media.SolidColorBrush ([Windows.Media.Color]::FromArgb($a, $r, $g, $b)); $x.Freeze(); $x }

# Eine Schar von Bahnen: Bezierkurven, deren Start, Ende und Stützpunkte von Bahn zu Bahn nur wenig wandern
function Bahnen($canvas, $n, $rgb, $p0, $p1, $p2, $p3, $spread, $alphaMax, $dick) {
  for ($i = 0; $i -lt $n; $i++) {
    $t = $i / [double]($n - 1) - 0.5
    $j = { param($s) ($rnd.NextDouble() - 0.5) * $s }
    $a = New-Object Windows.Point ($p0[0] + $t * $spread[0] + (& $j 30)), ($p0[1] + $t * $spread[1] + (& $j 30))
    $b = New-Object Windows.Point ($p1[0] + $t * $spread[2] + (& $j 60)), ($p1[1] + $t * $spread[3] + (& $j 60))
    $c = New-Object Windows.Point ($p2[0] + $t * $spread[4] + (& $j 60)), ($p2[1] + $t * $spread[5] + (& $j 60))
    $d = New-Object Windows.Point ($p3[0] + $t * $spread[6] + (& $j 30)), ($p3[1] + $t * $spread[7] + (& $j 30))
    $fig = New-Object Windows.Media.PathFigure; $fig.StartPoint = $a
    [void]$fig.Segments.Add((New-Object Windows.Media.BezierSegment $b, $c, $d, $true))
    $geo = New-Object Windows.Media.PathGeometry; [void]$geo.Figures.Add($fig)
    $path = New-Object Windows.Shapes.Path; $path.Data = $geo
    # Bahn läuft an beiden Enden aus
    $gb = New-Object Windows.Media.LinearGradientBrush; $gb.MappingMode = 'Absolute'; $gb.StartPoint = $a; $gb.EndPoint = $d
    $al = [byte]($alphaMax * (0.25 + 0.75 * $rnd.NextDouble()) * (1 - [Math]::Abs($t) * 1.2))
    $col = [Windows.Media.Color]::FromArgb($al, $rgb[0], $rgb[1], $rgb[2]); $clear = [Windows.Media.Color]::FromArgb(0, $rgb[0], $rgb[1], $rgb[2])
    [void]$gb.GradientStops.Add((New-Object Windows.Media.GradientStop $clear, 0)); [void]$gb.GradientStops.Add((New-Object Windows.Media.GradientStop $col, (0.3 + 0.3 * $rnd.NextDouble())))
    [void]$gb.GradientStops.Add((New-Object Windows.Media.GradientStop $clear, 1))
    $path.Stroke = $gb; $path.StrokeThickness = $dick * (0.5 + $rnd.NextDouble())
    [void]$canvas.Children.Add($path)
  }
}
function Lage($blur) { $c = New-Object Windows.Controls.Canvas; $c.Width = $W; $c.Height = $H; if ($blur -gt 0) { $e = New-Object Windows.Media.Effects.BlurEffect; $e.Radius = $blur; $c.Effect = $e }; $c }
function Schein($canvas, $rgb, $cx, $cy, $rx, $ry, $alpha) {
  $e = New-Object Windows.Shapes.Ellipse; $e.Width = 2 * $rx; $e.Height = 2 * $ry
  $g = New-Object Windows.Media.RadialGradientBrush
  [void]$g.GradientStops.Add((New-Object Windows.Media.GradientStop ([Windows.Media.Color]::FromArgb($alpha, $rgb[0], $rgb[1], $rgb[2])), 0))
  [void]$g.GradientStops.Add((New-Object Windows.Media.GradientStop ([Windows.Media.Color]::FromArgb(0, $rgb[0], $rgb[1], $rgb[2])), 1))
  $e.Fill = $g; [Windows.Controls.Canvas]::SetLeft($e, $cx - $rx); [Windows.Controls.Canvas]::SetTop($e, $cy - $ry); [void]$canvas.Children.Add($e)
}

$gruen = 118, 185, 0; $rot = 237, 28, 36
$root = New-Object Windows.Controls.Grid; $root.Width = $W; $root.Height = $H; $root.Background = (Brush 5 6 7 255)

# weicher Schein in den Ecken
$s = Lage 0
Schein $s $gruen 60 40 900 620 70
Schein $s $rot ($W - 40) ($H - 20) 900 640 66
[void]$root.Children.Add($s)

# breite, weiche Bahnen (Glühen), darüber dünne, scharfe
foreach ($pass in @(@(34, 26, 120, 20), @(7, 4, 150, 40), @(0, 1.5, 230, 90))) {
  $l = Lage $pass[0]
  # Grün: fächert links unten breit auf und läuft oben rechts zusammen
  Bahnen $l $pass[3] $gruen @(-200, 700) @(420, 760) @(760, 160) @(1300, -140) @(0, 760, 200, 560, 420, 260, 260, 0) $pass[2] $pass[1]
  # Rot: fächert rechts oben breit auf und läuft unten links zusammen
  Bahnen $l $pass[3] $rot @(2120, 380) @(1500, 320) @(1160, 920) @(620, 1220) @(0, 760, 200, 560, 420, 260, 260, 0) $pass[2] $pass[1]
  [void]$root.Children.Add($l)
}

# Mitte abdunkeln: dort liegen die Karten
$v = New-Object Windows.Shapes.Rectangle; $v.Width = $W; $v.Height = $H
$vg = New-Object Windows.Media.RadialGradientBrush; $vg.RadiusX = 0.62; $vg.RadiusY = 0.62
[void]$vg.GradientStops.Add((New-Object Windows.Media.GradientStop ([Windows.Media.Color]::FromArgb(150, 5, 6, 7)), 0))
[void]$vg.GradientStops.Add((New-Object Windows.Media.GradientStop ([Windows.Media.Color]::FromArgb(70, 5, 6, 7)), 0.6))
[void]$vg.GradientStops.Add((New-Object Windows.Media.GradientStop ([Windows.Media.Color]::FromArgb(0, 5, 6, 7)), 1))
$v.Fill = $vg; [void]$root.Children.Add($v)

$size = New-Object Windows.Size $W, $H
$root.Measure($size); $root.Arrange((New-Object Windows.Rect $size)); $root.UpdateLayout()
$bmp = New-Object Windows.Media.Imaging.RenderTargetBitmap $W, $H, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
$bmp.Render($root)
$enc = New-Object Windows.Media.Imaging.PngBitmapEncoder; [void]$enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
$fs = [IO.File]::Create($Out); $enc.Save($fs); $fs.Close()
"geschrieben: $Out ($([int]((Get-Item $Out).Length / 1024)) KB)"
