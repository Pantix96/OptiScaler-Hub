# OptiScaler Hub

OptiScaler, DLSS, FSR und XeSS je Spiel installieren und aktuell halten.

## Download

`OptiScaler-Hub.exe` aus den [Releases](../../releases) laden, in einen beliebigen Ordner legen und
starten. Es gibt keine Installation. Die Daten liegen in `%LOCALAPPDATA%\OptiScaler-Hub`.

Die exe ist nicht signiert: Windows SmartScreen warnt beim ersten Start. Die Prüfsumme lässt sich
mit der Datei `OptiScaler-Hub.exe.sha256` aus demselben Release vergleichen:

```
Get-FileHash .\OptiScaler-Hub.exe -Algorithm SHA256
```

Der Hash muss dem Wert in der `.sha256`-Datei entsprechen. Entfernen: Schaltfläche in den
Einstellungen, danach die exe löschen.

Kein Fork: Die App enthält keinen Code von OptiScaler F5. Sie lädt dessen
offizielle Releases und installiert sie. Alle Rechte am Paket liegen bei seinen Autoren,
siehe [Quellen](#quellen).

Windows-App (WPF, deutsche Oberfläche), die für die Spiele in ihrer Liste Folgendes erledigt:

- **OptiScaler F5** installieren, aktualisieren und entfernen, mit Wahl der
  Grafik-Schnittstelle (DX12, DX11, Vulkan) und des Proxy-DLL-Namens.
- **Modell-Datei für Neural Rendering** (`nvngx_dlssnr.dll`): Die App lädt sie nie. Zulässig sind
  drei bekannte Fassungen, erkannt nur an der SHA-256 (`app/Core.Model.cs`):
  - `310.8-nvidia`: das NVIDIA-Original 310.8, für RTX 50.
  - `310.8-mod`: eine veränderte 310.8, für RTX 20, 30 und 40.
  - `310.9.16`: die bisher benutzte Fassung, als Ersatz für alle drei Reihen.

  Die Datei bekommst du nach der Anleitung von F5:
  [INSTALL-DLSSNR.md](https://github.com/janblade/OptiScaler-F5-DLSSNR-Multipass/blob/main/INSTALL-DLSSNR.md)
  (in den Einstellungen verlinkt). F5 bekommt die Fassung passend zur Grafikkarte aus dem Vorrat
  (`modell\<Kennung>\` im Datenordner) oder aus einem anderen Spiel der Liste; in den Einstellungen
  lässt sich eine Datei wählen. In den Vorrat kommt nur eine Kopie, deren Prüfsumme nach dem
  Kopieren stimmt. Eine Modell-Datei, die schon im Spielordner liegt, wird nie ersetzt; vor der
  Deinstallation von F5 kommt eine bekannte Fassung in den Vorrat, falls sie dort fehlt. Wird die
  Grafikkarte nicht erkannt, gilt die zuletzt gewählte Fassung. Die App prüft nur die SHA-256: Sie
  weiß, dass es genau eine bekannte Fassung ist, nicht, wer sie erstellt hat. Die veränderte Fassung
  trägt keine gültige NVIDIA-Signatur.
- **Fremde Installationen** erkennen und entfernen: OptiScaler, das von Hand oder mit einem anderen
  Werkzeug installiert wurde (unter jedem Proxy-Namen, als `OptiScaler.asi` oder als altes
  `nvngx.dll`), DLSS Enabler und DLSS Unlocked. Die Spielkarte nennt, was gefunden wurde;
  „Deinstallieren“ verschiebt die Dateien in die Sicherung (`.optiscaler-hub-backups\<Zeit>\altbestand`),
  nichts wird gelöscht. Spieleigene DLLs wie das `dbghelp.dll` von Windows bleiben, erkannt an der
  Versionsinfo.
- **Frame Generation** einstellen (Spielseite, Reiter OptiScaler, mit erkannten Werten und Empfehlung).
- **ReShade** erkennen, aktualisieren und zurückholen. Das Setup von reshade.me wird nur benutzt,
  wenn es unverändert ist und das ReShade-Zertifikat trägt (Fingerabdruck wie auf reshade.me
  veröffentlicht). Die Effektpakete der offiziellen ReShade-Liste kommen von ihren Autoren auf
  github.com und haben keine Prüfsumme.
- **DLL-Updates:** DLSS-, Streamline-, XeSS-, FSR- und DirectStorage-DLLs eines Spiels oder aller
  Spiele mit einem Klick auf die neueste Version bringen. Jede ersetzte Datei wird gesichert und
  lässt sich pro Spiel zurückholen. Es kommen nur Dateien mit gültiger Herstellersignatur
  (NVIDIA, Intel, AMD, Microsoft) in einen Spielordner. Spiele auf der Sperrliste (Anti-Cheat)
  und eigene Ausschlüsse werden übersprungen.
- Steam-Bibliotheken nach Spielen durchsuchen, optional im Hintergrund nach Updates sehen
  (Schalter in den Einstellungen, anfangs aus).
- **DLSS-Presets im NVIDIA-Treiber** (nur mit NVIDIA-Karte): Super Resolution, Ray Reconstruction und
  Frame Generation global (Einstellungen) oder pro Spiel (Spielseite, Reiter Treiber, die exe
  wird vorgeschlagen und lässt sich ändern). Wirkt auf jedes DLSS-Spiel, auch ohne OptiScaler; das
  Preset im Reiter OptiScaler gilt dagegen nur für OptiScaler. Zum Prüfen ohne Oberfläche:
  `OptiScaler-Hub.exe --nv-read [exe]` (nur lesend).
- **DLSS-Indikator im Spiel** an- und ausschalten (Einstellungen).

Daten (Spieleliste, Cover, Paket- und DLL-Cache) liegen in `%LOCALAPPDATA%\OptiScaler-Hub`.
Mit der Umgebungsvariable `OSHUB_HOME` nutzt die App stattdessen diesen Ordner (für Tests).

## Netzwerk und Daten

Die App hat keinen eigenen Server, kein Konto, keine Telemetrie und keine Absturzberichte. Der Autor
erhält keine Daten. Alle Abrufe gehen direkt von deinem PC an die folgenden Dienste; jeder sieht
dabei wie bei jedem Aufruf deine IP-Adresse.

| Wann | Wohin | Was wird übertragen |
|---|---|---|
| Start und jede Update-Prüfung | `api.github.com`, `raw.githubusercontent.com` | nichts über dich: neueste Releases, DLL-Liste, Sperrliste |
| Start | `reshade.me` | nichts über dich: neueste ReShade-Version |
| Start, Hinzufügen eines Spiels, „Bilder neu zuordnen“ (je Spiel ohne Steam-Nummer) | `store.steampowered.com` | der Name des Spiels, um Steam-Nummer und Cover zu finden |
| Start, je Spiel ohne Cover | `cdn.cloudflare.steamstatic.com` | die Steam-Nummer des Spiels |
| Dialog zur Steam-Zuordnung eines Spiels | `store.steampowered.com` | der vorbelegte Spielname und was du ins Suchfeld tippst |
| Installieren, Aktualisieren | `github.com`, `raw.githubusercontent.com`, `reshade.me` und die Download-Server, auf die GitHub weiterleitet | nichts über dich: Pakete, DLLs, ReShade, Effektpakete |
| Klick auf einen GitHub-Link | `github.com` (im Browser) | nichts über dich |
| Klick auf „Auf Deutsch übersetzen“ | `translate.google.com` (im Browser) | der Text der Release-Notizen |

Steam erfährt also, welche Spiele ohne Steam-Nummer in deiner Liste stehen.

Die Hintergrundprüfung ist anfangs aus. Eingeschaltet legt sie eine geplante Windows-Aufgabe für
dein Benutzerkonto an (bei der Anmeldung und alle 6 Stunden, ohne Administratorrechte), die
GitHub abfragt und nur eine Windows-Meldung zeigt, dazu das Protokoll `optiscaler-hub:` (für den
Klick auf die Meldung). Die Aufgabe zeigt auf die exe, die gerade läuft; liegt sie später woanders,
stellt der nächste Start die Aufgabe um. Der Schalter in den Einstellungen entfernt beides wieder.

Die App ist portabel: Sie läuft aus jedem Ordner, kopiert sich nicht und legt weder einen
Startmenü-Eintrag noch einen Eintrag unter „Apps“ an. Solche Reste früherer Versionen entfernt sie
beim Start. „Alle Daten und Einträge entfernen…“ in den Einstellungen (oder `--uninstall-app`)
löscht Aufgabe, Registry-Einträge und die Dateien der App im Datenordner (Spieleliste, Caches, Vorrat der Modell-Datei); fremde Dateien dort bleiben samt Ordner, die Spiele und eine exe außerhalb des Datenordners bleiben, wie sie sind. Treiber-Presets
und den DLSS-Indikator setzt es nicht zurück: vorher in den Einstellungen auf Standard stellen.

`state.json` und `log.txt` im Datenordner enthalten Spielordner-Pfade und damit oft deinen
Windows-Benutzernamen. Sie verlassen den PC nicht. Sieh sie durch, bevor du sie in einem
Fehlerbericht teilst.

## Bauen

Kein .NET SDK und kein NuGet nötig, der C#-Compiler aus .NET Framework 4 reicht:

```
cd app
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
```

Das Skript baut `OptiScaler-Hub.exe` im Hauptordner und führt danach den Selbsttest aus
(`OptiScaler-Hub.exe --selftest`, Ausgabe „Selbsttest OK").
Mit `-Version X.Y.Z` setzt es die Programmversion (Vorgabe `0.0.0`); das Release baut ein
Workflow bei einem Tag `vX.Y.Z` (`.github/workflows/release.yml`). Release-Versionen beginnen bei
1.1.0; frühere Builds trugen `1.0.<Datum>` und gelten immer als älter.

## Tests

Beide Skripte starten die App nur mit `OSHUB_HOME` auf einem Temp-Ordner und fassen keine echten
Spielordner an.

- `tests\regress.ps1`: Kommandozeilen-Regression mit echten Paketen in Wegwerf-Ordnern
  (Installieren, Update, DLL-Updates, Zurückholen). Braucht rund 8 der 60 GitHub-API-Abfragen,
  die ohne Anmeldung pro Stunde erlaubt sind.
- `tests\shots.ps1`: Oberflächen-Rauchtest über UI-Automation, speichert Screenshots nach `tests\out`.

```
powershell -NoProfile -ExecutionPolicy Bypass -File tests\regress.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File tests\shots.ps1
```

## Administratorrechte

Die App läuft ohne Administratorrechte. Nur der DLSS-Indikator braucht sie, weil der Wert
`ShowDlssIndicator` unter `HKLM\SOFTWARE\NVIDIA Corporation\Global\NGXCore` liegt: Beim Umschalten
startet die App sich selbst einmal erhöht mit `--dlss-indicator on|off`, Windows fragt nach.
Die Treiber-Presets schreibt die App ohne Erhöhung über `nvapi64.dll`; scheitert das, nennt sie den Fehler.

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

Die App erkennt fremde Installationen (OptiScaler von Hand oder aus einem anderen Werkzeug, DLSS Enabler,
DLSS Unlocked). Auf Wunsch entfernt sie sie, vor einer F5-Installation immer: Ihre Dateien kommen in die
Sicherung. Sie lädt und startet nichts davon, auch keinen fremden Uninstaller.

Die Mechanismen für Treiber-Presets und DLSS-Indikator (NVAPI-Funktionsnummern, Setting-IDs und
Werte, Registry-Schlüssel) stammen aus einer Analyse von DLSS Updater; es sind Fakten, kein übernommener Code.

Aus [Recol/DLSS-Updater](https://github.com/Recol/DLSS-Updater) (AGPL-3.0) wurde kein Code
übernommen. Die App liest nur die öffentliche Versionsliste und die Sperrliste und lädt die
Herstellerdateien; ob eine Datei echt ist, prüft sie selbst über die Windows-Signaturprüfung.

## Lizenz und Marken

Der Quelltext dieser App steht unter der [MIT-Lizenz](LICENSE). Das gilt nur für die App selbst.
Die Pakete, DLLs, Shader und Cover, die sie auf deinem PC lädt, sind nicht Teil dieses Repos und
bleiben unter den Bedingungen ihrer Autoren und Hersteller. Das Hintergrundbild der App wurde mit
ChatGPT erzeugt (siehe `app/hintergrund.png.txt`).

Dies ist ein privates, nicht kommerzielles Projekt. Es steht in keiner Verbindung zu NVIDIA, AMD,
Intel, Microsoft oder Valve und wird von ihnen weder unterstützt noch geprüft. DLSS, FSR, XeSS,
DirectStorage, Steam und die übrigen Produktnamen sind Marken ihrer Inhaber und dienen hier nur
der Beschreibung.

Benutzung auf eigene Gefahr: Die App tauscht DLLs in Spielordnern. In Spielen mit Anti-Cheat
kann das zu einer Sperre führen; die Sperrliste deckt nicht jedes Spiel ab.
