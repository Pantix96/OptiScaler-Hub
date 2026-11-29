# Product

<!-- impeccable:product-schema 1 -->

## Platform

windows desktop (C# 5, WPF, one portable exe, no installer; not web, not mobile)

## Users

- Heute: ein Nutzer auf dem eigenen Spiele-PC. Oberfläche auf Deutsch und Englisch (Wahl beim ersten Start, umstellbar in den Einstellungen; seit 2026-11-29).
- Später: Veröffentlichung für andere PC-Spieler ist geplant (Antwort des Nutzers, 2026-11-16). Texte und Aussehen müssen für Fremde ohne Vorwissen verständlich sein.

## Job

Für jedes installierte Spiel an einer Stelle: OptiScaler F5 installieren und aktuell halten, die mitgelieferten DLSS-, Streamline-, FSR- und XeSS-Dateien mit einem Klick aktualisieren und zurückholen, Frame Generation und Bildqualität einstellen, DLSS-Presets im NVIDIA-Treiber setzen.

## Was es anders macht

Eine App statt mehrerer Werkzeuge: Sie verbindet den OptiScaler-Installer mit einem DLL-Updater und den Treiber-Presets. Vor jedem Ersetzen zeigt sie alte und neue Version, jede ersetzte Datei bleibt gesichert.

## Constraints

- Spieleliste und Spielseite (Reiter Übersicht, OptiScaler, DLSS-Dateien, Treiber, Mehr) sind die zwei Hauptflächen.
- Mindestfenster 780x520 DIP; Bedienung per Maus und vollständig per Tastatur (Tab, Pfeile, Leertaste, Enter, Esc), Fokusrahmen nur bei Tastaturfokus; Namen für UI Automation bleiben stabil (Tests hängen daran).
- Keine fremden Logos, Schriftzüge oder Bilder im Aussehen der App (NVIDIA, AMD, andere Apps). Spielcover kommen von Steam.
- Kein Code aus DLSS Updater (AGPL).

## Brand commitments

- Farben: NVIDIA-Grün und AMD-Rot als Lichtstimmung, ohne Text im Hintergrund (Vorgabe des Nutzers, 2026-11-16).
- Vorbilder für die Machart, nicht zum Kopieren: „DLSS5 Manager" und „OptiScaler Client".
- Abgelehnt vom Nutzer: zu viel Leuchten, zu überladen, zu schlicht.

## Offen

- Zeichen der App für die Veröffentlichung.
