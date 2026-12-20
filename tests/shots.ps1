# Oberflächen-Rauchtest mit Screenshots: startet die App mit einem eigenen Datenordner und der echten Spieleliste (nur lesend),
# öffnet Kurzmenü, Spielseite und Dialoge über UI-Automation (ohne Maus), speichert PNGs nach tests\out und bricht jeden Dialog mit "Abbrechen" ab.
# Es wird nichts installiert und keine INI geschrieben. Bei umbenannten Knöpfen oder Menüeinträgen die Namen hier anpassen.
# Aufruf: powershell -NoProfile -ExecutionPolicy Bypass -File tests\shots.ps1
$ErrorActionPreference = 'Stop'
$exe = Join-Path (Split-Path $PSScriptRoot) 'OptiScaler-Hub.exe'
$out = Join-Path $PSScriptRoot 'out'; New-Item -ItemType Directory $out -Force | Out-Null
$home2 = "$env:TEMP\dlshots-home"
$long = "$env:TEMP\dlshots-spiel\Ein sehr langer Spielname Definitive Ultimate Remastered Edition"
$realHome = Join-Path $env:LOCALAPPDATA 'OptiScaler-Hub'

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
# Kartenknöpfe heißen "<Aktion>: <Spiel>": erster Knopf, dessen Name so beginnt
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
  for ($i = 0; $i -lt 60; $i++) {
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
# im Hauptfenster die Spieleliste per AutomationId: die Reiter im Kopf scrollen auch und kommen zuerst
function ScrollTo($root, $percent, $id) {
  $c = Cond $A::IsScrollPatternAvailableProperty $true
  if ($id) { $c = Cond $A::AutomationIdProperty $id }
  $sv = $root.FindFirst($T::Descendants, $c)
  if ($sv) { try { $sv.GetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern).SetScrollPercent(-1, $percent) } catch { } }
}
# Auswahlliste aufklappen und eine Option suchen, ohne die Auswahl zu ändern
function HasOption($root, $name, $option) {
  $cb = ByName $root $name $CT::ComboBox
  $ec = $cb.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
  $before = $cb.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()[0].Current.Name
  $ec.Expand(); Start-Sleep -Milliseconds 500
  try { ByName $cb $option $CT::ListItem | Out-Null } finally { $ec.Collapse(); Start-Sleep -Milliseconds 300 }
  $after = $cb.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()[0].Current.Name
  Check ($before -eq $after) "$name bietet $option, Auswahl unverändert"
}

# eigener Datenordner mit der echten Spieleliste und einem Spiel mit sehr langem Namen
if (Test-Path $home2) { Remove-Item -LiteralPath $home2 -Recurse -Force }
New-Item -ItemType Directory "$home2\covers", $long -Force | Out-Null
New-Item -ItemType File "$long\game.exe" -Force | Out-Null
$games = @($long); $removed = @(); $names = @{}
if (Test-Path "$realHome\state.json") {
  $real = Get-Content "$realHome\state.json" -Raw -Encoding UTF8 | ConvertFrom-Json
  $games = @($real.games) + $long; $removed = @($real.removed)
  if ($real.names) { $real.names.PSObject.Properties | ForEach-Object { $names[$_.Name] = $_.Value } }
  if (Test-Path "$realHome\covers") { Copy-Item "$realHome\covers\*" "$home2\covers" -ErrorAction SilentlyContinue }
}
$state = [ordered]@{ games = $games; notified = ''; covers = @{}; names = $names; removed = $removed; libraries = @((Split-Path $long)) }
[IO.File]::WriteAllText("$home2\state.json", ($state | ConvertTo-Json -Depth 4), (New-Object Text.UTF8Encoding $false))
$env:OSHUB_HOME = $home2

