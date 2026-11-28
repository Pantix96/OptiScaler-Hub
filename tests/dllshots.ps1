# DLL-Update über die Oberfläche: eigener Datenordner und zwei Temp-Spiele mit alten, signierten DLLs (Streamline, im ersten auch FSR).
# Öffnet per UI-Automation (ohne Maus) „DLSS-Dateien aktualisieren“ und „nur Streamline“ im Kurzmenü, „Auswahl aktualisieren“, die Sicherungen und den Reiter DLSS-Dateien der Spielseite (auch „Zurückholen“),
# speichert die Dialoge als PNG und prüft, dass Dateien ersetzt, gesichert und zurückgeholt sind. Echte Spielordner kommen nicht vor.
# Aufruf: powershell -NoProfile -ExecutionPolicy Bypass -File tests\dllshots.ps1
$ErrorActionPreference = 'Stop'
$exe = Join-Path (Split-Path $PSScriptRoot) 'OptiScaler-Hub.exe'
$out = Join-Path $PSScriptRoot 'out'; New-Item -ItemType Directory $out -Force | Out-Null
$home2 = "$env:TEMP\dldlg-home"
$top = "$env:TEMP\dldlg-spiel"
# zwei Ebenen tiefer: die Anti-Cheat-Suche steigt zwei Ordner hoch und fände sonst AppData\Local\BattlEye
$game = "$top\a\b\Testspiel"
$game2 = "$top\a\b\Zweitspiel"
$pin = 'https://raw.githubusercontent.com/Recol/DLSS-Updater-DLLs/1688f59b09815f37e430a674dc37cfb74b72f176/dlls'
$old = "$pin/sl.common.dll"
$fsr = 'amd_fidelityfx_loader_dx12.dll'   # zweite Technik, 26 KB

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class W {
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  public struct RECT { public int L, T, R, B; }
}
"@
[W]::SetProcessDPIAware() | Out-Null
$A = [System.Windows.Automation.AutomationElement]; $T = [System.Windows.Automation.TreeScope]
$CT = [System.Windows.Automation.ControlType]
function Cond($prop, $v) { New-Object System.Windows.Automation.PropertyCondition($prop, $v) }
function ByName($root, $name, $type) {
  $c = Cond $A::NameProperty $name
  if ($type) { $c = New-Object System.Windows.Automation.AndCondition($c, (Cond $A::ControlTypeProperty $type)) }
  for ($i = 0; $i -lt 50; $i++) { $e = $root.FindFirst($T::Descendants, $c); if ($e) { return $e }; Start-Sleep -Milliseconds 200 }
  throw "nicht gefunden: $name"
}
function ByPrefix($root, $prefix) {
  $c = Cond $A::ControlTypeProperty $CT::Button
  for ($i = 0; $i -lt 50; $i++) {
    foreach ($e in $root.FindAll($T::Descendants, $c)) { if ($e.Current.Name.StartsWith($prefix)) { return $e } }
    Start-Sleep -Milliseconds 200
  }
  throw "nicht gefunden: $prefix…"
}
function ById($root, $id) { $e = $root.FindFirst($T::Descendants, (Cond $A::AutomationIdProperty $id)); if (-not $e) { throw "nicht gefunden: #$id" }; $e }
function Win($procId, $name) {
  $c = New-Object System.Windows.Automation.AndCondition((Cond $A::ProcessIdProperty $procId), (Cond $A::NameProperty $name), (Cond $A::ControlTypeProperty $CT::Window))
  for ($i = 0; $i -lt 120; $i++) {
    $w = $A::RootElement.FindFirst($T::Descendants, $c)
    # Antwortet die App beim ersten Zugriff noch nicht, liefert UI Automation ein leeres Win32-Ersatzobjekt, und das bleibt leer:
    # immer frisch über den Fenstergriff holen und warten, bis es das WPF-Fenster ist
    if ($w) { $f = $A::FromHandle([IntPtr]$w.Current.NativeWindowHandle); if ($f.Current.FrameworkId -eq 'WPF') { return $f } }
    Start-Sleep -Milliseconds 250
  }
  throw "Fenster fehlt: $name"
}
function Shot($w, $file) {
  Start-Sleep -Milliseconds 500
  $h = [IntPtr]$w.Current.NativeWindowHandle; $r = New-Object W+RECT; [W]::GetWindowRect($h, [ref]$r) | Out-Null
  $bmp = New-Object System.Drawing.Bitmap ($r.R - $r.L), ($r.B - $r.T); $g = [System.Drawing.Graphics]::FromImage($bmp)
  $dc = $g.GetHdc(); [W]::PrintWindow($h, $dc, 2) | Out-Null; $g.ReleaseHdc($dc); $bmp.Save((Join-Path $out $file)); $g.Dispose(); $bmp.Dispose(); "shot: $file"
}
function Invoke($e) { $e.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }
function Check($ok, $text) { if (-not $ok) { throw "FEHLER: $text" }; "ok: $text" }

