# OptiScaler Hub

OptiScaler, DLSS, FSR und XeSS je Spiel installieren und aktuell halten.

OptiScaler Hub ist eine Windows-App für PC-Spieler, die [OptiScaler F5](https://github.com/janblade/OptiScaler-F5-DLSSNR-Multipass)
in ihren Spielen nutzen wollen, ohne Dateien von Hand in Spielordner zu kopieren. Du legst deine
Spiele einmal in einer Liste an. Danach installierst und aktualisierst du F5 per Klick, bringst die
DLSS-, FSR- und XeSS-Dateien der Spiele auf den neuesten Stand und stellst die DLSS-Presets im
NVIDIA-Treiber ein. Bevor die App eine Datei im Spielordner ersetzt, sichert sie die alte, sodass
du Änderungen am Spiel zurücknehmen kannst.

Die Oberfläche gibt es auf Deutsch und Englisch. Beim ersten Start wählst du die Sprache, ändern
kannst du sie später in den Einstellungen (gilt ab dem nächsten Start).

Kein Fork: Die App enthält keinen Code von OptiScaler F5. Sie lädt dessen offizielle Releases und
installiert sie. Alle Rechte am Paket liegen bei seinen Autoren, siehe [Quellen](#quellen).

## Voraussetzungen

- Windows 10 ab Version 1903 oder Windows 11, jeweils 64 Bit. Das nötige .NET Framework 4.8 ist
  dort schon enthalten. Entwickelt und getestet unter Windows 11.
- Keine Administratorrechte, außer für den DLSS-Indikator (siehe [Administratorrechte](#administratorrechte)).
- Für Treiber-Presets, DLSS-Indikator und Modell-Datei eine NVIDIA-Grafikkarte. Die übrigen
  Funktionen der App setzen keine bestimmte Grafikkarte voraus.

## Download und Start

1. `OptiScaler-Hub.exe` aus den [Releases](../../releases) laden.
2. Die exe in einen beliebigen Ordner legen und starten. Es gibt kein Setup: Die App läuft aus
   jedem Ordner, kopiert sich nicht und legt weder einen Startmenü-Eintrag noch einen Eintrag
   unter „Apps“ an.
3. Spiele hinzufügen: Bei jedem Start sucht die App installierte Spiele mit DLSS, FSR oder XeSS aus
   Steam, Epic, GOG, Ubisoft Connect, EA app, Battle.net, Xbox und deinen eigenen
   Bibliotheksordnern und nimmt neue in die Liste auf; aus der Liste entfernte Spiele bleiben draußen.
   „Spiele suchen“ in den Einstellungen startet dieselbe Suche von Hand. Einzelne Spiele nimmst du mit „Spiel hinzufügen“ (Plus-Symbol oben) auf,
   indem du ihre EXE auswählst.
4. Auf der Karte eines Spiels „Installieren“ wählen. Die App schlägt Grafik-Schnittstelle und
   DLL-Namen vor, du kannst beides ändern.

Die exe ist nicht signiert, deshalb warnt Windows SmartScreen beim ersten Start. Ob die Datei
unverändert ist, prüfst du mit der Datei `OptiScaler-Hub.exe.sha256` aus demselben Release:

```
Get-FileHash .\OptiScaler-Hub.exe -Algorithm SHA256
```

Der angezeigte Hash muss dem Wert in der `.sha256`-Datei entsprechen.

## Was die App kann

### OptiScaler F5 installieren, aktualisieren und entfernen

Du wählst die Grafik-Schnittstelle (DX12, DX11 oder Vulkan) und den Namen der Proxy-DLL, unter dem
das Spiel OptiScaler lädt. Bei einem Update übernimmt die App die Werte, die du selbst in der
`OptiScaler.ini` geändert hast. Unter „Vorherige Version installieren“ kommst du auf das ältere
Release zurück, falls ein neues Probleme macht. Frame Generation stellst du auf der Spielseite im
Reiter OptiScaler ein; die App zeigt dort die erkannten Werte und eine Empfehlung.

### Fremde Installationen erkennen und entfernen

Die App erkennt Installationen, die nicht von ihr stammen, etwa OptiScaler, das von Hand oder mit
einem anderen Werkzeug installiert wurde. Sie findet es unter jedem der üblichen Proxy-Namen, als
`OptiScaler.asi` oder als altes `nvngx.dll`. Die Spielkarte zeigt dann „Fremde Installation“.

„Deinstallieren“ entfernt eine solche Installation und sichert dabei ihre Dateien (auch eine
`OptiScaler.ini`) nach `.optiscaler-hub-backups\<Zeit>\altbestand` im Spielordner. Gelöscht wird nichts, und den
Uninstaller des fremden Werkzeugs startet die App nie; sie lädt keines dieser Werkzeuge herunter
und führt nichts davon aus. Eine F5-Installation räumt eine fremde
Installation vorher auf dieselbe Weise beiseite. Welche Datei zu einer Mod gehört, liest die App aus
der Versionsinfo; spieleigene DLLs wie das `dbghelp.dll` von Windows bleiben deshalb liegen.

### Modell-Datei für Neural Rendering

F5 braucht für Neural Rendering die Datei `nvngx_dlssnr.dll`. Die App lädt sie nie herunter und
liefert sie nicht mit. Du bekommst sie im [Discord von RenoDX](https://discord.com/invite/renodx).
Welche Fassung zu deiner Grafikkarte passt, steht in der Anleitung von F5:
[INSTALL-DLSSNR.md](https://github.com/janblade/OptiScaler-F5-DLSSNR-Multipass/blob/main/INSTALL-DLSSNR.md)
(beides auch in den Einstellungen verlinkt). In den Einstellungen wählst du die Datei unter
„Modell-Datei wählen…“ aus.

Die App nimmt nur drei bekannte Fassungen an und erkennt sie allein an der SHA-256:

- `310.8-nvidia`: das NVIDIA-Original 310.8, für RTX 50.
- `310.8-mod`: eine veränderte 310.8, für RTX 20, 30 und 40.
- `310.9.16`: Ersatz für alle drei Reihen, wenn die passende Fassung fehlt.

Gewählte Dateien landen in einem Vorrat im Datenordner (`modell\<Kennung>\`), aber nur, wenn die
Prüfsumme nach dem Kopieren noch stimmt. Bei jeder F5-Installation holt die App die Fassung, die zu
deiner Grafikkarte passt, aus dem Vorrat oder aus einem anderen Spiel deiner Liste. Erkennt sie die
Grafikkarte nicht, nimmt sie die zuletzt gewählte Fassung. Eine Modell-Datei, die schon im
Spielordner liegt, ersetzt sie nie. Vor der Deinstallation von F5 kommt eine bekannte Fassung in den
Vorrat, falls sie dort noch fehlt.

Die Prüfsumme sagt nur, dass es eine der drei bekannten Fassungen ist, nicht, wer sie erstellt hat.
Die veränderte Fassung trägt keine gültige NVIDIA-Signatur.

### DLSS-, FSR- und XeSS-Dateien aktualisieren

Die App bringt die DLSS-, Streamline-, XeSS-, FSR- und DirectStorage-DLLs eines Spiels oder aller
Spiele mit einem Klick auf die neueste Version. Jede ersetzte Datei wird gesichert und lässt sich
pro Spiel zurückholen. In einen Spielordner kommen nur Dateien mit gültiger Signatur des Herstellers
(NVIDIA, Intel, AMD, Microsoft). Spiele auf der Sperrliste (Anti-Cheat) und Spiele, die du selbst
ausschließt, überspringt die App.

### ReShade

Die App erkennt ReShade, aktualisiert es und holt es auf Wunsch zurück. Das Setup von reshade.me
benutzt sie nur, wenn es unverändert ist und das ReShade-Zertifikat trägt, geprüft am Fingerabdruck,
den reshade.me veröffentlicht. Die Effektpakete aus der offiziellen ReShade-Liste kommen von ihren
Autoren auf github.com und haben keine Prüfsumme.

### DLSS-Presets und DLSS-Indikator

Mit einer NVIDIA-Karte setzt die App die Presets für Super Resolution, Ray Reconstruction und Frame
Generation im Treiber, entweder für alle Spiele (Einstellungen) oder für ein einzelnes Spiel
(Spielseite, Reiter Treiber; die exe wird vorgeschlagen und lässt sich ändern). Diese Presets wirken
auf jedes DLSS-Spiel, auch ohne OptiScaler. Das Preset im Reiter OptiScaler gilt dagegen nur für
OptiScaler. Ohne Oberfläche liest `OptiScaler-Hub.exe --nv-read [exe]` die gesetzten Presets
aus, ohne etwas zu ändern. Den DLSS-Indikator, der im Spiel die aktive DLSS-Version einblendet, schaltest du in den
Einstellungen an und aus.

### Hintergrundprüfung

Auf Wunsch sieht die App im Hintergrund nach neuen Versionen und zeigt dann eine Windows-Meldung.
Der Schalter dafür steht in den Einstellungen und ist anfangs aus. Details unter
[Netzwerk und Daten](#netzwerk-und-daten).

## Netzwerk und Daten

Die App hat keinen eigenen Server, kein Konto, keine Telemetrie und keine Absturzberichte, der Autor
erhält also keine Daten. Alle Abrufe gehen direkt von deinem PC an die folgenden Dienste, und wie bei
jedem Abruf sieht jeder dieser Dienste deine IP-Adresse.

| Wann | Wohin | Was wird übertragen |
|---|---|---|
| Start und jede Update-Prüfung | `api.github.com`, `raw.githubusercontent.com` | nichts über dich: neueste Releases, DLL-Liste, Sperrliste |
| Start | `reshade.me` | nichts über dich: neueste ReShade-Version |
| Start, Hinzufügen eines Spiels, „Bilder neu zuordnen“ (je Spiel ohne Steam-Nummer) | `store.steampowered.com` | der Name des Spiels, um Steam-Nummer und Cover zu finden |
| Start, je Spiel ohne Cover | `cdn.cloudflare.steamstatic.com` | die Steam-Nummer des Spiels |
| Dialog zur Steam-Zuordnung eines Spiels | `store.steampowered.com` | der vorbelegte Spielname und was du ins Suchfeld tippst |
| Installieren, Aktualisieren | `github.com`, `raw.githubusercontent.com`, `reshade.me` und die Download-Server, auf die GitHub weiterleitet | nichts über dich: Pakete, DLLs, ReShade, Effektpakete |
| Klick auf einen GitHub-Link | `github.com` (im Browser) | nichts über dich |
| Klick auf „Discord von RenoDX“ | `discord.com` (im Browser) | nichts über dich |
| Klick auf „Auf Deutsch übersetzen“ | `translate.google.com` (im Browser) | der Text der Release-Notizen |

Steam erfährt also, welche Spiele ohne Steam-Nummer in deiner Liste stehen.

Die Hintergrundprüfung legt eine geplante Windows-Aufgabe für dein Benutzerkonto an. Sie läuft bei
der Anmeldung und alle 6 Stunden ohne Administratorrechte, fragt GitHub ab und zeigt höchstens eine
Windows-Meldung. Dazu kommt das Protokoll `optiscaler-hub:`, damit ein Klick auf die Meldung die App
öffnet. Die Aufgabe zeigt auf die exe, die gerade läuft. Verschiebst du die exe, stellt der nächste
Start die Aufgabe um. Schaltest du die Prüfung aus, entfernt die App Aufgabe und Protokoll wieder.

Spieleliste, Cover, Paket- und DLL-Cache liegen in `%LOCALAPPDATA%\OptiScaler-Hub`. Die Dateien
`state.json` und `log.txt` dort enthalten Pfade zu deinen Spielordnern und damit oft deinen
Windows-Benutzernamen. Sie verlassen den PC nicht. Sieh sie durch, bevor du sie in einem
Fehlerbericht teilst.

## App entfernen

„Alle Daten und Einträge entfernen…“ in den Einstellungen (oder `OptiScaler-Hub.exe --uninstall-app`)
löscht die geplante Aufgabe, die Registry-Einträge und die Dateien der App im Datenordner
(Spieleliste, Caches, Vorrat der Modell-Datei). Fremde Dateien im Datenordner bleiben samt Ordner,
deine Spiele bleiben samt Mods und Sicherungen, wie sie sind. Liegt die exe außerhalb des
Datenordners, löschst du sie danach selbst.

Treiber-Presets und DLSS-Indikator setzt das nicht zurück. Stell sie vorher in den Einstellungen auf
Standard. Ein mit der App installiertes OptiScaler entfernst du vorher je Spiel mit
„Deinstallieren“.

## Administratorrechte

Die App läuft ohne Administratorrechte. Nur der DLSS-Indikator braucht sie, weil der Wert
`ShowDlssIndicator` unter `HKLM\SOFTWARE\NVIDIA Corporation\Global\NGXCore` liegt. Beim Umschalten
startet die App sich deshalb einmal erhöht mit `--dlss-indicator on|off`, und Windows fragt nach. Die
Treiber-Presets schreibt die App ohne Erhöhung über `nvapi64.dll`; scheitert das, nennt sie den Fehler.

## Für Entwickler

### Bauen

Du brauchst kein .NET SDK und kein NuGet, der C#-Compiler aus .NET Framework 4 reicht:

```
cd app
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
```

Das Skript baut `OptiScaler-Hub.exe` im Hauptordner und führt danach den Selbsttest aus
(`OptiScaler-Hub.exe --selftest`, Ausgabe „Selbsttest OK“). Mit `-Version X.Y.Z` setzt es die
Programmversion (Vorgabe `0.0.0`). Ein Release baut der Workflow `.github/workflows/release.yml`,
sobald ein Tag `vX.Y.Z` gepusht wird. Die App ist in C# mit WPF geschrieben.

### Tests

Beide Skripte starten die App nur mit `OSHUB_HOME` auf einem Temp-Ordner und fassen keine echten
Spielordner an. Mit der Umgebungsvariable `OSHUB_HOME` nutzt die App allgemein diesen Ordner statt
`%LOCALAPPDATA%\OptiScaler-Hub`.

- `tests\regress.ps1`: Regression über die Kommandozeile mit echten Paketen in Wegwerf-Ordnern
  (Installieren, Update, fremde Installationen, DLL-Updates, Zurückholen). Ein Lauf braucht rund 8
  der 60 GitHub-API-Abfragen, die ohne Anmeldung pro Stunde erlaubt sind.
- `tests\shots.ps1`: Rauchtest der Oberfläche über UI-Automation, speichert Screenshots nach `tests\out`.

```
powershell -NoProfile -ExecutionPolicy Bypass -File tests\regress.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File tests\shots.ps1
```

## Quellen

- [janblade/OptiScaler-F5-DLSSNR-Multipass](https://github.com/janblade/OptiScaler-F5-DLSSNR-Multipass) (GPL-3.0):
  OptiScaler F5, Releases über die GitHub-API, und die Anleitung zur Modell-Datei.
- [optiscaler/OptiScaler](https://github.com/optiscaler/OptiScaler) (GPL-3.0): OptiScaler, auf dem F5 aufbaut.
- [Recol/DLSS-Updater-DLLs](https://github.com/Recol/DLSS-Updater-DLLs): Versionsliste (`manifest.json`)
  und die Herstellerdateien für die DLL-Updates.
- [Recol/DLSS-Updater-Whitelist](https://github.com/Recol/DLSS-Updater-Whitelist): Sperrliste
  (`whitelist.csv`) der Spiele, deren DLLs nicht getauscht werden.
- [reshade.me](https://reshade.me) (ReShade, BSD 3-Clause, Patrick Mours): neueste ReShade-Version.
  Die Effektpakete stammen aus der offiziellen Liste
  [crosire/reshade-shaders](https://github.com/crosire/reshade-shaders/tree/list); jedes Paket
  hat seinen eigenen Autor und seine eigene Lizenz.
- Steam (Valve): Spielnamen und Cover aus dem Steam-Shop, nur zur Anzeige auf deinem PC.

Aus [Recol/DLSS-Updater](https://github.com/Recol/DLSS-Updater) (AGPL-3.0) wurde kein Code
übernommen. Die App liest nur die öffentliche Versionsliste und die Sperrliste und lädt die
Herstellerdateien; ob eine Datei echt ist, prüft sie selbst über die Windows-Signaturprüfung. Wie
Treiber-Presets und DLSS-Indikator funktionieren (NVAPI-Funktionsnummern, Setting-IDs und Werte,
Registry-Schlüssel), stammt aus einer Analyse von DLSS Updater; übernommen wurde nur dieses Wissen.

## Lizenz und Marken

Der Quelltext dieser App steht unter der [MIT-Lizenz](LICENSE). Das gilt nur für die App selbst.
Die Pakete, DLLs, Shader und Cover, die sie auf deinen PC lädt, sind nicht Teil dieses Repos und
bleiben unter den Bedingungen ihrer Autoren und Hersteller. Das Hintergrundbild der App wurde mit
ChatGPT erzeugt (siehe `app/hintergrund.png.txt`).

OptiScaler Hub ist ein nicht kommerzielles Hobbyprojekt. Es steht in keiner Verbindung zu NVIDIA,
AMD, Intel, Microsoft oder Valve und wird von ihnen weder unterstützt noch geprüft. DLSS, FSR, XeSS,
DirectStorage, Steam und die übrigen Produktnamen sind Marken ihrer Inhaber und dienen hier nur der
Beschreibung.

Benutzung auf eigene Gefahr: Die App tauscht DLLs in Spielordnern. In Spielen mit Anti-Cheat kann
das zu einer Sperre führen, und die Sperrliste deckt nicht jedes Spiel ab.
