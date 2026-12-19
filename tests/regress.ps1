# Regressionstest über die Kommandozeile mit echten Paketen, in Wegwerf-Ordnern.
# Pakete werden einmal geladen und in $Home wiederverwendet (GitHub erlaubt ohne Anmeldung nur 60 API-Abfragen pro Stunde;
# ein Lauf braucht rund 8). Fasst keine echten Spielordner und nicht die installierte App an.
# Aufruf: powershell -NoProfile -ExecutionPolicy Bypass -File tests\regress.ps1
$ErrorActionPreference = 'Stop'
$exe = Join-Path (Split-Path $PSScriptRoot) 'OptiScaler-Hub.exe'
$cache = "$env:TEMP\dlreg-home"   # Paket-Cache, bleibt zwischen Läufen
$g1 = "$env:TEMP\dlreg-f5"
$g2 = "$env:TEMP\dlreg-dlss"
$g3 = "$env:TEMP\dlreg-dll"
$g4 = "$env:TEMP\dlreg-f5b"
$g5 = "$env:TEMP\dlreg-fremd"
$g6 = "$env:TEMP\dlreg-rtx50"
$model = "$cache\modell\310.9.16\nvngx_dlssnr.dll"   # Vorrat der Fassung 310.9.16 (276 MB), bleibt zwischen Läufen
$modelSha = 'CDFA6C1EC784867182164C7836F324F087B5C9F374D0C9FE46F54999FEABF3ED'
# Die App lädt die Modell-Datei aus dlssnr-runtimes (310.9.16 ShortFuse 198 MB, NVIDIA-Original 188 MB), danach liegt sie im Vorrat und bleibt zwischen Läufen
$env:OSHUB_GPU = 'RTX40'   # RTX 40: 310.9.16, ersatzweise 310.8-mod
function Check($c, $m) { if (-not $c) { throw "FAIL: $m" }; "ok: $m" }
function Ver($f) { if (Test-Path -LiteralPath $f) { [Diagnostics.FileVersionInfo]::GetVersionInfo($f).FileVersion } else { '' } }
function Run([string[]]$a) { $o = & $exe @a | Out-String; $script:code = $LASTEXITCODE; $o.Trim() }
function Ini($file, $section, $key) {
  $in = $false
  foreach ($l in [IO.File]::ReadAllLines($file)) {
    if ($l -match '^\s*\[(.+)\]\s*$') { $in = $Matches[1] -eq $section; continue }
    if ($in -and $l -match "^\s*$([regex]::Escape($key))\s*=\s*(.*?)\s*$") { return $Matches[1] }
  }
}

$env:OSHUB_HOME = $cache
New-Item -ItemType Directory $cache -Force | Out-Null
foreach ($g in $g1, $g2, $g3, $g4, $g5, $g6) {
  Get-Process | Where-Object { $_.Path -like "$g\*" } | Stop-Process -Force
  if (Test-Path $g) { Remove-Item -LiteralPath $g -Recurse -Force }
  New-Item -ItemType Directory $g | Out-Null
  [IO.File]::WriteAllText("$g\game.exe", 'MZ dummy d3d12.dll d3d11.dll')
}
Set-Content "$cache\state.json" '{"games":[],"notified":""}' -Encoding UTF8

'--- 0: Selbsttest'
Run '--selftest'; Check ($code -eq 0) 'Selbsttest'

'--- 1: F5 frisch installieren (DX12, dxgi.dll); eine fremde Modell-Datei liegt schon da und bleibt'
[IO.File]::WriteAllText("$g1\nvngx_dlssnr.dll", 'fremd')
$u = Run '--update', $g1, 'f5', 'DX12'; Check ($code -eq 0 -and $u -match 'andere Fassung von nvngx_dlssnr.dll vorhanden, nicht ersetzt') "F5 installiert: $u"
Check ((Get-Content "$g1\nvngx_dlssnr.dll") -eq 'fremd') 'fremde Modell-Datei unverändert'
Check ((Ver "$g1\dxgi.dll") -ne '') "dxgi.dll vorhanden, Version $(Ver "$g1\dxgi.dll")"
Check (Test-Path "$g1\.optiscaler-f5.manifest") 'Dateiliste geschrieben'
Check (Test-Path "$g1\OptiScaler.ini") 'OptiScaler.ini vorhanden'
# eigener Prozess: install.ps1 lädt die exe per LoadFrom, im selben Prozess bliebe sie bis zum Ende der Sitzung gesperrt
powershell -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\install.ps1" (Get-ChildItem $cache -Filter '*OptiScaler*.zip' | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
Check ($LASTEXITCODE -eq 0) "Offline-Installationstest (install.ps1, Code $LASTEXITCODE)"

