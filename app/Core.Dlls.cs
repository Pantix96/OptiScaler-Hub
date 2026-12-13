// DLL-Updater: Versionsliste von Recol/DLSS-Updater-DLLs, Cache, Signaturprüfung und Suche im Spielordner.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

class DllInfo
{
    public string Name, Tech, Url;
    public Version Version;
}

class DllFinding
{
    public string Path, Name, Tech;
    public Version Have, Want;
    public string Skip; // null: wird aktualisiert
}

// Sicherung im Spielordner: <name>.dlsss vom DLL-Updater; <name>.dll.dlsss von DLSS Swapper wird nie gelesen oder angefasst
class DllBackup
{
    public string Backup, Dll, Name;
    public Version Saved, Current; // null: unlesbar bzw. Datei fehlt
}

class DllResult
{
    public int Updated, Restored;
    public List<string> Skipped = new List<string>(), Errors = new List<string>(), Done = new List<string>(); // Done: „<Pfad>: <was geschah>“
    public List<DllFinding> Changed = new List<DllFinding>(); // ersetzte Dateien mit alter und neuer Version, für die Zusammenfassung
}

static partial class Core
{
    public static readonly string[] DllTechs = { "DLSS", "Streamline", "XeSS", "FSR", "DirectStorage" };
    const string DllRepo = "https://github.com/Recol/DLSS-Updater-DLLs/";
    const string DllRaw = "https://raw.githubusercontent.com/Recol/DLSS-Updater-DLLs/main/";
    const string DllBlocklist = "https://raw.githubusercontent.com/Recol/DLSS-Updater-Whitelist/main/whitelist.csv";
    // Besteht die Signaturprüfung nicht; dafür gibt es in den Einstellungen „Modell-Datei für Neural Rendering“
    const string DllNeverOffered = "nvngx_dlssnr.dll";
    static string DllDir { get { return Path.Combine(Home, "dlls"); } }

    // NVIDIA schreibt "310,9,16,0", ältere Dateien "310, 9, 16, 0", die übrigen "2.0.2.68". null, wenn unlesbar.
    public static Version DllVersion(string text)
    {
        try { return ToVersion(Regex.Replace(text ?? "", @"\s*,\s*", ".")); }
        catch (OverflowException) { return null; }
    }

    // Eigene Download-Adresse nur unter dem Repo selbst, sonst die raw-Datei
    public static string DllUrl(string name, string url)
    {
        Uri u;
        if (url != null && Uri.TryCreate(url, UriKind.Absolute, out u) && u.Scheme == Uri.UriSchemeHttps && u.AbsoluteUri.StartsWith(DllRepo)) return u.AbsoluteUri;
        return DllRaw + "dlls/" + name;
    }

    // Nur Einträge mit bekannter Technik, lesbarer Version und schlichtem Dateinamen: der Name wird Teil eines Pfads im Cache
    static Dictionary<string, DllInfo> ParseDllManifest(string json)
    {
        var list = new Dictionary<string, DllInfo>(StringComparer.OrdinalIgnoreCase);
        var raw = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
        foreach (var kv in raw)
        {
            var e = kv.Value as Dictionary<string, object>;
            if (e == null || !Regex.IsMatch(kv.Key, @"^[A-Za-z0-9_.\-]+\.dll$") || string.Equals(kv.Key, DllNeverOffered, StringComparison.OrdinalIgnoreCase)) continue;
            object tech, version, url;
            e.TryGetValue("technology", out tech);
            e.TryGetValue("version", out version);
            e.TryGetValue("url", out url);
            string t = DllTechs.FirstOrDefault(x => x == tech as string);
            Version v = DllVersion(version as string);
            if (t == null || v == null || !DllNameFits(t, kv.Key)) continue;
            list[kv.Key] = new DllInfo { Name = kv.Key, Tech = t, Version = v, Url = DllUrl(kv.Key, url as string) };
        }
        return list;
    }

