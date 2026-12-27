// Frame-Generation-Einstellungen der OptiScaler.ini außerhalb des Spiels lesen, empfehlen und schreiben.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

class FgOption
{
    public string Value, Label, Hint;
    public FgOption(string value, string label, string hint) { Value = value; Label = label; Hint = hint; }
}

class FgSetting
{
    public string Id, Label, Default; // Id = "Sektion.Schlüssel", Default = was "auto" bedeutet
    public FgOption[] Options;        // null = Zahl im Textfeld
    public string Group;              // Überschrift im Reiter Grafik; Einträge einer Gruppe stehen hintereinander
    public bool Advanced;             // nur mit „Alle Einstellungen zeigen“ (oder wenn eine Warnung daran hängt)
    public bool Append;               // fehlt der Schlüssel, schreibt FgWrite ihn ans Ende seiner Sektion (F5 legt ihn erst beim Speichern im Overlay an)
}

class FgProbe
{
    public string Gpu = "", Gen = ""; // Gen: RTX50, RTX40, RTX30, RTX20, AMD, Intel oder leer
    public bool GameDlssg, GameFsrFg, GameUpscaler;
    public bool OutDlssg, OutFsrFg, OutXeFg, Nukems, Arturs, MfgUnlock, NrDll;
    public bool F5Low, XeFgLib; // OptiScaler\plugins\f5low.dll und libxess_fg.dll, beides braucht die Ausgabe F5Low
    public bool ReflexIni; // die INI kennt „Reflex erzwingen“ (fakenvapi.ForceReflex); ältere Builds nicht
    public bool F5LowIni; // die INI kennt F5Low; ältere F5-Builds nicht, dort wird F5Low weder angeboten noch empfohlen
    public bool Nr; // Neural Rendering von F5 ist in der INI an
    public int Hz; // Bildwiederholrate des Hauptmonitors, 0 = unbekannt
    public bool DlssFgCapable { get { return Gen == "RTX50" || Gen == "RTX40"; } }
}

class FgTip
{
    public Dictionary<string, string> Values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public List<string> Reasons = new List<string>();
}

static partial class Core
{
    // Wird beim ersten Zugriff gebaut, also nach dem Setzen von Lang.En.
    static FgSetting[] fgSettings;
    public static FgSetting[] FgSettings { get { return fgSettings ?? (fgSettings = BuildFgSettings()); } }