'--- 2: Update behält eigene INI-Werte und getauschte DLLs (Sicherung name.dlsss); name.dll.dlsss von DLSS Swapper zählt nicht'
& $exe --fg $g1 'Framerate.FramerateLimit=117' 'FrameGen.FGOutput=fsrfg' | Out-Null
$o = "$g1\OptiScaler"
$pkgXess = Ver "$o\libxess.dll"; $pkgAmd = Ver "$o\amd_fidelityfx_upscaler_dx12.dll"
Move-Item "$o\libxess.dll" "$o\libxess.dll.dlsss"
$swapperHash = (Get-FileHash -LiteralPath "$o\libxess.dll.dlsss").Hash
Move-Item "$o\amd_fidelityfx_upscaler_dx12.dll" "$o\amd_fidelityfx_upscaler_dx12.dlsss"
Set-Content "$o\libxess.dll" 'getauscht-xess'; Set-Content "$o\amd_fidelityfx_upscaler_dx12.dll" 'getauscht-amd'
foreach ($f in "$o\libxess.dll", "$o\amd_fidelityfx_upscaler_dx12.dll") { (Get-Item $f).LastWriteTime = (Get-Date).AddMinutes(5) }
Run '--update', $g1, 'f5', 'DX12'; Check ($code -eq 0) 'Update ohne Fehler'
Check ((Ini "$g1\OptiScaler.ini" 'Framerate' 'FramerateLimit') -eq '117') 'FramerateLimit=117 übernommen'
Check ((Ini "$g1\OptiScaler.ini" 'FrameGen' 'FGOutput') -eq 'fsrfg') 'FGOutput=fsrfg übernommen'
Check ((Ver "$o\libxess.dll") -eq $pkgXess -and (Get-FileHash -LiteralPath "$o\libxess.dll.dlsss").Hash -eq $swapperHash) 'libxess.dll mit nur libxess.dll.dlsss: Paket-DLL, Swapper-Datei unverändert'
Check ((Get-Content "$o\amd_fidelityfx_upscaler_dx12.dll") -eq 'getauscht-amd') 'getauschte amd-DLL behalten'
Check ((Ver "$o\amd_fidelityfx_upscaler_dx12.dlsss") -eq $pkgAmd) 'Sicherung enthält die Paket-DLL'

'--- 3: F5 unter eigenem DLL-Namen (winmm.dll), dann deinstallieren'
Run '--update', $g1, 'f5', 'DX12', 'winmm.dll'; Check ($code -eq 0) 'Umbenennen auf winmm.dll'
Check ((Ver "$g1\winmm.dll") -ne '' -and -not (Test-Path "$g1\dxgi.dll")) 'winmm.dll ist OptiScaler, dxgi.dll weg'

