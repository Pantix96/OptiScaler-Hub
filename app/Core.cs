// Logik ohne Oberfläche: Versionen, Download, stille Installation, INI-Übernahme, Meldung.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Xml;
using Microsoft.Win32;

class State
{
    public List<string> games = new List<string>();
    public string notified = "";
    public Dictionary<string, string> covers = new Dictionary<string, string>(); // Spielordner -> eigenes Bild
    public Dictionary<string, string> names = new Dictionary<string, string>(); // Spielordner -> eigener Name
    public List<string> removed = new List<string>(); // aus der Liste entfernt: Steam-Suche fügt sie nicht wieder hinzu
    public Dictionary<string, string> apis = new Dictionary<string, string>(); // Spielordner -> "Fingerabdruck|DX12,DX11"
    public Dictionary<string, string> builds = new Dictionary<string, string>(); // Spielordner -> Steam-buildid bei der letzten Installation
    public double left, top, width, height; // Fenster beim letzten Schließen, width 0 = nie gespeichert
    public bool max;
    public List<string> dllSkip = new List<string>(); // von DLL-Updates ausgeschlossene Spielordner
    public List<string> dllTechs = null; // gewählte Techniken für DLL-Updates, null = alle
    public Dictionary<string, string> launchers = new Dictionary<string, string>(); // Spielordner -> Launcher; fehlt: Steam oder Eigene (LauncherOf)
    public string cardSize = "normal"; // "compact", "normal" oder "large"
    public List<string> libraries = new List<string>(); // eigene Bibliotheksordner: „Spiele suchen“ nimmt ihre Unterordner mit Upscaler auf
    public Dictionary<string, string> appids = new Dictionary<string, string>(); // Spielordner -> Steam-Nummer aus der Store-Suche oder vom Nutzer gewählt, "" = Suche ohne Treffer
    public Dictionary<string, string> storeNames = new Dictionary<string, string>(); // Spielordner -> Steam-Name zur Nummer in appids
    public Dictionary<string, string> launcherNames = new Dictionary<string, string>(); // Spielordner -> Name aus dem Launcher, gilt vor dem Ordnernamen
    public Dictionary<string, string> exes = new Dictionary<string, string>(); // Spielordner -> gewählte exe für das DLSS-Preset im Treiber
    public Dictionary<string, string> noUpscaler = new Dictionary<string, string>(); // Steam-Ordner ohne Upscaler -> buildid beim Prüfen: die Suche bei jedem Start prüft sie erst nach einem Spiel-Update wieder
    public bool expert; // Reiter Grafik zeigt alle Einstellungen, nicht nur die häufigen
    public bool allGames = true; // „Spiele suchen“ nimmt auch Spiele ohne DLSS/FSR/XeSS auf (F5 braucht keinen Upscaler im Spiel)
    public string lang; // Sprache der Oberfläche: "de", "en" oder null (noch nicht gewählt, Lang.Saved)
    [ScriptIgnore] public string warning; // Hinweis von LoadState, wird nicht gespeichert
}

// Ein GitHub-Projekt, aus dem installiert werden kann.
class Source
{
    public string Key, Name, Repo;
    public Regex Asset; // Dateiname des Pakets im Release
    public string Url { get { return "https://github.com/" + Repo; } }
}

class Release
{
    public Source Source;
    public string Tag, Name, Url, Sha256;
    public Version Version;
    public string Page, Notes; // Release-Seite und Release-Notizen
    public DateTime Published;  // UTC, MinValue = unbekannt
    public long Size;
}

// Was bei einer Installation gewählt wurde.
class Plan
{
    public string Api = "DX12";
    public string Proxy;                    // Dateiname der OptiScaler-DLL
    public string ReShadeMode;              // null = unverändert, "none", "via" (ReShade64.dll), "separate"
    public string ReShadeName;              // nur bei "separate"
}

class Proxy
{
    public string File;
    public Version Version;
}

class SteamGame
{
    public string AppId, Name, BuildId;
}

class StoreHit
{
    public string AppId, Name;
}

class IniEntry
{
    public string Section, Key, Value;
}

class MergeResult
{
    public string Text;
    public int Changed, Kept;
    public List<IniChange> Changes = new List<IniChange>();
}

// Ein INI-Wert, den das Update berührt. Kind: own (dein Wert übernommen), conflict (dein Wert, aber das Paket
// hat den Standard auch geändert), gone (dein Wert für eine Einstellung, die es nicht mehr gibt),
// updated (neuer Standard, du hattest nichts geändert), new (neue Einstellung), removed (Einstellung entfällt).
class IniChange
{
    public string Section, Key, Kind, Mine, Before, After;
    public bool Applied; // später per Klick auf den Wert des Updates gesetzt
}

// Bericht des letzten Updates eines Spiels, liegt im Sicherungsordner des Spiels
class UpdateReport
{
    public string Source, From, To, Date, Notes, Page, Backup;
    public bool Merged, Template; // Merged: alte INI übernommen; Template: Standardwerte des alten Pakets bekannt
    public List<IniChange> Changes = new List<IniChange>();
}

static partial class Core
{
    // Seit v0.1.37 heißt das Paket "v0.1.37-Optiscaler-F5.zip" statt "OptiScaler-DLSSNR-F5-v0.1.36-with-dlss-fg.zip";
    // "Optional-…zip" sind Zusatzpakete, nicht OptiScaler.
    public static readonly Source F5 = new Source
    {
        Key = "f5", Name = "OptiScaler F5", Repo = "janblade/OptiScaler-F5-DLSSNR-Multipass",
        Asset = new Regex(@"^(?!Optional-).*optiscaler.*\.zip$", RegexOptions.IgnoreCase)
    };
    public static readonly Source[] Sources = { F5 };
    // angezeigt und per Contains verglichen (App.NoteBrush): als Eigenschaft, damit beide Seiten dieselbe Sprache haben
    public static string DlssnrMissing { get { return Lang.T("nvngx_dlssnr.dll fehlt", "nvngx_dlssnr.dll is missing"); } }
    public static string IniCheck { get { return Lang.T("bitte prüfen (Änderungen des letzten Updates)", "please check (what's new in the last update)"); } }
    public static readonly string DlssnrGuide = F5.Url + "/blob/main/INSTALL-DLSSNR.md";
    public static readonly string[] Apis = { "DX12", "DX11", "Vulkan" };
    const string Manifest = ".optiscaler-f5.manifest";
    // Namen, unter denen Windows bzw. das Spiel OptiScaler lädt (Liste aus dem F5-Setup-Skript).
    public static readonly string[] ProxyNames = { "dxgi.dll", "winmm.dll", "version.dll", "dbghelp.dll", "d3d12.dll", "wininet.dll", "winhttp.dll" };
    public const string AppName = "OptiScaler Hub";
    public const string TaskName = AppName;
    public const string AppId = "OptiScaler.Hub";
    const string BackupDir = ".optiscaler-hub-backups"; // alter Name in Legacy.BackupDir, MoveOldBackups zieht um
    static readonly Encoding Latin1 = Encoding.GetEncoding(28591); // bildet Bytes 1:1 ab, die INI bleibt in jeder Kodierung unverändert