$p = Start-Process $exe -PassThru
try {
  $main = Win $p.Id 'OptiScaler Hub'
  Start-Sleep -Seconds 12   # Versionsabfrage, Cover, API-Erkennung
  Shot $main '01-spiele.png'
  # Kapsel nur, wenn etwas zu tun ist; den Stand trägt der Statuspunkt, für Screenreader im Kartenknopf
  $pills = @($main.FindAll($T::Descendants, (Cond $A::ControlTypeProperty $CT::Button)) | Where-Object { $_.Current.Name.StartsWith('Aktuell: ') })
  Check ($pills.Count -eq 0) 'keine Kapsel „Aktuell“ auf den Karten'
  Check ((ByPrefix $main 'Spielseite: ').Current.ItemStatus -ne '') 'Kartenknopf nennt den Stand'
  ByName $main 'OptiScaler Hub' $CT::Text | Out-Null
  ScrollTo $main 100 GamesScroll; Shot $main '02-spiele-unten.png'
  $tp = $main.GetCurrentPattern([System.Windows.Automation.TransformPattern]::Pattern)

  # Spielseite der ersten Karte mit installiertem OptiScaler (Stand „… · Paket Version“, sonst fehlt die OptiScaler.ini für den Reiter Grafik)
  # über ihren unsichtbaren Knopf: Übersicht und Mehr ansehen, bei Start- und Mindestgröße; nichts betätigen
  $first = @($main.FindAll($T::Descendants, (Cond $A::ControlTypeProperty $CT::Button)) | Where-Object { $_.Current.Name.StartsWith('Spielseite: ') -and $_.Current.ItemStatus.Contains(' · ') }) | Select-Object -First 1
  if (-not $first) { throw 'keine Karte mit installiertem OptiScaler' }
  Invoke $first; Start-Sleep 1
  $page = ById $main 'GamePage'
  Check ((ByName $page 'Spielreiter: Übersicht' $CT::Button).Current.ItemStatus -eq 'gewählt') 'Seite öffnet mit Übersicht'
  ByName $page 'Ordner öffnen' $CT::Button | Out-Null
  # zwei Spalten bei normaler Höhe: Felder „Status“ und „Erkannte Dateien“ rechts oben
  ByName $page 'Erkannte Dateien' $CT::Text | Out-Null
  # Feld „Status“ nennt die API der Installation bzw. den Vorschlag, nicht eine von mehreren erkannten
  $apiRow = @('Installiert für', 'Vorschlag', 'Grafik-API') | Where-Object { $page.FindFirst($T::Descendants, (Cond $A::NameProperty $_)) }
  Check (($apiRow -join '|') -eq 'Installiert für' -or ($apiRow -join '|') -eq 'Vorschlag') "Feld Status: $($apiRow -join ', ')"
  Shot $main '29-seite-uebersicht.png'
  Invoke (ByName $page 'Spielreiter: Verwalten' $CT::Button); Start-Sleep 1
  Check ((ByName $page 'Spielreiter: Verwalten' $CT::Button).Current.ItemStatus -eq 'gewählt') 'Reiter Verwalten gewählt'
  ByName $page 'Aus der Liste entfernen' $CT::Button | Out-Null
  Shot $main '30-seite-mehr.png'
  # Reiter Spieldateien nur ansehen: kein Knopf darauf wird betätigt
  function Dateien {
    Invoke (ByName $page 'Spielreiter: Spieldateien' $CT::Button)
    $c = New-Object System.Windows.Automation.AndCondition((Cond $A::NameProperty 'Liest die Dateien …'), (Cond $A::ControlTypeProperty $CT::Text))
    for ($i = 0; $i -lt 50 -and $page.FindFirst($T::Descendants, $c); $i++) { Start-Sleep -Milliseconds 200 }
    Check (-not $page.FindFirst($T::Descendants, $c)) 'Reiter Spieldateien hat gelesen'
  }
  Dateien; Shot $main '33-seite-dateien.png'
  # Reiter Grafik und NVIDIA-Treiber nur ansehen: weder „Speichern“ noch „Zurücksetzen“ betätigen, nichts wird geschrieben.
  # Voraussetzung: die erste Karte hat eine OptiScaler.ini, und eine NVIDIA-Karte ist da; sonst bricht der Test hier laut ab
  function Reiter($name) {
    Invoke (ByName $page "Spielreiter: $name" $CT::Button); Start-Sleep 1
    Check ((ByName $page "Spielreiter: $name" $CT::Button).Current.ItemStatus -eq 'gewählt') "Reiter $name gewählt"
  }
  Reiter 'Grafik'
  ByName $page 'Alle Einstellungen zeigen' $CT::CheckBox | Out-Null
  Shot $main '37-seite-optiscaler.png'
  ScrollTo $main 100 GameTabContent; Shot $main '38-seite-optiscaler-unten.png'
  # ungespeicherte Auswahl (nur im Speicher): Reiterwechsel fragt; „Abbrechen“ bleibt, „Verwerfen“ wechselt
  $radios = $page.FindAll($T::Descendants, (Cond $A::ControlTypeProperty $CT::RadioButton))
  $pick = $radios | Where-Object { -not $_.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected } | Select-Object -First 1
  $pick.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep -Milliseconds 300
  ByName $page 'Speichern' $CT::Button | Out-Null # Leiste erscheint mit ungespeicherter Auswahl
  Invoke (ByName $page 'Spielreiter: NVIDIA-Treiber' $CT::Button)
  $dlg = Win $p.Id 'Änderungen verwerfen?'
  Shot $dlg '39-seite-verwerfen.png'
  Invoke (ByName $dlg 'Abbrechen' $CT::Button); Start-Sleep 1
  Check ((ByName $page 'Spielreiter: Grafik' $CT::Button).Current.ItemStatus -eq 'gewählt') 'Abbrechen bleibt im Reiter Grafik'
  Invoke (ByName $page 'Spielreiter: NVIDIA-Treiber' $CT::Button)
  $dlg = Win $p.Id 'Änderungen verwerfen?'
  Invoke (ByName $dlg 'Verwerfen' $CT::Button); Start-Sleep 1
  Check ((ByName $page 'Spielreiter: NVIDIA-Treiber' $CT::Button).Current.ItemStatus -eq 'gewählt') 'Verwerfen wechselt zum Reiter NVIDIA-Treiber'
  HasOption $page 'Super Resolution' 'Standard'
  Shot $main '40-seite-treiber.png'
  $size = $main.Current.BoundingRectangle
  # Anteil des Reiterinhalts an der Fensterhöhe: normal großer Kopf bei Startgröße, kompakter bei Mindestgröße (mindestens die Hälfte)
  function Anteil { (ById $main 'GameTabContent').Current.BoundingRectangle.Height / $main.Current.BoundingRectangle.Height }
  "Reiterinhalt bei Startgröße ($($size.Width) x $($size.Height) px): {0:P0} der Fensterhöhe" -f (Anteil)
  $tp.Resize(780, 520); Start-Sleep 1; Shot $main '41-seite-treiber-mindestgroesse.png'
  $r = $main.Current.BoundingRectangle
  Check ((Anteil) -ge 0.5) ("Reiterinhalt bei Mindestgröße ($($r.Width) x $($r.Height) px): {0:P0} der Fensterhöhe" -f (Anteil))
  $f = $page.FindFirst($T::Descendants, (Cond $A::NameProperty 'Erkannte Dateien'))
  Check (-not $f -or $f.Current.IsOffscreen) 'kompakter Kopf ohne Felder bei Mindestgröße'
  Reiter 'Grafik'; Shot $main '42-seite-optiscaler-mindestgroesse.png'
  Dateien; Shot $main '34-seite-dateien-mindestgroesse.png'
  Invoke (ByName $page 'Spielreiter: Verwalten' $CT::Button); Start-Sleep 1; Shot $main '31-seite-mehr-mindestgroesse.png'
  Invoke (ByName $page 'Spielreiter: Übersicht' $CT::Button); Start-Sleep 1; Shot $main '32-seite-uebersicht-mindestgroesse.png'
  $tp.Resize($size.Width, $size.Height); Start-Sleep 1
  Invoke (ById $main 'GameBack'); Start-Sleep 1
  Check (-not (ById $main 'NavSettings').Current.IsOffscreen) 'Zurück zeigt die Spieleliste'
  # Scrollposition: unten in der Liste die Seite der letzten Karte (langer Name) öffnen und schließen.
  # Nach Namen, nicht nach Reihenfolge: die angehobene Karte (ZIndex) steht im Automation-Baum zuletzt
  ScrollTo $main 100 GamesScroll; Start-Sleep 1
  $scroll = (ById $main 'GamesScroll').GetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern)
  $listPos = $scroll.Current.VerticalScrollPercent
  Invoke (ByName $main "Spielseite: $(Split-Path $long -Leaf)" $CT::Button); Start-Sleep 1
  Invoke (ById $main 'GameBack'); Start-Sleep 1
  Check ([math]::Abs($scroll.Current.VerticalScrollPercent - $listPos) -lt 1) 'Scrollposition der Liste bleibt'

  $tp.Resize(780, 520); Start-Sleep 1; Shot $main '03-mindestgroesse.png'
  $tp.Resize(1060, 700); Start-Sleep 1; ScrollTo $main 0 GamesScroll
  # das alte Element liefert manchmal keine Kinder mehr (gleiches Fenster): neu suchen
  $main = Win $p.Id 'OptiScaler Hub'

  # Kurzmenü einer Karte: nur die festen Einträge; ein zweites Invoke auf „…“ schließt es, die Seite öffnet der Kartenknopf
  function KartenMenue {
    Invoke (ByPrefix $main 'Weitere Aktionen: '); Start-Sleep -Milliseconds 700
    # das Menü liegt in eigenem Popup-Fenster: bis zu dessen Fenstergriff hochgehen
    $m = $A::RootElement.FindFirst($T::Descendants, (New-Object System.Windows.Automation.AndCondition((Cond $A::ProcessIdProperty $p.Id), (Cond $A::ControlTypeProperty $CT::Menu))))
    if (-not $m) { throw 'Kartenmenü fehlt' }
    $m
  }
  $menu = KartenMenue
  $entries = @($menu.FindAll($T::Descendants, (Cond $A::ControlTypeProperty $CT::MenuItem)) | ForEach-Object { $_.Current.Name } | Where-Object { -not $_.StartsWith('nur ') })
  Check (($entries -join '|') -eq 'Ordner öffnen|Änderungen des letzten Updates|DLSS-Dateien aktualisieren|Deinstallieren|Aus der Liste entfernen') "Kurzmenü: $($entries -join ', ')"
  $win = $menu
  while ($win -and $win.Current.NativeWindowHandle -eq 0) { $win = [System.Windows.Automation.TreeWalker]::RawViewWalker.GetParent($win) }
  if ($win) { Shot $win '04-menue.png' }
  Invoke (ByPrefix $main 'Weitere Aktionen: '); Start-Sleep -Milliseconds 500
  Invoke (ByPrefix $main 'Spielseite: '); Start-Sleep 1
  $page = ById $main 'GamePage'
  Check ((ByName $page 'Spielreiter: Übersicht' $CT::Button).Current.ItemStatus -eq 'gewählt') 'Kartenknopf öffnet die Spielseite'
  ByName $page 'Deinstallieren' $CT::Button | Out-Null

  # „Bild ändern“ auf der Spielseite (Reiter Verwalten): eine Store-Suche nach dem Namen, nur ansehen, „Abbrechen“ schreibt nichts
  Invoke (ByName $page 'Spielreiter: Verwalten' $CT::Button); Start-Sleep 1
  Invoke (ByName $page 'Bild ändern' $CT::Button)
  $dlg = Win $p.Id 'Bild ändern'
  for ($i = 0; $i -lt 40 -and -not $dlg.FindFirst($T::Descendants, (Cond $A::ControlTypeProperty $CT::RadioButton)); $i++) { Start-Sleep -Milliseconds 250 }
  Shot $dlg '26-bild-aendern.png'
  Invoke (ByName $dlg 'Abbrechen' $CT::Button); Start-Sleep 1
  Invoke (ById $main 'GameBack'); Start-Sleep 1

  # Installieren-Dialog der ersten nicht installierten Karte, nur ansehen
  Invoke (ByPrefix $main 'Installieren: ')
  $dlg = Win $p.Id 'Installieren'
  Shot $dlg '07-installieren.png'
  Invoke (ByName $dlg 'Abbrechen' $CT::Button); Start-Sleep 1

  # Technik-Menü neben „Alle aktualisieren“: nur öffnen und ansehen, ein zweites Invoke schließt es wieder
  $techs = ByName $main 'Techniken wählen' $CT::Button
  Invoke $techs; Start-Sleep -Milliseconds 700
  $menu = $A::RootElement.FindFirst($T::Descendants, (New-Object System.Windows.Automation.AndCondition((Cond $A::ProcessIdProperty $p.Id), (Cond $A::ControlTypeProperty $CT::Menu))))
  while ($menu -and $menu.Current.NativeWindowHandle -eq 0) { $menu = [System.Windows.Automation.TreeWalker]::RawViewWalker.GetParent($menu) }
  if (-not $menu) { throw 'Technik-Menü fehlt' }
  Shot $menu '10-techniken.png'
  Invoke $techs; Start-Sleep -Milliseconds 500

  # Reiter: das Spiel mit langem Namen liegt außerhalb von Steam, also unter „Eigene“
  Invoke (ByName $main 'Reiter: Eigene' $CT::Button); Start-Sleep 1
  Shot $main '15-reiter.png'
  Invoke (ByName $main 'Reiter: Alle' $CT::Button); Start-Sleep 1

  # Auswahl-Leiste: erste Karte wählen, ansehen, mit „Fertig“ beenden
  Invoke (ByPrefix $main 'Auswählen: '); Start-Sleep 1
  Shot $main '21-auswahl-leiste.png'
  Invoke (ByName $main 'Fertig' $CT::Button); Start-Sleep 1
  ByPrefix $main 'Alle aktualisieren' | Out-Null

  # Einstellungen
  Invoke (ById $main 'NavSettings'); Start-Sleep 1
  Shot $main '09-einstellungen.png'
  # Treiber-Presets und DLSS-Anzeige (NVIDIA-Karte): nur ansehen, weder Knopf noch Schalter betätigen
  ByName $main 'DLSS-Anzeige im Spiel' $CT::CheckBox | Out-Null
  HasOption $main 'Frame Generation' 'Standard'
  ScrollTo $main 55 SettingsScroll; Shot $main '28-einstellungen-treiber.png'
  ScrollTo $main 0 SettingsScroll
  ByName $main "Entfernen: $(Split-Path $long)" $CT::Button | Out-Null   # Bibliotheksordner aus state.json steht in der Liste
  # Modell-Datei: Auswahl und Anleitung vorhanden, nur ansehen (die Auswahl öffnet einen Dateidialog)
  ByName $main 'Modell-Datei wählen' $CT::Button | Out-Null
  ByName $main 'Anleitung zur Modell-Datei (F5)' $CT::Button | Out-Null
  # Sicherungs-Ansicht über alle Spiele, nur lesen
  Invoke (ByName $main 'Sicherungen anzeigen' $CT::Button)
  $dlg = Win $p.Id 'Sicherungen'
  Shot $dlg '22-sicherungen.png'
  Invoke (ByName $dlg 'Schließen' $CT::Button); Start-Sleep 1
  # Kartengrößen: Kompakt und Groß, Groß auch bei Mindestgröße, danach zurück auf Normal
  foreach ($size in @(@('Kompakt', '23-kompakt.png'), @('Groß', '24-gross.png'))) {
    Invoke (ByName $main "Kartengröße: $($size[0])" $CT::Button)
    Invoke (ByName $main 'Zurück' $CT::Button); Start-Sleep 1
    Shot $main $size[1]
    Invoke (ById $main 'NavSettings'); Start-Sleep 1
  }
  Invoke (ByName $main 'Zurück' $CT::Button); Start-Sleep 1
  $tp.Resize(780, 520); Start-Sleep 1; Shot $main '25-gross-mindestgroesse.png'
  $tp.Resize(1060, 700); Start-Sleep 1
  Invoke (ById $main 'NavSettings'); Start-Sleep 1
  Invoke (ByName $main 'Kartengröße: Normal' $CT::Button); Start-Sleep 1
  Check ((Get-Content "$home2\state.json" -Raw) -match '"cardSize":"normal"') 'Kartengröße gespeichert'
  # Alle Daten entfernen: erst „Abbrechen“, dann „Entfernen“; mit eigenem OSHUB_HOME löscht die App nur diesen Ordner und beendet sich
  Invoke (ByName $main 'Alle Daten und Einträge entfernen' $CT::Button)
  $dlg = Win $p.Id 'Alle Daten und Einträge entfernen?'
  Shot $dlg '43-alles-entfernen.png'
  Invoke (ByName $dlg 'Abbrechen' $CT::Button); Start-Sleep 1
  Check (Test-Path "$home2\state.json") 'Abbrechen löscht nichts'
  Invoke (ByName $main 'Alle Daten und Einträge entfernen' $CT::Button)
  $dlg = Win $p.Id 'Alle Daten und Einträge entfernen?'
  Invoke (ByName $dlg 'Entfernen' $CT::Button)
  Check ($p.WaitForExit(10000)) 'App beendet sich nach dem Entfernen'
  for ($i = 0; $i -lt 40 -and (Test-Path $home2); $i++) { Start-Sleep -Milliseconds 250 }
  Check (-not (Test-Path $home2)) 'Datenordner entfernt'
  Check (Test-Path $exe) 'exe bleibt liegen'
  'ALLES OK'
} finally {
  Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
  Remove-Item -LiteralPath $home2 -Recurse -Force -ErrorAction SilentlyContinue
  Remove-Item -LiteralPath "$env:TEMP\dlshots-spiel" -Recurse -Force -ErrorAction SilentlyContinue
}