'--- 4: F5 über eine alte DLSS-Unlocked-Installation (Attrappe): ihre Dateien nach altbestand\ in der Sicherung, Uninstaller nicht gestartet; Frame-Generation-Werte lesen und schreiben'
Copy-Item "$g1\winmm.dll" "$g2\dxgi.dll"
[IO.File]::WriteAllText("$g2\OptiScaler.ini", "[FrameGen]`r`nEnabled=false`r`n")
[IO.File]::WriteAllText("$g2\unins000.dat", 'Inno Setup DLSS Unlocked'); [IO.File]::WriteAllText("$g2\unins000.exe", 'MZ dummy')
New-Item -ItemType Directory "$g2\OptiScaler" | Out-Null; [IO.File]::WriteAllText("$g2\OptiScaler\x.dll", 'alt')
Run '--update', $g2, 'f5', 'DX12'; Check ($code -eq 0) 'F5 über DLSS Unlocked installiert'
Check ((Test-Path "$g2\.optiscaler-f5.manifest") -and (Ver "$g2\dxgi.dll") -ne '') "dxgi.dll von F5, Version $(Ver "$g2\dxgi.dll")"
$alt = @(Get-ChildItem "$g2\.optiscaler-hub-backups" -Directory -Recurse -Filter 'altbestand')
Check ($alt.Count -eq 1 -and (Ver "$($alt[0].FullName)\dxgi.dll") -ne '' -and (Test-Path "$($alt[0].FullName)\OptiScaler\x.dll")) 'alte dxgi.dll und OptiScaler\ unter altbestand\'
Check ((Get-Content "$($alt[0].FullName)\unins000.exe") -eq 'MZ dummy' -and (Test-Path "$($alt[0].FullName)\unins000.dat") -and -not (Test-Path "$g2\unins000.exe") -and -not (Test-Path "$g2\OptiScaler\x.dll")) 'Uninstaller nicht gestartet, verschoben; Spielordner frei'
$fg = Run '--fg', $g2, 'DLSSG.InterpolationCount=2', 'XeFG.InterpolationCount=3'
Check ($code -eq 0 -and $fg -match 'Tipp ') 'Frame-Generation-Empfehlung ausgegeben'
Check ((Ini "$g2\OptiScaler.ini" 'DLSSG' 'InterpolationCount') -eq '2' -and (Ini "$g2\OptiScaler.ini" 'XeFG' 'InterpolationCount') -eq '3') 'FG-Werte je Sektion geschrieben'
# 310.9.16 aus dlssnr-runtimes oder aus dem Vorrat früherer Läufe; ein alter Vorratspfad ist danach umgezogen
Check ((Test-Path $model) -and -not (Test-Path "$cache\modell\nvngx_dlssnr.dll") -and (Get-FileHash -LiteralPath "$g2\nvngx_dlssnr.dll").Hash -eq $modelSha) 'Modell-Datei 310.9.16 eingesetzt'
Check (@(Get-ChildItem $cache -Filter 'nvngx_dlssnr_*.zip*').Count -eq 0) 'Modell-ZIP nach dem Laden gelöscht'

'--- 4b: F5 in einem leeren Ordner bekommt die Modell-Datei aus dem Vorrat'
$u = Run '--update', $g4, 'f5', 'DX12'; Check ($code -eq 0 -and $u -match 'Modell-Datei nvngx_dlssnr.dll eingesetzt') "F5 mit Modell-Datei: $u"
Check ((Get-FileHash -LiteralPath "$g4\nvngx_dlssnr.dll").Hash -eq $modelSha -and (Get-Content "$g4\.optiscaler-f5.manifest") -contains 'file=nvngx_dlssnr.dll') 'Modell-Datei geprüft und in der Dateiliste'

'--- 4e: RTX 50 bekommt das NVIDIA-Original aus dlssnr-runtimes'
$env:OSHUB_GPU = 'RTX50'
$u = Run '--update', $g6, 'f5', 'DX12'; Check ($code -eq 0 -and $u -match 'NVIDIA-Original 310.9.16') "F5 auf RTX 50: $u"
Check ((Get-FileHash -LiteralPath "$g6\nvngx_dlssnr.dll").Hash -eq '2BC19BC09A7B89DD44F73E2AC0108FCC586E2154BDD0830F242F4F040E28789F' -and (Get-AuthenticodeSignature "$g6\nvngx_dlssnr.dll").Status -eq 'Valid') 'NVIDIA-Original signiert eingesetzt'
$env:OSHUB_GPU = 'RTX40'