    public static readonly bool Isolated = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("OSHUB_HOME"));
    public static readonly string Home = Isolated
        ? Environment.GetEnvironmentVariable("OSHUB_HOME")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OptiScaler-Hub");
    static string StateFile { get { return Path.Combine(Home, "state.json"); } }
    // die laufende exe: portabel, sie liegt, wo der Nutzer sie hinlegt
    public static string SelfPath { get { return Process.GetCurrentProcess().MainModule.FileName; } }

    // Hängt eine Zeile an Home\log.txt; ab 1 MB wird die Datei zu log.old.txt. Darf selbst nie scheitern.
    public static void Log(string text)
    {
        try
        {
            Directory.CreateDirectory(Home);
            string log = Path.Combine(Home, "log.txt");
            if (File.Exists(log) && new FileInfo(log).Length > 1024 * 1024)
            {
                string old = Path.Combine(Home, "log.old.txt");
                if (File.Exists(old)) File.Delete(old);
                File.Move(log, old);
            }
            File.AppendAllText(log, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + text + "\r\n", Encoding.UTF8);
        }
        catch (Exception) { }
    }

    // ---------- Zustand ----------

    public static bool StateExists { get { return File.Exists(StateFile); } }

    static string NotifiedFile { get { return Path.Combine(Home, "notified.txt"); } }

    static State ReadState(string file)
    {
        try { return new JavaScriptSerializer().Deserialize<State>(File.ReadAllText(file, Encoding.UTF8)); }
        catch (Exception) { return null; } // unlesbar oder kein gültiges JSON
    }

    // Beschädigte Liste: erst die Sicherung, sonst leer starten und die kaputte Datei aufheben
    public static State LoadState()
    {
        if (!StateExists) return new State();
        var s = ReadState(StateFile);
        if (s == null)
        {
            s = ReadState(StateFile + ".bak");
            string warning = s != null ? Lang.T("Spieleliste war beschädigt, die letzte Sicherung wurde geladen.", "The game list was damaged, the last backup was loaded.")
                : Lang.T("Spieleliste war beschädigt und wurde als state.json.defekt aufgehoben. Die Liste beginnt leer.", "The game list was damaged and was kept as state.json.defekt. The list starts empty.");
            if (s == null)
            {
                s = new State();
                // nicht löschen: sonst gilt der nächste Start als erster, und --notify verschluckt den Hinweis
                File.Copy(StateFile, StateFile + ".defekt", true);
            }
            s.warning = warning;
        }
        if (s.games == null) s.games = new List<string>();
        if (s.notified == null) s.notified = "";
        if (s.covers == null) s.covers = new Dictionary<string, string>();
        if (s.names == null) s.names = new Dictionary<string, string>();
        if (s.removed == null) s.removed = new List<string>();
        if (s.apis == null) s.apis = new Dictionary<string, string>();
        if (s.builds == null) s.builds = new Dictionary<string, string>();
        if (s.dllSkip == null) s.dllSkip = new List<string>();
        if (s.launchers == null) s.launchers = new Dictionary<string, string>();
        if (s.libraries == null) s.libraries = new List<string>();
        if (s.appids == null) s.appids = new Dictionary<string, string>();
        if (s.storeNames == null) s.storeNames = new Dictionary<string, string>();
        if (s.launcherNames == null) s.launcherNames = new Dictionary<string, string>();
        if (s.exes == null) s.exes = new Dictionary<string, string>();
        if (s.noUpscaler == null) s.noUpscaler = new Dictionary<string, string>();
        return s;
    }

    public static void SaveState(State s)
    {
        Directory.CreateDirectory(Home);
        // Erst vollständig schreiben, dann austauschen: ein Absturz mittendrin lässt die alte Liste ganz
        string tmp = StateFile + ".tmp";
        File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(s), new UTF8Encoding(false));
        if (StateExists) File.Replace(tmp, StateFile, StateFile + ".bak");
        else File.Move(tmp, StateFile);
    }

    public static string AddGame(State s, string path)
    {
        path = path.Trim('"').TrimEnd('\\');
        if (File.Exists(path))
        {
            bool shipping = path.EndsWith("-Shipping.exe", StringComparison.OrdinalIgnoreCase);
            path = Path.GetDirectoryName(path);
            // Unreal: der Starter im Hauptordner lädt nichts, OptiScaler gehört neben die *-Shipping.exe in Binaries\Win64
            string ship = shipping ? null : Walk(path, "*-Shipping.exe", 4).FirstOrDefault(f => f.IndexOf(@"\Engine\", StringComparison.OrdinalIgnoreCase) < 0);
            if (ship != null) path = Path.GetDirectoryName(ship);
        }
        if (!Directory.Exists(path)) throw new Exception(Lang.T("Ordner nicht gefunden: {0}", "Folder not found: {0}", path));
        if (!Directory.EnumerateFiles(path, "*.exe").Any())
            throw new Exception(Lang.T("Keine EXE in {0}. Es muss der Ordner mit der Spiel-EXE sein.", "No EXE in {0}. It must be the folder with the game EXE.", path));
        if (!s.games.Contains(path, StringComparer.OrdinalIgnoreCase)) s.games.Add(path);
        return path;
    }

    // Merkliste der Paket-Prüfsummen, Dateitypen der Effektpakete, Steam-installdir, INI-Zeilen ohne quadratische Laufzeit
    // Anfangsbuchstabe für den A–Z-Filter: Umlaute und Akzente zählen als Grundbuchstabe, Ziffern und andere Schriften als „#“
    public static string Initial(string name)
    {
        string decomposed;
        try { decomposed = (name ?? "").Normalize(NormalizationForm.FormD); }
        catch (ArgumentException) { return "#"; } // ungültiges UTF-16 (einzelnes Surrogat) im Namen
        foreach (char c in decomposed)
        {
            if (char.IsLetter(c)) { char u = char.ToUpperInvariant(c); return u >= 'A' && u <= 'Z' ? u.ToString() : "#"; }
            if (char.IsDigit(c) || char.IsSurrogate(c)) return "#"; // Zeichen außerhalb der Basisebene (z. B. 𠮷) sind kein A–Z
        }
        return "#";
    }

    // Suche nach dem Spielnamen: Groß- und Kleinschreibung und Akzente egal, leere Suche trifft alles
    public static bool NameMatches(string name, string query)
    {
        query = (query ?? "").Trim();
        return query == "" || CultureInfo.InvariantCulture.CompareInfo.IndexOf(name ?? "", query, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
    }

    static void FilterSelfTest(Action<bool, string> check)
    {
        check(Initial("Ärger") == "A" && Initial("éclair") == "E" && Initial(" „Zeta“") == "Z" && Initial("7 Days") == "#" && Initial("") == "#" && Initial(null) == "#"
            && Initial("ゼルダ") == "#" && Initial("\U00020BB7World") == "#" && Initial("\uD800World") == "#", "Anfangsbuchstabe falsch");
        check(NameMatches("Crimson Vale", " vale") && NameMatches("Pokémon Arena", "pokemon") && NameMatches("Aster Run", "") && !NameMatches("Aster Run", "xyz"),
            "Namenssuche falsch");
    }

    static void AuditSelfTest(Action<bool, string> check)
    {
        string list = Path.Combine(Path.GetTempPath(), "oshub-selftest-pakete-" + Guid.NewGuid().ToString("N") + ".sha256");
        try
        {
            KnownDigest(list, "v1-F5.zip", "AA11");
            KnownDigest(list, "v1-F5.zip", "aa11"); // gleiche Prüfsumme, andere Schreibweise
            KnownDigest(list, "v2-F5.zip", "BB22");
            bool refused = false;
            try { KnownDigest(list, "v1-F5.zip", "CC33"); } catch (Exception) { refused = true; }
            check(refused && File.ReadAllLines(list).Length == 2, "ersetztes Paket nicht abgelehnt");
            KnownDigest(list, "v3-F5.zip", "DD44", false);
            check(File.ReadAllLines(list).Length == 2, "reine Prüfung hat eingetragen");
            File.WriteAllText(list, File.ReadAllText(list).TrimEnd()); // Handbearbeitung: kein Zeilenende am Schluss
            KnownDigest(list, "v3-F5.zip", "DD44");
            refused = false;
            try { KnownDigest(list, "v2-F5.zip", "EE55", false); } catch (Exception) { refused = true; }
            check(refused && File.ReadAllLines(list).Length == 3, "Einträge nach Handbearbeitung zusammengeklebt");
        }
        finally { File.Delete(list); }

        check(IsEffectFile(@"x\Shaders\Bloom.FX") && IsEffectFile("lut.cube") && IsEffectFile("a.fxh")
            && !IsEffectFile("evil.dll") && !IsEffectFile("run.bat") && !IsEffectFile("dummy"), "Dateityp im Effektpaket falsch beurteilt");

        string apps = @"D:\SteamLibrary\steamapps";
        check(SteamGameDir(apps, "Cyberpunk 2077") == apps + @"\common\Cyberpunk 2077" && SteamGameDir(apps, @"..\..\Windows") == null
            && SteamGameDir(apps, @"C:\Windows") == null && SteamGameDir(apps, "..") == null && SteamGameDir(apps, "a/b") == null, "installdir nicht geprüft");

        check(NotTheGame.IsMatch(@"D:\S\Driver Booster for Steam\DpInst\x64\dpinst.exe") && NotTheGame.IsMatch(@"D:\S\Palworld\PalServer-Win64-Shipping-Cmd.exe")
            && NotTheGame.IsMatch(@"D:\S\SteamVR\bin\win64\vrserver.exe") && NotTheGame.IsMatch(@"D:\S\SteamVR\tools\steamvr_media_player\win64\media_player.exe")
            && !NotTheGame.IsMatch(@"D:\S\Observer System Redux\Observer.exe") && !NotTheGame.IsMatch(@"D:\S\Cyberpunk 2077\bin\x64\Cyberpunk2077.exe"), "Nicht-Spiel-exe falsch erkannt");
        check(!NotGameExe(@"D:\OptiScaler\Spiele\X", @"D:\OptiScaler\Spiele\X\X.exe") && NotGameExe(@"D:\G\X\", @"D:\G\X\OptiScaler\a.exe")
            && NotGameExe(@"D:\G\X", @"D:\G\X\.optiscaler-backup\X.exe") && NotGameExe(@"D:\S\Demo\Redist", @"D:\S\Demo\Redist\PhysX.exe") && NotGameExe(@"D:\S\_CommonRedist\PhysX", @"D:\S\_CommonRedist\PhysX\PhysX.exe")
            && !NotGameExe(@"D:\", @"D:\Game.exe") && !NotGameExe(@"D:\S\OptiScaler", @"D:\S\OptiScaler\Game.exe"), "Ordner über dem Spiel schließt dessen exe aus");
        string lib = Path.Combine(Path.GetTempPath(), "oshub-selftest-vac-" + Guid.NewGuid().ToString("N"));
        try
        {
            string cs = Path.Combine(lib, @"steamapps\common\Counter-Strike Global Offensive\game\bin\win64"), other = Path.Combine(lib, @"steamapps\common\Anderes\bin");
            Directory.CreateDirectory(cs);
            Directory.CreateDirectory(other);
            File.WriteAllText(Path.Combine(lib, @"steamapps\appmanifest_730.acf"), "\"AppState\"\n{\n\t\"appid\"\t\t\"730\"\n\t\"installdir\"\t\t\"Counter-Strike Global Offensive\"\n}\n");
            File.WriteAllText(Path.Combine(lib, @"steamapps\appmanifest_99.acf"), "\"AppState\"\n{\n\t\"appid\"\t\t\"99\"\n\t\"installdir\"\t\t\"Anderes\"\n}\n");
            check(AntiCheat(cs) == "Valve Anti-Cheat" && AntiCheat(other) == null, "VAC-Spiel nicht erkannt");
        }
        finally { DeleteTestDir(lib); }

        var old = new Regex(@"^(\s*)([^;#\[=\s][^=]*?)(\s*=\s*)(.*?)(\s*)$");
        foreach (string l in new[] { "Key=Value", "  Key = Value  ", "Frame Gen = auto ; x", "a=", "a =  ", "; kommentar = x", "[Sektion]", "x=y=z", "k=\tv\t", "=v", " k  =v w ", "k" })
        {
            Match a = old.Match(l), b = IniKey.Match(l);
            check(a.Success == b.Success && Enumerable.Range(1, 5).All(g => a.Groups[g].Value == b.Groups[g].Value), "INI-Zeile anders gelesen: " + l);
        }
        var sw = Stopwatch.StartNew();
        IniKey.Match("a" + new string(' ', 40000) + "b");
        IniKey.Match("a=b" + new string(' ', 40000) + "c");
        check(sw.ElapsedMilliseconds < 500, "lange INI-Zeile braucht " + sw.ElapsedMilliseconds + " ms");
    }

    // installdir aus einem appmanifest: nur ein Ordnername direkt unter steamapps\common, kein absoluter Pfad und kein ..\ (sonst null)
    static string SteamGameDir(string steamapps, string installdir)
    {
        if (installdir.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || installdir.Trim('.', ' ') == "") return null;
        return Path.Combine(steamapps, "common", installdir);
    }

    // links = false: Unterordner, die Links sind (Junction, Symlink), auslassen. Für alles, was danach Dateien ersetzt oder verschiebt.
    static IEnumerable<string> Walk(string dir, string pattern, int maxDepth = int.MaxValue, bool links = true)
    {
        var pending = new Stack<KeyValuePair<string, int>>();
        pending.Push(new KeyValuePair<string, int>(dir, 0));
        while (pending.Count > 0)
        {
            var d = pending.Pop();
            string[] files, subs;
            try
            {
                files = Directory.GetFiles(d.Key, pattern);
                subs = d.Value < maxDepth ? Directory.GetDirectories(d.Key) : new string[0];
                if (!links) subs = subs.Where(s => !IsLink(s)).ToArray();
            }
            catch (UnauthorizedAccessException) { continue; }
            catch (IOException) { continue; }
            foreach (var f in files) yield return f;
            foreach (var x in subs) pending.Push(new KeyValuePair<string, int>(x, d.Value + 1));
        }
    }

    public static List<string> FindSteamGames()
    {
        var found = new List<string>();
        var steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        if (steam == null) return found;
        string vdf = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
        if (!File.Exists(vdf)) return found;
        foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
        {
            string steamapps = Path.Combine(m.Groups[1].Value.Replace(@"\\", @"\"), "steamapps");
            if (!Directory.Exists(steamapps)) continue;
            // Nur was Steam als installiert führt; nach einer Deinstallation bleiben oft Ordner mit Spielständen übrig.
            foreach (string acf in Directory.GetFiles(steamapps, "appmanifest_*.acf"))
            {
                string text;
                try { text = File.ReadAllText(acf); }
                catch (IOException) { continue; } // gesperrte oder kaputte Datei: die übrigen Spiele trotzdem finden
                var dir = Regex.Match(text, "\"installdir\"\\s+\"([^\"]+)\"");
                string game = dir.Success ? SteamGameDir(steamapps, dir.Groups[1].Value) : null;
                if (game == null || !Directory.Exists(game)) continue;
                string exeDir = GameExeDir(game);
                if (exeDir != null) found.Add(exeDir);
            }
        }
        return found;
    }

    // Ordner der Spiel-exe in einem Spielordner; null ohne passende exe
    public static string GameExeDir(string game)
    {
        // Tiefe 5 reicht für Unreal (Spiel\Binaries\Win64) und hält große Ordner kurz.
        // Eine INI ohne exe daneben ist meist die Kopie in der Sicherung, etwa nach einer Deinstallation.
        string ini = Walk(game, "OptiScaler.ini", 5).FirstOrDefault(i => Directory.EnumerateFiles(Path.GetDirectoryName(i), "*.exe").Any());
        if (ini != null) return Path.GetDirectoryName(ini);
        // Bei Unreal ist die Shipping-exe in Binaries\Win64 die größte, nicht der kleine Starter im Hauptordner.
        string exe = Walk(game, "*.exe", 5).Where(f => !NotGameExe(game, f) && Is64Bit(f))
            .OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault();
        return exe == null ? null : Path.GetDirectoryName(exe);
    }

    // shortcut: Namensliste statt echter Erkennung; ein Spiel mit "launcher" im exe-Namen wird übersprungen, dann von Hand hinzufügen.
    static readonly Regex NotTheGame = new Regex(@"\\(_?CommonRedist|Redist|Redistributables?|DirectX|Support|Installers?)\\|[^\\]*(unins|crash|setup|redist|launcher|helper|install|update|report|vc_|dxsetup|dotnet|prereq|easyanticheat|battleye|cefprocess|subprocess|dpinst|(?<!ob)server|vrmonitor|media_player)[^\\]*$",
        RegexOptions.IgnoreCase);
    // OptiScaler-Ordner und Sicherungen im Spiel: nur unterhalb des Spielordners geprüft, ein Ordner wie D:\OptiScaler darüber schließt nichts aus
    static readonly Regex OurFolder = new Regex(@"\\(OptiScaler|\.optiscaler[^\\]*|\.dlss-unlocked[^\\]*)\\", RegexOptions.IgnoreCase);
    static bool NotGameExe(string root, string f) { return NotTheGame.IsMatch(f) || OurFolder.IsMatch(f.Substring(root.TrimEnd('\\').Length)); }

    // OptiScaler gibt es nur für 64-Bit-Spiele: Maschinentyp im PE-Kopf ist dann 0x8664.
    static bool Is64Bit(string exe)
    {
        try
        {
            using (var r = new BinaryReader(File.OpenRead(exe)))
            {
                if (r.BaseStream.Length < 0x40) return false;
                r.BaseStream.Position = 0x3C;
                int pe = r.ReadInt32();
                if (pe < 0 || pe + 6 > r.BaseStream.Length) return false;
                r.BaseStream.Position = pe;
                return r.ReadUInt32() == 0x4550 && r.ReadUInt16() == 0x8664;
            }
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    // Pfad ab "\common\": bleibt gleich, wenn Steam ein Spiel in eine andere Bibliothek verschiebt. null außerhalb von Steam.
    public static string SteamTail(string dir)
    {
        int i = dir.IndexOf(@"\common\", StringComparison.OrdinalIgnoreCase);
        return i < 0 ? null : dir.Substring(i);
    }

    // Reiter eines Spielordners: gemerkter Launcher, sonst „Steam“ unter steamapps\common, sonst „Eigene“
    public static string LauncherOf(Dictionary<string, string> launchers, string dir)
    {
        foreach (var kv in launchers) if (string.Equals(kv.Key, dir, StringComparison.OrdinalIgnoreCase)) return kv.Value;
        return dir.IndexOf(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase) >= 0 ? "Steam" : "Eigene";
    }

    // Der Steam-Spielordner (…\common\<Spiel>) eines Pfads darin; null außerhalb von Steam.
    public static string SteamFolder(string dir)
    {
        int i = dir.IndexOf(@"\common\", StringComparison.OrdinalIgnoreCase);
        if (i < 0) return null;
        int j = dir.IndexOf('\\', i + 8);
        return j < 0 ? dir : dir.Substring(0, j);
    }

    // Name aus dem Pfad: Steam-Spielordner, sonst der erste Ordner über Win64, Binaries und Co.
    public static string FolderName(string dir)
    {
        string steam = SteamFolder(dir);
        if (steam != null) return Path.GetFileName(steam);
        var skip = new[] { "win64", "x64", "bin", "binaries", "content", "retail", "shipping" };
        while (skip.Contains(Path.GetFileName(dir).ToLowerInvariant()) && Path.GetFileName(Path.GetDirectoryName(dir) ?? "") != "") dir = Path.GetDirectoryName(dir);
        return Path.GetFileName(dir);
    }

    // Ordnet einen Spielordner über die appmanifest-Dateien seiner Steam-Bibliothek zu.
    public static SteamGame FindSteamGame(string dir)
    {
        int i = dir.IndexOf(@"\common\", StringComparison.OrdinalIgnoreCase);
        if (i < 0) return null;
        string steamapps = dir.Substring(0, i);
        string installDir = dir.Substring(i + 8).Split('\\')[0];
        foreach (string acf in Directory.GetFiles(steamapps, "appmanifest_*.acf"))
        {
            string text = File.ReadAllText(acf);
            var m = Regex.Match(text, "\"installdir\"\\s+\"([^\"]+)\"");
            if (!m.Success || !string.Equals(m.Groups[1].Value, installDir, StringComparison.OrdinalIgnoreCase)) continue;
            return new SteamGame
            {
                AppId = Regex.Match(text, "\"appid\"\\s+\"(\\d+)\"").Groups[1].Value,
                Name = Regex.Match(text, "\"name\"\\s+\"([^\"]+)\"").Groups[1].Value,
                BuildId = Regex.Match(text, "\"buildid\"\\s+\"(\\d+)\"").Groups[1].Value
            };
        }
        return null;
    }

    // Steam-buildid, nach jeder Installation in state.builds gemerkt: weicht sie später ab, hat Steam das Spiel aktualisiert. null außerhalb von Steam.
    public static string SteamBuild(string dir)
    {
        try
        {
            SteamGame g = FindSteamGame(dir);
            return g == null || g.BuildId == "" ? null : g.BuildId;
        }
        catch (Exception) { return null; } // nur für einen Hinweis: die Installation ist fertig
    }

    // Erst der Bilder-Cache von Steam, sonst einmalig vom Steam-CDN laden.
    public static string FindCover(string appId)
    {
        var steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        if (steam != null)
        {
            string cache = Path.Combine(steam, @"appcache\librarycache");
            string flat = Path.Combine(cache, appId + "_library_600x900.jpg");
            if (File.Exists(flat)) return flat;
            string own = Path.Combine(cache, appId);
            if (Directory.Exists(own))
            {
                // manche Spiele haben im Cache nur das kleinere Hochformat library_capsule (300x450)
                string hit = Walk(own, "library_600x900*.jpg").FirstOrDefault() ?? Walk(own, "library_capsule*.jpg").FirstOrDefault();
                if (hit != null) return hit;
            }
        }
        string covers = Path.Combine(Home, "covers");
        string local = Path.Combine(covers, appId + ".jpg");
        if (File.Exists(local)) return local;
        string none = Path.Combine(covers, appId + ".none"); // Steam hat kein Bild: nicht bei jedem Start erneut fragen
        if (File.Exists(none)) return null;
        Directory.CreateDirectory(covers);
        try
        {
            var req = (HttpWebRequest)WebRequest.Create("https://cdn.cloudflare.steamstatic.com/steam/apps/" + appId + "/library_600x900.jpg");
            req.Timeout = req.ReadWriteTimeout = 10000; // nur ein Bild: nicht 100 s auf einen hängenden Server warten
            using (var res = req.GetResponse())
            using (var input = res.GetResponseStream())
            using (var output = File.Create(local))
                input.CopyTo(output);
            return local;
        }
        catch (Exception e)
        {
            if (!(e is WebException || e is IOException)) throw;
            File.Delete(local);
            var http = e is WebException ? ((WebException)e).Response as HttpWebResponse : null;
            if (http != null && http.StatusCode == HttpStatusCode.NotFound) File.WriteAllText(none, "");
            return null;
        }
    }

    // „Bilder neu suchen“: Spiele ohne Bild fragen Steam beim nächsten Laden wieder
    public static void ClearCoverMarks()
    {
        string covers = Path.Combine(Home, "covers");
        if (Directory.Exists(covers)) foreach (string f in Directory.GetFiles(covers, "*.none")) File.Delete(f);
    }

    // Antwort der Steam-Store-Suche: items[] mit id und name, in Steams Reihenfolge; nur Spiele, höchstens 20
    public static List<StoreHit> ParseStoreSearch(string json)
    {
        var hits = new List<StoreHit>();
        var d = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
        object items;
        if (d == null || !d.TryGetValue("items", out items) || !(items is object[])) return hits;
        foreach (var it in ((object[])items).OfType<Dictionary<string, object>>())
        {
            object id, name, type;
            if (!it.TryGetValue("id", out id) || !it.TryGetValue("name", out name) || !(name is string)) continue;
            if (it.TryGetValue("type", out type) && type as string != "app") continue;
            string appId = Convert.ToString(id, CultureInfo.InvariantCulture);
            if (!Regex.IsMatch(appId, @"^\d{1,10}$")) continue; // landet in Dateinamen und Adressen
            hits.Add(new StoreHit { AppId = appId, Name = ((string)name).Trim() });
            if (hits.Count == 20) break;
        }
        return hits;
    }

    // Steam-Store-Suche ohne Schlüssel; wirft bei Netzfehler, Zeitüberschreitung oder Drosselung (429)
    public static List<StoreHit> StoreSearch(string name)
    {
        var req = (HttpWebRequest)WebRequest.Create("https://store.steampowered.com/api/storesearch/?term=" + Uri.EscapeDataString(name) + "&l=english&cc=US");
        req.UserAgent = "optiscaler-hub";
        req.Timeout = req.ReadWriteTimeout = 10000; // hält sonst bis zu 100 s die API-Erkennung und die DLL-Suche auf
        using (var res = req.GetResponse())
        using (var reader = new StreamReader(res.GetResponseStream(), Encoding.UTF8))
            return ParseStoreSearch(reader.ReadToEnd());
    }

    // Name a (Ordner oder Anzeige) passt zum Store-Namen b: gleich bis auf Groß-/Kleinschreibung, Zeichen wie ™ : -,
    // oder b ist der Anfang von a in ganzen Wörtern („Empire“ zu „Empire of the Ants“). Ein längerer Store-Name
    // (Demo, Soundtrack, DLC), ein Wort aus der Mitte („Ants“) oder der Vorgänger („Dying Light“ zu „Dying Light 2“) passt nicht.
    public static bool NameSimilar(string a, string b)
    {
        Func<string, string> norm = s => " " + Regex.Replace((s ?? "").ToLowerInvariant(), @"[^\p{L}\p{N}]+", " ").Trim() + " ";
        string x = norm(a), y = norm(b);
        return y.Trim() != "" && x.StartsWith(y, StringComparison.Ordinal) && (x.Length == y.Length || !char.IsDigit(x[y.Length]));
    }

    // ---------- Versionen ----------

    public static Version ToVersion(string text)
    {
        var m = Regex.Match(text ?? "", @"\d+(\.\d+)+");
        if (!m.Success) return null;
        // auf 4 Stellen auffüllen: 0.9.81 wäre sonst kleiner als 0.9.81.0
        var p = m.Value.Split('.').Concat(new[] { "0", "0", "0" }).Take(4);
        return new Version(string.Join(".", p));
    }

    public static string Short(Version v)
    {
        return v.Revision == 0 ? v.ToString(3) : v.ToString();
    }

    // Seitenleiste: "vor 5 Std. · 517 MB", ab einer Woche "04.11. · 517 MB"; F5 bessert oft am selben Tag nach
    public static string ReleaseInfo(Release r, DateTime nowUtc)
    {
        var parts = new List<string>();
        if (r.Published != DateTime.MinValue)
        {
            var age = nowUtc - r.Published;
            if (age < TimeSpan.Zero) age = TimeSpan.Zero;
            string ago = age.TotalHours < 1 ? Lang.T("vor {0} Min.", "{0} min ago", Math.Max(1, (int)age.TotalMinutes))
                : age.TotalDays < 1 ? Lang.T("vor {0} Std.", "{0} h ago", (int)age.TotalHours)
                : age.TotalDays < 2 ? Lang.T("vor 1 Tag", "1 day ago")
                : age.TotalDays < 7 ? Lang.T("vor {0} Tagen", "{0} days ago", (int)age.TotalDays) : null;
            parts.Add(ago ?? r.Published.ToLocalTime().ToString(Lang.T("dd.MM.", "MM/dd"), CultureInfo.InvariantCulture));
        }
        if (r.Size > 0) parts.Add(Math.Max(1, Math.Round(r.Size / 1048576.0)) + " MB"); // geschütztes Leerzeichen: kein Umbruch vor MB
        return string.Join(" · ", parts);
    }

    // Erste Zeilen der Release-Notizen ohne Markdown-Zeichen, für den Tooltip
    public static string NotesPreview(string notes)
    {
        var lines = (notes ?? "").Split('\n').Select(l => Regex.Replace(l, @"\*\*|`|^\s*[#>]+\s*", "").Trim()).Where(l => l != "").Take(6);
        string text = string.Join("\n", lines);
        return text.Length > 600 ? text.Substring(0, 600) + " …" : text;
    }

    static T GitHub<T>(string path)
    {
        var req = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + path);
        req.UserAgent = "optiscaler-hub";
        req.Accept = "application/vnd.github+json";
        req.Timeout = 30000;
        string json;
        using (var res = req.GetResponse())
        using (var r = new StreamReader(res.GetResponseStream(), Encoding.UTF8))
            json = r.ReadToEnd();
        return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<T>(json);
    }

    public static Release GetLatest(Source src)
    {
        Release r = ParseRelease(src, GitHub<Dictionary<string, object>>(src.Repo + "/releases/latest"));
        // ohne Version wären Statusanzeige und Versionsprüfung nach der Installation falsch
        if (r.Version == null) throw new Exception(Lang.T("Versionsnummer im Tag nicht erkannt: {0}", "Version number not recognized in tag: {0}", r.Tag));
        if (r.Url == null) throw new Exception(Lang.T("{0} {1} enthält kein passendes Paket.", "{0} {1} has no matching package.", src.Name, r.Tag));
        return r;
    }

    // Url bleibt null, wenn kein Paket des Releases passt
    static Release ParseRelease(Source src, Dictionary<string, object> rel)
    {
        string tag = (string)rel["tag_name"];
        object page, notes, published;
        rel.TryGetValue("html_url", out page);
        rel.TryGetValue("body", out notes);
        rel.TryGetValue("published_at", out published);
        DateTime when;
        if (!DateTime.TryParse(published as string, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out when)) when = DateTime.MinValue;
        var r = new Release
        {
            Source = src, Tag = tag, Version = ToVersion(tag),
            // nur Seiten auf github.com öffnen
            Page = (page as string ?? "").StartsWith("https://github.com/") ? (string)page : src.Url + "/releases",
            Notes = notes as string ?? "", Published = when
        };
        foreach (Dictionary<string, object> a in (System.Collections.IEnumerable)rel["assets"])
        {
            string name = (string)a["name"];
            if (!src.Asset.IsMatch(name)) continue;
            object digest, size;
            a.TryGetValue("digest", out digest);
            a.TryGetValue("size", out size);
            r.Name = name;
            r.Url = (string)a["browser_download_url"];
            r.Sha256 = ((digest as string) ?? "").Replace("sha256:", "");
            r.Size = size == null ? 0 : Convert.ToInt64(size);
            break;
        }
        return r;
    }

    // Eine GitHub-Abfrage je Aufruf. null, wenn unter den letzten 10 Releases kein älteres mit passendem Paket ist.
    public static Release GetPrevious(Source src, Version installed)
    {
        var list = GitHub<List<Dictionary<string, object>>>(src.Repo + "/releases?per_page=10");
        // Vorabversionen bietet /releases/latest auch nicht an
        return PreviousRelease(list.Where(r => !true.Equals(r.ContainsKey("prerelease") ? r["prerelease"] : null)).Select(r => ParseRelease(src, r)).ToList(), installed);
    }

    // Installiert ist das neueste Release bis zur DLL-Version (F5 v0.1.38 liefert 0.1.38.1), vorherig das nächstältere mit Paket.
    public static Release PreviousRelease(List<Release> releases, Version installed)
    {
        var sorted = releases.Where(r => r.Version != null).OrderByDescending(r => r.Version).ToList();
        Release current = sorted.FirstOrDefault(r => r.Version <= installed);
        return current == null ? null : sorted.FirstOrDefault(r => r.Version < current.Version && r.Url != null);
    }

    // Findet die installierte OptiScaler-DLL; File ist null, wenn keine da ist.
    public static Proxy GetProxy(string dir)
    {
        // Auch eigene Namen stehen als file= in der Liste. Nur DLLs direkt im Spielordner prüfen.
        string api;
        IEnumerable<string> listed = new string[0];
        try { listed = ReadManifest(dir, out api).Where(ValidDllName); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        foreach (string name in listed.Concat(ProxyNames).Concat(new[] { Legacy.Asi }).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string f = Path.Combine(dir, name);
            if (!File.Exists(f)) continue;
            var info = FileVersionInfo.GetVersionInfo(f);
            if (info.ProductName == "OptiScaler")
                return new Proxy { File = f, Version = ToVersion(info.FileVersion) };
        }
        return new Proxy();
    }

    static string ProductOf(string file)
    {
        return File.Exists(file) ? FileVersionInfo.GetVersionInfo(file).ProductName : null;
    }

    // Name ist frei, wenn dort nichts liegt, OptiScaler (wird ersetzt) oder ReShade, das ohnehin weichen soll.
    public static bool IsFree(string dir, string name, bool reshadeGoes)
    {
        string product = ProductOf(Path.Combine(dir, name));
        return !File.Exists(Path.Combine(dir, name)) || product == "OptiScaler" || (reshadeGoes && product == "ReShade");
    }

    // Vorschlag für die OptiScaler-DLL: dxgi.dll lädt in DX11/DX12 am zuverlässigsten, Vulkan lädt kein dxgi.dll,
    // und neben einem getrennten ReShade (meist dxgi.dll) ist version.dll der übliche Ausweich-Name.
    public static string SuggestProxy(string dir, Source src, string api, string reshadeMode, string reshadeName, bool reshadeGoes)
    {
        string[] order = api == "Vulkan" ? new[] { "winmm.dll", "version.dll" }
            : reshadeMode == "separate" ? new[] { "version.dll", "winmm.dll", "dxgi.dll" }
            : new[] { "dxgi.dll", "winmm.dll", "version.dll" };
        foreach (string n in order)
            if (!string.Equals(n, reshadeName, StringComparison.OrdinalIgnoreCase) && IsFree(dir, n, reshadeGoes)) return n;
        return order[0];
    }

    // ReShade getrennt: dxgi.dll ist der übliche Name, d3d12.dll bzw. d3d11.dll die Alternative.
    public static string[] ReShadeNames(string api)
    {
        return api == "DX11" ? new[] { "dxgi.dll", "d3d11.dll" } : new[] { "dxgi.dll", "d3d12.dll" };
    }

    // ---------- INI ----------

    // Gruppen: Einzug, Schlüssel, „ = “, Wert, Leerraum am Ende. Gierig statt faul: die faulen Teile vor \s* liefen bei langen Leerzeichenfolgen quadratisch.
    static readonly Regex IniKey = new Regex(@"^(\s*)([^;#\[=\s](?:[^=]*[^=\s])?)(\s*=\s*)((?:.*\S)?)(\s*)$");
    static readonly Regex IniSection = new Regex(@"^\s*\[([^\]]+)\]\s*$");

    static List<KeyValuePair<string, IniEntry>> ReadIni(string text)
    {
        var values = new List<KeyValuePair<string, IniEntry>>();
        string section = "";
        foreach (string line in Regex.Split(text, "\r?\n"))
        {
            var s = IniSection.Match(line);
            if (s.Success) { section = s.Groups[1].Value; continue; }
            var k = IniKey.Match(line);
            if (k.Success)
                values.Add(new KeyValuePair<string, IniEntry>(section.ToLowerInvariant() + "|" + k.Groups[2].Value.ToLowerInvariant(),
                    new IniEntry { Section = section, Key = k.Groups[2].Value, Value = k.Groups[4].Value }));
        }
        return values;
    }

    // Neue Vorlage bleibt samt Kommentaren erhalten, nur die Werte kommen aus der alten INI.
    // Das Overlay speichert auch Schlüssel, die in der Vorlage fehlen: eigene Werte davon
    // bleiben in ihrer Sektion erhalten, "auto" ist der Standard und entfällt.
    // Mit der Vorlage der alten Paket-INI zählt nur, was davon abweicht: neue Standardwerte bleiben so stehen.
    public static MergeResult MergeIni(string oldText, string newText, string templateText = null)
    {
        var tpl = new Dictionary<string, string>();
        if (templateText != null) foreach (var e in ReadIni(templateText)) tpl[e.Key] = e.Value.Value;
        string tv;
        var old = new Dictionary<string, IniEntry>();
        var oldOrder = ReadIni(oldText).Where(e => templateText != null
            ? !(tpl.TryGetValue(e.Key, out tv) && tv == e.Value.Value)
            : !string.Equals(e.Value.Value, "auto", StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var e in oldOrder) old[e.Key] = e.Value;
        var inNew = new HashSet<string>(ReadIni(newText).Select(e => e.Key));

        // Bericht: was mit jedem Wert passiert. Ohne Vorlage ist der alte Standard unbekannt, dann gibt es keine Konflikte.
        var changes = new List<IniChange>();
        var oldAll = new Dictionary<string, string>();
        foreach (var e in ReadIni(oldText)) oldAll[e.Key] = e.Value.Value;
        var reported = new HashSet<string>();
        foreach (var e in ReadIni(newText))
        {
            if (!reported.Add(e.Key)) continue;
            string nv = e.Value.Value, t = null, prev = null;
            bool hasT = templateText != null && tpl.TryGetValue(e.Key, out t);
            if (hasT) prev = t; else oldAll.TryGetValue(e.Key, out prev); // bisheriger Standard bzw. ohne Vorlage der alte Wert
            IniEntry o;
            var c = new IniChange { Section = e.Value.Section, Key = e.Value.Key, After = nv, Before = hasT ? t : null };
            if (old.TryGetValue(e.Key, out o))
            {
                if (o.Value == nv) continue;
                c.Mine = o.Value;
                c.Kind = hasT && t != nv ? "conflict" : "own";
            }
            else if (prev != null)
            {
                if (prev == nv) continue;
                c.Kind = "updated";
                c.Before = prev;
            }
            else c.Kind = "new";
            changes.Add(c);
        }

        var extras = new Dictionary<string, List<IniEntry>>();
        var extraOrder = new List<string>();
        int kept = 0;
        foreach (var e in oldOrder)
        {
            if (inNew.Contains(e.Key) || old[e.Key] != e.Value) continue;
            if (string.Equals(e.Value.Value, "auto", StringComparison.OrdinalIgnoreCase)) continue;
            string s = e.Value.Section.ToLowerInvariant();
            if (!extras.ContainsKey(s)) { extras[s] = new List<IniEntry>(); extraOrder.Add(s); }
            extras[s].Add(e.Value);
            kept++;
            // stand in der alten Paket-INI und fehlt in der neuen: vom Update entfernt, dein Wert wirkt vermutlich nicht mehr
            string t2;
            changes.Add(new IniChange { Section = e.Value.Section, Key = e.Value.Key, Mine = e.Value.Value,
                Kind = templateText != null && tpl.TryGetValue(e.Key, out t2) ? "gone" : "extra", Before = templateText != null && tpl.TryGetValue(e.Key, out t2) ? t2 : null });
            reported.Add(e.Key);
        }
        if (templateText != null)
            foreach (var e in ReadIni(templateText))
                if (!inNew.Contains(e.Key) && reported.Add(e.Key))
                    changes.Add(new IniChange { Section = e.Value.Section, Key = e.Value.Key, Kind = "removed", Before = e.Value.Value });

        string nl = newText.Contains("\r\n") ? "\r\n" : "\n";
        var sb = new StringBuilder();
        Action<string> flush = s =>
        {
            if (!extras.ContainsKey(s)) return;
            foreach (var x in extras[s]) sb.Append(x.Key + " = " + x.Value + nl);
            extras.Remove(s);
        };

        string section = "";
        int changed = 0;
        foreach (string raw in Regex.Split(newText, "(?<=\n)"))
        {
            if (raw.Length == 0) continue; // Split liefert nach dem letzten Zeilenende ein leeres Element
            string eol = raw.EndsWith("\r\n") ? "\r\n" : raw.EndsWith("\n") ? "\n" : "";
            string line = raw.Substring(0, raw.Length - eol.Length);
            var s = IniSection.Match(line);
            if (s.Success)
            {
                flush(section);
                section = s.Groups[1].Value.ToLowerInvariant();
            }
            else
            {
                var k = IniKey.Match(line);
                IniEntry o;
                if (k.Success && old.TryGetValue(section + "|" + k.Groups[2].Value.ToLowerInvariant(), out o) && o.Value != k.Groups[4].Value)
                {
                    line = k.Groups[1].Value + k.Groups[2].Value + k.Groups[3].Value + o.Value + k.Groups[5].Value;
                    changed++;
                }
            }
            sb.Append(line).Append(eol);
        }
        if (extras.Count > 0 && sb.Length > 0 && sb[sb.Length - 1] != '\n') sb.Append(nl);
        flush(section);
        // Sektionen, die es in der neuen Vorlage gar nicht mehr gibt
        foreach (string s in extraOrder.Where(extras.ContainsKey).ToList())
        {
            sb.Append("[" + extras[s][0].Section + "]" + nl);
            flush(s);
        }
        return new MergeResult { Text = sb.ToString(), Changed = changed, Kept = kept, Changes = changes };
    }

    // ---------- Bericht des letzten Updates ----------

    public static readonly string[] ChangeKinds = { "conflict", "gone", "updated", "new", "removed", "own", "extra" };

    // Überschrift je Gruppe im Änderungsbericht, Deutsch und Englisch in einfacher Sprache
    public static string ChangeGroup(string kind, bool en)
    {
        switch (kind)
        {
            case "conflict": return en ? "Check: the update also changed these" : "Prüfen: hier hat das Update auch etwas geändert";
            case "gone": return en ? "Check: these settings no longer exist" : "Prüfen: diese Einstellungen gibt es nicht mehr";
            case "updated": return en ? "Changed by the update" : "Vom Update geändert";
            case "new": return en ? "New settings" : "Neue Einstellungen";
            case "removed": return en ? "Removed settings" : "Entfernte Einstellungen";
            case "own": return en ? "Your values, kept" : "Deine Werte, übernommen";
            default: return en ? "Your extra values, kept" : "Deine zusätzlichen Werte, übernommen";
        }
    }

    // Ein Satz je Wert, ohne Fachwörter
    public static string ChangeText(IniChange c, bool en)
    {
        if (c.Applied) return en ? "Update value applied: " + c.After + " (yours was " + c.Mine + ")." : "Wert des Updates übernommen: " + c.After + " (deiner war " + c.Mine + ").";
        switch (c.Kind)
        {
            case "conflict": return en
                ? "You set " + c.Mine + ". The update changed the default from " + c.Before + " to " + c.After + ". Your " + c.Mine + " stays. Check if it still fits."
                : "Du hattest " + c.Mine + " eingestellt. Das Update ändert den Standard von " + c.Before + " auf " + c.After + ". Dein Wert " + c.Mine + " bleibt. Prüfe, ob er noch passt.";
            case "gone": return en
                ? "You set " + c.Mine + ". The new version no longer has this setting. Your value is still in the file but probably does nothing."
                : "Du hattest " + c.Mine + " eingestellt. Die neue Version hat diese Einstellung nicht mehr. Dein Wert steht noch in der Datei, wirkt aber vermutlich nicht.";
            case "updated": return en
                ? "Now " + c.After + ", before " + c.Before + ". You had not changed it."
                : "Jetzt " + c.After + ", vorher " + c.Before + ". Du hattest hier nichts geändert.";
            case "new": return en ? "New in this version, set to " + c.After + "." : "Neu in dieser Version, steht auf " + c.After + ".";
            case "removed": return en ? "No longer in the new version (was " + c.Before + ")." : "Nicht mehr in der neuen Version (war " + c.Before + ").";
            case "own": return en
                ? "Your " + c.Mine + " stays" + (c.After == null ? "." : " (the update default would be " + c.After + ").")
                : "Dein Wert " + c.Mine + " bleibt" + (c.After == null ? "." : " (Standard des Updates wäre " + c.After + ").");
            default: return en
                ? "Your " + c.Mine + " stays. The new package file does not list this setting; the in-game menu saves some settings on its own."
                : "Dein Wert " + c.Mine + " bleibt. Die neue Paket-INI nennt diese Einstellung nicht; das Menü im Spiel speichert manche Einstellungen selbst.";
        }
    }

    // Release-Notizen ganz, ohne Markdown-Zeichen, Aufzählungen als Punkte
    public static string NotesText(string notes)
    {
        var lines = (notes ?? "").Replace("\r", "").Split('\n')
            .Select(l => Regex.Replace(Regex.Replace(l, @"\*\*|`|^\s*[#>]+\s*", ""), @"^(\s*)[-*]\s+", "$1• ").TrimEnd());
        return Regex.Replace(string.Join("\n", lines), @"\n{3,}", "\n\n").Trim();
    }

    // Google Übersetzer im Browser; die Adresse nimmt nur den Anfang langer Notizen auf.
    // truncated: true, wenn abgeschnitten wurde
    public static string TranslateUrl(string text, out bool truncated)
    {
        const int max = 4500; // Google übersetzt per Adresse bis 5000 Zeichen
        truncated = text.Length > max;
        if (truncated)
        {
            int cut = text.LastIndexOf('\n', max);
            cut = cut > max / 2 ? cut : char.IsHighSurrogate(text[max - 1]) ? max - 1 : max; // kein halbes Emoji, sonst wirft EscapeDataString
            text = text.Substring(0, cut);
        }
        return "https://translate.google.com/?sl=en&tl=de&op=translate&text=" + Uri.EscapeDataString(text);
    }

    static string ReportFile(string dir) { return Path.Combine(dir, BackupDir, "last-update.json"); }

    public static void SaveReport(string dir, UpdateReport r)
    {
        File.WriteAllText(ReportFile(dir), new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(r), new UTF8Encoding(false));
    }

    // null, wenn es noch kein Update über den Hub gab oder die Datei kaputt ist
    public static UpdateReport LoadReport(string dir)
    {
        try
        {
            string file = ReportFile(dir);
            if (!File.Exists(file)) file = Path.Combine(dir, Legacy.BackupDir, "last-update.json"); // noch nicht umgezogen
            var r = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<UpdateReport>(File.ReadAllText(file, Encoding.UTF8));
            if (r != null) r.Changes = (r.Changes ?? new List<IniChange>()).Where(c => c != null).ToList(); // Datei liegt im Spielordner, kann von Hand geändert sein
            // Sicherungspfad aus der Zeit vor dem Umzug
            if (r != null && r.Backup != null)
            {
                string moved = r.Backup.Replace("\\" + Legacy.BackupDir + "\\", "\\" + BackupDir + "\\");
                if (moved != r.Backup && Directory.Exists(moved)) r.Backup = moved;
            }
            return r;
        }
        catch (Exception) { return null; }
    }

    // ---------- Meldung und Einrichtung ----------

    public static void RegisterAppId(string iconPath)
    {
        using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\AppUserModelId\" + AppId))
        {
            k.SetValue("DisplayName", AppName);
            if (iconPath != null) k.SetValue("IconUri", iconPath);
        }
        // Klick auf die Meldung startet die App über dieses Protokoll; ohne %1, sonst landete die URI als CLI-Argument in Main
        using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + Protocol))
        {
            k.SetValue("", "URL:" + AppName);
            k.SetValue("URL Protocol", "");
            using (var c = k.CreateSubKey(@"shell\open\command")) c.SetValue("", "\"" + SelfPath + "\"");
        }
    }

    static void UnregisterAppId()
    {
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\AppUserModelId\" + AppId, false);
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\" + Protocol, false);
    }

    const string Protocol = "optiscaler-hub";

    static void ShowToast(string title, string text)
    {
        var xml = new Windows.Data.Xml.Dom.XmlDocument();
        xml.LoadXml("<toast activationType='protocol' launch='" + Protocol + ":open'><visual><binding template='ToastGeneric'><text>" + System.Security.SecurityElement.Escape(title) +
            "</text><text>" + System.Security.SecurityElement.Escape(text) + "</text></binding></visual></toast>");
        Windows.UI.Notifications.ToastNotificationManager.CreateToastNotifier(AppId)
            .Show(new Windows.UI.Notifications.ToastNotification(xml));
    }

    public static void Notify()
    {
        State s = LoadState();
        var latest = new Dictionary<Source, Release>();
        foreach (Source src in Sources)
        {
            try { latest[src] = GetLatest(src); }
            catch (Exception e) { Log("Meldung, " + src.Name + ": " + e.Message); } // Quelle offline oder ohne passendes Paket: die DLL-Liste trotzdem prüfen
        }
        // Bereits gemeldete Versionen merken: fällt eine Quelle kurz aus, kommt sonst dieselbe Meldung erneut
        // Eigene Datei statt state.json: so überschreibt die Meldung keine gleichzeitige Änderung der App
        var seen = (File.Exists(NotifiedFile) ? File.ReadAllText(NotifiedFile) : s.notified ?? "").Split('|');
        var shown = new List<string>();
        if (!latest.Values.All(r => seen.Contains(r.Tag)))
        {
            int outdated = s.games.Count(g =>
            {
                if (!Directory.Exists(g)) return false;
                Source src = InstalledSource(g);
                Release r;
                if (src == null || !latest.TryGetValue(src, out r)) return false;
                Version v = GetProxy(g).Version;
                return v != null && v < r.Version;
            });
            if (outdated > 0)
            {
                ShowToast(Lang.T("Neue Version verfügbar", "New version available"), outdated == 1
                    ? Lang.T("1 Spiel veraltet. Klicken zum Aktualisieren.", "1 game is out of date. Click to update.")
                    : Lang.T("{0} Spiele veraltet. Klicken zum Aktualisieren.", "{0} games are out of date. Click to update.", outdated));
                shown.AddRange(latest.Values.Select(r => r.Tag));
            }
        }
        // neue Version dieser App: einmal je Version melden; installiert wird erst nach Rückfrage im Fenster
        try
        {
            Release app = CheckAppUpdate();
            if (app != null && !seen.Contains("hub-" + app.Tag))
            {
                ShowToast(Lang.T("{0} {1} ist da", "{0} {1} is available", AppName, Short(app.Version)), Lang.T("Klicken, um die App zu öffnen und das Update zu installieren.", "Click to open the app and install the update."));
                shown.Add("hub-" + app.Tag);
            }
        }
        catch (Exception e) { Log("Meldung, App-Update: " + e.Message); }
        // DLL-Liste: einmal je Listenstand melden
        var dlls = DllManifest(true);
        string key = DllListKey(dlls);
        if (dlls.Count > 0 && !seen.Contains(key))
        {
            int pending = s.games.Count(g =>
            {
                try { return !s.dllSkip.Contains(g, StringComparer.OrdinalIgnoreCase) && !DllBlocked(g) && DllScan(g, s.dllTechs).Any(f => f.Skip == null); }
                catch (Exception) { return false; } // Ordner fehlt
            });
            if (pending > 0)
            {
                ShowToast(Lang.T("Neue DLSS-Dateien verfügbar", "New DLSS files available"), pending == 1
                    ? Lang.T("1 Spiel hat DLL-Updates. Klicken zum Aktualisieren.", "1 game has DLL updates. Click to update.")
                    : Lang.T("{0} Spiele haben DLL-Updates. Klicken zum Aktualisieren.", "{0} games have DLL updates. Click to update.", pending));
                shown.Add(key);
            }
        }
        if (shown.Count > 0) File.WriteAllText(NotifiedFile, string.Join("|", seen.Union(shown).Where(t => t != "")));
    }

    // Kennung des Listenstands aus Namen und Versionen, unabhängig von der Reihenfolge
    static string DllListKey(Dictionary<string, DllInfo> list)
    {
        string all = string.Join(";", list.Values.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).Select(d => d.Name.ToLowerInvariant() + "=" + d.Version));
        using (var sha = SHA1.Create())
            return "dlls-" + BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(all))).Replace("-", "").Substring(0, 16);
    }

    static string Schtasks(string args, out int exit)
    {
        var psi = new ProcessStartInfo("schtasks.exe", args)
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
          StandardOutputEncoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage) }; // schtasks schreibt in der OEM-Codepage, sonst kommen Umlaute falsch an
        using (var p = Process.Start(psi))
        {
            string o = p.StandardOutput.ReadToEnd();
            p.StandardError.ReadToEnd();
            p.WaitForExit();
            exit = p.ExitCode;
            return o;
        }
    }

    public static bool TaskExists(out bool pointsToSelf)
    {
        int exit;
        string xml = Schtasks("/Query /TN \"" + TaskName + "\" /XML", out exit);
        pointsToSelf = exit == 0 && TaskPointsTo(xml, SelfPath);
        return exit == 0;
    }

    // Ob <Command> der Aufgabe (XML von schtasks) auf path zeigt; im XML steht & als &amp;, darum gelesen statt als Teilstring gesucht
    static bool TaskPointsTo(string xml, string path)
    {
        try
        {
            var doc = new XmlDocument();
            doc.LoadXml(xml);
            var ns = new XmlNamespaceManager(doc.NameTable);
            ns.AddNamespace("t", "http://schemas.microsoft.com/windows/2004/02/mit/task");
            var cmd = doc.SelectSingleNode("/t:Task/t:Actions/t:Exec/t:Command", ns);
            return cmd != null && string.Equals(Path.GetFullPath(cmd.InnerText.Trim().Trim('"')), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception) { return false; } // unlesbar: gilt als fremd, die Aufgabe wird neu geschrieben
    }

    // An: Aufgabe auf die laufende exe, dazu Icon und Registrierung für die Windows-Meldung. Aus: alles wieder weg.
    public static void SetBackgroundCheck(bool on)
    {
        // Testinstanz: Aufgabe und Registry gehören der echten Einrichtung, der Schalter ist dort aus und gesperrt
        if (Isolated) throw new InvalidOperationException(Lang.T("Mit OSHUB_HOME bleibt die geplante Aufgabe unangetastet.", "With OSHUB_HOME the scheduled task is left untouched."));
        int exit;
        if (!on)
        {
            bool toSelf;
            // fehlt die Aufgabe schon, ist das Ziel erreicht
            if (TaskExists(out toSelf)) Schtasks("/Delete /TN \"" + TaskName + "\" /F", out exit);
            else exit = 0;
            UnregisterAppId();
            if (exit != 0) throw new Exception(Lang.T("Geplante Aufgabe ließ sich nicht entfernen (Code {0}).", "The scheduled task could not be removed (code {0}).", exit));
            return;
        }
        Directory.CreateDirectory(Home);
        string iconPath = Path.Combine(Home, "icon.ico");
        using (var s = typeof(Core).Assembly.GetManifestResourceStream("icon.ico"))
        using (var f = File.Create(iconPath)) s.CopyTo(f);
        RegisterAppId(iconPath);
        string user = System.Security.SecurityElement.Escape(WindowsIdentity.GetCurrent().Name);
        string start = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss");
        string xml = "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
            "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">" +
            "<Triggers><LogonTrigger><UserId>" + user + "</UserId></LogonTrigger>" +
            "<TimeTrigger><Repetition><Interval>PT6H</Interval></Repetition><StartBoundary>" + start + "</StartBoundary></TimeTrigger></Triggers>" +
            "<Principals><Principal id=\"Author\"><UserId>" + user + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>" +
            "<Settings><StartWhenAvailable>true</StartWhenAvailable><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>" +
            "<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><RunOnlyIfNetworkAvailable>true</RunOnlyIfNetworkAvailable></Settings>" +
            "<Actions Context=\"Author\"><Exec><Command>\"" + System.Security.SecurityElement.Escape(SelfPath) + "\"</Command><Arguments>--notify</Arguments></Exec></Actions></Task>";
        string tmp = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xml");
        File.WriteAllText(tmp, xml, Encoding.Unicode);
        try
        {
            Schtasks("/Create /TN \"" + TaskName + "\" /XML \"" + tmp + "\" /F", out exit);
            if (exit != 0) throw new Exception(Lang.T("Geplante Aufgabe ließ sich nicht anlegen (Code {0}).", "The scheduled task could not be created (code {0}).", exit));
        }
        finally { File.Delete(tmp); }
    }

    public static Version AppVersion { get { return typeof(Core).Assembly.GetName().Version; } }

    // ---------- Altlasten der früheren Selbstinstallation ----------

    // Kopie der exe im Datenordner, Startmenü-Verknüpfung und Eintrag unter Windows-Einstellungen > Apps
    public static string LegacyExe { get { return Path.Combine(Home, "OptiScaler-Hub.exe"); } }
    static string LegacyLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk"); } }
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + AppId;

    // Bei jedem Start ohne OSHUB_HOME, ohne Merker: was scheitert, kommt beim nächsten Start wieder dran. Liefert die Meldung für die Statuszeile oder null.
    public static string CleanSelfInstall()
    {
        return CleanSelfInstall(SelfPath, LegacyExe, RepointTask, File.Delete, new Action[]
        {
            () => File.Delete(LegacyLink),
            () => Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false)
        });
    }

    // Erst Aufgabe und Protokoll auf die laufende exe, dann löschen: sonst liefen sie ins Leere. Die laufende exe bleibt immer liegen.
    internal static string CleanSelfInstall(string self, string legacy, Func<string> repoint, Action<string> delete, Action[] entries)
    {
        var notes = new List<string>();
        bool repointed = false;
        try
        {
            string n = repoint();
            if (n != null) notes.Add(n);
            repointed = true;
        }
        catch (Exception e) { Log("Hintergrundprüfung nicht umgestellt: " + e.Message); }
        foreach (string f in new[] { legacy, legacy + ".old" })
        {
            if (string.Equals(Path.GetFullPath(f), Path.GetFullPath(self), StringComparison.OrdinalIgnoreCase))
            {
                notes.Add(Lang.T("{0} läuft jetzt aus jedem Ordner. Diese Kopie ({1}) liegt im Datenordner: erst an einen anderen Ort legen und von dort starten.",
                    "{0} now runs from any folder. This copy ({1}) is in the data folder: move it somewhere else first and start it from there.", AppName, f));
                continue;
            }
            if (!repointed || !File.Exists(f)) continue; // die Aufgabe zeigt womöglich noch auf die Kopie
            try { delete(f); } catch (Exception e) { Log("Alte Kopie nicht gelöscht: " + f + ": " + e.Message); }
        }
        foreach (Action a in entries)
        {
            try { a(); } catch (Exception e) { Log("Alter Eintrag nicht entfernt: " + e.Message); }
        }
        return notes.Count == 0 ? null : string.Join(" ", notes);
    }

    // Aufgabe zeigt nicht auf die laufende exe (verschoben oder alte Kopie): neu schreiben. Ohne Aufgabe auch keine Registrierung für die Meldung.
    static string RepointTask()
    {
        bool toSelf;
        if (!TaskExists(out toSelf)) { UnregisterAppId(); return null; }
        if (toSelf) return null;
        SetBackgroundCheck(true);
        return Lang.T("Hintergrundprüfung zeigt jetzt auf {0}.", "The background check now points to {0}.", SelfPath);
    }

    // Entfernt Aufgabe, Registry-Einträge, Reste der Selbstinstallation und zuletzt die Einträge der App in Home. Die Spiele bleiben, wie sie sind, eine exe außerhalb von Home auch.
    // Mit OSHUB_HOME nur Home: ein Test darf die echte Einrichtung nicht anfassen.
    public static void UninstallApp()
    {
        if (!Isolated)
        {
            bool pointsToSelf;
            if (TaskExists(out pointsToSelf)) SetBackgroundCheck(false);
            UnregisterAppId();
            File.Delete(LegacyLink);
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
        }
        RemoveHome(Home, SelfPath);
    }

    // Was die App in Home anlegt; dazu Paket-Cache (Muster von F5), *.part und alte Setups von DLSS Unlocked
    static readonly string[] HomeFiles = { "state.json.tmp", "state.json.bak", "state.json.defekt", "notified.txt", "log.txt", "log.old.txt", "pakete.sha256", "icon.ico", "OptiScaler-Hub.exe", "OptiScaler-Hub.exe.old" };
    static readonly string[] HomeDirs = { "covers", "dlls", "modell", "reshade" };

    // Löscht nur die Einträge der App, den Ordner nur, wenn danach nichts Fremdes darin liegt. Ohne state.json nichts, falls OSHUB_HOME auf etwas anderes zeigt.
    // Liefert, ob gelöscht wurde. self: die laufende exe; liegt sie direkt in Home, löscht sie ein cmd, sobald die App beendet ist.
    internal static bool RemoveHome(string home, string self)
    {
        string state = Path.Combine(home, "state.json");
        if (!File.Exists(state)) return false;
        bool running = SelfInHome(home, self);
        var files = HomeFiles.Select(n => Path.Combine(home, n))
            .Concat(Directory.GetFiles(home).Where(f => F5.Asset.IsMatch(Path.GetFileName(f)) || Hub.Asset.IsMatch(Path.GetFileName(f)) || f.EndsWith(".part", StringComparison.OrdinalIgnoreCase)))
            .Concat(Directory.GetFiles(home, Legacy.SetupPattern))
            .Where(f => !(running && string.Equals(Path.GetFullPath(f), Path.GetFullPath(self), StringComparison.OrdinalIgnoreCase)));
        foreach (string f in files) if (File.Exists(f)) File.Delete(f);
        foreach (string d in HomeDirs.Select(n => Path.Combine(home, n))) if (Directory.Exists(d)) Directory.Delete(d, true);
        File.Delete(state); // zuletzt: scheitert vorher etwas, schützt der Löschschutz beim nächsten Versuch weiter
        if (running)
            // die laufende exe geht erst nach dem Beenden; rmdir ohne /s entfernt nur einen leeren Ordner
            Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 4 127.0.0.1 >nul & del /f /q \"" + self + "\" & rmdir \"" + home + "\"")
            { UseShellExecute = false, CreateNoWindow = true });
        else if (!Directory.EnumerateFileSystemEntries(home).Any()) Directory.Delete(home);
        return true;
    }

    // Liegt die exe direkt in Home, löscht „Alle Daten und Einträge entfernen“ sie mit.
    public static bool SelfInHome(string home, string self)
    {
        return string.Equals(Path.GetDirectoryName(Path.GetFullPath(self)).TrimEnd('\\'), Path.GetFullPath(home).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    }

    static void SelfInstallSelfTest(Action<bool, string> check)
    {
        string tmp = Path.Combine(Path.GetTempPath(), "oshub-selftest-portabel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            // Löschschutz: ohne state.json bleibt ein fremder Ordner stehen
            File.WriteAllText(Path.Combine(tmp, "fremd.txt"), "x");
            string legacy = Path.Combine(tmp, "OptiScaler-Hub.exe"), other = Path.Combine(tmp, "woanders", "OptiScaler-Hub.exe");
            check(!RemoveHome(tmp, other) && File.Exists(Path.Combine(tmp, "fremd.txt")), "Löschschutz ohne state.json");
            // mit state.json: nur die Einträge der App gehen; Fremdes bleibt und mit ihm der Ordner, ohne Fremdes ist er weg
            string h = Path.Combine(tmp, "home");
            Action fill = () =>
            {
                foreach (string d in HomeDirs) Directory.CreateDirectory(Path.Combine(h, d, "x"));
                foreach (string f in HomeFiles.Concat(new[] { "state.json", "v0.1.39-Optiscaler-F5.zip", "v0.1.39-Optiscaler-F5.zip.part", "dlss-unlocked-setup-NR-v0.9.86.exe", "OptiScaler-Hub-v1.6.0.exe" }))
                    File.WriteAllText(Path.Combine(h, f), "x");
                File.WriteAllText(Path.Combine(h, @"modell\x", ModelName), "x");
            };
            fill();
            File.WriteAllText(Path.Combine(h, "fremd.txt"), "x");
            Directory.CreateDirectory(Path.Combine(h, "fremder Ordner"));
            File.WriteAllText(Path.Combine(h, @"fremder Ordner\a.txt"), "x");
            Func<string> left = () => string.Join(",", Directory.GetFileSystemEntries(h, "*", SearchOption.AllDirectories).Select(f => f.Substring(h.Length + 1)).OrderBy(f => f));
            check(RemoveHome(h, other) && left() == @"fremd.txt,fremder Ordner,fremder Ordner\a.txt", "Löschschutz: fremde Einträge angefasst: " + left());
            File.Delete(Path.Combine(h, "fremd.txt"));
            DeleteTestDir(Path.Combine(h, "fremder Ordner"));
            fill();
            check(RemoveHome(h, other) && !Directory.Exists(h), "Datenordner nicht entfernt");
            // Aufgabe: <Command> aus dem XML von schtasks, & als &amp; und Umlaut im Pfad
            string task = "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"><Actions Context=\"Author\"><Exec>"
                + "<Command>\"C:\\Spiele &amp; Tools\\Jürgen\\OptiScaler-Hub.exe\"</Command><Arguments>--notify</Arguments></Exec></Actions></Task>";
            check(TaskPointsTo(task, @"c:\spiele & tools\JÜRGEN\.\OptiScaler-Hub.exe") && !TaskPointsTo(task, @"C:\Spiele & Tools\OptiScaler-Hub.exe") && !TaskPointsTo("kein xml", legacy),
                "Ziel der geplanten Aufgabe falsch gelesen");
            Action reset = () => { File.WriteAllText(legacy, "x"); File.WriteAllText(legacy + ".old", "x"); };
            var steps = new List<string>();
            Func<string> repoint = () => { steps.Add("aufgabe"); return "umgestellt"; };
            Action<string> delete = f => { steps.Add("lösche " + Path.GetFileName(f)); File.Delete(f); };
            Action[] entries = { () => steps.Add("einträge"), () => { throw new Exception("gesperrt"); } };
            // exe liegt woanders: Aufgabe zuerst, dann Kopie und .old weg, Einträge auch bei einem Fehler davor
            reset();
            string note = CleanSelfInstall(other, legacy, repoint, delete, entries);
            check(string.Join(",", steps) == "aufgabe,lösche OptiScaler-Hub.exe,lösche OptiScaler-Hub.exe.old,einträge", "Altlasten-Reihenfolge: " + string.Join(",", steps));
            check(note == "umgestellt" && !File.Exists(legacy) && !File.Exists(legacy + ".old"), "Altlasten nicht gelöscht");
            // läuft selbst als alte Kopie (andere Schreibweise): die exe bleibt, nur .old und die Einträge gehen
            reset();
            steps.Clear();
            note = CleanSelfInstall(legacy.ToUpperInvariant().Replace(@"\OPTISCALER-HUB.EXE", @"\.\OptiScaler-Hub.exe"), legacy, () => null, delete, entries);
            check(File.Exists(legacy) && !File.Exists(legacy + ".old") && string.Join(",", steps) == "lösche OptiScaler-Hub.exe.old,einträge", "laufende exe gelöscht: " + string.Join(",", steps));
            check(note != null && note.Contains("an einen anderen Ort"), "Hinweis zur alten Kopie fehlt");
            // Aufgabe nicht umgestellt: die Kopie bleibt, sonst liefe die Aufgabe ins Leere
            reset();
            steps.Clear();
            note = CleanSelfInstall(other, legacy, () => { throw new Exception("schtasks"); }, delete, entries);
            check(note == null && File.Exists(legacy) && File.Exists(legacy + ".old") && string.Join(",", steps) == "einträge", "Kopie trotz alter Aufgabe gelöscht");
        }
        finally { DeleteTestDir(tmp); }
    }

    // ---------- Selbsttest ----------

    // Kartenbreite, bei der die Spalten den Platz füllen; avail zählt den 14-px-Abstand der letzten Karte mit.
    // 2 px Luft: bei 125 % Skalierung runden die Karten auf Bildschirmpixel auf und würden sonst umbrechen.
    // size: Kartengröße aus State.cardSize, sie bestimmt die Mindestbreite einer Spalte
    public static double CardWidth(double avail, string size = "normal")
    {
        int n = Math.Max(1, (int)((avail - 2) / (size == "compact" ? 150 : size == "large" ? 250 : 192)));
        return Math.Floor((avail - 2) / n) - 14;
    }

    // Nur zum Aufräumen der Temp-Ordner des Selbsttests, nie für eine geprüfte Aussage: ein Virenscanner hält frisch geschriebene Dateien
    // kurz offen, dann meldet Directory.Delete „Das Verzeichnis ist nicht leer“. Darum bis zu 2 s lang erneut.
    static void DeleteTestDir(string dir)
    {
        for (int i = 1; ; i++)
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); return; }
            catch (IOException e)
            {
                if (i == 20) throw;
                string left;
                try { left = string.Join(", ", Directory.GetFileSystemEntries(dir, "*", SearchOption.AllDirectories)); } catch (Exception) { left = "?"; }
                Log("Selbsttest: " + dir + " noch nicht leer (" + e.Message + "): " + left);
                System.Threading.Thread.Sleep(100);
            }
        }
    }

    // Ein Virenscanner hält frisch geschriebene Dateien kurz offen: gelöscht stehen sie dann noch bis zu ~1 s im Ordner. Bis zu 2 s lang erneut prüfen.
    static bool Settles(Func<bool> done)
    {
        for (int i = 1; ; i++)
        {
            if (done()) return true;
            if (i == 20) return false;
            System.Threading.Thread.Sleep(100);
        }
    }

    // leerer Ordner, den der Virenscanner gerade noch prüft, meldet „nicht leer“: bis zu 2 s lang erneut, dann der Fehler wie bisher
    static void DeleteEmptyDir(string dir)
    {
        for (int i = 1; ; i++)
        {
            try { Directory.Delete(dir); return; }
            catch (DirectoryNotFoundException) { return; }
            catch (IOException) { if (i == 20) throw; }
            System.Threading.Thread.Sleep(100);
        }
    }

    public static void SelfTest()
    {
        Action<bool, string> check = (c, m) => { if (!c) throw new Exception("SELFTEST FEHLER: " + m); };
        string old = "[A]\r\nKeep = 1\r\nGone = x\r\nGoneAuto = auto\r\nSame = auto\r\n[B]\r\nKeep = 2.5\r\nEmpty = \r\n; Keep = kommentar\r\n[Alt]\r\nZ = 7\r\n";
        string neu = "; Kopf\r\n[A]\r\n; Doku zu Keep\r\nKeep = auto\r\nSame = auto\r\nNeu = auto\r\n[B]\r\nkeep=auto\r\nEmpty = auto\r\n; Keep = 9\r\n";
        string want = "; Kopf\r\n[A]\r\n; Doku zu Keep\r\nKeep = 1\r\nSame = auto\r\nNeu = auto\r\nGone = x\r\n[B]\r\nkeep=2.5\r\nEmpty = \r\n; Keep = 9\r\n[Alt]\r\nZ = 7\r\n";
        MergeResult r = MergeIni(old, neu);
        check(r.Text == want, "Merge falsch: " + Regex.Escape(r.Text));
        check(r.Changed == 3, "Changed=" + r.Changed);
        check(r.Kept == 2, "Kept=" + r.Kept);
        check(MergeIni("a=1", "a=2").Text == "a=1", "Merge ohne Zeilenende falsch");
        check(MergeIni("[S]\nb=1", "[S]\na=2").Text == "[S]\na=2\nb = 1\n", "Zusatzwert ohne Zeilenende falsch");
        check(MergeIni("[S]\nX=auto\n", "[S]\nX=true\n").Text == "[S]\nX=true\n", "altes auto überschreibt neuen Standard");
        check(MergeIni("X=1\nY=5\n", "X=3\nY=2\n", "X=1\nY=2\n").Text == "X=3\nY=5\n", "Vorlage nicht beachtet");
        var rep = MergeIni("[S]\nMine=5\nConf=7\nDef=1\nGone=9\nKeepDef=2\nX=4\n", "[S]\nMine=1\nConf=3\nDef=8\nKeepDef=2\nNeu=6\n",
            "[S]\nMine=1\nConf=1\nDef=1\nGone=1\nKeepDef=2\nRem=0\n").Changes;
        check(string.Join(",", rep.Select(c => c.Key + ":" + c.Kind)) == "Mine:own,Conf:conflict,Def:updated,Neu:new,Gone:gone,X:extra,Rem:removed",
            "INI-Bericht falsch: " + string.Join(",", rep.Select(c => c.Key + ":" + c.Kind)));
        var conf = rep[1];
        check(conf.Mine == "7" && conf.Before == "1" && conf.After == "3" && rep[2].Before == "1" && rep[2].After == "8" && rep[4].Before == "1",
            "INI-Bericht Werte falsch");
        check(ChangeKinds.All(k => ChangeText(new IniChange { Kind = k, Mine = "a", Before = "b", After = "c" }, true) != ChangeText(new IniChange { Kind = k, Mine = "a", Before = "b", After = "c" }, false)),
            "Bericht-Text nicht zweisprachig");
        check(ChangeText(new IniChange { Kind = "conflict", Mine = "7", After = "3", Applied = true }, false) == "Wert des Updates übernommen: 3 (deiner war 7).", "Text nach Übernahme falsch");
        var auto = MergeIni("[S]\nX=auto\n", "[S]\nX=true\n").Changes;
        check(auto.Count == 1 && auto[0].Kind == "updated" && auto[0].Before == "auto", "INI-Bericht ohne Vorlage falsch");
        check(NotesText("## Neu\r\n- **Fix** für `x`\r\n\r\n\r\n\r\n* b") == "Neu\n• Fix für x\n\n• b", "Notizen-Text falsch");
        bool cut;
        check(!TranslateUrl("a b", out cut).Contains(" ") && !cut && TranslateUrl(new string('x', 5000), out cut).Length < 4700 && cut
            && TranslateUrl(new string('x', 4499) + "\U0001F680" + new string('x', 100), out cut).EndsWith("x"), "Übersetzen-Adresse falsch");
        check(AntiCheatName("EAAntiCheat.GameServiceLauncher.exe") == "EA Anti-Cheat" && AntiCheatName("BEClient_x64.dll") == "BattlEye"
            && AntiCheatName("EasyAntiCheat") == "Easy Anti-Cheat" && AntiCheatName("Engine") == null, "Anti-Cheat falsch erkannt");
        check(CardWidth(578) == 178 && CardWidth(678) == 211 && 3 * (CardWidth(678) + 14) <= 678 && CardWidth(100) == 84
            && CardWidth(678, "compact") == 155 && CardWidth(678, "large") == 324, "Kartenbreite falsch");
        check(ToVersion("0.9.81.0") == ToVersion("NR-v0.9.81"), "Versionen ungleich");
        check(ToVersion("NR-v0.9.81") > ToVersion("0.9.80.0"), "Version nicht größer");
        check(ToVersion("NR-v0.10.0") > ToVersion("0.9.81"), "Version 0.10 nicht größer");
        check(Short(ToVersion("NR-v0.9.81")) == "0.9.81", "Kurzform falsch");
        var rel = new Release { Published = new DateTime(2026, 11, 12, 8, 0, 0, DateTimeKind.Utc), Size = 542624394 };
        check(ReleaseInfo(rel, rel.Published.AddHours(5)) == "vor 5 Std. · 517 MB" && ReleaseInfo(rel, rel.Published.AddDays(9)).EndsWith(". · 517 MB")
            && ReleaseInfo(new Release(), DateTime.UtcNow) == "", "Release-Info falsch");
        check(NotesPreview("## Neu\r\n\r\n> **Fix** für `x`\r\n") == "Neu\nFix für x", "Release-Notizen falsch");
        check(FpsCap(144) == 138 && FpsCap(60) == 59 && FpsCap(240) == 224, "FPS-Limit falsch");
        check(FgRecommend(new FgProbe { Gen = "RTX40", OutDlssg = true, Hz = 144 }).Values["Framerate.FramerateLimit"] == "138"
            && !FgRecommend(new FgProbe()).Values.ContainsKey("Framerate.FramerateLimit"), "FPS-Tipp falsch");
        var fg = FgRecommend(new FgProbe { Gen = "RTX40", GameDlssg = true, OutDlssg = true }).Values;
        check(fg["FrameGen.Enabled"] == "false" && fg["FrameGen.FGOutput"] == "nofg" && fg["DLSSG.AmpereMfgUnlock"] == "false", "FG-Tipp: eigenes DLSS-FG auf RTX 40 falsch");
        fg = FgRecommend(new FgProbe { Gen = "RTX40", OutDlssg = true }).Values;
        check(fg["FrameGen.External"] == "false" && fg["DLSSG.AmpereMfgUnlock"] == "false" && fg["FrameGen.FGOutput"] == "dlssg", "FG-Tipp: External oder Ampere-Unlock auf RTX 40 falsch");
        Func<bool, bool> reflexTip = iniKnows => FgRecommend(new FgProbe { Gen = "RTX40", OutDlssg = true, ReflexIni = iniKnows }).Reasons.Any(reason => reason.Contains("Reflex erzwingen") || reason.Contains("Force Reflex"));
        check(reflexTip(true) && !reflexTip(false), "Reflex-Tipp nur, wenn die INI „Reflex erzwingen“ kennt");
        Func<bool, bool> f5lowTip = iniKnows => FgRecommend(new FgProbe { Gen = "RTX40", OutDlssg = true, F5Low = true, XeFgLib = true, F5LowIni = iniKnows }).Reasons.Any(reason => reason.Contains("F5Low"));
        check(f5lowTip(true) && !f5lowTip(false), "F5Low nur empfohlen, wenn die INI es kennt");
        check(FgWarning(new FgProbe { Gen = "RTX40" }, "F5Low.FrameGenerator", "dlssg") != null && FgWarning(new FgProbe { Gen = "RTX40", OutDlssg = true }, "F5Low.FrameGenerator", "dlssg") == null,
            "F5Low mit DLSS-FG ohne nvngx_dlssg.dll nicht gemeldet");
        // Schlüssel=Wert wie in der INI; ohne DisableOverlays (ältere Builds) gibt es nichts zu warnen
        Func<string, bool> steamInputOff = list => FgBlocksSteamInput(list.Split(' ').Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1], StringComparer.OrdinalIgnoreCase));
        check(steamInputOff("Hotfix.DisableOverlays=auto FrameGen.FGInput=Upscaler") && steamInputOff("Hotfix.DisableOverlays= FrameGen.FGInput=upscaler FrameGen.External=auto")
            && steamInputOff("Hotfix.DisableOverlays=yes FrameGen.FGInput=upscaler FrameGen.Enabled=false"), "Steam Input: Quelle Upscaler mit „Automatisch“ nicht gemeldet");
        foreach (string harmless in new[] { "Hotfix.DisableOverlays=false FrameGen.FGInput=upscaler", "Hotfix.DisableOverlays=True FrameGen.FGInput=upscaler", "FrameGen.FGInput=upscaler",
            "Hotfix.DisableOverlays=auto FrameGen.FGInput=auto", "Hotfix.DisableOverlays=auto FrameGen.FGInput=dlssg", "Hotfix.DisableOverlays=auto",
            "Hotfix.DisableOverlays=auto FrameGen.FGInput=upscaler FrameGen.External=true", "Hotfix.DisableOverlays=auto FrameGen.FGInput=upscaler fakenvapi.ForceXeLL=true" })
            check(!steamInputOff(harmless), "Steam Input: falsche Warnung bei " + harmless);
        var overlays = FgSettings.FirstOrDefault(x => x.Id == "Hotfix.DisableOverlays");
        check(overlays != null && overlays.Default == "auto" && string.Join(",", overlays.Options.Select(o => o.Value)) == "auto,false,true", "Schalter für Steam Input fehlt oder verliert „auto“ beim Lesen");
        check(new[] { new FgProbe(), new FgProbe { Gen = "RTX40", OutDlssg = true, GameDlssg = true }, new FgProbe { Gen = "RTX40", OutDlssg = true }, new FgProbe { Gen = "RTX30", OutDlssg = true, Arturs = true },
            new FgProbe { Gen = "RTX30", OutDlssg = true, Nukems = true }, new FgProbe { OutFsrFg = true }, new FgProbe { OutXeFg = true } }.All(x => !FgRecommend(x).Values.ContainsKey("Hotfix.DisableOverlays")), "Empfehlung stellt Steam Input ungefragt um");
        var detect = new Dictionary<string, string> { { "MFGUnlock.RTX40", "detect" } };
        check(FgMfgUnlock(detect, "RTX40") && !FgMfgUnlock(detect, "RTX30") && !FgMfgUnlock(detect, "AMD")
            && !FgMfgUnlock(new Dictionary<string, string> { { "MFGUnlock.RTX40", "true" } }, "AMD")
            && !FgMfgUnlock(new Dictionary<string, string> { { "MFGUnlock.RTX40", "true" } }, "RTX30")
            && FgMfgUnlock(new Dictionary<string, string> { { "MFGUnlock.RTX2030", "true" } }, "RTX40")
            && !FgMfgUnlock(new Dictionary<string, string> { { "MFGUnlock.RTX2030", "detect" } }, "RTX40"), "MFG-Unlock gilt nur auf der Karte, für die er gedacht ist");
        check(FgWarning(new FgProbe { Gen = "RTX40", Gpu = "RTX 4090" }, "DLSSG.AmpereMfgUnlock", "true") != null
            && FgWarning(new FgProbe { Gen = "RTX30" }, "DLSSG.AmpereMfgUnlock", "true") == null, "Warnung Ampere-Unlock falsch");
        fg = FgRecommend(new FgProbe { Gen = "RTX50", OutDlssg = true }).Values;
        check(fg["FrameGen.FGInput"] == "upscaler" && fg["FrameGen.FGOutput"] == "dlssg" && fg["FrameGen.FGNvngxReplacement"] == "None"
            && fg["DLSSG.InterpolationCount"] == "2", "FG-Tipp: RTX 50 falsch");
        fg = FgRecommend(new FgProbe { Gen = "RTX30", OutDlssg = true, Arturs = true, Nukems = true }).Values;
        check(fg["FrameGen.FGOutput"] == "dlssg" && fg["FrameGen.FGNvngxReplacement"] == "Arturs" && fg["DLSSG.InterpolationCount"] == "2", "FG-Tipp: Arturs auf RTX 30 falsch");
        fg = FgRecommend(new FgProbe { Gen = "AMD", GameFsrFg = true, OutFsrFg = true }).Values;
        check(fg["FrameGen.Enabled"] == "true" && fg["FrameGen.FGInput"] == "fsrfg" && fg["FrameGen.FGOutput"] == "fsrfg", "FG-Tipp: AMD mit FSR-FG falsch");
        fg = FgRecommend(new FgProbe { Nr = true }).Values;
        check(fg["DlssNr.Passes"] == "1" && fg["DlssNr.NativeDepthFinder"] == "true" && !fg.ContainsKey("DlssNr.DetailReuse") && !fg.ContainsKey("DlssNr.Transfer"), "NR-Tipp ohne Upscaler falsch");
        check(!FgRecommend(new FgProbe { Nr = true, GameUpscaler = true }).Values.ContainsKey("DlssNr.NativeDepthFinder")
            && !FgRecommend(new FgProbe()).Values.ContainsKey("DlssNr.Passes"), "NR-Tipp mit Upscaler oder ohne F5 falsch");
        check(FgSame("1.0", "1.000000") && FgSame("auto", "AUTO") && !FgSame("1", "11") && !FgSame("", "0"), "FgSame falsch");
        string fgDir = Path.Combine(Path.GetTempPath(), "oshub-selftest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(fgDir);
        try
        {
            string fgIni = Path.Combine(fgDir, "OptiScaler.ini");
            File.WriteAllText(fgIni, "[DlssNr]\r\nEnabled=true\r\nPasses = auto\r\n\r\n; Log\r\n[Log]\r\nLogLevel=2");
            FgWrite(fgIni, new Dictionary<string, string> { { "DlssNr.Passes", "2" }, { "DlssNr.Transfer", "11" }, { "DlssNr.SuperiorScalingPreset", "1" } });
            check(File.ReadAllText(fgIni) == "[DlssNr]\r\nEnabled=true\r\nPasses = 2\r\nTransfer=11\r\nSuperiorScalingPreset=1\r\n\r\n; Log\r\n[Log]\r\nLogLevel=2", "FgWrite: Anhängen in der Sektion falsch");
            File.WriteAllText(fgIni, "[Log]\nLogLevel=2\n[DlssNr]\nEnabled=true");
            FgWrite(fgIni, new Dictionary<string, string> { { "DlssNr.Transfer", "11" } });
            check(File.ReadAllText(fgIni) == "[Log]\nLogLevel=2\n[DlssNr]\nEnabled=true\nTransfer=11\n", "FgWrite: Anhängen am Dateiende falsch");
            bool threw = false;
            try { FgWrite(fgIni, new Dictionary<string, string> { { "DlssNr.Style", "1" } }); } catch (Exception) { threw = true; }
            check(threw && !File.ReadAllText(fgIni).Contains("Style"), "FgWrite: fremder fehlender Schlüssel angehängt");
            File.WriteAllText(fgIni, "[Log]\nLogLevel=2");
            threw = false;
            try { FgWrite(fgIni, new Dictionary<string, string> { { "DlssNr.Transfer", "11" } }); } catch (Exception) { threw = true; }
            check(threw, "FgWrite: Schlüssel ohne Sektion angehängt");
            File.WriteAllText(fgIni, "[DlssNr]\nEnabled=true");
            FgWrite(fgIni, new Dictionary<string, string> { { "dlssnr.transfer", "2" } });
            threw = false;
            try { FgWrite(fgIni, new Dictionary<string, string> { { "DlssNr.Enabled", "true\n[Log]" } }); } catch (ArgumentException) { threw = true; }
            check(threw && File.ReadAllText(fgIni) == "[DlssNr]\nEnabled=true\nTransfer=2\n", "FgWrite: Schreibweise oder Zeilenumbruch im Wert falsch");
        }
        finally { Directory.Delete(fgDir, true); }
        check(GpuGen("NVIDIA GeForce RTX 4090") == "RTX40" && GpuGen("NVIDIA GeForce RTX 5070 Ti") == "RTX50" && GpuGen("NVIDIA GeForce RTX 3060 Laptop GPU") == "RTX30"
            && GpuGen("NVIDIA GeForce RTX 2080 SUPER") == "RTX20", "GeForce-Generation nicht erkannt");
        check(new[] { "Quadro RTX 5000", "NVIDIA RTX 5000 Ada Generation", "NVIDIA RTX A4000", "NVIDIA RTX PRO 6000 Blackwell Workstation Edition" }.All(g => GpuGen(g) == ""),
            "Arbeitsplatzkarte als GeForce eingeordnet");
        byte[] needle = Encoding.ASCII.GetBytes("d3d12.dll");
        check(ContainsAscii(Encoding.ASCII.GetBytes("xxD3D12.DLLyy"), needle), "d3d12 groß nicht gefunden");
        check(!ContainsAscii(Encoding.ASCII.GetBytes("d3d11.dll d3d12.dl"), needle), "d3d12 falsch gefunden");
        check(ContainsAscii(Encoding.ASCII.GetBytes("x VULKAN-1.DLL"), Encoding.ASCII.GetBytes("vulkan-1.dll")), "vulkan nicht gefunden");
        string apiDir = Path.Combine(Path.GetTempPath(), "oshub-selftest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(apiDir);
        try
        {
            string exe = Path.Combine(apiDir, "Spiel.exe");
            File.WriteAllText(exe, "x d3d11.dll vulkan-1.dll");
            string first = DetectApisCached(apiDir, null);
            check(first.EndsWith("|DX11,Vulkan") && ApisOf(first).SequenceEqual(new[] { "DX11", "Vulkan" }), "API-Erkennung falsch: " + first);
            string fake = first.Split('|')[0] + "|DX12";
            check(DetectApisCached(apiDir, fake) == fake, "gemerkte API-Erkennung nicht genutzt");
            File.WriteAllText(exe, "x d3d12.dll");
            File.SetLastWriteTimeUtc(exe, DateTime.UtcNow.AddMinutes(1));
            check(ApisOf(DetectApisCached(apiDir, fake)).SequenceEqual(new[] { "DX12" }), "Spiel-Patch nicht erkannt");
            check(ApisOf("abc|").Count == 0, "leere API-Liste falsch");
        }
        finally { DeleteTestDir(apiDir); }
        // Sicherung wie von RemoveReShade, danach eine Installation mit eigenem Zeitstempel
        string rsDir = Path.Combine(Path.GetTempPath(), "oshub-selftest-" + Guid.NewGuid().ToString("N"));
        string rsBackup = Path.Combine(rsDir, BackupDir, "20260101-000000", "ReShade");
        Directory.CreateDirectory(Path.Combine(rsBackup, @"reshade-shaders\Shaders"));
        Directory.CreateDirectory(Path.Combine(rsDir, BackupDir, "20260102-000000"));
        try
        {
            File.WriteAllText(Path.Combine(rsBackup, "dxgi.dll"), "x");
            File.WriteAllText(Path.Combine(rsBackup, "ReShade.ini"), "x");
            File.WriteAllText(Path.Combine(rsBackup, @"reshade-shaders\Shaders\a.fx"), "x");
            File.WriteAllText(Path.Combine(rsDir, BackupDir, @"20260102-000000\OptiScaler.ini"), "x");
            File.WriteAllText(Path.Combine(rsDir, "ReShade.ini"), "eigene");
            check(ReShadeBackup(rsDir) == rsBackup, "ReShade-Sicherung nicht gefunden");
            bool refused = false;
            try { RestoreReShade(rsDir); } catch (Exception) { refused = true; }
            check(refused && File.Exists(Path.Combine(rsBackup, "dxgi.dll")) && !File.Exists(Path.Combine(rsDir, "dxgi.dll")), "ReShade über vorhandene Datei zurückgeholt");
            File.Delete(Path.Combine(rsDir, "ReShade.ini"));
            RestoreReShade(rsDir);
            check(File.Exists(Path.Combine(rsDir, "dxgi.dll")) && File.Exists(Path.Combine(rsDir, @"reshade-shaders\Shaders\a.fx")) && File.Exists(Path.Combine(rsDir, "ReShade.ini"))
                && ReShadeBackup(rsDir) == null && !Directory.Exists(Path.GetDirectoryName(rsBackup)), "ReShade nicht vollständig zurückgeholt");
            // ReShade64.dll ohne OptiScaler im Ordner: abgelehnt, Sicherung bleibt
            Directory.CreateDirectory(rsBackup);
            File.WriteAllText(Path.Combine(rsBackup, "ReShade64.dll"), "x");
            refused = false;
            try { RestoreReShade(rsDir); } catch (Exception) { refused = true; }
            check(refused && File.Exists(Path.Combine(rsBackup, "ReShade64.dll")) && !File.Exists(Path.Combine(rsDir, "ReShade64.dll")), "ReShade64.dll ohne OptiScaler zurückgeholt");
        }
        finally { DeleteTestDir(rsDir); }
        Func<string, bool, Release> rl = (tag, pkg) => new Release { Tag = tag, Version = ToVersion(tag), Url = pkg ? "https://x/" + tag : null };
        var history = new List<Release> { rl("v0.1.38", true), rl("v0.1.37.2", true), rl("v0.1.37.1", false), rl("v0.1.37", true), rl("x", true) };
        check(PreviousRelease(history, ToVersion("0.1.38.1")).Tag == "v0.1.37.2" && PreviousRelease(history, ToVersion("0.1.37.2")).Tag == "v0.1.37"
            && PreviousRelease(history, ToVersion("0.1.37.0")) == null && PreviousRelease(history, ToVersion("0.1.36")) == null, "vorherige Version falsch gewählt");
        check(IsF5Payload("OptiScaler.dll") && IsF5Payload(@"OptiScaler\streamline\sl.common.dll") && IsF5Payload(@"Licenses\XeSS_LICENSE.txt"), "F5-Datei fehlt");
        check(!IsF5Payload("setup_windows.bat") && !IsF5Payload(@"docs\CREDITS.md") && !IsF5Payload("README.md"), "F5-Doku würde installiert");
        check(!IsF5Payload(ModelName) && !IsF5Payload(@"OptiScaler\" + ModelName) && !IsF5Payload(@"OptiScaler\streamline\NVNGX_DLSSNR.DLL") && IsF5Payload("nvngx.dll_dlssnr.dll"),
            "Modell-Datei aus dem Paket würde installiert");
        // echte Paketnamen aus den Releases
        check(new[] { "OptiScaler-DLSSNR-F5-0.1.31.zip", "OptiScaler-DLSSNR-F5-v0.1.36-with-dlss-fg.zip", "v0.1.37-Optiscaler-F5.zip", "v0.1.37.2-Optiscaler-F5.zip" }
            .All(n => F5.Asset.IsMatch(n)), "F5-Paket nicht erkannt");
        check(!new[] { "Optional-F5Low-Update-1.1.0.155-prerelease.zip", "Optional-Vendor-Neutral-DLSS5-Forwarder.zip", "OptiScaler-DLSSNR-Troubleshooting.md", "v0.1.37.2-Optiscaler-F5.zip.part" }
            .Any(n => F5.Asset.IsMatch(n)), "falsches F5-Paket erkannt");
        check(SwappedDll(@"C:\g\nvngx_dlssg.dlsss") == @"C:\g\nvngx_dlssg.dll" && SwappedDll(@"C:\g\sl.common.dlsss") == @"C:\g\sl.common.dll", "Sicherung falsch zugeordnet");
        check(SteamTail(@"D:\S\steamapps\common\Spiel\Bin") == SteamTail(@"E:\T\steamapps\common\Spiel\Bin") && SteamTail(@"E:\Games\Spiel") == null, "Steam-Pfad ab common falsch");
        check(SteamFolder(@"E:\S\steamapps\common\Spiel\Binaries\Win64") == @"E:\S\steamapps\common\Spiel" && SteamFolder(@"E:\S\steamapps\common\Spiel") == @"E:\S\steamapps\common\Spiel"
            && SteamFolder(@"E:\Games\Spiel") == null, "Steam-Spielordner falsch");
        // gekürzte echte Antwort der Store-Suche nach „Empire of the Ants“ (2026-11-15), dazu ein Paket und eine ungültige Nummer
        var hits = ParseStoreSearch("{\"total\":4,\"items\":[{\"type\":\"app\",\"name\":\"Empire of the Ants\",\"id\":2287330,\"price\":{\"currency\":\"USD\",\"initial\":3999,\"final\":3999},"
            + "\"tiny_image\":\"https:\\/\\/shared.akamai.steamstatic.com\\/store_item_assets\\/steam\\/apps\\/2287330\\/capsule_231x87.jpg?t=1776352325\",\"metascore\":\"\","
            + "\"platforms\":{\"windows\":true,\"mac\":false,\"linux\":false},\"streamingvideo\":false,\"controller_support\":\"full\"},"
            + "{\"type\":\"app\",\"name\":\"Empire of the Ants - Demo\",\"id\":3062270,\"metascore\":\"\"},"
            + "{\"type\":\"sub\",\"name\":\"Paket\",\"id\":1},{\"type\":\"app\",\"name\":\"Pfad\",\"id\":\"..\\\\x\"}]}");
        check(hits.Count == 2 && hits[0].AppId == "2287330" && hits[0].Name == "Empire of the Ants" && hits[1].AppId == "3062270", "Store-Suche falsch gelesen");
        check(ParseStoreSearch("{\"total\":0,\"items\":[]}").Count == 0 && ParseStoreSearch("[]").Count == 0, "leere Store-Antwort falsch gelesen");
        check(NameSimilar("Dying Light The Beast", "Dying Light: The Beast") && NameSimilar("EMPIRE OF THE ANTS", "Empire of the Ants™")
            && NameSimilar("Half-Life 2", "Half Life 2") && NameSimilar("Empire of the Ants", "Empire"), "ähnlicher Name nicht erkannt");
        check(!NameSimilar("Empire of the Ants", "Ants") && !NameSimilar("Empire of the Ants", "Empire of the Ants - Demo") && !NameSimilar("Empire of the Ants", "Empires")
            && !NameSimilar("Spiel", "") && !NameSimilar("Spiel", "™")
            && !NameSimilar("Dying Light 2", "Dying Light") && NameSimilar("Dying Light 2", "Dying Light® 2"), "unähnlicher Name angenommen");
        var known = new Dictionary<string, string> { { @"E:\Epic\Spiel", "Epic" } };
        check(LauncherOf(known, @"e:\epic\spiel") == "Epic" && LauncherOf(known, @"E:\S\SteamApps\common\Spiel\bin") == "Steam" && LauncherOf(known, @"E:\Games\Spiel") == "Eigene",
            "Launcher eines Ordners falsch");
        check(FolderName(@"E:\Games\Spiel\Binaries\Win64") == "Spiel" && FolderName(@"E:\Games\Spiel\bin\x64") == "Spiel" && FolderName(@"E:\Win64") == "Win64"
            && FolderName(@"E:\S\steamapps\common\Spiel\Binaries\Win64") == "Spiel" && FolderName(@"E:\Games\Spiel") == "Spiel", "Name aus dem Ordner falsch");
        check(UpscalerDll("nvngx_dlss.dll") && UpscalerDll("ffx_fsr2_api_x64.dll") && !UpscalerDll("nvngx_dlssg.dll") && !UpscalerDll("d3d12.dll"), "Upscaler-DLL falsch erkannt");
        check(DllRoot(@"E:\Games\Spiel\Proj\Binaries\Win64") == @"E:\Games\Spiel" && DllRoot(@"E:\Proj\Binaries\Win64") == @"E:\Proj\Binaries\Win64"
            && DllRoot(@"E:\S\steamapps\common\Spiel\Proj\Binaries\Win64") == @"E:\S\steamapps\common\Spiel" && DllRoot(@"E:\Games\Spiel") == @"E:\Games\Spiel", "Startordner für Upscaler-Suche falsch");
        // gesperrte Dateiliste: die Spielseite fragt die API beim Auffrischen ab und darf daran nicht scheitern
        string mv = Path.Combine(Path.GetTempPath(), "oshub-selftest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(mv);
        try
        {
            File.WriteAllText(Path.Combine(mv, Manifest), "api=DX11\r\n");
            check(ManifestApi(mv) == "DX11", "API aus Dateiliste falsch");
            using (new FileStream(Path.Combine(mv, Manifest), FileMode.Open, FileAccess.Read, FileShare.None))
                check(ManifestApi(mv) == null, "gesperrte Dateiliste wirft");
        }
        finally { DeleteTestDir(mv); }
        DllSelfTest(check);
        LauncherSelfTest(check);
        NvSelfTest(check);
        ApiSelfTest(check);
        LegacySelfTest(check);
        BackupMoveSelfTest(check);
        LinkSelfTest(check);
        AuditSelfTest(check);
        ModelSelfTest(check);
        FilterSelfTest(check);
        AppUpdateSelfTest(check);
        SelfInstallSelfTest(check);
        Lang.SelfTest(check);
    }
}