    // Feste Namen je Technik: eine manipulierte Liste kann so keine Spiel-DLL (etwa steam_api64.dll) gegen eine andere,
    // vom selben Hersteller signierte Datei tauschen. Neue Dateinamen der Hersteller brauchen hier einen Eintrag.
    public static bool DllNameFits(string tech, string name)
    {
        string pattern;
        switch (tech)
        {
            case "DLSS": pattern = @"^nvngx_dlss\w*\.dll$"; break;
            case "Streamline": pattern = @"^sl\.\w+\.dll$"; break;
            case "XeSS": pattern = @"^libxe(ss|ll)\w*\.dll$"; break;
            case "FSR": pattern = @"^amd_fidelityfx\w*\.dll$"; break;
            case "DirectStorage": pattern = @"^dstorage(core)?\.dll$"; break;
            default: return false;
        }
        return Regex.IsMatch(name, pattern, RegexOptions.IgnoreCase);
    }

    static void WriteAtomic(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string tmp = file + ".tmp";
        File.WriteAllText(tmp, text, new UTF8Encoding(false));
        if (File.Exists(file)) File.Replace(tmp, file, null);
        else File.Move(tmp, file);
    }

    // online: Liste und Sperrliste neu laden und speichern. Ohne Netz gilt die gespeicherte Liste, ohne die eine leere.
    public static Dictionary<string, DllInfo> DllManifest(bool online)
    {
        string file = Path.Combine(DllDir, "manifest.json");
        if (online)
        {
            try { WriteAtomic(Path.Combine(DllDir, "whitelist.csv"), Fetch(DllBlocklist)); }
            catch (Exception e) { Log("Sperrliste nicht geladen: " + e.Message); }
            try
            {
                string json = Fetch(DllRaw + "manifest.json");
                var fresh = ParseDllManifest(json);
                // eine leere oder umgebaute Liste ersetzt die gespeicherte nicht
                if (fresh.Count > 0) { WriteAtomic(file, json); return fresh; }
                Log("DLL-Liste ohne verwendbare Einträge, nutze die gespeicherte");
            }
            catch (Exception e) { Log("DLL-Liste nicht geladen: " + e.Message); }
        }
        try { return ParseDllManifest(File.ReadAllText(file, Encoding.UTF8)); }
        catch (Exception) { return new Dictionary<string, DllInfo>(StringComparer.OrdinalIgnoreCase); } // fehlt oder kaputt
    }

