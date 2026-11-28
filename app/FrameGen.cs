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
    public string Group;              // Überschrift im Dialog, null = Frame Generation oben ohne eigene
}

class FgProbe
{
    public string Gpu = "", Gen = ""; // Gen: RTX50, RTX40, RTX30, RTX20, AMD, Intel oder leer
    public bool GameDlssg, GameFsrFg, GameUpscaler;
    public bool OutDlssg, OutFsrFg, OutXeFg, Nukems, Arturs, MfgUnlock, NrDll;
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
    // ältere OptiScaler-Builds: DLSSG.AdaMfgUnlock, F5: MFGUnlock.RTX40; muss vor FgSettings stehen
    static readonly FgOption[] UnlockOptions =
    {
        new FgOption("false", "Aus", "RTX 40 bleibt bei DLSS-FG 2X."),
        new FgOption("true", "Ein", "Experimentell: 3X bis 6X auf RTX 40. Gilt nach Neustart des Spiels. Nie zusammen mit einem externen MFG-Unlocker."),
    };

    // Werte und Texte nach den Kommentaren der OptiScaler.ini
    public static readonly FgSetting[] FgSettings =
    {
        new FgSetting { Id = "FrameGen.Enabled", Label = "Frame Generation", Default = "false", Options = new[]
        {
            new FgOption("true", "Ein", "OptiScaler erzeugt Zwischenbilder."),
            new FgOption("false", "Aus", "OptiScaler erzeugt keine Zwischenbilder. Eigenes DLSS-FG des Spiels bleibt davon unberührt."),
        } },
        // überlässt FG dem Spiel oder einem externen Unlocker, dann wirkt keine FG-Einstellung von OptiScaler
        new FgSetting { Id = "FrameGen.External", Label = "Externe Frame Generation / MFG-Unlocker", Default = "false", Options = new[]
        {
            new FgOption("false", "Aus", "OptiScaler steuert Frame Generation selbst, mit den Einstellungen hier."),
            new FgOption("true", "Ein", "Frame Generation bleibt beim Spiel oder einem externen MFG-Unlocker. Die Frame-Generation-Einstellungen hier wirken dann nicht. Gilt nach Neustart des Spiels."),
        } },
        new FgSetting { Id = "FrameGen.FGInput", Label = "Quelle – woher FG die Bilder nimmt", Default = "nofg", Options = new[]
        {
            new FgOption("nofg", "Keine", "OptiScaler holt keine Bilddaten für FG."),
            new FgOption("dlssg", "DLSS-FG des Spiels", "Beste Quelle: liefert Bilder ohne HUD, dadurch kein UI-Flackern. Nur Spiele mit DLSS-FG (Streamline)."),
            new FgOption("fsrfg", "FSR-FG des Spiels", "Gute Quelle mit Bildern ohne HUD. Nur Spiele mit FSR 3.1/4 Frame Generation."),
            new FgOption("fsrfg30", "FSR 3.0-FG des Spiels", "Für Spiele mit dem älteren FSR 3.0 Frame Generation."),
            new FgOption("nvngxfg", "DLSS-FG über Nvngx", "Spiel muss DLSS-FG haben. Nur zusammen mit einem Ersatz (Nukems, Arturs, FFX)."),
            new FgOption("upscaler", "Upscaler", "Geht in jedem Spiel mit DLSS, FSR oder XeSS. Die Spiel-UI kann flackern: dann im Overlay HUDFix einschalten."),
        } },
        new FgSetting { Id = "FrameGen.FGOutput", Label = "Ausgabe – welche FG-Technik die Zwischenbilder erzeugt", Default = "nofg", Options = new[]
        {
            new FgOption("nofg", "Keine", "Kein Frame Generation durch OptiScaler."),
            new FgOption("dlssg", "DLSS-FG", "NVIDIA DLSS Frame Generation. Beste Qualität und Latenz, ab Werk nur RTX 40/50. Andere GPUs brauchen einen Ersatz."),
            new FgOption("fsrfg", "FSR-FG", "AMD FSR Frame Generation, läuft auf jeder Grafikkarte."),
            new FgOption("xefg", "XeSS-FG", "Intel XeSS Frame Generation, läuft auf jeder Grafikkarte."),
        } },
        new FgSetting { Id = "FrameGen.FGNvngxReplacement", Label = "DLSS-FG-Ersatz", Default = "None", Options = new[]
        {
            new FgOption("None", "Keiner", "Echtes DLSS-FG von NVIDIA."),
            new FgOption("Nukems", "Nukems", "Ersetzt DLSS-FG durch FSR 3 FG (2X). Für GPUs ohne DLSS-FG."),
            new FgOption("Arturs", "Arturs", "DLSS Enabler: FSR 3 mit Multi-Frame-Generation (3X und mehr)."),
            new FgOption("FFX", "FFX", "FSR 3 oder 4 Frame Generation über die AMD-Bibliothek."),
            new FgOption("Combo", "Combo", "FFX für das mittlere Bild, DLSS Enabler für den Rest. Für 4X und 6X mit FSR 4."),
        } },
        new FgSetting { Id = "DLSSG.AdaMfgUnlock", Label = "MFG-Unlock für RTX 40", Default = "false", Options = UnlockOptions },
        new FgSetting { Id = "MFGUnlock.RTX40", Label = "MFG-Unlock für RTX 40", Default = "false", Options = UnlockOptions },
        // ältere OptiScaler-Builds: lädt dlssg_sm86 nach und schaltet dabei External ein (AmpereMfgMode=External)
        new FgSetting { Id = "DLSSG.AmpereMfgUnlock", Label = "MFG-Unlock für RTX 20/30", Default = "false", Options = new[]
        {
            new FgOption("false", "Aus", "Kein MFG-Unlock für RTX 20/30."),
            new FgOption("true", "Ein", "Experimentell, nur RTX 20 und 30: schaltet External ein, das Spiel steuert dann FG. Gilt nach Neustart des Spiels. Nie zusammen mit dem MFG-Unlock für RTX 40 oder einem externen MFG-Unlocker."),
        } },
        new FgSetting { Id = "DLSSG.InterpolationCount", Label = "DLSS-FG-Faktor", Default = "1", Options = new[]
        {
            new FgOption("1", "2X", "Ein Zwischenbild je echtem Bild. Die wenigsten Artefakte, die geringste Latenz."),
            new FgOption("2", "3X", "Zwei Zwischenbilder. Ab etwa 60 FPS ohne FG gut nutzbar."),
            new FgOption("3", "4X", "Drei Zwischenbilder. Für sehr schnelle Monitore (240 Hz und mehr)."),
            new FgOption("4", "5X", "Vier Zwischenbilder. Nur mit Ersatz oder Unlock."),
            new FgOption("5", "6X", "Fünf Zwischenbilder. Nur mit Ersatz oder Unlock."),
        } },
        new FgSetting { Id = "XeFG.InterpolationCount", Label = "XeSS-FG-Faktor", Default = "1", Options = new[]
        {
            new FgOption("1", "2X", "Ein Zwischenbild. Die wenigsten Artefakte."),
            new FgOption("2", "3X", "Zwei Zwischenbilder."),
            new FgOption("3", "4X", "Drei Zwischenbilder."),
        } },
        new FgSetting { Id = "Framerate.FramerateLimit", Label = "FPS-Limit", Default = "0" },
        // DlssNr.Enabled: F5
        new FgSetting { Id = "DlssNr.Enabled", Label = "Neural Rendering (DLSS 5)", Default = "false", Group = "Bildqualität", Options = new[]
        {
            new FgOption("false", "Aus", "Kein Neural Rendering durch OptiScaler."),
            new FgOption("true", "Ein", "Erzeugt zusätzliche Details im hochskalierten Bild. Inoffiziell, braucht nvngx_dlssnr.dll (eine von drei bekannten Fassungen, siehe Einstellungen) und einen aktuellen NVIDIA-Treiber."),
        } },
        new FgSetting { Id = "Upscalers.Dx12Upscaler", Label = "Upscaler (DirectX 12)", Default = "auto", Group = "Bildqualität", Options = new[]
        {
            new FgOption("auto", "Automatisch", "DLSS auf passenden NVIDIA-Karten, sonst FSR 4 wo möglich, sonst XeSS."),
            new FgOption("dlss", "DLSS", "NVIDIA DLSS. Nur RTX-Karten."),
            new FgOption("ffx", "FSR", "AMD FSR 2.3, 3.1 oder 4. FSR 4 nur auf passenden AMD-Karten."),
            new FgOption("xess", "XeSS", "Intel XeSS, läuft auf jeder Grafikkarte."),
        } },
        new FgSetting { Id = "DLSS.RenderPresetForAll", Label = "DLSS-Preset", Default = "0", Group = "Bildqualität", Options = new[]
        {
            new FgOption("0", "Standard", "DLSS wählt das Preset selbst."),
            new FgOption("11", "K", "Preset K für alle Qualitätsstufen."),
            new FgOption("12", "L", "Preset L für alle Qualitätsstufen. Braucht eine aktuelle DLSS-Version."),
            new FgOption("13", "M", "Preset M für alle Qualitätsstufen. Braucht eine aktuelle DLSS-Version."),
        } },
        // Werte sind Windows-Tastencodes (Virtual-Key), wie in der INI beschrieben
        new FgSetting { Id = "Menu.ShortcutKey", Label = "Taste für das OptiScaler-Overlay", Default = "0x2D", Group = "Overlay", Options = new[]
        {
            new FgOption("0x2D", "Einfg", "Standard. Die Taste heißt auch Insert oder Ins."),
            new FgOption("0x24", "Pos1", "Die Taste heißt auch Home. War früher der Standard."),
            new FgOption("0x23", "Ende", "Die Taste heißt auch End."),
            new FgOption("0x21", "Bild ↑", "Die Taste heißt auch Page Up."),
            new FgOption("0x22", "Bild ↓", "Die Taste heißt auch Page Down."),
            new FgOption("0x13", "Pause", "Die Taste heißt auch Pause/Break."),
            new FgOption("0x70", "F1", "Achtung: viele Spiele öffnen mit F1 die Hilfe."),
            new FgOption("0x71", "F2", "Nur nehmen, wenn das Spiel F2 nicht selbst belegt."),
            new FgOption("0x72", "F3", "Nur nehmen, wenn das Spiel F3 nicht selbst belegt."),
            new FgOption("0x73", "F4", "Nur nehmen, wenn das Spiel F4 nicht selbst belegt."),
            new FgOption("0x74", "F5", "Achtung: viele Spiele speichern mit F5 schnell."),
            new FgOption("0x75", "F6", "Nur nehmen, wenn das Spiel F6 nicht selbst belegt."),
            new FgOption("0x76", "F7", "Nur nehmen, wenn das Spiel F7 nicht selbst belegt."),
            new FgOption("0x77", "F8", "Nur nehmen, wenn das Spiel F8 nicht selbst belegt."),
            new FgOption("0x78", "F9", "Achtung: viele Spiele laden mit F9 schnell."),
            new FgOption("0x79", "F10", "Nur nehmen, wenn das Spiel F10 nicht selbst belegt."),
            new FgOption("0x7A", "F11", "Achtung: manche Spiele schalten mit F11 den Vollbildmodus um."),
        } },
    };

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
    public static void FgWrite(string ini, Dictionary<string, string> values)
    {
        var wanted = new Dictionary<string, string>(values, StringComparer.OrdinalIgnoreCase);
        string[] lines = Regex.Split(Latin1.GetString(File.ReadAllBytes(ini)), "(?<=\n)");
        string section = "";
        for (int i = 0; i < lines.Length; i++)
        {
            string body = lines[i].TrimEnd('\r', '\n');
            var s = IniSection.Match(body);
            if (s.Success) { section = s.Groups[1].Value; continue; }
            var k = IniKey.Match(body);
            string id = k.Success ? section + "." + k.Groups[2].Value : null, value;
            if (id == null || !wanted.TryGetValue(id, out value)) continue;
            lines[i] = k.Groups[1].Value + k.Groups[2].Value + k.Groups[3].Value + value + k.Groups[5].Value + lines[i].Substring(body.Length);
            wanted.Remove(id);
        }
        if (wanted.Count > 0) throw new Exception(string.Join(", ", wanted.Keys) + " fehlt in der OptiScaler.ini.");
        File.WriteAllBytes(ini, Latin1.GetBytes(string.Concat(lines)));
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
        p.MfgUnlock = FgMfgUnlock(ini);
        p.NrDll = has("nvngx_dlssnr.dll"); // laut INI neben OptiScaler oder der exe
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

    public static bool FgMfgUnlock(Dictionary<string, string> ini)
    {
        string v;
        return (ini.TryGetValue("DLSSG.AdaMfgUnlock", out v) && v.Trim() == "true") || (ini.TryGetValue("MFGUnlock.RTX40", out v) && v.Trim() == "true");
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
        string gpu = p.Gpu == "" ? "deine Grafikkarte" : p.Gpu;
        t.Values["DLSSG.AmpereMfgUnlock"] = "false"; // experimentell und schaltet External ein
        if (p.GameDlssg && p.DlssFgCapable)
        {
            t.Values["FrameGen.Enabled"] = "false";
            t.Values["FrameGen.FGInput"] = "nofg";
            t.Values["FrameGen.FGOutput"] = "nofg";
            t.Reasons.Add("Das Spiel hat eigenes DLSS-FG und " + gpu + " kann es. Schalte es im Spiel ein: beste Bildqualität und Latenz. OptiScaler-FG bleibt aus.");
            FgFpsTip(t, p);
            return t;
        }

        string input = p.GameDlssg ? "dlssg" : p.GameFsrFg ? "fsrfg" : "upscaler";
        t.Values["FrameGen.External"] = "false"; // sonst wirkt OptiScaler-FG nicht
        t.Values["FrameGen.FGInput"] = input;
        t.Reasons.Add(input == "dlssg" ? "Quelle DLSS-FG des Spiels: liefert Bilder ohne HUD, die UI flackert nicht."
            : input == "fsrfg" ? "Quelle FSR-FG des Spiels: liefert Bilder ohne HUD, die UI flackert nicht."
            : "Quelle Upscaler: das Spiel hat kein eigenes FG" + (p.GameUpscaler ? "" : " (DLSS/FSR/XeSS nicht als Datei gefunden, kann aber eingebaut sein)")
              + ". Upscaling muss im Spiel an sein. Flackert die UI, im Overlay HUDFix einschalten.");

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
            t.Reasons.Add("Keine Ausgabe möglich: Im Spielordner fehlen die FG-Dateien von OptiScaler. Paket neu installieren.");
        else if (output == "dlssg" && repl == "None")
        {
            t.Reasons.Add("Ausgabe DLSS-FG: läuft auf " + gpu + " in Hardware, mit Reflex.");
            bool more = p.Gen == "RTX50" || p.MfgUnlock;
            t.Values["DLSSG.InterpolationCount"] = more ? "2" : "1";
            t.Reasons.Add(p.Gen == "RTX50" ? "Faktor 3X: RTX 50 kann bis 4X, 3X ist ab etwa 60 FPS ohne FG der beste Kompromiss."
                : more ? "Faktor 3X: der MFG-Unlock für RTX 40 ist an (experimentell). Bei Rucklern 2X nehmen."
                : "Faktor 2X: RTX 40 kann ab Werk nur 2X. Mehr nur mit MFG-Unlock (experimentell).");
        }
        else if (output == "dlssg")
        {
            t.Values["DLSSG.InterpolationCount"] = repl == "Arturs" ? "2" : "1";
            t.Reasons.Add(repl == "Arturs" ? "Ausgabe DLSS-FG mit Ersatz Arturs: FSR 3 Multi-Frame-Generation auf " + gpu + ", Faktor 3X."
                : "Ausgabe DLSS-FG mit Ersatz Nukems: FSR 3 FG auf " + gpu + ", Faktor 2X.");
        }
        else if (output == "fsrfg")
            t.Reasons.Add("Ausgabe FSR-FG: läuft auf " + gpu + " ohne Zusatzdateien.");
        else
        {
            t.Values["XeFG.InterpolationCount"] = "1";
            t.Reasons.Add("Ausgabe XeSS-FG mit Faktor 2X: läuft auf " + gpu + ".");
        }
        FgFpsTip(t, p);
        return t;
    }

    static void FgFpsTip(FgTip t, FgProbe p)
    {
        if (p.Hz <= 0)
        {
            t.Reasons.Add("FPS-Limit trägst du selbst unten ein: ein paar FPS unter der Bildwiederholrate deines Monitors (z. B. 138 bei 144 Hz). Das verhindert Tearing und Ruckler. 0 = aus.");
            return;
        }
        int cap = FpsCap(p.Hz);
        t.Values["Framerate.FramerateLimit"] = cap.ToString(CultureInfo.InvariantCulture);
        t.Reasons.Add("FPS-Limit " + cap + ": knapp unter den " + p.Hz + " Hz deines Monitors. Das verhindert Tearing und Ruckler. Ein schon eingetragenes Limit bleibt beim Übernehmen stehen.");
    }

    // Warnung, wenn eine Wahl Dateien oder Hardware braucht, die fehlen
    public static string FgWarning(FgProbe p, string id, string value, string replacement = "none")
    {
        value = (value ?? "").ToLowerInvariant();
        switch (id)
        {
            case "FrameGen.FGInput":
                if ((value == "dlssg" || value == "nvngxfg") && !p.GameDlssg) return "Im Spielordner wurde kein DLSS-FG gefunden.";
                if ((value == "fsrfg" || value == "fsrfg30") && !p.GameFsrFg) return "Im Spielordner wurde kein FSR-FG gefunden.";
                break;
            case "FrameGen.FGOutput":
                if (value == "dlssg" && !p.OutDlssg) return @"Fehlt: OptiScaler\streamline\nvngx_dlssg.dll";
                if (value == "fsrfg" && !p.OutFsrFg) return "Fehlt: amd_fidelityfx_dx12.dll oder amd_fidelityfx_loader_dx12.dll mit amd_fidelityfx_framegeneration_dx12.dll";
                if (value == "xefg" && !p.OutXeFg) return "Fehlt: libxess_fg.dll und libxell.dll";
                break;
            case "FrameGen.FGNvngxReplacement":
                if ((value == "nukems") && !p.Nukems) return "Fehlt: dlssg_to_fsr3_amd_is_better.dll";
                if ((value == "arturs" || value == "combo") && !p.Arturs) return "Fehlt: dlss-enabler-headless.dll";
                if ((value == "ffx" || value == "combo") && !p.OutFsrFg) return "Fehlt: AMD-FidelityFX-Dateien";
                if (value == "none" && p.Gen != "" && !p.DlssFgCapable) return p.Gpu + " kann kein echtes DLSS-FG. Wähle einen Ersatz.";
                break;
            case "DLSSG.InterpolationCount":
                bool replaced = replacement != null && replacement.ToLowerInvariant() != "none";
                if (p.Gen == "RTX40" && !p.MfgUnlock && !replaced && value != "1" && value != "auto") return "RTX 40 kann ab Werk nur 2X. Mehr nur mit Ersatz (Arturs, Combo) oder MFG-Unlock.";
                if (p.Gen == "RTX50" && !replaced && (value == "4" || value == "5")) return "RTX 50 kann ab Werk bis 4X.";
                break;
            case "Framerate.FramerateLimit":
                double d;
                if (value != "" && value != "auto" && !double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return "Bitte eine Zahl eingeben, z. B. 138 oder 0.";
                break;
            case "FrameGen.External":
                if (value == "true") return "Die Frame-Generation-Einstellungen hier und die MFG-Unlocks wirken nicht.";
                break;
            case "DLSSG.AmpereMfgUnlock":
                if (value == "true" && p.Gen != "" && p.Gen != "RTX30" && p.Gen != "RTX20") return p.Gpu + " ist keine RTX 20 oder 30. Der Unlock läuft nicht, schaltet aber External ein.";
                break;
            case "DlssNr.Enabled":
                if (value == "true" && !p.NrDll) return "Fehlt: nvngx_dlssnr.dll neben OptiScaler oder der exe des Spiels.";
                break;
        }
        return null;
    }
}