'--- 4c: fremde OptiScaler-Installation von Hand (OptiScaler.asi, Setup-Skript-Reste) entfernen; spieleigene DLLs bleiben'
Copy-Item "$g1\winmm.dll" "$g5\OptiScaler.asi"; Copy-Item "$env:WINDIR\System32\dbghelp.dll" "$g5\dbghelp.dll"
foreach ($f in 'OptiScaler.ini', 'OptiScaler.log', 'Remove_OptiScaler.bat', 'OptiScaler\plugins\OptiPatcher.asi', 'Licenses\a.txt', 'libxess.dll') { New-Item -ItemType Directory (Split-Path "$g5\$f") -Force | Out-Null; [IO.File]::WriteAllText("$g5\$f", 'x') }
$u = Run '--uninstall', $g5; Check ($code -eq 0 -and $u -match '^Fremde Installation entfernt') "fremdes OptiScaler entfernt: $u"
$alt = @(Get-ChildItem "$g5\.optiscaler-hub-backups" -Directory -Recurse -Filter 'altbestand')
Check ($alt.Count -eq 1 -and (Ver "$($alt[0].FullName)\OptiScaler.asi") -ne '' -and (Test-Path "$($alt[0].FullName)\Remove_OptiScaler.bat") -and (Test-Path "$($alt[0].FullName)\OptiScaler\plugins\OptiPatcher.asi")) 'OptiScaler.asi, Skript und OptiScaler\ unter altbestand\'
Check (-not (Test-Path "$g5\OptiScaler.asi") -and -not (Test-Path "$g5\OptiScaler.ini") -and -not (Test-Path "$g5\OptiScaler") -and (Test-Path "$g5\dbghelp.dll") -and (Test-Path "$g5\libxess.dll") -and (Test-Path "$g5\Licenses\a.txt")) 'Spielordner frei, dbghelp.dll, libxess.dll und Licenses\ bleiben'
Run '--uninstall', $g5 | Out-Null; Check ($code -eq 1) 'zweites Entfernen ohne Installation abgelehnt'
$enabler = $env:OSHUB_TEST_ENABLER   # optional: Pfad zu einer echten version.dll von DLSS Enabler, wird nur gelesen und kopiert
if ($enabler -and (Test-Path -LiteralPath $enabler)) {
  Copy-Item -LiteralPath $enabler "$g5\version.dll"; [IO.File]::WriteAllText("$g5\dlss-enabler.ini", 'x')
  $u = Run '--uninstall', $g5; Check ($code -eq 0 -and $u -match '^Fremde Installation entfernt' -and -not (Test-Path "$g5\version.dll") -and -not (Test-Path "$g5\dlss-enabler.ini")) "DLSS Enabler entfernt: $u"
} else { 'übersprungen: DLSS Enabler (OSHUB_TEST_ENABLER nicht gesetzt)' }

'--- 4d: F5 über ein von Hand installiertes OptiScaler: Altes nach altbestand\, getauschte DLL in OptiScaler\ bleibt'
Copy-Item "$g1\winmm.dll" "$g5\dxgi.dll"; New-Item -ItemType Directory "$g5\OptiScaler" -Force | Out-Null
[IO.File]::WriteAllText("$g5\OptiScaler\amd_fidelityfx_upscaler_dx12.dll", 'getauscht-hand'); [IO.File]::WriteAllText("$g5\OptiScaler\amd_fidelityfx_upscaler_dx12.dlsss", 'orig')
$u = Run '--update', $g5, 'f5', 'DX12'; Check ($code -eq 0 -and $u -match '(^|\D)1 getauschte DLL behalten') "F5 über Handinstallation: $u"
Check ((Get-Content "$g5\OptiScaler\amd_fidelityfx_upscaler_dx12.dll") -eq 'getauscht-hand' -and (Test-Path "$g5\.optiscaler-f5.manifest")) 'getauschte DLL der Handinstallation behalten'

'--- 5: falsche Eingaben werden abgelehnt'
Run '--update', $g2, 'dlss-unlocked', 'DX12' | Out-Null; Check ($code -eq 2) 'Quelle dlss-unlocked abgelehnt'
Run '--update', $g2, 'f5', 'DX12', 'dxgi.asi' | Out-Null; Check ($code -ne 0 -and (Test-Path "$g2\dxgi.dll")) 'DLL-Name dxgi.asi abgelehnt'

'--- 6: Benachrichtigungsprüfung'
Set-Content "$cache\state.json" ('{"games":["' + ($g1 -replace '\\', '\\') + '","' + ($g2 -replace '\\', '\\') + '"],"notified":""}') -Encoding UTF8
& $exe --notify | Out-Null; Check ($LASTEXITCODE -eq 0) '--notify ohne Fehler'