    public static string DllSigner(string tech)
    {
        switch (tech)
        {
            case "DLSS": case "Streamline": return "NVIDIA Corporation";
            case "XeSS": return "Intel Corporation";
            case "FSR": return "Advanced Micro Devices";
            case "DirectStorage": return "Microsoft Corporation";
            default: return null;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WinTrustFileInfo
    {
        public uint cbStruct;
        public string pcwszFilePath;
        public IntPtr hFile, pgKnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WinTrustData
    {
        public uint cbStruct;
        public IntPtr pPolicyCallbackData, pSIPClientData;
        public uint dwUIChoice, fdwRevocationChecks, dwUnionChoice;
        public IntPtr pFile;
        public uint dwStateAction;
        public IntPtr hWVTStateData, pwszURLReference;
        public uint dwProvFlags, dwUIContext;
        public IntPtr pSignatureSettings;
    }

    [DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
    static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref WinTrustData data);

    // null = eingebettete Authenticode-Signatur gültig und Unterzeichner (O=) passt zur Technik, sonst der Grund.
    // Nur eingebettete Signaturen (WTD_CHOICE_FILE prüft keine Kataloge); die Herstellerdateien sind eingebettet signiert.
    // online: Sperrlisten der ganzen Kette abfragen (ohne Antwort ungültig); für Dateien aus fremden Quellen wie der Modell-Datei
    public static string CheckSignature(string file, string tech, bool online = false)
    {
        string signer = DllSigner(tech);
        if (signer == null) return Lang.T("unbekannte Technik {0}", "unknown technology {0}", tech);
        if (!File.Exists(file)) return Lang.T("Datei fehlt", "file is missing");
        int result = VerifyTrust(file, online);
        if (result == unchecked((int)0x800B0100)) return Lang.T("nicht signiert", "not signed");
        if (result == unchecked((int)0x80096010)) return Lang.T("Signatur passt nicht zum Inhalt (Datei verändert)", "signature does not match the content (file changed)");
        if (result != 0) return Lang.T("Signatur ungültig (Code 0x{0})", "invalid signature (code 0x{0})", result.ToString("X8"));
        string subject;
        try { subject = X509Certificate.CreateFromSignedFile(file).Subject; }
        catch (System.Security.Cryptography.CryptographicException) { return Lang.T("Unterzeichner nicht lesbar", "signer not readable"); }
        if (!Regex.IsMatch(subject, @"(^|,\s*)O=" + Regex.Escape(signer) + @"(,|$)"))
            return Lang.T("falscher Unterzeichner ({0}), erwartet {1}", "wrong signer ({0}), expected {1}", subject, signer);
        return null;
    }

    // Ergebnis von WinVerifyTrust für die eingebettete Signatur: 0 = gültig und vertrauenswürdig
    static int VerifyTrust(string file, bool online)
    {
        var info = new WinTrustFileInfo { cbStruct = (uint)Marshal.SizeOf(typeof(WinTrustFileInfo)), pcwszFilePath = file };
        IntPtr pInfo = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WinTrustFileInfo)));
        try
        {
            Marshal.StructureToPtr(info, pInfo, false);
            var data = new WinTrustData
            {
                cbStruct = (uint)Marshal.SizeOf(typeof(WinTrustData)),
                dwUIChoice = 2,          // WTD_UI_NONE
                fdwRevocationChecks = online ? 1u : 0u, // WTD_REVOKE_WHOLECHAIN oder WTD_REVOKE_NONE
                dwUnionChoice = 1,       // WTD_CHOICE_FILE
                pFile = pInfo,
                // online: WTD_REVOCATION_CHECK_CHAIN_EXCLUDE_ROOT; sonst WTD_REVOCATION_CHECK_NONE | WTD_CACHE_ONLY_URL_RETRIEVAL: keine Online-Abfrage
                dwProvFlags = online ? 0x80u : 0x10u | 0x1000u
            };
            var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"); // WINTRUST_ACTION_GENERIC_VERIFY_V2
            return WinVerifyTrust(new IntPtr(-1), ref action, ref data); // INVALID_HANDLE_VALUE: ohne Fenster
        }
        finally
        {
            Marshal.DestroyStructure(pInfo, typeof(WinTrustFileInfo));
            Marshal.FreeHGlobal(pInfo);
        }
    }

    // Recols Liste: eine Zeile „Name,“ je Spiel; Treffer = Name des obersten Spielordners, ohne Groß-/Kleinschreibung.
    // Beide Namen prüfen: Unreal ohne Steam hat oft einen Projektordner (Fortnite\FortniteGame\Binaries\Win64), aber nicht immer.
    static bool DllBlocked(string dir, string csv)
    {
        var names = new[] { FolderName(dir), FolderName(DllRoot(dir)) };
        return csv.Split('\n').Any(l => names.Contains(l.Split(',')[0].Trim(), StringComparer.OrdinalIgnoreCase));
    }

    // Liest die von DllManifest(true) gespeicherte Sperrliste
    public static bool DllBlocked(string dir)
    {
        string file = Path.Combine(DllDir, "whitelist.csv");
        try { return File.Exists(file) && DllBlocked(dir, File.ReadAllText(file, Encoding.UTF8)); }
        catch (IOException) { return false; }
    }

    // techs == null: alle Techniken. Nutzt die gespeicherte Liste; vorher DllManifest(true) aufrufen, um sie zu erneuern.
    public static List<DllFinding> DllScan(string dir, ICollection<string> techs)
    {
        return DllScan(dir, techs, DllManifest(false));
    }