if (Test-Path $home2) { Remove-Item -LiteralPath $home2 -Recurse -Force }
if (Test-Path $top) { Remove-Item -LiteralPath $top -Recurse -Force }
New-Item -ItemType Directory $home2, "$game\bin", "$game2\bin" -Force | Out-Null
New-Item -ItemType File "$game\game.exe", "$game2\game.exe" -Force | Out-Null
[Net.ServicePointManager]::SecurityProtocol = 'Tls12'
(New-Object Net.WebClient).DownloadFile($old, "$game\bin\sl.common.dll")
(New-Object Net.WebClient).DownloadFile("$pin/$fsr", "$game\bin\$fsr")
Copy-Item "$game\bin\sl.common.dll" "$game2\bin\sl.common.dll"
# Sicherung von DLSS Swapper: wird ignoriert, die DLL daneben trotzdem aktualisiert, die Datei bleibt Byte für Byte gleich
$swapper = "$game\bin\sl.common.dll.dlsss"
[IO.File]::WriteAllBytes($swapper, [byte[]](1..200 | ForEach-Object { $_ % 256 }))
$swapperHash = (Get-FileHash -LiteralPath $swapper).Hash
function Ver($f) { [Diagnostics.FileVersionInfo]::GetVersionInfo($f).FileVersion }
$before = Ver "$game\bin\sl.common.dll"
$fsrBefore = Ver "$game\bin\$fsr"
$state = [ordered]@{ games = @($game, $game2); notified = ''; covers = @{}; names = @{}; removed = @() }
[IO.File]::WriteAllText("$home2\state.json", ($state | ConvertTo-Json -Depth 4), (New-Object Text.UTF8Encoding $false))
$env:OSHUB_HOME = $home2