'--- 7: DLL-Updater: aktualisieren, sichern, zurückholen, ablehnen, gesperrte Datei'
$old = "$cache\sl.common-alt.dll"   # alte signierte Streamline-DLL aus festem Commit (raw zählt nicht zum API-Kontingent)
if (-not (Test-Path $old)) { Invoke-WebRequest -UseBasicParsing 'https://raw.githubusercontent.com/Recol/DLSS-Updater-DLLs/1688f59b09815f37e430a674dc37cfb74b72f176/dlls/sl.common.dll' -OutFile $old }
function Hash($f) { (Get-FileHash -LiteralPath $f).Hash }
$oldVer = Ver $old; $oldHash = Hash $old
New-Item -ItemType Directory "$g3\bin", "$g3\OptiScaler" | Out-Null
Copy-Item $old "$g3\bin\sl.common.dll"; Copy-Item $old "$g3\OptiScaler\sl.common.dll"
$d = "$g3\bin\sl.common"
$s = Run '--dlls-scan', $g3; Check ($code -eq 0 -and @($s -split "`r?`n").Count -eq 1 -and $s -match '^Streamline sl\.common\.dll' -and $s -notmatch '\[') "--dlls-scan meldet 1 Update: $s"
$u = Run '--dlls', $g3; Check ($code -eq 0 -and $u -match '1 aktualisiert, 0 übersprungen, 0 Fehler') "--dlls aktualisiert: $u"
$newVer = Ver "$d.dll"
Check ($newVer -ne $oldVer -and (Ver "$d.dlsss") -eq $oldVer) "neue Version $newVer, sl.common.dlsss hat die alte $oldVer"
Check ((Get-AuthenticodeSignature "$d.dll").Status -eq 'Valid') 'neue DLL gültig signiert'
$u = Run '--dlls', $g3; Check ($code -eq 0 -and $u -match '0 aktualisiert, 0 übersprungen, 0 Fehler') "zweites --dlls ändert nichts: $u"
Check ((Ver "$d.dll") -eq $newVer -and (Ver "$d.dlsss") -eq $oldVer) 'Sicherung bleibt das Original'
# Sicherungen auflisten und einzeln zurückholen; eine Datei von DLSS Swapper erscheint nicht und bleibt unangetastet
Copy-Item $old "$g3\bin\sl.interposer.dll.dlsss"
$s = Run '--dlls-backups', $g3
$want = [regex]::Escape("sl.common.dll $($oldVer -replace ',\s*', '.') $($newVer -replace ',\s*', '.')")
Check ($code -eq 0 -and $s -match "(?m)^$want\s*$" -and @($s -split "`r?`n").Count -eq 1) "--dlls-backups: $s"
Run '--dlls-restore-file', "$g3\bin\sl.interposer.dll.dlsss" | Out-Null; Check ($code -ne 0 -and (Hash "$g3\bin\sl.interposer.dll.dlsss") -eq $oldHash -and -not (Test-Path "$g3\bin\sl.interposer.dll")) 'Swapper-Datei abgelehnt'
Remove-Item "$g3\bin\sl.interposer.dll.dlsss"
$u = Run '--dlls-restore-file', "$d.dlsss"; Check ($code -eq 0 -and (Hash "$d.dll") -eq $oldHash -and -not (Test-Path "$d.dlsss")) "--dlls-restore-file: $u"
$u = Run '--dlls', $g3; Check ($code -eq 0 -and $u -match '1 aktualisiert') "wieder aktualisiert: $u"
Check ((Hash "$g3\OptiScaler\sl.common.dll") -eq $oldHash) 'OptiScaler\sl.common.dll unverändert'
$u = Run '--dlls-restore', $g3; Check ($code -eq 0 -and $u -match '1 zurückgeholt') "--dlls-restore: $u"
Check ((Hash "$d.dll") -eq $oldHash -and -not (Test-Path "$d.dlsss")) 'Original zurück, Sicherung gelöscht'
# Signatur der Cache-Datei austragen (Datenverzeichnis 4): gleiche Version und Größe, aber unsigniert
$c = "$cache\dlls\sl.common.dll"; $b = [IO.File]::ReadAllBytes($c)
$pe = [BitConverter]::ToInt32($b, 0x3C); $dd = $pe + 24 + $(if ([BitConverter]::ToUInt16($b, $pe + 24) -eq 0x20b) { 112 } else { 96 })
for ($i = 0; $i -lt 8; $i++) { $b[$dd + 32 + $i] = 0 }
[IO.File]::WriteAllBytes($c, $b)
$u = Run '--dlls', $g3; Check ($code -eq 1 -and $u -match 'nicht signiert') "unsignierte Cache-Datei abgelehnt: $u"
Check ((Hash "$d.dll") -eq $oldHash -and -not (Test-Path "$d.dlsss") -and -not (Test-Path $c)) 'Zieldatei unverändert, keine Sicherung, Cache-Datei gelöscht'
$lock = [IO.File]::Open("$d.dll", 'Open', 'Read', 'None')
try { $u = Run '--dlls', $g3 } finally { $lock.Close() }
Check ($code -eq 0 -and $u -match 'in Benutzung' -and $u -match '0 aktualisiert, 1 übersprungen, 0 Fehler') "gesperrte DLL übersprungen: $u"
Check ((Hash "$d.dll") -eq $oldHash -and -not (Test-Path "$d.dlsss") -and @(Get-ChildItem $g3 -Recurse -Filter '*.tmp').Count -eq 0) 'gesperrte DLL unverändert, keine Sicherung, keine Temp-Datei'
# Abschnitt 2 nach einem DLL-Update im selben Ordner: Sicherungen unter bin\ und auf Spielordner-Ebene sind keine getauschten DLLs
New-Item -ItemType Directory "$g1\bin" | Out-Null; Copy-Item $old "$g1\bin\sl.common.dll"; Copy-Item $old "$g1\sl.common.dll"
$u = Run '--dlls', $g1; Check ($code -eq 0 -and $u -match '2 aktualisiert') "--dlls im F5-Ordner: $u"
$u = Run '--update', $g1, 'f5', 'DX12'; Check ($code -eq 0 -and $u -match '(^|\D)1 getauschte DLL behalten') "OptiScaler-Update danach: $u"
Check ((Ver "$g1\bin\sl.common.dll") -eq $newVer -and (Ver "$g1\bin\sl.common.dlsss") -eq $oldVer -and (Ver "$g1\sl.common.dll") -eq $newVer -and (Ver "$g1\sl.common.dlsss") -eq $oldVer) 'DLL-Update und Sicherungen bleiben, auch auf Spielordner-Ebene'