    static List<DllFinding> DllScan(string dir, ICollection<string> techs, Dictionary<string, DllInfo> list)
    {
        if (!Directory.Exists(dir)) throw new Exception(Lang.T("Ordner nicht gefunden: {0}", "Folder not found: {0}", dir));
        // was OptiScaler mitgebracht hat, gehört dem OptiScaler-Paket
        string api;
        var own = new HashSet<string>(ReadManifest(dir, out api).Select(f => Path.GetFullPath(Path.Combine(dir, f))), StringComparer.OrdinalIgnoreCase);
        string proxy = GetProxy(dir).File;
        if (proxy != null) own.Add(Path.GetFullPath(proxy));
        string root = DllRoot(dir);
        var found = new List<DllFinding>();
        foreach (string f in Walk(root, "*.dll", 8, false))
        {
            DllInfo info;
            if (!list.TryGetValue(Path.GetFileName(f), out info) || (techs != null && !techs.Contains(info.Tech))) continue;
            if (Regex.IsMatch(f.Substring(root.Length), NotGameDll, RegexOptions.IgnoreCase) || own.Contains(Path.GetFullPath(f))) continue;
            Version have;
            try { have = DllVersion(FileVersionInfo.GetVersionInfo(f).FileVersion); }
            catch (IOException) { have = null; }
            found.Add(new DllFinding
            {
                Path = f, Name = info.Name, Tech = info.Tech, Have = have, Want = info.Version,
                Skip = have == null ? (InUse(f) ? DllInUse : Lang.T("Version unlesbar", "version not readable")) : have >= info.Version ? DllCurrent : null
            });
        }
        return found;
    }

    // angezeigt und verglichen (Skip): Eigenschaften, damit beides dieselbe Sprache hat
    static string DllInUse { get { return Lang.T("in Benutzung (Spiel läuft?)", "in use (is the game running?)"); } }
    static string DllCurrent { get { return Lang.T("aktuell", "up to date"); } }
    // OptiScaler\ und beide Sicherungsordner (der alte bis zum Umzug) liefern keine Spiel-DLLs
    static readonly string NotGameDll = @"(^|\\)(OptiScaler|" + Regex.Escape(BackupDir) + "|" + Regex.Escape(Legacy.BackupDir) + @")\\";