$p = Start-Process $exe -PassThru
try {
  $main = Win $p.Id 'OptiScaler Hub'
  Start-Sleep -Seconds 10
  # Technik-Marken aus dem DLL-Scan: Streamline zählt als DLSS, dazu FSR im ersten Spiel
  Check ((ByName $main 'DLSS' $CT::Text) -ne $null -and (ByName $main 'FSR' $CT::Text) -ne $null) 'Karten zeigen die Marken DLSS und FSR'
  Shot $main '43-marken.png'
  Invoke (ByPrefix $main 'Weitere Aktionen: Testspiel'); Start-Sleep -Milliseconds 700
  Invoke (ByName $A::RootElement 'DLSS-Dateien aktualisieren')
  $dlg = Win $p.Id 'Aktualisieren?'
  Shot $dlg '12-vorschau.png'
  Check ([Diagnostics.FileVersionInfo]::GetVersionInfo("$game\bin\sl.common.dll").FileVersion -eq $before) 'vor der Bestätigung nichts ersetzt'
  Invoke (ByName $dlg 'Aktualisieren' $CT::Button)
  $dlg = Win $p.Id 'DLSS-Dateien'
  Shot $dlg '13-zusammenfassung.png'
  Invoke (ByName $dlg 'OK' $CT::Button); Start-Sleep 1
  $after = [Diagnostics.FileVersionInfo]::GetVersionInfo("$game\bin\sl.common.dll").FileVersion
  Check ($after -ne $before) "Datei ersetzt: $before -> $after"
  Check (Test-Path "$game\bin\sl.common.dlsss") 'Sicherung sl.common.dlsss vorhanden'
  Check ((Get-FileHash -LiteralPath $swapper).Hash -eq $swapperHash) 'sl.common.dll.dlsss von DLSS Swapper unverändert'

  # Abbrechen in der Vorschau ändert nichts: Original zurückholen (Spielseite, Reiter DLSS-Dateien), Vorschau öffnen, abbrechen
  Invoke (ByName $main 'Spielseite: Testspiel' $CT::Button); Start-Sleep 1
  $page = ById $main 'GamePage'
  Invoke (ByName $page 'Spielreiter: DLSS-Dateien' $CT::Button); Start-Sleep 1
  Invoke (ByName $page 'Zurückholen' $CT::Button)
  $dlg = Win $p.Id 'DLSS-Dateien'
  Shot $dlg '14-zurueckgeholt.png'
  Invoke (ByName $dlg 'OK' $CT::Button); Start-Sleep 1
  Invoke (ById $main 'GameBack'); Start-Sleep 1
  Check ([Diagnostics.FileVersionInfo]::GetVersionInfo("$game\bin\sl.common.dll").FileVersion -eq $before) 'Original zurück'
  Invoke (ByPrefix $main 'Weitere Aktionen: Testspiel'); Start-Sleep -Milliseconds 700
  Invoke (ByName $A::RootElement 'DLSS-Dateien aktualisieren')
  $dlg = Win $p.Id 'Aktualisieren?'
  Invoke (ByName $dlg 'Abbrechen' $CT::Button); Start-Sleep 2
  Check ([Diagnostics.FileVersionInfo]::GetVersionInfo("$game\bin\sl.common.dll").FileVersion -eq $before) 'Abbrechen ersetzt nichts'
  Check (-not (Test-Path "$game\bin\sl.common.dlsss")) 'Abbrechen legt keine Sicherung an'
  Check ((Ver "$game\bin\$fsr") -eq $fsrBefore) 'FSR-Datei wieder im Original'

  # nur eine Technik: Streamline wird ersetzt, die FSR-Datei bleibt
  Invoke (ByPrefix $main 'Weitere Aktionen: Testspiel'); Start-Sleep -Milliseconds 700
  $item = ByName $A::RootElement 'nur Streamline (1)'
  Check ((ByName $A::RootElement 'nur FSR (1)') -ne $null) 'Menü bietet je Technik einen Eintrag'
  $menu = [System.Windows.Automation.TreeWalker]::RawViewWalker.GetParent($item)
  while ($menu -and $menu.Current.NativeWindowHandle -eq 0) { $menu = [System.Windows.Automation.TreeWalker]::RawViewWalker.GetParent($menu) }
  if ($menu) { Shot $menu '15-menue-technik.png' }
  Invoke $item
  $dlg = Win $p.Id 'Aktualisieren?'
  Invoke (ByName $dlg 'Aktualisieren' $CT::Button)
  $dlg = Win $p.Id 'DLSS-Dateien'
  Shot $dlg '16-nur-technik.png'
  Invoke (ByName $dlg 'OK' $CT::Button); Start-Sleep 1
  Check ((Ver "$game\bin\sl.common.dll") -ne $before -and (Ver "$game\bin\$fsr") -eq $fsrBefore) 'nur Streamline ersetzt, FSR unverändert'

  # Auswahl: beide Spiele wählen und gemeinsam aktualisieren
  Invoke (ByName $main 'Auswählen: Testspiel' $CT::Button)
  Invoke (ByName $main 'Auswählen: Zweitspiel' $CT::Button); Start-Sleep 1
  Check ((ByName $main '2 gewählt') -ne $null) 'Leiste zeigt 2 gewählt'
  Shot $main '17-auswahl.png'
  Invoke (ByName $main 'Auswahl aktualisieren (2)' $CT::Button)
  $dlg = Win $p.Id 'Aktualisieren?'
  Invoke (ByName $dlg 'Aktualisieren' $CT::Button)
  $dlg = Win $p.Id 'DLSS-Dateien'
  Shot $dlg '18-auswahl-fertig.png'
  $text = ($dlg.FindAll($T::Descendants, (Cond $A::ControlTypeProperty $CT::Text)) | ForEach-Object { $_.Current.Name }) -join "`n"
  Check ($text -match 'Testspiel' -and $text -match 'Zweitspiel' -and $text -match '2 Dateien aktualisiert') 'Zusammenfassung nennt beide Spiele'
  Invoke (ByName $dlg 'OK' $CT::Button); Start-Sleep 1
  Check ((Ver "$game2\bin\sl.common.dll") -ne $before -and (Ver "$game\bin\$fsr") -ne $fsrBefore) 'Zweitspiel und FSR-Datei ersetzt'
  Check ((ByName $main 'Alle aktualisieren' $CT::Button) -ne $null) 'Auswahl danach beendet'

  # Sicherungen: eine einzelne Datei zurückholen
  Invoke (ById $main 'NavSettings'); Start-Sleep 1
  Invoke (ByName $main 'Sicherungen anzeigen' $CT::Button)
  $dlg = Win $p.Id 'Sicherungen'
  Shot $dlg '19-sicherungen.png'
  Invoke (ByName $dlg 'Zurückholen: sl.common.dll (Zweitspiel)' $CT::Button); Start-Sleep 1
  Shot $dlg '20-sicherung-zurueck.png'
  Check ((Ver "$game2\bin\sl.common.dll") -eq $before -and -not (Test-Path "$game2\bin\sl.common.dlsss")) 'Zweitspiel: Original zurück, Sicherung verbraucht'
  Check ((Test-Path "$game\bin\sl.common.dlsss") -and (Test-Path "$game\bin\amd_fidelityfx_loader_dx12.dlsss")) 'Sicherungen des ersten Spiels bleiben'
  $text = ($dlg.FindAll($T::Descendants, (Cond $A::ControlTypeProperty $CT::Text)) | ForEach-Object { $_.Current.Name }) -join "`n"
  Check ($text -notmatch 'Swapper' -and @($dlg.FindAll($T::Descendants, (Cond $A::NameProperty 'Zurückholen: sl.common.dll (Testspiel)'))).Count -eq 1) 'Sicherungen zeigen nur eigene, nichts von DLSS Swapper'
  Check ((Get-FileHash -LiteralPath $swapper).Hash -eq $swapperHash) 'sl.common.dll.dlsss nach Updates und Zurückholen unverändert'
  Invoke (ByName $dlg 'Schließen' $CT::Button); Start-Sleep 1

  # Spielseite, Reiter DLSS-Dateien: alte sl.common.dll des Zweitspiels mit „alt → neu“, über den Knopf der Technik aktualisieren, danach „aktuell“
  Invoke (ById $main 'BackButton'); Start-Sleep 1
  Invoke (ByName $main 'Spielseite: Zweitspiel' $CT::Button); Start-Sleep 1
  $page = ById $main 'GamePage'
  Invoke (ByName $page 'Spielreiter: DLSS-Dateien' $CT::Button)
  $tech = ByName $page 'Aktualisieren: Streamline' $CT::Button
  function Texts { ($page.FindAll($T::Descendants, (Cond $A::ControlTypeProperty $CT::Text)) | ForEach-Object { $_.Current.Name }) }
  $texts = Texts
  Check (($texts -contains 'sl.common.dll') -and @($texts | Where-Object { $_ -match '^\S+  →  \S+$' }).Count -eq 1) 'Reiter zeigt sl.common.dll mit alt → neu'
  Check ((ByName $page 'Alle aktualisieren (1)' $CT::Button) -ne $null) 'Alle aktualisieren nennt 1 Datei'
  Shot $main '35-seite-dateien.png'
  Invoke $tech
  $dlg = Win $p.Id 'Aktualisieren?'
  Invoke (ByName $dlg 'Aktualisieren' $CT::Button)
  $dlg = Win $p.Id 'DLSS-Dateien'
  Invoke (ByName $dlg 'OK' $CT::Button); Start-Sleep 2
  Check ((Ver "$game2\bin\sl.common.dll") -ne $before) 'Zweitspiel über den Reiter aktualisiert'
  ByName $page 'Alle aktualisieren (0)' $CT::Button | Out-Null
  $texts = Texts
  Check (@($texts | Where-Object { $_ -match '  aktuell$' }).Count -eq 1 -and @($texts | Where-Object { $_ -match '→' }).Count -eq 0) 'Reiter liest neu: sl.common.dll aktuell'
  Shot $main '36-seite-dateien-aktuell.png'
  Invoke (ById $main 'GameBack'); Start-Sleep 1
  'ALLES OK'
} finally {
  Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
  Remove-Item -LiteralPath $home2 -Recurse -Force -ErrorAction SilentlyContinue
  Remove-Item -LiteralPath $top -Recurse -Force -ErrorAction SilentlyContinue
}