'--- 8: Spiele suchen: eigener Bibliotheksordner mit einem Spiel mit DLL und einem ohne (nur lesend, keine Registry)'
$lib = "$env:TEMP\dlreg-lib"
if (Test-Path $lib) { Remove-Item -LiteralPath $lib -Recurse -Force }
New-Item -ItemType Directory "$lib\MitDll\bin", "$lib\OhneDll" | Out-Null
[IO.File]::WriteAllText("$lib\MitDll\game.exe", 'MZ'); [IO.File]::WriteAllText("$lib\MitDll\bin\nvngx_dlss.dll", 'x'); [IO.File]::WriteAllText("$lib\OhneDll\game.exe", 'MZ')
Set-Content "$cache\state.json" ('{"games":[],"notified":"","libraries":["' + ($lib -replace '\\', '\\') + '\\"]}') -Encoding UTF8
$s = Run '--find-games'
$mine = @($s -split "`r?`n" | Where-Object { $_ -like "*`t$lib\*" } | Sort-Object)
Check ($code -eq 0 -and $mine.Count -eq 2 -and $mine[0] -eq "Eigene`tMitDll`t$lib\MitDll" -and $mine[1] -eq "Eigene`tOhneDll`t$lib\OhneDll") "--find-games (Standard: auch ohne Upscaler): $s"
Set-Content "$cache\state.json" ('{"games":[],"notified":"","allGames":false,"libraries":["' + ($lib -replace '\\', '\\') + '\\"]}') -Encoding UTF8
$s = Run '--find-games'
$mine = @($s -split "`r?`n" | Where-Object { $_ -like "*`t$lib\*" })
Check ($code -eq 0 -and $mine.Count -eq 1 -and $mine[0] -eq "Eigene`tMitDll`t$lib\MitDll") "--find-games (allGames aus): $s"

foreach ($g in $g1, $g2, $g3, $g4, $g5, $lib) { Remove-Item -LiteralPath $g -Recurse -Force -ErrorAction SilentlyContinue }
'ALLES OK'