    // geladen oder exklusiv geöffnet: nichts anfassen. Schreibgeschützt zählt nicht, das meldet dann das Ersetzen als Fehler.
    static bool InUse(string file)
    {
        try { using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } }
        catch (IOException) { return true; }
        catch (UnauthorizedAccessException) { }
        return false;
    }

    static Version FileDllVersion(string file)
    {
        try { return DllVersion(FileVersionInfo.GetVersionInfo(file).FileVersion); }
        catch (IOException) { return null; }
    }

    // Lädt bei Bedarf nach <Home>\dlls\<name> und prüft die Signatur jedes Mal, auch ohne neuen Download: der Cache kann verändert sein.
    public static string DllFile(DllInfo info, Action<string> progress)
    {
        string file = Path.Combine(DllDir, info.Name);
        if (!File.Exists(file) || FileDllVersion(file) != info.Version)
        {
            if (progress != null) progress(Lang.T("Lade {0} {1} …", "Downloading {0} {1} …", info.Name, info.Version));
            Directory.CreateDirectory(DllDir);
            string tmp = file + ".download";
            try
            {
                Fetch(info.Url, tmp);
                if (File.Exists(file)) File.Delete(file);
                File.Move(tmp, file);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }
        Version got = FileDllVersion(file);
        string why = got != info.Version ? Lang.T("Version {0} passt nicht zur Liste ({1})", "version {0} does not match the list ({1})", got, info.Version) : CheckSignature(file, info.Tech);
        if (why != null)
        {
            File.Delete(file);
            throw new Exception(Lang.T("{0} abgelehnt: {1}. Aus dem Cache gelöscht.", "{0} rejected: {1}. Deleted from the cache.", info.Name, why));
        }
        return file;
    }

    // Ersetzt veraltete DLLs; das Original bleibt als <name>.dlsss (wie bei DLSS Updater), eine vorhandene Sicherung bleibt das Original.
    public static DllResult DllUpdate(string dir, ICollection<string> techs, bool evenWithAntiCheat, Action<string> progress)
    {
        var r = new DllResult();
        string ac = evenWithAntiCheat ? null : AntiCheat(dir);
        // ohne geladene Sperrliste wird nichts ersetzt
        if (!File.Exists(Path.Combine(DllDir, "whitelist.csv"))) r.Skipped.Add(Lang.T("Sperrliste nicht geladen (kein Netz?)", "Block list not loaded (no network?)"));
        else if (DllBlocked(dir)) r.Skipped.Add(Lang.T("Spiel steht auf der Sperrliste von DLSS Updater", "Game is on the DLSS Updater block list"));
        else if (LoadState().dllSkip.Contains(dir, StringComparer.OrdinalIgnoreCase)) r.Skipped.Add(Lang.T("Spiel ist von DLL-Updates ausgeschlossen", "Game is excluded from DLL updates"));
        else if (ac != null) r.Skipped.Add(Lang.T("Anti-Cheat ({0}): nur einzeln nach Rückfrage", "Anti-cheat ({0}): only one by one after confirmation", ac));
        if (r.Skipped.Count > 0) return r;
        MoveOldBackups(dir);
        var list = DllManifest(false);
        foreach (DllFinding f in DllScan(dir, techs, list))
        {
            if (f.Skip == DllCurrent) continue;
            if (f.Skip != null) { r.Skipped.Add(f.Path + ": " + f.Skip); continue; }
            string backup = Path.ChangeExtension(f.Path, ".dlsss"), tmp = f.Path + ".tmp";
            bool madeBackup = false;
            try
            {
                if (InUse(f.Path)) { r.Skipped.Add(f.Path + ": " + DllInUse); continue; }
                // Statuszeile: vor dem Tausch „Pfad: alt → neu“, beim Download mit „lädt …“
                string step = f.Path + ": " + Short(f.Have) + " → " + Short(f.Want);
                if (progress != null) progress(step);
                string src = DllFile(list[f.Name], progress == null ? null : (Action<string>)(t => progress(step + Lang.T(", lädt …", ", downloading …"))));
                if (!File.Exists(backup)) { File.Copy(f.Path, backup); madeBackup = true; }
                File.Copy(src, tmp, true);
                File.Replace(tmp, f.Path, null);
                madeBackup = false; // ab hier ist die Sicherung das einzige Original
                r.Updated++;
                r.Done.Add(f.Path + ": " + Short(f.Have) + " → " + Short(f.Want));
                r.Changed.Add(f);            }
            catch (Exception e)
            {
                r.Errors.Add(f.Path + ": " + e.Message);
                try
                {
                    if (!File.Exists(f.Path) && File.Exists(backup)) File.Copy(backup, f.Path);
                    else if (madeBackup) File.Delete(backup);
                }
                catch (Exception) { } // die Sicherung bleibt dann liegen
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); }
                catch (Exception) { }
            }
        }
        return r;
    }

    // Alle Sicherungen im Suchbereich von DllScan, ohne OptiScaler\ und Sicherungsordner
    public static List<DllBackup> DllBackups(string dir)
    {
        if (!Directory.Exists(dir)) throw new Exception(Lang.T("Ordner nicht gefunden: {0}", "Folder not found: {0}", dir));
        string root = DllRoot(dir);
        return Walk(root, "*.dlsss", 8, false)
            .Where(b => !b.EndsWith(".dll.dlsss", StringComparison.OrdinalIgnoreCase) && !Regex.IsMatch(b.Substring(root.Length), NotGameDll, RegexOptions.IgnoreCase))
            .Select(b =>
            {
                string dll = SwappedDll(b);
                return new DllBackup
                {
                    Backup = b, Dll = dll, Name = Path.GetFileName(dll), Saved = FileDllVersion(b), Current = File.Exists(dll) ? FileDllVersion(dll) : null
                };
            }).OrderBy(b => b.Dll, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // Eine Sicherung zurück an ihren Platz, die Sicherung ist danach verbraucht. Dateien <name>.dll.dlsss (DLSS Swapper) bleiben unangetastet.
    public static void DllRestoreFile(string backup)
    {
        if (!backup.EndsWith(".dlsss", StringComparison.OrdinalIgnoreCase) || backup.EndsWith(".dll.dlsss", StringComparison.OrdinalIgnoreCase))
            throw new Exception(Lang.T("Keine Sicherung dieser App: {0}", "Not a backup from this app: {0}", backup));
        string dll = SwappedDll(backup);
        if (File.Exists(dll)) File.Replace(backup, dll, null);
        else File.Move(backup, dll);
    }

    // Holt jede Sicherung <name>.dlsss im Suchbereich von DllScan zurück.
    public static DllResult DllRestore(string dir)
    {
        var r = new DllResult();
        MoveOldBackups(dir);
        foreach (DllBackup b in DllBackups(dir))
        {
            try
            {
                DllRestoreFile(b.Backup);
                r.Restored++;
                r.Done.Add(b.Dll + Lang.T(": Original zurück", ": original restored"));
            }
            catch (Exception e) { r.Errors.Add(b.Dll + ": " + e.Message); }
        }
        return r;
    }

    static void DllSelfTest(Action<bool, string> check)
    {
        check(DllVersion("310,9,16,0") == new Version(310, 9, 16, 0) && DllVersion("310, 9, 16, 0") == new Version(310, 9, 16, 0)
            && DllVersion("2.0.2.68") == new Version(2, 0, 2, 68) && DllVersion("") == null && DllVersion(null) == null, "DLL-Version falsch gelesen");
        string own = "https://github.com/Recol/DLSS-Updater-DLLs/releases/download/x/y.dll", raw = DllRaw + "dlls/y.dll";
        check(DllUrl("y.dll", own) == own && DllUrl("y.dll", null) == raw && DllUrl("y.dll", "http://github.com/Recol/DLSS-Updater-DLLs/x/y.dll") == raw
            && DllUrl("y.dll", "https://github.com/Other/DLSS-Updater-DLLs/x/y.dll") == raw && DllUrl("y.dll", "https://evil.example/Recol/DLSS-Updater-DLLs/y.dll") == raw
            && DllUrl("y.dll", "https://github.com/Recol/DLSS-Updater-DLLs/../Other/y.dll") == raw, "DLL-Adresse falsch");
        check(DllSigner("FSR").Contains("Advanced Micro Devices") && DllSigner("Streamline") == "NVIDIA Corporation" && DllSigner("x") == null, "Unterzeichner falsch");
        check(DllBlocked(@"E:\S\steamapps\common\fortnite\bin", "3DMark,\nFortnite,\n") && !DllBlocked(@"E:\S\steamapps\common\Fortnite2\bin", "Fortnite,\r\n")
            && DllBlocked(@"E:\Games\EVIL DEAD The Game\Binaries\Win64", "EVIL DEAD The Game,\r\n")
            && DllBlocked(@"C:\Program Files\Epic Games\Fortnite\FortniteGame\Binaries\Win64", "Fortnite,\r\n"), "Sperrliste falsch angewendet");
        var list = ParseDllManifest("{\"nvngx_dlss.dll\":{\"version\":\"310.9.16.0\",\"technology\":\"DLSS\"},\"nvngx_dlssnr.dll\":{\"version\":\"310.8.0.0\",\"technology\":\"DLSS\"},"
            + "\"libxess.dll\":{\"version\":\"2.0.2.68\",\"technology\":\"XeSS\"},\"..\\\\x.dll\":{\"version\":\"1.0\",\"technology\":\"DLSS\"},\"a.dll\":{\"version\":\"1.0\",\"technology\":\"Foo\"},"
            + "\"b.dll\":{\"version\":\"\",\"technology\":\"FSR\"},\"date\":\"2026\"}");
        check(list.Count == 2 && list.ContainsKey("NVNGX_DLSS.DLL") && list["libxess.dll"].Tech == "XeSS" && list["libxess.dll"].Url == DllRaw + "dlls/libxess.dll", "DLL-Liste falsch gelesen");
        var swapped = ParseDllManifest("{\"libxess.dll\":{\"version\":\"2.0.2.68\",\"technology\":\"XeSS\"},\"nvngx_dlss.dll\":{\"version\":\"310.9.16.0\",\"technology\":\"DLSS\"}}");
        var newer = ParseDllManifest("{\"libxess.dll\":{\"version\":\"2.0.2.69\",\"technology\":\"XeSS\"},\"nvngx_dlss.dll\":{\"version\":\"310.9.16.0\",\"technology\":\"DLSS\"}}");
        check(DllListKey(list) == DllListKey(swapped) && DllListKey(list) != DllListKey(newer), "Listenstand für die Meldung falsch");
        var foreign = ParseDllManifest("{\"steam_api64.dll\":{\"version\":\"99.0\",\"technology\":\"DirectStorage\"},\"nvngx_dlss.dll\":{\"version\":\"1.0\",\"technology\":\"XeSS\"},"
            + "\"dstoragecore.dll\":{\"version\":\"1.0\",\"technology\":\"DirectStorage\"},\"sl.dlss_g.dll\":{\"version\":\"1.0\",\"technology\":\"Streamline\"},"
            + "\"libxell.dll\":{\"version\":\"1.0\",\"technology\":\"XeSS\"},\"amd_fidelityfx_upscaler_vk.dll\":{\"version\":\"1.0\",\"technology\":\"FSR\"},\"nvngx_dlssg.dll\":{\"version\":\"1.0\",\"technology\":\"DLSS\"}}");
        check(string.Join(",", foreign.Keys.OrderBy(k => k)) == "amd_fidelityfx_upscaler_vk.dll,dstoragecore.dll,libxell.dll,nvngx_dlssg.dll,sl.dlss_g.dll", "fremder DLL-Name aus der Liste angenommen");

        // Signatur: kernel32.dll ist (auch) eingebettet von Microsoft signiert
        string kernel = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "kernel32.dll");
        check(CheckSignature(kernel, "DirectStorage") == null, "Signatur von kernel32.dll abgelehnt: " + CheckSignature(kernel, "DirectStorage"));
        check(CheckSignature(kernel, "DLSS") != null, "falscher Unterzeichner angenommen");
        // ReShade-Setup: gültig signiert reicht nicht, es zählt der Fingerabdruck
        check((CheckReShadeSetup(kernel) ?? "").StartsWith("fremdes Zertifikat"), "ReShade-Prüfung nimmt fremdes Zertifikat an: " + CheckReShadeSetup(kernel));
        // signierter Teil endet vor der Zertifikatstabelle (WIN_CERTIFICATE, Revision 0x0200)
        byte[] signed = File.ReadAllBytes(kernel);
        int table = SignedLength(signed);
        check(table < signed.Length && BitConverter.ToUInt16(signed, table + 4) == 0x200, "Ende des signierten Teils falsch: " + table);
        // ein hinter dem signierten Teil angehängtes Archiv zählt nicht
        Func<string, byte[]> zipOf = entry =>
        {
            var ms = new MemoryStream();
            using (var z = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, true)) z.CreateEntry(entry);
            return ms.ToArray();
        };
        byte[] signedZip = zipOf("echt.dll"), appended = zipOf("fremd.dll");
        byte[] both = new byte[100].Concat(signedZip).Concat(new byte[50]).Concat(appended).ToArray();
        using (var z = OpenAppendedZip(both, 100 + signedZip.Length))
            check(z.Entries.Count == 1 && z.Entries[0].FullName == "echt.dll", "angehängtes Archiv hinter der Signatur gelesen");
        string dir = Path.Combine(Path.GetTempPath(), "oshub-selftest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string text = Path.Combine(dir, "nvngx_dlss.dll");
            File.WriteAllText(text, "keine DLL");
            check(CheckSignature(text, "DLSS") != null, "unsignierte Datei angenommen");
            check(CheckReShadeSetup(text) != null, "unsigniertes ReShade-Setup angenommen");
            // veränderter Inhalt fällt vor dem Fingerabdruck auf
            signed[signed.Length / 2] ^= 0xFF;
            string changed = Path.Combine(dir, "veraendert.dll");
            File.WriteAllBytes(changed, signed);
            check((CheckReShadeSetup(changed) ?? "").StartsWith("Signatur passt nicht"), "verändertes Setup nicht erkannt: " + CheckReShadeSetup(changed));
            // Suche: OptiScaler, Sicherungen und Dateien aus der OptiScaler-Dateiliste bleiben außen vor
            foreach (string f in new[] { @"OptiScaler\nvngx_dlss.dll", BackupDir + @"\1\nvngx_dlss.dll", Legacy.BackupDir + @"\1\nvngx_dlss.dll", @"sub\libxess.dll", @"sub\libxess.dll.dlsss", @"pkg\nvngx_dlss.dll", "nvngx_dlssnr.dll" })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(dir, f)));
                File.WriteAllText(Path.Combine(dir, f), "x");
            }
            File.WriteAllText(Path.Combine(dir, Manifest), "api=DX12\nfile=pkg\\nvngx_dlss.dll\n");
            var hits = DllScan(dir, null, list).OrderBy(h => h.Path).ToList();
            check(hits.Count == 2 && hits[0].Path == text && hits[0].Skip == "Version unlesbar" && hits[1].Name == "libxess.dll" && hits[1].Skip == "Version unlesbar",
                "DLL-Suche falsch: " + string.Join(", ", hits.Select(h => h.Path + "=" + h.Skip)));
            check(DllScan(dir, new[] { "XeSS" }, list).Single().Name == "libxess.dll", "Technik-Auswahl nicht beachtet");
            check(DllScan(dir + "\\", null, list).Count == 2, "DLL-Suche mit \\ am Ende nimmt OptiScaler oder Sicherungen mit");
            // Sicherungen: nur eigene, keine <name>.dll.dlsss von DLSS Swapper, keine aus OptiScaler\ und den Sicherungsordnern
            foreach (string f in new[] { @"OptiScaler\nvngx_dlss.dlsss", BackupDir + @"\1\nvngx_dlss.dlsss", Legacy.BackupDir + @"\1\nvngx_dlss.dlsss", @"pkg\nvngx_dlss.dlsss" })
                File.WriteAllText(Path.Combine(dir, f), "alt");
            var backups = DllBackups(dir + "\\");
            check(backups.Count == 1 && backups[0].Name == "nvngx_dlss.dll" && backups[0].Dll == Path.Combine(dir, @"pkg\nvngx_dlss.dll"),
                "Sicherungen falsch gefunden: " + string.Join(", ", backups.Select(b => b.Backup)));
            string swapper = Path.Combine(dir, @"sub\libxess.dll.dlsss");
            bool refused = false;
            try { DllRestoreFile(swapper); } catch (Exception) { refused = true; }
            check(refused && File.ReadAllText(swapper) == "x" && File.ReadAllText(Path.Combine(dir, @"sub\libxess.dll")) == "x", "DLSS-Swapper-Datei angefasst");
            DllRestoreFile(backups[0].Backup);
            check(File.ReadAllText(backups[0].Dll) == "alt" && !File.Exists(backups[0].Backup), "einzelne Sicherung nicht zurückgeholt");
        }
        finally { DeleteTestDir(dir); }
    }
}