    // Werte und Texte nach den Kommentaren der OptiScaler.ini
    static FgSetting[] BuildFgSettings()
    {
        // ältere OptiScaler-Builds: DLSSG.AdaMfgUnlock, F5: MFGUnlock.RTX40
        var unlockOptions = new[]
        {
            new FgOption("false", Lang.T("Aus", "Off"), Lang.T("RTX 40 bleibt bei DLSS-FG 2X.", "RTX 40 stays at DLSS-FG 2X.")),
            new FgOption("true", Lang.T("Ein", "On"), Lang.T("Experimentell: 3X bis 6X auf RTX 40. Gilt nach Neustart des Spiels. Nie zusammen mit einem externen MFG-Unlocker.", "Experimental: 3X to 6X on RTX 40. Applies after the game restarts. Never use it together with an external MFG unlocker.")),
        };
        return new[]
        {
        new FgSetting { Id = "FrameGen.Enabled", Label = Lang.T("Zwischenbilder erzeugen", "Generate in-between frames"), Default = "false", Group = "Frame Generation", Options = new[]
        {
            new FgOption("true", Lang.T("Ein", "On"), Lang.T("OptiScaler erzeugt Zwischenbilder.", "OptiScaler generates in-between frames.")),
            new FgOption("false", Lang.T("Aus", "Off"), Lang.T("OptiScaler erzeugt keine Zwischenbilder. Eigenes DLSS-FG des Spiels bleibt davon unberührt.", "OptiScaler generates no in-between frames. The game's own DLSS-FG is not affected.")),
        } },
        // überlässt FG dem Spiel oder einem externen Unlocker, dann wirkt keine FG-Einstellung von OptiScaler
        new FgSetting { Id = "FrameGen.External", Label = Lang.T("Externe Frame Generation / MFG-Unlocker", "External Frame Generation / MFG unlocker"), Default = "false", Group = "Frame Generation", Advanced = true, Options = new[]
        {
            new FgOption("false", Lang.T("Aus", "Off"), Lang.T("OptiScaler steuert Frame Generation selbst, mit den Einstellungen hier.", "OptiScaler controls Frame Generation itself, using the settings here.")),
            new FgOption("true", Lang.T("Ein", "On"), Lang.T("Frame Generation bleibt beim Spiel oder einem externen MFG-Unlocker. Die Frame-Generation-Einstellungen hier wirken dann nicht. Gilt nach Neustart des Spiels.", "Frame Generation stays with the game or an external MFG unlocker. The Frame Generation settings here then have no effect. Applies after the game restarts.")),
        } },
        new FgSetting { Id = "FrameGen.FGInput", Label = Lang.T("Quelle – woher FG die Bilder nimmt", "Source – where FG gets its frames"), Default = "nofg", Group = "Frame Generation", Advanced = true, Options = new[]
        {
            new FgOption("nofg", Lang.T("Keine", "None"), Lang.T("OptiScaler holt keine Bilddaten für FG.", "OptiScaler fetches no image data for FG.")),
            new FgOption("dlssg", Lang.T("DLSS-FG des Spiels", "Game's DLSS-FG"), Lang.T("Beste Quelle: liefert Bilder ohne HUD, dadurch kein UI-Flackern. Nur Spiele mit DLSS-FG (Streamline).", "Best source: delivers frames without the HUD, so the UI does not flicker. Only for games with DLSS-FG (Streamline).")),
            new FgOption("fsrfg", Lang.T("FSR-FG des Spiels", "Game's FSR-FG"), Lang.T("Gute Quelle mit Bildern ohne HUD. Nur Spiele mit FSR 3.1/4 Frame Generation.", "Good source with frames without the HUD. Only for games with FSR 3.1/4 Frame Generation.")),
            new FgOption("fsrfg30", Lang.T("FSR 3.0-FG des Spiels", "Game's FSR 3.0 FG"), Lang.T("Für Spiele mit dem älteren FSR 3.0 Frame Generation.", "For games with the older FSR 3.0 Frame Generation.")),
            new FgOption("nvngxfg", Lang.T("DLSS-FG über Nvngx", "DLSS-FG via Nvngx"), Lang.T("Spiel muss DLSS-FG haben. Nur zusammen mit einem Ersatz (Nukems, Arturs, FFX).", "The game must have DLSS-FG. Only together with a replacement (Nukems, Arturs, FFX).")),
            new FgOption("upscaler", Lang.T("Upscaler", "Upscaler"), Lang.T("Geht in jedem Spiel mit DLSS, FSR oder XeSS. Die Spiel-UI kann flackern: dann im Overlay HUDFix einschalten.", "Works in any game with DLSS, FSR or XeSS. The game UI may flicker: if so, turn on HUDFix in the overlay.")),
        } },
        new FgSetting { Id = "FrameGen.FGOutput", Label = Lang.T("Ausgabe – welche FG-Technik die Zwischenbilder erzeugt", "Output – which FG technology generates the in-between frames"), Default = "nofg", Group = "Frame Generation", Options = new[]
        {
            new FgOption("nofg", Lang.T("Keine", "None"), Lang.T("Kein Frame Generation durch OptiScaler.", "No Frame Generation by OptiScaler.")),
            new FgOption("dlssg", Lang.T("DLSS-FG", "DLSS-FG"), Lang.T("NVIDIA DLSS Frame Generation. Beste Qualität und Latenz, ab Werk nur RTX 40/50. Andere GPUs brauchen einen Ersatz.", "NVIDIA DLSS Frame Generation. Best quality and latency, only RTX 40/50 out of the box. Other GPUs need a replacement.")),
            new FgOption("f5low", Lang.T("F5Low", "F5Low"), Lang.T("Eigene Frame Generation von OptiScaler F5, bis 6X mit niedriger Latenz. Nur NVIDIA. Im Spiel: Upscaler an, eigenes FG aus, Reflex an, V-Sync aus. Gilt nach Neustart des Spiels.", "OptiScaler F5's own Frame Generation, up to 6X with low latency. NVIDIA only. In the game: upscaler on, the game's own FG off, Reflex on, V-Sync off. Applies after the game restarts.")),
            new FgOption("fsrfg", Lang.T("FSR-FG", "FSR-FG"), Lang.T("AMD FSR Frame Generation, läuft auf jeder Grafikkarte.", "AMD FSR Frame Generation, runs on any graphics card.")),
            new FgOption("xefg", Lang.T("XeSS-FG", "XeSS-FG"), Lang.T("Intel XeSS Frame Generation, läuft auf jeder Grafikkarte.", "Intel XeSS Frame Generation, runs on any graphics card.")),
        } },
        new FgSetting { Id = "F5Low.FrameGenerator", Label = Lang.T("F5Low-Technik", "F5Low technology"), Default = "xefg_tensor", Group = "Frame Generation", Advanced = true, Options = new[]
        {
            new FgOption("xefg_tensor", Lang.T("XeFG auf Tensor-Kernen", "XeFG on tensor cores"), Lang.T("Standard. Die Tensor-Kerne der NVIDIA-Karte rechnen die Zwischenbilder.", "Default. The NVIDIA card's tensor cores compute the in-between frames.")),
            new FgOption("dlssg", Lang.T("DLSS-FG", "DLSS-FG"), Lang.T("NVIDIAs DLSS-FG, von F5Low getaktet. Braucht eine RTX-Karte und die Streamline-Dateien von OptiScaler.", "NVIDIA's DLSS-FG, paced by F5Low. Needs an RTX card and OptiScaler's Streamline files.")),
            new FgOption("intel", Lang.T("Intel XeFG", "Intel XeFG"), Lang.T("Intels eigenes XeFG, von F5Low getaktet, bis 6X.", "Intel's own XeFG, paced by F5Low, up to 6X.")),
        } },
        new FgSetting { Id = "FrameGen.FGNvngxReplacement", Label = Lang.T("DLSS-FG-Ersatz", "DLSS-FG replacement"), Default = "None", Group = "Frame Generation", Advanced = true, Options = new[]
        {
            new FgOption("None", Lang.T("Keiner", "None"), Lang.T("Echtes DLSS-FG von NVIDIA.", "Real DLSS-FG from NVIDIA.")),
            new FgOption("Nukems", Lang.T("Nukems", "Nukems"), Lang.T("Ersetzt DLSS-FG durch FSR 3 FG (2X). Für GPUs ohne DLSS-FG.", "Replaces DLSS-FG with FSR 3 FG (2X). For GPUs without DLSS-FG.")),
            new FgOption("Arturs", Lang.T("Arturs", "Arturs"), Lang.T("DLSS Enabler: FSR 3 mit Multi-Frame-Generation (3X und mehr).", "DLSS Enabler: FSR 3 with Multi-Frame Generation (3X and more).")),
            new FgOption("FFX", Lang.T("FFX", "FFX"), Lang.T("FSR 3 oder 4 Frame Generation über die AMD-Bibliothek.", "FSR 3 or 4 Frame Generation through the AMD library.")),
            new FgOption("Combo", Lang.T("Combo", "Combo"), Lang.T("FFX für das mittlere Bild, DLSS Enabler für den Rest. Für 4X und 6X mit FSR 4.", "FFX for the middle frame, DLSS Enabler for the rest. For 4X and 6X with FSR 4.")),
        } },
        new FgSetting { Id = "DLSSG.AdaMfgUnlock", Label = Lang.T("MFG-Unlock für RTX 40", "MFG unlock for RTX 40"), Default = "false", Group = "Frame Generation", Options = unlockOptions },
        new FgSetting { Id = "MFGUnlock.RTX40", Label = Lang.T("MFG-Unlock für RTX 40", "MFG unlock for RTX 40"), Default = "false", Group = "Frame Generation", Options = unlockOptions },
        // ältere OptiScaler-Builds: lädt dlssg_sm86 nach und schaltet dabei External ein (AmpereMfgMode=External)
        new FgSetting { Id = "DLSSG.AmpereMfgUnlock", Label = Lang.T("MFG-Unlock für RTX 20/30", "MFG unlock for RTX 20/30"), Default = "false", Group = "Frame Generation", Options = new[]
        {
            new FgOption("false", Lang.T("Aus", "Off"), Lang.T("Kein MFG-Unlock für RTX 20/30.", "No MFG unlock for RTX 20/30.")),
            new FgOption("true", Lang.T("Ein", "On"), Lang.T("Experimentell, nur RTX 20 und 30: schaltet External ein, das Spiel steuert dann FG. Gilt nach Neustart des Spiels. Nie zusammen mit dem MFG-Unlock für RTX 40 oder einem externen MFG-Unlocker.", "Experimental, RTX 20 and 30 only: turns External on, so the game then controls FG. Applies after the game restarts. Never use it together with the MFG unlock for RTX 40 or an external MFG unlocker.")),
        } },
        new FgSetting { Id = "MFGUnlock.RTX2030", Label = Lang.T("MFG-Unlock für RTX 20/30", "MFG unlock for RTX 20/30"), Default = "false", Group = "Frame Generation", Options = new[]
        {
            new FgOption("false", Lang.T("Aus", "Off"), Lang.T("RTX 20 und 30 bleiben ohne DLSS-FG.", "RTX 20 and 30 stay without DLSS-FG.")),
            new FgOption("detect", Lang.T("Automatisch", "Automatic"), Lang.T("Experimentell: wie „Ein“, wirkt aber nur auf RTX 20 und 30. Gilt nach Neustart des Spiels. Nie zusammen mit einem externen MFG-Unlocker.", "Experimental: like “On”, but only acts on RTX 20 and 30. Applies after the game restarts. Never use it together with an external MFG unlocker.")),
            new FgOption("true", Lang.T("Ein", "On"), Lang.T("Experimentell: DLSS-FG mit bis zu 6X auf RTX 20 und 30, wirkt laut F5 auch auf RTX 40. Gilt nach Neustart des Spiels. Nie zusammen mit einem externen MFG-Unlocker.", "Experimental: DLSS-FG with up to 6X on RTX 20 and 30; according to F5 it also acts on RTX 40. Applies after the game restarts. Never use it together with an external MFG unlocker.")),
        } },
        new FgSetting { Id = "DLSSG.InterpolationCount", Label = Lang.T("DLSS-FG-Faktor", "DLSS-FG factor"), Default = "1", Group = "Frame Generation", Options = new[]
        {
            new FgOption("1", Lang.T("2X", "2X"), Lang.T("Ein Zwischenbild je echtem Bild. Die wenigsten Artefakte, die geringste Latenz.", "One in-between frame per real frame. Fewest artifacts, lowest latency.")),
            new FgOption("2", Lang.T("3X", "3X"), Lang.T("Zwei Zwischenbilder. Ab etwa 60 FPS ohne FG gut nutzbar.", "Two in-between frames. Works well from about 60 FPS without FG.")),
            new FgOption("3", Lang.T("4X", "4X"), Lang.T("Drei Zwischenbilder. Für sehr schnelle Monitore (240 Hz und mehr).", "Three in-between frames. For very fast monitors (240 Hz and above).")),
            new FgOption("4", Lang.T("5X", "5X"), Lang.T("Vier Zwischenbilder. Nur mit Ersatz oder Unlock.", "Four in-between frames. Only with a replacement or unlock.")),
            new FgOption("5", Lang.T("6X", "6X"), Lang.T("Fünf Zwischenbilder. Nur mit Ersatz oder Unlock.", "Five in-between frames. Only with a replacement or unlock.")),
        } },
        new FgSetting { Id = "XeFG.InterpolationCount", Label = Lang.T("XeSS-FG- und F5Low-Faktor", "XeSS-FG and F5Low factor"), Default = "1", Group = "Frame Generation", Options = new[]
        {
            new FgOption("1", Lang.T("2X", "2X"), Lang.T("Ein Zwischenbild. Die wenigsten Artefakte.", "One in-between frame. Fewest artifacts.")),
            new FgOption("2", Lang.T("3X", "3X"), Lang.T("Zwei Zwischenbilder.", "Two in-between frames.")),
            new FgOption("3", Lang.T("4X", "4X"), Lang.T("Drei Zwischenbilder. Mit F5Low gibt es im OptiScaler-Overlay auch 5X und 6X.", "Three in-between frames. With F5Low the OptiScaler overlay also offers 5X and 6X.")),
        } },
        new FgSetting { Id = "DLSSG.Preset", Label = Lang.T("DLSS-FG-Modell", "DLSS-FG model"), Default = "auto", Group = "Frame Generation", Advanced = true, Options = new[]
        {
            new FgOption("auto", Lang.T("Wie im Treiber", "As in the driver"), Lang.T("Standard. Es gilt das Preset aus dem NVIDIA-Treiberprofil.", "Default. The preset from the NVIDIA driver profile applies.")),
            new FgOption("A", Lang.T("A: Standard", "A: Default"), Lang.T("Das normale Modell. Gilt beim nächsten Spielstart.", "The normal model. Applies the next time you start the game.")),
            new FgOption("B", Lang.T("B: Menüs schonen", "B: UI focus"), Lang.T("Achtet mehr darauf, dass Menüs und Anzeigen sauber bleiben. Gilt beim nächsten Spielstart.", "Takes more care to keep menus and HUD clean. Applies the next time you start the game.")),
            new FgOption("C", Lang.T("C: FG Lite", "C: FG Lite"), Lang.T("Schneller, etwas schlechtere Qualität. Braucht nvngx_dlssg.dll 310.9.16 oder neuer. Gilt beim nächsten Spielstart.", "Faster, slightly lower quality. Needs nvngx_dlssg.dll 310.9.16 or newer. Applies the next time you start the game.")),
        } },
        new FgSetting { Id = "FrameGen.MotionSource", Label = Lang.T("Bewegung für die Zwischenbilder", "Motion for the in-between frames"), Default = "game", Group = "Frame Generation", Advanced = true, Options = new[]
        {
            new FgOption("game", Lang.T("Aus dem Spiel", "From the game"), Lang.T("Standard. Nimmt die Bewegungsdaten des Spiels.", "Default. Uses the game's motion data.")),
            new FgOption("optical", Lang.T("Aus dem fertigen Bild", "From the finished picture"), Lang.T("Misst die Bewegung im fertigen Bild, kostet etwa 1 ms. Probieren, wenn Zwischenbilder reißen oder schmieren. Nur DirectX 12.", "Measures the motion in the finished picture, costs about 1 ms. Try it when in-between frames tear or smear. DirectX 12 only.")),
        } },
        new FgSetting { Id = "OptiFG.HUDFix", Label = Lang.T("HUD-Korrektur", "HUD fix"), Default = "false", Group = "Frame Generation", Options = new[]
        {
            new FgOption("false", Lang.T("Aus", "Off"), Lang.T("Standard.", "Default.")),
            new FgOption("true", Lang.T("Ein", "On"), Lang.T("Einschalten, wenn Menüs oder Anzeigen im Spiel flackern. Kann abstürzen, vor allem mit Async.", "Turn it on if menus or the HUD flicker in the game. Can crash, especially with Async.")),
        } },
        new FgSetting { Id = "Hotfix.DisableOverlays", Label = Lang.T("Steam-Overlay und Steam Input", "Steam overlay and Steam Input"), Default = "auto", Group = "Frame Generation", Advanced = true, Options = new[]
        {
            new FgOption("auto", Lang.T("Automatisch", "Automatic"), Lang.T("Standard. OptiScaler blockiert beides nur bei Quelle „Upscaler“.", "Default. OptiScaler blocks both only with the source “Upscaler”.")),
            new FgOption("false", Lang.T("Erlauben", "Allow"), Lang.T("Beides bleibt an, auch das Epic-Overlay. Mit Frame Generation kann das Spiel dadurch instabil werden.", "Both stay on, and so does the Epic overlay. With Frame Generation this can make the game unstable.")),
            new FgOption("true", Lang.T("Blockieren", "Block"), Lang.T("Beides ist aus, auch das Epic-Overlay. Controller, die Steam Input brauchen, reagieren im Spiel nicht.", "Both are off, and so is the Epic overlay. Controllers that need Steam Input do not respond in the game.")),
        } },
        new FgSetting { Id = "Framerate.FramerateLimit", Label = Lang.T("FPS-Limit", "FPS limit"), Default = "0", Group = Lang.T("Leistung und Latenz", "Performance and latency") },
        new FgSetting { Id = "fakenvapi.ForceReflex", Label = Lang.T("Reflex erzwingen", "Force Reflex"), Default = "0", Group = Lang.T("Leistung und Latenz", "Performance and latency"), Options = new[]
        {
            new FgOption("0", Lang.T("Wie im Spiel", "As in the game"), Lang.T("Standard. Reflex folgt der Einstellung im Spiel.", "Default. Reflex follows the setting in the game.")),
            new FgOption("2", Lang.T("Immer an", "Always on"), Lang.T("Für Spiele ohne eigenen Reflex-Schalter und für Spiele mit FPS-Limit, in denen Reflex aus ist. Senkt dort die Latenz deutlich, vor allem mit XeFG und F5Low.", "For games without their own Reflex switch, and for games with an FPS limit where Reflex is off. Lowers latency a lot there, especially with XeFG and F5Low.")),
            new FgOption("1", Lang.T("Immer aus", "Always off"), Lang.T("Schaltet Reflex ab. Nur zur Fehlersuche.", "Turns Reflex off. Only for troubleshooting.")),
        } },
        new FgSetting { Id = "Framerate.LowLatencyInput", Label = Lang.T("Wer die Latenz senkt", "Who lowers latency"), Default = "auto", Group = Lang.T("Leistung und Latenz", "Performance and latency"), Advanced = true, Options = new[]
        {
            new FgOption("auto", Lang.T("Automatisch", "Automatic"), Lang.T("Standard. Reflex des Spiels; ohne eigenes Reflex übernimmt OptiScaler, solange XeFG, FSR-FG oder Optical F5Low läuft.", "Default. The game's Reflex; without one, OptiScaler takes over while XeFG, FSR-FG or Optical F5Low runs.")),
            new FgOption("game", Lang.T("Nur das Spiel", "Only the game"), Lang.T("Nur das Reflex des Spiels. OptiScaler hält sich heraus.", "Only the game's Reflex. OptiScaler stays out.")),
            new FgOption("optiscaler", Lang.T("OptiScaler", "OptiScaler"), Lang.T("OptiScaler übernimmt in jedem Spiel ohne eigenes Reflex.", "OptiScaler takes over in any game without its own Reflex.")),
            new FgOption("off", Lang.T("Aus", "Off"), Lang.T("Keine niedrige Latenz. Nicht mit DLSS-FG, das braucht Reflex.", "No low latency. Not with DLSS-FG, which needs Reflex.")),
        } },
        new FgSetting { Id = "XeFG.LowLatencyOutput", Label = Lang.T("Latenz-Technik bei XeFG und F5Low", "Latency technology with XeFG and F5Low"), Default = "xell", Group = Lang.T("Leistung und Latenz", "Performance and latency"), Advanced = true, Options = new[]
        {
            new FgOption("xell", Lang.T("XeLL", "XeLL"), Lang.T("Standard. Intels XeLL senkt die Latenz.", "Default. Intel's XeLL lowers latency.")),
            new FgOption("reflex", Lang.T("Reflex", "Reflex"), Lang.T("NVIDIA Reflex über den Treiber. Nur NVIDIA. Mit „Reflex erzwingen“ bleibt XeLL in Gebrauch.", "NVIDIA Reflex through the driver. NVIDIA only. With “Force Reflex” set, XeLL stays in use.")),
            new FgOption("antilag2", Lang.T("Anti-Lag 2", "Anti-Lag 2"), Lang.T("AMD Anti-Lag 2. Nur AMD. Mit „Reflex erzwingen“ bleibt XeLL in Gebrauch.", "AMD Anti-Lag 2. AMD only. With “Force Reflex” set, XeLL stays in use.")),
        } },
        new FgSetting { Id = "Framerate.FrameCapOnly", Label = Lang.T("FPS-Limit vor der Eingabe", "FPS limit before input"), Default = "false", Group = Lang.T("Leistung und Latenz", "Performance and latency"), Advanced = true, Options = new[]
        {
            new FgOption("false", Lang.T("Aus", "Off"), Lang.T("Standard.", "Default.")),
            new FgOption("true", Lang.T("Ein", "On"), Lang.T("Wartet für das FPS-Limit kurz bevor das Spiel die Eingabe liest. Nur nehmen, wenn Anti-Lag 2, XeLL oder LatencyFlex Probleme machen. Nicht mit XeFG und nicht, wo NVIDIA Reflex läuft. Wirkt nur mit FPS-Limit.", "Waits for the FPS limit just before the game reads input. Only use it if Anti-Lag 2, XeLL or LatencyFlex cause problems. Not with XeFG, and not where NVIDIA Reflex runs. Only works with an FPS limit.")),
        } },
        // DlssNr.Enabled: F5
        new FgSetting { Id = "DlssNr.Enabled", Label = Lang.T("Neural Rendering (DLSS 5)", "Neural Rendering (DLSS 5)"), Default = "false", Group = Lang.T("Bildqualität", "Image quality"), Options = new[]
        {
            new FgOption("false", Lang.T("Aus", "Off"), Lang.T("Kein Neural Rendering durch OptiScaler.", "No Neural Rendering by OptiScaler.")),
            new FgOption("true", Lang.T("Ein", "On"), Lang.T("Erzeugt zusätzliche Details im hochskalierten Bild. Inoffiziell, braucht nvngx_dlssnr.dll (lädt die App bei der Installation, siehe Einstellungen) und einen aktuellen NVIDIA-Treiber.", "Adds extra detail to the upscaled image. Unofficial, needs nvngx_dlssnr.dll (the app downloads it when installing, see Settings) and a current NVIDIA driver.")),
        } },
        new FgSetting { Id = "Upscalers.Dx12Upscaler", Label = Lang.T("Upscaler (DirectX 12)", "Upscaler (DirectX 12)"), Default = "auto", Group = Lang.T("Bildqualität", "Image quality"), Options = new[]
        {
            new FgOption("auto", Lang.T("Automatisch", "Automatic"), Lang.T("DLSS auf passenden NVIDIA-Karten, sonst FSR 4 wo möglich, sonst XeSS.", "DLSS on suitable NVIDIA cards, otherwise FSR 4 where possible, otherwise XeSS.")),
            new FgOption("dlss", Lang.T("DLSS", "DLSS"), Lang.T("NVIDIA DLSS. Nur RTX-Karten.", "NVIDIA DLSS. RTX cards only.")),
            new FgOption("ffx", Lang.T("FSR", "FSR"), Lang.T("AMD FSR 2.3, 3.1 oder 4. FSR 4 nur auf passenden AMD-Karten.", "AMD FSR 2.3, 3.1 or 4. FSR 4 only on suitable AMD cards.")),
            new FgOption("xess", Lang.T("XeSS", "XeSS"), Lang.T("Intel XeSS, läuft auf jeder Grafikkarte.", "Intel XeSS, runs on any graphics card.")),
        } },
        new FgSetting { Id = "DLSS.RenderPresetForAll", Label = Lang.T("DLSS-Preset", "DLSS preset"), Default = "0", Group = Lang.T("Bildqualität", "Image quality"), Options = new[]
        {
            new FgOption("0", Lang.T("Standard", "Default"), Lang.T("DLSS wählt das Preset selbst.", "DLSS picks the preset itself.")),
            new FgOption("11", Lang.T("K", "K"), Lang.T("Preset K für alle Qualitätsstufen.", "Preset K for all quality levels.")),
            new FgOption("12", Lang.T("L", "L"), Lang.T("Preset L für alle Qualitätsstufen. Braucht eine aktuelle DLSS-Version.", "Preset L for all quality levels. Needs a current DLSS version.")),
            new FgOption("13", Lang.T("M", "M"), Lang.T("Preset M für alle Qualitätsstufen. Braucht eine aktuelle DLSS-Version.", "Preset M for all quality levels. Needs a current DLSS version.")),
        } },
        new FgSetting { Id = "CAS.Enabled", Label = Lang.T("Nachschärfen", "Sharpening"), Default = "false", Group = Lang.T("Bildqualität", "Image quality"), Options = new[]
        {
            new FgOption("false", Lang.T("Aus", "Off"), Lang.T("Standard. OptiScaler schärft nicht nach.", "Default. OptiScaler does not sharpen.")),
            new FgOption("true", Lang.T("Ein", "On"), Lang.T("Schärft das Bild mit AMD RCAS nach. Die Stärke wählst du darunter.", "Sharpens the picture with AMD RCAS. Pick the strength below.")),
        } },
        new FgSetting { Id = "Sharpness.Sharpness", Label = Lang.T("Stärke des Nachschärfens", "Sharpening strength"), Default = "0.4", Group = Lang.T("Bildqualität", "Image quality"), Options = new[]
        {
            new FgOption("0.2", Lang.T("Leicht", "Light"), Lang.T("Kaum sichtbar, für ein ruhiges Bild.", "Barely visible, for a calm picture.")),
            new FgOption("0.4", Lang.T("Mittel", "Medium"), Lang.T("Standard.", "Default.")),
            new FgOption("0.6", Lang.T("Stark", "Strong"), Lang.T("Deutlich schärfer, feine Muster können flimmern.", "Clearly sharper, fine patterns may shimmer.")),
            new FgOption("0.8", Lang.T("Sehr stark", "Very strong"), Lang.T("Kann Kanten überzeichnen.", "Can over-draw edges.")),
        } },
        new FgSetting { Id = "HDR.Enabled", Label = Lang.T("HDR für SDR-Spiele", "HDR for SDR games"), Default = "false", Group = Lang.T("Bildqualität", "Image quality"), Advanced = true, Options = new[]
        {
            new FgOption("false", Lang.T("Aus", "Off"), Lang.T("Standard.", "Default.")),
            new FgOption("true", Lang.T("Ein", "On"), Lang.T("Macht aus dem SDR-Bild eines Spiels ein HDR-Bild. Nur DirectX 11 und 12, Windows-HDR muss an sein. Gilt beim nächsten Spielstart.", "Turns a game's SDR picture into HDR. DirectX 11 and 12 only, Windows HDR must be on. Applies the next time you start the game.")),
        } },
        // Neural Rendering von F5: Werte und Texte nach der OptiScaler.ini und dem Overlay von F5 v0.1.42
        new FgSetting { Id = "DlssNr.NativeDepthFinder", Label = Lang.T("Tiefe des Spiels nutzen", "Use the game's depth"), Default = "false", Group = "Neural Rendering", Advanced = true, Options = new[]
        {
            new FgOption("false", Lang.T("Aus", "Off"), Lang.T("Optical F5Low schätzt die Bewegung nur aus dem fertigen Bild.", "Optical F5Low estimates motion from the finished picture only.")),
            new FgOption("true", Lang.T("Ein", "On"), Lang.T("Bessere Bewegung und Bildqualität mit Optical F5Low, dem Weg für Spiele ohne eigenes DLSS, FSR oder XeSS. Gilt nach Neustart des Spiels.", "Better motion and image quality with Optical F5Low, the route for games without their own DLSS, FSR or XeSS. Applies after a game restart.")),
        } },
        new FgSetting { Id = "DlssNr.DetailReuse", Label = Lang.T("Details zwischen Bildern weiterverwenden", "Reuse detail between frames"), Default = "false", Group = "Neural Rendering", Advanced = true, Options = new[]
        {
            new FgOption("false", Lang.T("Aus", "Off"), Lang.T("Das Modell rechnet jedes Bild neu.", "The model runs on every frame.")),
            new FgOption("true", Lang.T("Ein", "On"), Lang.T("Experimentell. Das Modell rechnet seltener, dazwischen wandert sein letztes Detail mit der Bewegung mit. Spart etwa die Hälfte der NR-Rechenzeit und kann Flimmern in Bewegung beruhigen; Details ziehen etwas nach. Am besten mit 1 Durchgang.", "Experimental. The model runs less often; in between, its last detail moves along with the motion. Saves about half of NR's GPU time and can calm flicker in motion; detail trails a little. Best with 1 pass.")),
        } },
        new FgSetting { Id = "DlssNr.DetailReuseInterval", Label = Lang.T("Modell rechnet", "Model runs"), Default = "2", Group = "Neural Rendering", Advanced = true, Options = new[]
        {
            new FgOption("2", Lang.T("Jedes 2. Bild", "Every other frame"), Lang.T("Die Hälfte der Bilder rechnet das Modell.", "The model runs on half the frames.")),
            new FgOption("3", Lang.T("Jedes 3. Bild", "Every 3rd frame"), Lang.T("Ein Drittel der Bilder: spart mehr, Details ziehen bei Bewegung mehr nach.", "A third of the frames: saves more, detail trails more in motion.")),
        } },
        new FgSetting { Id = "DlssNr.DetailReuseSpread", Label = Lang.T("Neue Details glätten", "Smooth the model's frames"), Default = "0", Group = "Neural Rendering", Advanced = true, Options = new[]
        {
            new FgOption("0", Lang.T("Automatisch", "Automatic"), Lang.T("Bei jedem 2. Bild aus, bei jedem 3. Bild über 3 Bilder.", "Off at every other frame, over 3 frames at every 3rd frame.")),
            new FgOption("1", Lang.T("Aus", "Off"), Lang.T("Neue Details erscheinen sofort; das Licht kann im Takt des Modells pulsieren.", "New detail appears at once; the light can pulse at the model's rate.")),
            new FgOption("2", Lang.T("Über 2 Bilder", "Over 2 frames"), Lang.T("Neue Details blenden über 2 Bilder ein.", "New detail fades in over 2 frames.")),
            new FgOption("3", Lang.T("Über 3 Bilder", "Over 3 frames"), Lang.T("Über 3 Bilder, nur bei jedem 3. Bild; sonst wirkt es wie 2.", "Over 3 frames, only at every 3rd frame; otherwise it acts like 2.")),
        } },
        new FgSetting { Id = "DlssNr.Transfer", Label = Lang.T("Upscale-Modus", "Upscale mode"), Default = "1", Append = true, Group = "Neural Rendering", Advanced = true, Options = new[]
        {
            new FgOption("0", Lang.T("Classic", "Classic"), Lang.T("Vergrößert das ganze Ergebnis. Wirkt nur unter 100 % Modell-Auflösung.", "Enlarges the whole output. Only matters below 100% model resolution.")),
            new FgOption("1", Lang.T("Matched residual", "Matched residual"), Lang.T("Standard. Vergrößert nur die Änderungen von NR: weniger Unschärfe und Farbverschiebung. Wirkt nur unter 100 % Modell-Auflösung.", "Default. Enlarges only NR's changes: less blur and colour shift. Only matters below 100% model resolution.")),
            new FgOption("2", Lang.T("NVIDIA residual", "NVIDIA residual"), Lang.T("Nur die Änderungen, auf NVIDIAs Art. Wirkt nur unter 100 % Modell-Auflösung.", "Only the changes, NVIDIA's way. Only matters below 100% model resolution.")),
            new FgOption("11", Lang.T("Superior Scaling", "Superior Scaling"), Lang.T("Beruhigt NR über die Zeit mit einem eigenen DLSS-Durchlauf, auch bei 100 %. Braucht DLSS über NGX, kostet etwas Leistung.", "Steadies NR over time with its own DLSS pass, also at 100%. Needs DLSS through NGX and costs some performance.")),
        } },
        new FgSetting { Id = "DlssNr.SuperiorScalingPreset", Label = Lang.T("DLSS für Superior Scaling", "DLSS for Superior Scaling"), Default = "1", Append = true, Group = "Neural Rendering", Advanced = true, Options = new[]
        {
            new FgOption("1", Lang.T("CNN", "CNN"), Lang.T("Standard und Empfehlung von F5.", "Default and F5's recommendation.")),
            new FgOption("11", Lang.T("Transformer", "Transformer"), Lang.T("DLSS-Preset K. Kostet mehr Leistung.", "DLSS preset K. Costs more performance.")),
            new FgOption("0", Lang.T("Ohne DLSS", "No DLSS"), Lang.T("Nur die Skalierung, ohne Beruhigung über die Zeit.", "Scaling only, without steadying over time.")),
        } },
        new FgSetting { Id = "DlssNr.Preset", Label = Lang.T("NR-Modell", "NR model"), Default = "0", Group = "Neural Rendering", Advanced = true, Options = new[]
        {
            new FgOption("0", Lang.T("Automatisch", "Automatic"), Lang.T("Standard. Die DLL wählt das Modell.", "Default. The DLL picks the model.")),
            new FgOption("1", Lang.T("A: Hauptmodell", "A: main model"), Lang.T("Das große Modell.", "The large model.")),
            new FgOption("2", Lang.T("B: kleines Modell", "B: small model"), Lang.T("Etwa die halbe Rechenzeit, etwas weicher. Nur mit 310.9-DLLs.", "About half the GPU time, a little softer. Only with 310.9 DLLs.")),
        } },
        new FgSetting { Id = "DlssNr.Passes", Label = Lang.T("Durchgänge", "Passes"), Default = "1", Group = "Neural Rendering", Options = new[]
        {
            new FgOption("1", Lang.T("1", "1"), Lang.T("Normal.", "Normal.")),
            new FgOption("2", Lang.T("2", "2"), Lang.T("Stärkerer Effekt, kostet doppelt so viel Rechenzeit.", "Stronger effect, costs twice the GPU time.")),
            new FgOption("3", Lang.T("3", "3"), Lang.T("Noch stärker, kostet dreimal so viel Rechenzeit.", "Stronger still, costs three times the GPU time.")),
        } },
        new FgSetting { Id = "DlssNr.WorkingScale", Label = Lang.T("Modell-Auflösung", "Model resolution"), Default = "1.0", Group = "Neural Rendering", Options = new[]
        {
            new FgOption("0.5", Lang.T("50 %", "50%"), Lang.T("Ein Viertel der Rechenzeit, weniger feine Details.", "A quarter of the GPU time, less fine detail.")),
            new FgOption("0.75", Lang.T("75 %", "75%"), Lang.T("Gut die Hälfte der Rechenzeit.", "A little over half the GPU time.")),
            new FgOption("1.0", Lang.T("100 %", "100%"), Lang.T("Standard. Das Modell rechnet in voller Größe.", "Default. The model works at full size.")),
            new FgOption("1.5", Lang.T("150 %", "150%"), Lang.T("Supersampling über der Bildgröße: mehr als doppelte Rechenzeit. Nur DirectX 12 und Vulkan.", "Supersampling above the frame size: more than twice the GPU time. DirectX 12 and Vulkan only.")),
        } },
        // Werte sind Windows-Tastencodes (Virtual-Key), wie in der INI beschrieben
        new FgSetting { Id = "Menu.ShortcutKey", Label = Lang.T("Taste für das OptiScaler-Overlay", "Key for the OptiScaler overlay"), Default = "0x2D", Group = Lang.T("Overlay", "Overlay"), Options = new[]
        {
            new FgOption("0x2D", Lang.T("Einfg", "Ins"), Lang.T("Standard. Die Taste heißt auch Insert oder Ins.", "Default. The key is also called Insert.")),
            new FgOption("0x24", Lang.T("Pos1", "Home"), Lang.T("Die Taste heißt auch Home. War früher der Standard.", "Called Pos1 on German keyboards. It used to be the default.")),
            new FgOption("0x23", Lang.T("Ende", "End"), Lang.T("Die Taste heißt auch End.", "The key is also called Ende on German keyboards.")),
            new FgOption("0x21", Lang.T("Bild ↑", "Page Up"), Lang.T("Die Taste heißt auch Page Up.", "The key is also called Bild ↑ on German keyboards.")),
            new FgOption("0x22", Lang.T("Bild ↓", "Page Down"), Lang.T("Die Taste heißt auch Page Down.", "The key is also called Bild ↓ on German keyboards.")),
            new FgOption("0x13", Lang.T("Pause", "Pause"), Lang.T("Die Taste heißt auch Pause/Break.", "The key is also called Pause/Break.")),
            new FgOption("0x70", Lang.T("F1", "F1"), Lang.T("Achtung: viele Spiele öffnen mit F1 die Hilfe.", "Careful: many games open help with F1.")),
            new FgOption("0x71", Lang.T("F2", "F2"), Lang.T("Nur nehmen, wenn das Spiel F2 nicht selbst belegt.", "Only use it if the game does not use F2 itself.")),
            new FgOption("0x72", Lang.T("F3", "F3"), Lang.T("Nur nehmen, wenn das Spiel F3 nicht selbst belegt.", "Only use it if the game does not use F3 itself.")),
            new FgOption("0x73", Lang.T("F4", "F4"), Lang.T("Nur nehmen, wenn das Spiel F4 nicht selbst belegt.", "Only use it if the game does not use F4 itself.")),
            new FgOption("0x74", Lang.T("F5", "F5"), Lang.T("Achtung: viele Spiele speichern mit F5 schnell.", "Careful: many games quick-save with F5.")),
            new FgOption("0x75", Lang.T("F6", "F6"), Lang.T("Nur nehmen, wenn das Spiel F6 nicht selbst belegt.", "Only use it if the game does not use F6 itself.")),
            new FgOption("0x76", Lang.T("F7", "F7"), Lang.T("Nur nehmen, wenn das Spiel F7 nicht selbst belegt.", "Only use it if the game does not use F7 itself.")),
            new FgOption("0x77", Lang.T("F8", "F8"), Lang.T("Nur nehmen, wenn das Spiel F8 nicht selbst belegt.", "Only use it if the game does not use F8 itself.")),
            new FgOption("0x78", Lang.T("F9", "F9"), Lang.T("Achtung: viele Spiele laden mit F9 schnell.", "Careful: many games quick-load with F9.")),
            new FgOption("0x79", Lang.T("F10", "F10"), Lang.T("Nur nehmen, wenn das Spiel F10 nicht selbst belegt.", "Only use it if the game does not use F10 itself.")),
            new FgOption("0x7A", Lang.T("F11", "F11"), Lang.T("Achtung: manche Spiele schalten mit F11 den Vollbildmodus um.", "Careful: some games toggle fullscreen with F11.")),
        } },
        new FgSetting { Id = "Menu.ShowFps", Label = Lang.T("FPS-Anzeige im Spiel", "FPS overlay in the game"), Default = "false", Group = Lang.T("Overlay", "Overlay"), Options = new[]
        {
            new FgOption("false", Lang.T("Aus", "Off"), Lang.T("Standard.", "Default.")),
            new FgOption("true", Lang.T("Ein", "On"), Lang.T("Zeigt die Bildrate im Spiel. Die Art wählst du darunter.", "Shows the frame rate in the game. Pick the type below.")),
        } },
        new FgSetting { Id = "Menu.FpsOverlayType", Label = Lang.T("Art der FPS-Anzeige", "FPS overlay type"), Default = "0", Group = Lang.T("Overlay", "Overlay"), Options = new[]
        {
            new FgOption("0", Lang.T("Nur FPS", "FPS only"), Lang.T("Nur die Bildrate.", "The frame rate only.")),
            new FgOption("1", Lang.T("Einfach", "Simple"), Lang.T("Wenige Werte.", "A few values.")),
            new FgOption("2", Lang.T("Ausführlich", "Detailed"), Lang.T("Mehr Werte.", "More values.")),
            new FgOption("3", Lang.T("Ausführlich mit Grafik", "Detailed with graph"), Lang.T("Wie Ausführlich, mit Verlauf.", "Like Detailed, with a graph.")),
            new FgOption("4", Lang.T("Voll", "Full"), Lang.T("Alle Werte.", "All values.")),
            new FgOption("5", Lang.T("Voll mit Grafik", "Full with graph"), Lang.T("Alle Werte, mit Verlauf.", "All values, with a graph.")),
            new FgOption("6", Lang.T("Reflex-Zeiten", "Reflex timings"), Lang.T("Zeigt, wann jede Stufe eines Bilds lief, und die Eingabelatenz. Bei F5Low ist dessen Wartezeit darin enthalten.", "Shows when each stage of a frame ran, and the input latency. With F5Low its wait time is included.")),
        } },
        };
    }

