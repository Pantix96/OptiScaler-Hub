# Baut OptiScaler-Hub.exe mit dem in Windows enthaltenen C#-Compiler.
param([ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version = '0.0.0')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Set-Location $PSScriptRoot

# Icon: grobes Raster, das nach rechts unten feiner wird
$size = 256
$bmp = New-Object Drawing.Bitmap $size, $size
$g = [Drawing.Graphics]::FromImage($bmp)
$g.Clear([Drawing.Color]::FromArgb(0x0D, 0x12, 0x18))
$amber = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(0x76, 0xB9, 0x00))
$dim = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(0x2F, 0x4A, 0x10))
$g.FillRectangle($dim, 28, 28, 72, 72)
$g.FillRectangle($amber, 28, 108, 72, 72)
$g.FillRectangle($amber, 108, 68, 36, 36)
$g.FillRectangle($dim, 108, 112, 36, 36)
$g.FillRectangle($amber, 108, 156, 36, 36)
foreach ($p in @(@(152, 28), @(152, 92), @(176, 60), @(200, 124), @(176, 148), @(152, 188), @(208, 188))) {
    $g.FillRectangle($amber, $p[0], $p[1], 20, 20)
}
$g.Dispose()
function Png($b) { $m = New-Object IO.MemoryStream; $b.Save($m, [Drawing.Imaging.ImageFormat]::Png); , $m.ToArray() }
$pngs = @(, (Png $bmp))

# Kleine Größen: vereinfachtes Motiv aus drei Blöcken auf einem 16er-Raster, damit es nicht verschwimmt
foreach ($s in 16, 32, 48) {
    $k = $s / 16
    $b = New-Object Drawing.Bitmap $s, $s
    $g = [Drawing.Graphics]::FromImage($b)
    $g.Clear([Drawing.Color]::FromArgb(0x0D, 0x12, 0x18))
    $g.FillRectangle($dim, 2 * $k, 2 * $k, 5 * $k, 5 * $k)
    $g.FillRectangle($amber, 2 * $k, 9 * $k, 5 * $k, 5 * $k)
    $g.FillRectangle($amber, 9 * $k, 6 * $k, 5 * $k, 5 * $k)
    $g.Dispose()
    $pngs += , (Png $b)
}

# ICO mit einem PNG je Größe; Größe 0 im Verzeichnis steht für 256
$w = New-Object IO.BinaryWriter ([IO.File]::Create("$PSScriptRoot\icon.ico"))
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$pngs.Count)
$offset = 6 + 16 * $pngs.Count
$sizes = 0, 16, 32, 48
for ($i = 0; $i -lt $pngs.Count; $i++) {
    $w.Write([byte]$sizes[$i]); $w.Write([byte]$sizes[$i]); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$pngs[$i].Length); $w.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($p in $pngs) { $w.Write($p) }
$w.Close()

# Version aus dem Tag (X.Y.Z); lokal ohne Angabe 0.0.0. Die erzeugte Datei ist in .gitignore
@("[assembly: System.Reflection.AssemblyVersion(`"$Version.0`")]", "[assembly: System.Reflection.AssemblyFileVersion(`"$Version.0`")]") | Set-Content "$PSScriptRoot\Version.g.cs" -Encoding ASCII

$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$meta = "$env:WINDIR\System32\WinMetadata"
$refs = @(
    "$net\WPF\PresentationFramework.dll", "$net\WPF\PresentationCore.dll", "$net\WPF\WindowsBase.dll",
    "$net\System.Xaml.dll", "$net\System.Web.Extensions.dll", "$net\System.IO.Compression.dll", "$net\System.IO.Compression.FileSystem.dll", "$net\Microsoft.CSharp.dll", "$net\System.Core.dll",
    "$net\System.Runtime.dll", "$net\System.Runtime.InteropServices.WindowsRuntime.dll", "$net\System.Runtime.WindowsRuntime.dll",
    "$meta\Windows.Foundation.winmd", "$meta\Windows.Data.winmd", "$meta\Windows.UI.winmd"
) | ForEach-Object { "/r:`"$_`"" }

& "$net\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /win32icon:icon.ico `
    /resource:Main.xaml,Main.xaml /resource:icon.ico,icon.ico /resource:hintergrund.png,hintergrund.png $refs /out:..\OptiScaler-Hub.exe *.cs
if ($LASTEXITCODE) { throw "Compiler-Code $LASTEXITCODE" }

# Selbsttest mit eigenem Home-Ordner, damit nichts an der installierten App hängt; ein bloßes & wartet bei einer Fenster-exe nicht
$home0 = $env:OSHUB_HOME
$env:OSHUB_HOME = Join-Path $env:TEMP ('oshub-build-' + [guid]::NewGuid().ToString('N'))
try { $p = Start-Process ..\OptiScaler-Hub.exe -ArgumentList '--selftest' -Wait -PassThru -NoNewWindow }
finally { if (Test-Path $env:OSHUB_HOME) { Remove-Item $env:OSHUB_HOME -Recurse -Force }; $env:OSHUB_HOME = $home0 }
if ($p.ExitCode) { throw "Selbsttest fehlgeschlagen (Code $($p.ExitCode))" }
Write-Host 'Gebaut: OptiScaler-Hub.exe'