    // Reflex-Faustregel: knapp unter der Bildwiederholrate, z. B. 144 Hz -> 138
    public static int FpsCap(int hz) { return (int)Math.Floor(hz - hz * hz / 3600.0); }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        public short SpecVersion, DriverVersion, Size, DriverExtra;
        public int Fields, PositionX, PositionY, Orientation, FixedOutput;
        public short Color, Duplex, YResolution, TTOption, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
        public short LogPixels;
        public int BitsPerPel, PelsWidth, PelsHeight, DisplayFlags, DisplayFrequency, ICMMethod, ICMIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool EnumDisplaySettings(string device, int mode, ref DevMode dm);

    // shortcut: nur der Hauptmonitor; bei mehreren Monitoren mit verschiedenen Raten den des Spiels nehmen
    static int RefreshRate()
    {
        var dm = new DevMode { Size = (short)Marshal.SizeOf(typeof(DevMode)) };
        return EnumDisplaySettings(null, -1, ref dm) && dm.DisplayFrequency > 1 ? dm.DisplayFrequency : 0; // -1 = aktuelle Einstellung; 0 und 1 = Standard der Hardware
    }

    public static Dictionary<string, string> FgRead(string ini)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in ReadIni(Latin1.GetString(File.ReadAllBytes(ini))))
            if (!values.ContainsKey(e.Value.Section + "." + e.Value.Key)) values[e.Value.Section + "." + e.Value.Key] = e.Value.Value;
        return values;
    }

    // Schreibt nur die genannten Schlüssel, je in ihrer Sektion; Kommentare und alles andere bleiben Byte für Byte.
    // Fehlt ein Schlüssel mit Append, kommt er hinter den letzten Schlüssel seiner Sektion, sonst ist das ein Fehler.
    public static void FgWrite(string ini, Dictionary<string, string> values)
    {
        if (values.Values.Any(v => v.IndexOfAny(new[] { '\r', '\n' }) >= 0)) throw new ArgumentException(Lang.T("Ein Wert enthält einen Zeilenumbruch.", "A value contains a line break."));
        var wanted = new Dictionary<string, string>(values, StringComparer.OrdinalIgnoreCase);
        var lines = Regex.Split(Latin1.GetString(File.ReadAllBytes(ini)), "(?<=\n)").ToList();
        var last = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); // Sektion -> letzte Zeile mit Inhalt
        string section = "";
        for (int i = 0; i < lines.Count; i++)
        {
            string body = lines[i].TrimEnd('\r', '\n');
            var s = IniSection.Match(body);
            if (s.Success) { section = s.Groups[1].Value; last[section] = i; continue; }
            var k = IniKey.Match(body);
            if (k.Success) last[section] = i; // nur Schlüssel: Kommentare vor der nächsten Sektion gehören zu ihr
            string id = k.Success ? section + "." + k.Groups[2].Value : null, value;
            if (id == null || !wanted.TryGetValue(id, out value)) continue;
            lines[i] = k.Groups[1].Value + k.Groups[2].Value + k.Groups[3].Value + value + k.Groups[5].Value + lines[i].Substring(body.Length);
            wanted.Remove(id);
        }
        string nl = lines.Any(l => l.EndsWith("\r\n")) ? "\r\n" : "\n";
        foreach (var kv in wanted.ToList())
        {
            var set = FgSettings.FirstOrDefault(x => x.Append && x.Id.Equals(kv.Key, StringComparison.OrdinalIgnoreCase));
            int dot = set == null ? -1 : set.Id.IndexOf('.'), at;
            if (dot < 1 || !last.TryGetValue(set.Id.Substring(0, dot), out at)) continue;
            if (!lines[at].EndsWith("\n")) lines[at] += nl; // Sektion endet in der letzten Zeile ohne Umbruch
            lines.Insert(at + 1, set.Id.Substring(dot + 1) + "=" + kv.Value + nl); // Schreibweise aus der Liste, nicht vom Aufrufer
            foreach (var k in last.Keys.ToList()) if (last[k] > at) last[k]++;
            last[set.Id.Substring(0, dot)] = at + 1;
            wanted.Remove(kv.Key);
        }
        if (wanted.Count > 0) throw new Exception(Lang.T("{0} fehlt in der OptiScaler.ini.", "{0} is missing in OptiScaler.ini.", string.Join(", ", wanted.Keys)));
        File.WriteAllBytes(ini, Latin1.GetBytes(string.Concat(lines)));
    }

    // Gleicher Wert, auch als Zahl: das Overlay schreibt 1.000000, wo die App 1.0 anbietet
    public static bool FgSame(string a, string b)
    {
        double x, y;
        return string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase)
            || (double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out x) && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out y) && x == y);
    }

    public static FgProbe FgProbeGame(string dir, Dictionary<string, string> ini)
    {
        var p = new FgProbe();
        StrongestGpu(out p.Gpu, out p.Gen);

        foreach (string n in GameDlls(dir))
        {
            if (n == "sl.dlss_g.dll" || n == "nvngx_dlssg.dll") p.GameDlssg = true;
            if (n == "amd_fidelityfx_dx12.dll" || n == "amd_fidelityfx_framegeneration_dx12.dll" || n.StartsWith("ffx_frameinterpolation") || n.StartsWith("ffx_fsr3")) p.GameFsrFg = true;
            if (UpscalerDll(n)) p.GameUpscaler = true;
        }

        // Was OptiScaler für die Ausgabe braucht (laut Kommentaren der INI)
        string opti = Path.Combine(dir, "OptiScaler");
        Func<string, bool> has = n => File.Exists(Path.Combine(dir, n)) || File.Exists(Path.Combine(opti, n));
        p.OutDlssg = File.Exists(Path.Combine(opti, @"streamline\nvngx_dlssg.dll")) || has("nvngx_dlssg.dll");
        p.OutFsrFg = has("amd_fidelityfx_dx12.dll") || (has("amd_fidelityfx_loader_dx12.dll") && has("amd_fidelityfx_framegeneration_dx12.dll"));
        p.OutXeFg = has("libxess_fg.dll") && has("libxell.dll");
        p.Nukems = has("dlssg_to_fsr3_amd_is_better.dll");
        p.Arturs = has("dlss-enabler-headless.dll");
        p.F5Low = File.Exists(Path.Combine(opti, @"plugins\f5low.dll"));
        p.F5LowIni = ini.Keys.Any(k => k.StartsWith("F5Low.", StringComparison.OrdinalIgnoreCase));
        p.ReflexIni = ini.Keys.Any(k => k.Equals("fakenvapi.ForceReflex", StringComparison.OrdinalIgnoreCase));
        p.XeFgLib = has("libxess_fg.dll");
        p.MfgUnlock = FgMfgUnlock(ini, p.Gen);
        p.NrDll = has("nvngx_dlssnr.dll"); // laut INI neben OptiScaler oder der exe
        string nr;
        p.Nr = ini.TryGetValue("DlssNr.Enabled", out nr) && nr.Trim().Equals("true", StringComparison.OrdinalIgnoreCase);
        p.Hz = RefreshRate();
        return p;
    }

    // Stärkste Grafikkarte und ihre Gen (RTX50, RTX40, RTX30, RTX20, AMD, Intel oder leer); OSHUB_GPU gibt die Gen für Tests vor, nur mit OSHUB_HOME
    public static void StrongestGpu(out string gpu, out string gen)
    {
        gpu = gen = "";
        string forced = Isolated ? Environment.GetEnvironmentVariable("OSHUB_GPU") : null;
        if (!string.IsNullOrEmpty(forced)) { gpu = "OSHUB_GPU " + forced; gen = forced; return; }
        foreach (string g in Gpus())
        {
            string n = GpuGen(g);
            // Die stärkste gewinnt, z. B. RTX statt Grafik im Prozessor
            if (gpu == "" || Rank(n) > Rank(gen)) { gpu = g; gen = n; }
        }
    }

    // Nur GeForce-Nummern (xx50 bis xx90, bei RTX 20 bis 2080): Arbeitsplatzkarten wie „Quadro RTX 5000“ oder „RTX A4000“ gelten als nicht erkannt
    static string GpuGen(string g)
    {
        return Regex.IsMatch(g, @"RTX\s*50[5-9]0") ? "RTX50" : Regex.IsMatch(g, @"RTX\s*40[5-9]0") ? "RTX40"
            : Regex.IsMatch(g, @"RTX\s*30[5-9]0") ? "RTX30" : Regex.IsMatch(g, @"RTX\s*20[5-8]0") ? "RTX20"
            : Regex.IsMatch(g, "Radeon", RegexOptions.IgnoreCase) ? "AMD" : Regex.IsMatch(g, @"\bArc\b") ? "Intel" : "";
    }

    // Ein MFG-Unlock für DLSS-FG wirkt auf dieser Karte. Laut F5-INI: RTX40 (und das ältere AdaMfgUnlock) nur auf Ada;
    // RTX2030 mit detect nur auf RTX 20/30, mit true auf jeder NVIDIA-Karte unter RTX 50
    public static bool FgMfgUnlock(Dictionary<string, string> ini, string gen)
    {
        Func<string, string[], string[], bool> on = (id, onTrue, onDetect) =>
        {
            string v;
            if (!ini.TryGetValue(id, out v)) return false;
            v = v.Trim();
            return v.Equals("true", StringComparison.OrdinalIgnoreCase) ? onTrue.Contains(gen)
                : v.Equals("detect", StringComparison.OrdinalIgnoreCase) && onDetect.Contains(gen);
        };
        var ada = new[] { "RTX40" };
        return on("DLSSG.AdaMfgUnlock", ada, ada) || on("MFGUnlock.RTX40", ada, ada)
            || on("MFGUnlock.RTX2030", new[] { "RTX20", "RTX30", "RTX40" }, new[] { "RTX20", "RTX30" });
    }

    // F5 stellt „auto“ bei Quelle Upscaler beim Start auf true und blockiert dann das Steam-Overlay samt Steam Input (F5-Quelltext, dllmain.cpp,
    // „OptiFG & Overlay Checks“). FrameGen.Enabled zählt dort nicht; External und ForceXeLL ersetzen die Quelle vorher. Alles außer true und false gilt als auto.
    public static bool FgBlocksSteamInput(Dictionary<string, string> ini)
    {
        Func<string, string, bool> has = (id, value) => { string v; return ini.TryGetValue(id, out v) && v.Trim().Equals(value, StringComparison.OrdinalIgnoreCase); };
        return ini.ContainsKey("Hotfix.DisableOverlays") && !has("Hotfix.DisableOverlays", "true") && !has("Hotfix.DisableOverlays", "false")
            && has("FrameGen.FGInput", "upscaler") && !has("FrameGen.External", "true") && !has("fakenvapi.ForceXeLL", "true");
    }

    // Was das Spiel selbst mitbringt: DLL-Namen (klein) im Spielordner außer dem, was OptiScaler und Sicherungen ablegen
    static IEnumerable<string> GameDlls(string dir)
    {
        string opti = Path.Combine(dir, "OptiScaler");
        return Walk(DllRoot(dir), "*.dll", 8)
            .Where(f => !f.StartsWith(opti + "\\", StringComparison.OrdinalIgnoreCase) && f.IndexOf("\\" + BackupDir + "\\", StringComparison.OrdinalIgnoreCase) < 0
                && f.IndexOf("\\" + Legacy.BackupDir + "\\", StringComparison.OrdinalIgnoreCase) < 0)
            .Select(f => Path.GetFileName(f).ToLowerInvariant());
    }

    // Unreal ohne Steam: von Binaries\Win64 drei Ebenen hoch zum Spielordner, denn DLSS liegt oft unter Engine\Plugins. Nie bis zum Laufwerk.
    static string DllRoot(string dir)
    {
        string root = GameRoot(dir);
        var top = new DirectoryInfo(dir).Parent;
        if (top != null) top = top.Parent;
        if (top != null) top = top.Parent;
        bool unreal = Regex.IsMatch(dir, @"\\Binaries\\Win(64|GDK)$", RegexOptions.IgnoreCase);
        return root == dir && unreal && top != null && top.Parent != null ? top.FullName : root;
    }

    static bool UpscalerDll(string n) { return n == "nvngx_dlss.dll" || n == "libxess.dll" || n.StartsWith("ffx_fsr2") || n == "amd_fidelityfx_upscaler_dx12.dll"; }

    // Bringt das Spiel DLSS, FSR oder XeSS als Datei mit? Fest eingebaute Upscaler findet das nicht.
    public static bool HasUpscaler(string dir) { return GameDlls(dir).Any(UpscalerDll); }

    static int Rank(string gen) { return gen == "RTX50" ? 6 : gen == "RTX40" ? 5 : gen == "RTX30" ? 4 : gen == "RTX20" ? 3 : gen == "AMD" ? 2 : gen == "Intel" ? 1 : 0; }

    static IEnumerable<string> Gpus()
    {
        using (var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
        {
            if (cls == null) yield break;
            foreach (string sub in cls.GetSubKeyNames().Where(n => Regex.IsMatch(n, @"^\d{4}$")))
            {
                string name = null;
                try { using (var k = cls.OpenSubKey(sub)) name = k == null ? null : k.GetValue("DriverDesc") as string; }
                catch (System.Security.SecurityException) { }
                if (name != null) yield return name;
            }
        }
    }

    // Steam: der Ordner unter steamapps\common; sonst der Ordner der exe
    static string GameRoot(string dir)
    {
        for (var d = new DirectoryInfo(dir); d.Parent != null; d = d.Parent)
            if (d.Parent.Name.Equals("common", StringComparison.OrdinalIgnoreCase)) return d.FullName;
        return dir;
    }

    public static FgTip FgRecommend(FgProbe p)
    {
        var t = new FgTip();
        string gpu = p.Gpu == "" ? Lang.T("deine Grafikkarte", "your graphics card") : p.Gpu;
        t.Values["DLSSG.AmpereMfgUnlock"] = "false"; // experimentell und schaltet External ein
        if (p.GameDlssg && p.DlssFgCapable)
        {
            t.Values["FrameGen.Enabled"] = "false";
            t.Values["FrameGen.FGInput"] = "nofg";
            t.Values["FrameGen.FGOutput"] = "nofg";
            t.Reasons.Add(Lang.T("Das Spiel hat eigenes DLSS-FG und {0} kann es. Schalte es im Spiel ein: beste Bildqualität und Latenz. OptiScaler-FG bleibt aus.",
                "The game has its own DLSS-FG and {0} supports it. Turn it on in the game: best image quality and latency. OptiScaler FG stays off.", gpu));
            FgNrTip(t, p);
            FgFpsTip(t, p);
            return t;
        }

        string input = p.GameDlssg ? "dlssg" : p.GameFsrFg ? "fsrfg" : "upscaler";
        t.Values["FrameGen.External"] = "false"; // sonst wirkt OptiScaler-FG nicht
        t.Values["FrameGen.FGInput"] = input;
        t.Reasons.Add(input == "dlssg" ? Lang.T("Quelle DLSS-FG des Spiels: liefert Bilder ohne HUD, die UI flackert nicht.", "Source: the game's DLSS-FG. It delivers frames without the HUD, so the UI does not flicker.")
            : input == "fsrfg" ? Lang.T("Quelle FSR-FG des Spiels: liefert Bilder ohne HUD, die UI flackert nicht.", "Source: the game's FSR-FG. It delivers frames without the HUD, so the UI does not flicker.")
            : Lang.T("Quelle Upscaler: das Spiel hat kein eigenes FG", "Source: upscaler. The game has no FG of its own")
              + (p.GameUpscaler ? "" : Lang.T(" (DLSS/FSR/XeSS nicht als Datei gefunden, kann aber eingebaut sein)", " (DLSS/FSR/XeSS not found as a file, but it may be built in)"))
              + Lang.T(". Upscaling muss im Spiel an sein. Flackert die UI, die HUD-Korrektur einschalten (unten oder im OptiScaler-Overlay).", ". Upscaling must be on in the game. If the UI flickers, turn on the HUD fix (below or in the OptiScaler overlay)."));

        string output = "nofg", repl = "None";
        if (p.DlssFgCapable && p.OutDlssg) output = "dlssg";
        else if (p.OutDlssg && p.Arturs) { output = "dlssg"; repl = "Arturs"; }
        else if (p.OutFsrFg) output = "fsrfg";
        else if (p.OutXeFg) output = "xefg";
        else if (p.OutDlssg && p.Nukems) { output = "dlssg"; repl = "Nukems"; }
        t.Values["FrameGen.FGOutput"] = output;
        t.Values["FrameGen.Enabled"] = output == "nofg" ? "false" : "true";
        if (output == "dlssg") t.Values["FrameGen.FGNvngxReplacement"] = repl;

        if (output == "nofg")
            t.Reasons.Add(Lang.T("Keine Ausgabe möglich: Im Spielordner fehlen die FG-Dateien von OptiScaler. Paket neu installieren.", "No output possible: the OptiScaler FG files are missing in the game folder. Reinstall the package."));
        else if (output == "dlssg" && repl == "None")
        {
            t.Reasons.Add(Lang.T("Ausgabe DLSS-FG: läuft auf {0} in Hardware, mit Reflex.", "Output DLSS-FG: runs on {0} in hardware, with Reflex.", gpu));
            bool more = p.Gen == "RTX50" || p.MfgUnlock;
            t.Values["DLSSG.InterpolationCount"] = more ? "2" : "1";
            t.Reasons.Add(p.Gen == "RTX50" ? Lang.T("Faktor 3X: RTX 50 kann bis 4X, 3X ist ab etwa 60 FPS ohne FG der beste Kompromiss.", "Factor 3X: RTX 50 can do up to 4X, 3X is the best compromise from about 60 FPS without FG.")
                : more ? Lang.T("Faktor 3X: der MFG-Unlock für RTX 40 ist an (experimentell). Bei Rucklern 2X nehmen.", "Factor 3X: the MFG unlock for RTX 40 is on (experimental). If it stutters, use 2X.")
                : Lang.T("Faktor 2X: RTX 40 kann ab Werk nur 2X. Mehr nur mit MFG-Unlock (experimentell).", "Factor 2X: RTX 40 only does 2X out of the box. More only with the MFG unlock (experimental)."));
        }
        else if (output == "dlssg")
        {
            t.Values["DLSSG.InterpolationCount"] = repl == "Arturs" ? "2" : "1";
            t.Reasons.Add(repl == "Arturs" ? Lang.T("Ausgabe DLSS-FG mit Ersatz Arturs: FSR 3 Multi-Frame-Generation auf {0}, Faktor 3X.", "Output DLSS-FG with the Arturs replacement: FSR 3 Multi-Frame Generation on {0}, factor 3X.", gpu)
                : Lang.T("Ausgabe DLSS-FG mit Ersatz Nukems: FSR 3 FG auf {0}, Faktor 2X.", "Output DLSS-FG with the Nukems replacement: FSR 3 FG on {0}, factor 2X.", gpu));
        }
        else if (output == "fsrfg")
            t.Reasons.Add(Lang.T("Ausgabe FSR-FG: läuft auf {0} ohne Zusatzdateien.", "Output FSR-FG: runs on {0} without extra files.", gpu));
        else
        {
            t.Values["XeFG.InterpolationCount"] = "1";
            t.Reasons.Add(Lang.T("Ausgabe XeSS-FG mit Faktor 2X: läuft auf {0}.", "Output XeSS-FG with factor 2X: runs on {0}.", gpu));
        }
        // F5Low nur als Hinweis: der Tipp wählt es nicht, solange es keine Erfahrung je Spiel gibt
        if (p.F5Low && p.F5LowIni && p.XeFgLib && (p.Gen == "RTX40" || p.Gen == "RTX30" || p.Gen == "RTX20"))
            t.Reasons.Add(Lang.T("Mehr als {0}: Ausgabe F5Low probieren, bis 6X mit niedriger Latenz. Im Spiel dann Reflex an, V-Sync aus und ein FPS-Limit knapp unter der Bildrate, die das Spiel sonst erreicht. Bei niedriger Bildrate einen kleineren Faktor nehmen.",
                "More than {0}: try the F5Low output, up to 6X with low latency. Then in the game: Reflex on, V-Sync off and an FPS limit just under the frame rate the game reaches otherwise. At a low frame rate, use a smaller factor.", output == "dlssg" && repl == "Arturs" ? "3X" : "2X"));
        if (p.ReflexIni)
            t.Reasons.Add(Lang.T("Hat das Spiel ein FPS-Limit, aber Reflex ist aus oder fehlt: „Reflex erzwingen“ auf „Immer an“ stellen. Das senkt die Latenz oft deutlich.",
                "If the game has an FPS limit but Reflex is off or missing: set “Force Reflex” to “Always on”. That often lowers latency a lot."));
        FgNrTip(t, p);
        FgFpsTip(t, p);
        return t;
    }

    // Neural Rendering: nur sichere Werte. Reuse und Superior Scaling bleiben eigene Wahl, sie wirken je nach Spiel anders.
    static void FgNrTip(FgTip t, FgProbe p)
    {
        if (!p.Nr) return;
        t.Values["DlssNr.Passes"] = "1";
        string text = Lang.T("Neural Rendering: 1 Durchgang, 2 und 3 kosten doppelt und dreifach.", "Neural Rendering: 1 pass, 2 and 3 cost twice and three times as much.");
        if (!p.GameUpscaler)
        {
            t.Values["DlssNr.NativeDepthFinder"] = "true";
            text += Lang.T(" Tiefe des Spiels an: ohne DLSS/FSR/XeSS als Datei braucht NR meist Optical F5Low, und dort verbessert die Tiefe die Bewegung.", " Game's depth on: without DLSS/FSR/XeSS as a file, NR usually needs Optical F5Low, where the depth improves the motion.");
        }
        t.Reasons.Add(text + Lang.T(" Flimmert es in Bewegung, „Details zwischen Bildern weiterverwenden“ probieren.", " If it flickers in motion, try “Reuse detail between frames”."));
    }

    static void FgFpsTip(FgTip t, FgProbe p)
    {
        if (p.Hz <= 0)
        {
            t.Reasons.Add(Lang.T("FPS-Limit trägst du selbst unten ein: ein paar FPS unter der Bildwiederholrate deines Monitors (z. B. 138 bei 144 Hz). Das verhindert Tearing und Ruckler. 0 = aus.",
                "Enter the FPS limit yourself below: a few FPS under your monitor's refresh rate (e.g. 138 at 144 Hz). This prevents tearing and stutter. 0 = off."));
            return;
        }
        int cap = FpsCap(p.Hz);
        t.Values["Framerate.FramerateLimit"] = cap.ToString(CultureInfo.InvariantCulture);
        t.Reasons.Add(Lang.T("FPS-Limit {0}: knapp unter den {1} Hz deines Monitors. Das verhindert Tearing und Ruckler. Ein schon eingetragenes Limit bleibt beim Übernehmen stehen.",
            "FPS limit {0}: just under the {1} Hz of your monitor. This prevents tearing and stutter. A limit already entered stays when you apply.", cap, p.Hz));
    }

    // Warnung, wenn eine Wahl Dateien oder Hardware braucht, die fehlen
    public static string FgWarning(FgProbe p, string id, string value, string replacement = "none")
    {
        value = (value ?? "").ToLowerInvariant();
        switch (id)
        {
            case "FrameGen.FGInput":
                if ((value == "dlssg" || value == "nvngxfg") && !p.GameDlssg) return Lang.T("Im Spielordner wurde kein DLSS-FG gefunden.", "No DLSS-FG was found in the game folder.");
                if ((value == "fsrfg" || value == "fsrfg30") && !p.GameFsrFg) return Lang.T("Im Spielordner wurde kein FSR-FG gefunden.", "No FSR-FG was found in the game folder.");
                break;
            case "FrameGen.FGOutput":
                if (value == "dlssg" && !p.OutDlssg) return Lang.T(@"Fehlt: OptiScaler\streamline\nvngx_dlssg.dll", @"Missing: OptiScaler\streamline\nvngx_dlssg.dll");
                if (value == "fsrfg" && !p.OutFsrFg) return Lang.T("Fehlt: amd_fidelityfx_dx12.dll oder amd_fidelityfx_loader_dx12.dll mit amd_fidelityfx_framegeneration_dx12.dll", "Missing: amd_fidelityfx_dx12.dll or amd_fidelityfx_loader_dx12.dll with amd_fidelityfx_framegeneration_dx12.dll");
                if (value == "xefg" && !p.OutXeFg) return Lang.T("Fehlt: libxess_fg.dll und libxell.dll", "Missing: libxess_fg.dll and libxell.dll");
                if (value == "f5low" && (p.Gen == "AMD" || p.Gen == "Intel")) return Lang.T("F5Low läuft nur auf NVIDIA-Karten.", "F5Low only runs on NVIDIA cards.");
                if (value == "f5low" && !p.F5Low) return Lang.T(@"Fehlt: OptiScaler\plugins\f5low.dll", @"Missing: OptiScaler\plugins\f5low.dll");
                if (value == "f5low" && !p.XeFgLib) return Lang.T("Fehlt: libxess_fg.dll", "Missing: libxess_fg.dll");
                break;
            case "FrameGen.FGNvngxReplacement":
                if ((value == "nukems") && !p.Nukems) return Lang.T("Fehlt: dlssg_to_fsr3_amd_is_better.dll", "Missing: dlssg_to_fsr3_amd_is_better.dll");
                if ((value == "arturs" || value == "combo") && !p.Arturs) return Lang.T("Fehlt: dlss-enabler-headless.dll", "Missing: dlss-enabler-headless.dll");
                if ((value == "ffx" || value == "combo") && !p.OutFsrFg) return Lang.T("Fehlt: AMD-FidelityFX-Dateien", "Missing: AMD FidelityFX files");
                if (value == "none" && p.Gen != "" && !p.DlssFgCapable && !p.MfgUnlock) return Lang.T("{0} kann kein echtes DLSS-FG. Wähle einen Ersatz.", "{0} cannot do real DLSS-FG. Choose a replacement.", p.Gpu);
                break;
            case "DLSSG.InterpolationCount":
                bool replaced = replacement != null && replacement.ToLowerInvariant() != "none";
                if (p.Gen == "RTX40" && !p.MfgUnlock && !replaced && value != "1" && value != "auto") return Lang.T("RTX 40 kann ab Werk nur 2X. Mehr nur mit Ersatz (Arturs, Combo) oder MFG-Unlock.", "RTX 40 only does 2X out of the box. More only with a replacement (Arturs, Combo) or the MFG unlock.");
                if (p.Gen == "RTX50" && !replaced && (value == "4" || value == "5")) return Lang.T("RTX 50 kann ab Werk bis 4X.", "RTX 50 does up to 4X out of the box.");
                break;
            case "Framerate.FramerateLimit":
                double d;
                if (value != "" && value != "auto" && !double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return Lang.T("Bitte eine Zahl eingeben, z. B. 138 oder 0.", "Please enter a number, e.g. 138 or 0.");
                break;
            case "FrameGen.External":
                if (value == "true") return Lang.T("Die Frame-Generation-Einstellungen hier und die MFG-Unlocks wirken nicht.", "The Frame Generation settings here and the MFG unlocks have no effect.");
                break;
            case "F5Low.FrameGenerator":
                if (value == "dlssg" && !p.OutDlssg) return Lang.T(@"Fehlt: OptiScaler\streamline\nvngx_dlssg.dll", @"Missing: OptiScaler\streamline\nvngx_dlssg.dll");
                break;
            case "XeFG.LowLatencyOutput":
                if (value == "reflex" && (p.Gen == "AMD" || p.Gen == "Intel")) return Lang.T("Reflex braucht eine NVIDIA-Karte.", "Reflex needs an NVIDIA card.");
                if (value == "antilag2" && p.Gen != "" && p.Gen != "AMD") return Lang.T("Anti-Lag 2 braucht eine AMD-Karte.", "Anti-Lag 2 needs an AMD card.");
                break;
            case "DLSSG.AmpereMfgUnlock":
                if (value == "true" && p.Gen != "" && p.Gen != "RTX30" && p.Gen != "RTX20") return Lang.T("{0} ist keine RTX 20 oder 30. Der Unlock läuft nicht, schaltet aber External ein.", "{0} is not an RTX 20 or 30. The unlock does not work, but it turns External on.", p.Gpu);
                break;
            case "DlssNr.Enabled":
                if (value == "true" && !p.NrDll) return Lang.T("Fehlt: nvngx_dlssnr.dll neben OptiScaler oder der exe des Spiels.", "Missing: nvngx_dlssnr.dll next to OptiScaler or the game's exe.");
                break;
        }
        return null;
    }
}
