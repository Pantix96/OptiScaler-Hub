// Installation: Download, Paket entpacken, Setup, Sicherung, ReShade, API- und Anti-Cheat-Erkennung, Deinstallation.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Net;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

static partial class Core
{
    // ---------- Installation ----------

    static string Sha256Of(string file)
    {
        using (var sha = SHA256.Create())
        using (var f = File.OpenRead(file))
            return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "");
    }

    // Merkliste „Prüfsumme  Paketname“ je Paket beim ersten Download. GitHub-Releases lassen sich ersetzen; hat dasselbe Paket
    // später eine andere Prüfsumme, wurde das Release still getauscht (etwa ein übernommenes Konto): dann nichts installieren.
    static string KnownDigestsFile { get { return Path.Combine(Home, "pakete.sha256"); } }

    // record = false: nur prüfen (vor dem Download), true: unbekanntes Paket eintragen (nach der Prüfung des Downloads)
    static readonly object DigestLock = new object(); // Paket und Modell-Datei können zugleich laden: sonst geht eine Zeile verloren
    static void KnownDigest(string file, string name, string sha, bool record = true)
    {
        lock (DigestLock) KnownDigestLocked(file, name, sha, record);
    }

    static void KnownDigestLocked(string file, string name, string sha, bool record)
    {
        var lines = File.Exists(file) ? File.ReadAllLines(file) : new string[0];
        foreach (string l in lines)
        {
            string[] p = l.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length < 2 || p[1].Trim() != name) continue;
            if (string.Equals(p[0], sha, StringComparison.OrdinalIgnoreCase)) return;
            throw new Exception(Lang.T("{0} hat sich auf GitHub geändert, seit die App es zum ersten Mal geladen hat (Prüfsumme damals {1}, jetzt {2}). Das Release wurde ersetzt, nichts installiert. Wenn die Autoren das bestätigen, die Zeile in {3} löschen.",
                "{0} has changed on GitHub since the app first downloaded it (checksum then {1}, now {2}). The release was replaced, nothing installed. If its authors confirm the change, delete the line in {3}.", name, p[0], sha.ToLowerInvariant(), file));
        }
        // ganz neu schreiben statt anhängen: nach Handbearbeitung fehlt oft das letzte Zeilenende, dann klebten zwei Einträge zusammen
        if (record) File.WriteAllLines(file, lines.Concat(new[] { sha.ToLowerInvariant() + "  " + name }));
    }

    // cancel: bricht nur den Download ab (OperationCanceledException), die .part-Datei wird gelöscht
    public static string GetPackage(Release latest, Action<double> progress, CancellationToken cancel = default(CancellationToken))
    {
        Directory.CreateDirectory(Home);
        if (latest.Sha256.Length == 0) throw new Exception(Lang.T("GitHub liefert keine Prüfsumme für das Paket. Nichts installiert.", "GitHub provides no checksum for the package. Nothing installed."));
        if (latest.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || latest.Name.StartsWith("."))
            throw new Exception(Lang.T("Ungültiger Dateiname im Release: {0}", "Invalid file name in the release: {0}", latest.Name));
        string file = Path.Combine(Home, latest.Name);
        // Reste abgebrochener Downloads; eine gerade laufende (anderer Aufruf) ist gesperrt und bleibt
        foreach (string old in Directory.GetFiles(Home, "*.part"))
        {
            try { File.Delete(old); } catch (IOException) { }
        }
        // Modell-Pakete mit Repo im Namen: rhi-repo, die frühere Quelle, hatte unter gleichem Namen eine andere ZIP
        string known = latest.Source == F5 ? latest.Name : latest.Source.Repo + "/" + latest.Name;
        KnownDigest(KnownDigestsFile, known, latest.Sha256, false); // vor dem Download: ein ersetztes Release verdrängt nicht das gute Paket im Cache
        Func<bool> valid = () => string.Equals(Sha256Of(file), latest.Sha256, StringComparison.OrdinalIgnoreCase);
        string cached = File.Exists(file) ? Sha256Of(file) : null;
        if (!string.Equals(cached, latest.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            // Grund ins Log: ein Neu-Download trotz Datei im Cache soll sich später erklären lassen
            Log("Lade " + latest.Name + " neu: " + (cached == null ? "nicht im Cache " + Home : "Prüfsumme im Cache " + cached + ", laut GitHub " + latest.Sha256));
            // nur Release-Dateien des Quell-Repos: Adresse und Prüfsumme kommen aus derselben Antwort, der Host steht sonst nirgends fest
            // über Uri prüfen: ".." in der Adresse würde sonst aus dem Repo herausführen
            Uri from;
            if (!Uri.TryCreate(latest.Url, UriKind.Absolute, out from) || !from.AbsoluteUri.StartsWith(latest.Source.Url + "/releases/download/", StringComparison.OrdinalIgnoreCase))
                throw new Exception(Lang.T("Download-Adresse gehört nicht zu {0} (umbenanntes Repo braucht ein App-Update): {1}", "Download address does not belong to {0} (a renamed repo needs an app update): {1}", latest.Source.Url, latest.Url));
            var req = (HttpWebRequest)WebRequest.Create(latest.Url);
            req.UserAgent = "optiscaler-hub";
            req.Timeout = 30000;
            req.ReadWriteTimeout = 60000;
            string part = file + ".part";
            try
            {
                cancel.ThrowIfCancellationRequested();
                // Abort beendet auch ein hängendes Read sofort, statt bis zum ReadWriteTimeout zu warten
                using (cancel.Register(req.Abort))
                using (var res = req.GetResponse())
                {
                    // keine Größengrenze: der SHA-256 sichert den Inhalt
                    if (res.ResponseUri.Scheme != Uri.UriSchemeHttps) throw new Exception(Lang.T("Download wurde auf http umgeleitet: {0}", "Download was redirected to http: {0}", latest.Url));
                    using (var input = res.GetResponseStream())
                    using (var output = File.Create(part))
                    {
                        long total = res.ContentLength, done = 0;
                        var buf = new byte[1 << 20];
                        int n;
                        while ((n = input.Read(buf, 0, buf.Length)) > 0)
                        {
                            cancel.ThrowIfCancellationRequested();
                            output.Write(buf, 0, n);
                            done += n;
                            if (total > 0) progress((double)done / total);
                        }
                    }
                }
            }
            catch (Exception)
            {
                // gesperrte Reste räumt der nächste Aufruf weg (Schleife oben); ein Löschfehler darf den Abbruch nicht verdecken
                try { if (File.Exists(part)) File.Delete(part); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                // nach Abort meldet WebRequest einen Fehler: als Abbruch weitergeben, nicht als Netzwerkfehler
                cancel.ThrowIfCancellationRequested();
                throw;
            }
            File.Delete(file);
            File.Move(part, file);
            if (!valid())
            {
                File.Delete(file);
                throw new Exception(Lang.T("SHA-256 des Downloads passt nicht zu GitHub. Datei gelöscht, nichts installiert.", "The SHA-256 of the download does not match GitHub. File deleted, nothing installed."));
            }
        }
        KnownDigest(KnownDigestsFile, known, latest.Sha256);
        // Unbrauchbares Paket hier abweisen, bevor irgendein Spiel angefasst wird; Modell-ZIPs prüft AdoptZip
        if (latest.Source == F5)
            using (var z = ZipFile.OpenRead(file))
                if (z.GetEntry("OptiScaler.dll") == null) throw new Exception(Lang.T("Das Paket enthält keine OptiScaler.dll. Nichts installiert.", "The package contains no OptiScaler.dll. Nothing installed."));
        foreach (string f in Directory.GetFiles(Home))
            if (latest.Source.Asset.IsMatch(Path.GetFileName(f)) && !string.Equals(f, file, StringComparison.OrdinalIgnoreCase)) File.Delete(f);
        return file;
    }

    // Setups von DLSS Unlocked aus früheren Versionen im Cache; gesperrte oder schreibgeschützte bleiben bis zum nächsten Start
    public static void RemoveOldSetups(string home)
    {
        if (!Directory.Exists(home)) return;
        foreach (string f in Directory.GetFiles(home, Legacy.SetupPattern).Concat(Directory.GetFiles(home, Legacy.SetupPattern + ".part")))
        {
            try { File.Delete(f); } catch (Exception e) { Log("Altes Setup nicht gelöscht: " + f + ": " + e.Message); }
        }
    }

    internal static string RunningProcess(string dir)
    {
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.MainModule.FileName.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase)) return p.ProcessName;
            }
            catch (Exception) { } // Systemprozesse sind nicht lesbar
        }
        return null;
    }

    // Prozesse mit Adminrechten oder Anti-Cheat lassen sich nicht auslesen: eine geladene DLL lässt sich aber nicht zum Schreiben öffnen.
    static void CheckNotLoaded(string dll)
    {
        if (dll == null || !File.Exists(dll)) return;
        try { using (new FileStream(dll, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } }
        catch (IOException) { throw new Exception(Lang.T("OptiScaler-DLL ist in Benutzung: Spiel läuft noch. Bitte beenden.", "The OptiScaler DLL is in use: the game is still running. Please close it.")); }
        catch (UnauthorizedAccessException) { } // schreibgeschützt: entscheidet sich beim Verschieben
    }

    // Sicherung des Originals neben der getauschten DLL: name.dlsss. Dateien name.dll.dlsss (DLSS Swapper) werden nie angefasst.
    // Liefert getauschte DLL -> ihre Sicherung.
    // shortcut: Tausch gilt nur als solcher, wenn die DLL neuer als die OptiScaler-DLL ist.
    // Ein Tausch von vor dem letzten fremden Update wird nicht erkannt und dann überschrieben.
    static Dictionary<string, string> GetSwaps(string dir, Proxy proxy)
    {
        var swaps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (proxy.File == null) return swaps;
        DateTime reference = File.GetLastWriteTime(proxy.File);
        // nur Paket-Dateien: OptiScaler\ ganz, auf Spielordner-Ebene Dateiliste und Proxy; Sicherungen des DLL-Updaters sind kein Tausch
        string api;
        var own = new HashSet<string>(ReadManifest(dir, out api).Select(f => Path.GetFullPath(Path.Combine(dir, f))), StringComparer.OrdinalIgnoreCase);
        own.Add(Path.GetFullPath(proxy.File));
        foreach (string f in Walk(dir, "*.dlsss", 0).Where(f => own.Contains(Path.GetFullPath(SwappedDll(f)))).Concat(ThroughLink(dir, Path.Combine(dir, "OptiScaler", "x")) ? new string[0] : Walk(Path.Combine(dir, "OptiScaler"), "*.dlsss", int.MaxValue, false))
            .Where(f => !f.EndsWith(".dll.dlsss", StringComparison.OrdinalIgnoreCase)))
        {
            string dll = SwappedDll(f);
            if (!swaps.ContainsKey(dll) && File.Exists(dll) && File.GetLastWriteTime(dll) > reference) swaps[dll] = f;
        }
        return swaps;
    }

    static string SwappedDll(string backup)
    {
        return Path.ChangeExtension(backup, ".dll");
    }

    // Ob die App in einem Ordner installiert hat: F5 führt eine Dateiliste. Alles andere ist fremd (null).
    public static Source InstalledSource(string dir)
    {
        return File.Exists(Path.Combine(dir, Manifest)) ? F5 : null;
    }

    static List<string> ReadManifest(string dir, out string api)
    {
        string modelSha;
        return ReadManifest(dir, out api, out modelSha);
    }

    static List<string> ReadManifest(string dir, out string api, out string modelSha)
    {
        api = null;
        modelSha = null;
        var files = new List<string>();
        string path = Path.Combine(dir, Manifest);
        if (!File.Exists(path)) return files;
        foreach (string line in File.ReadAllLines(path))
        {
            if (line.StartsWith("api=")) api = line.Substring(4);
            else if (line.StartsWith("modelSha=")) modelSha = line.Substring(9);
            else if (line.StartsWith("file=")) files.Add(line.Substring(5));
        }
        return files;
    }

    public static string ManifestApi(string dir)
    {
        string api;
        // nur Anzeige und Vorwahl, auch auf dem UI-Thread: unlesbare Dateiliste wie keine Angabe
        try { ReadManifest(dir, out api); }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        return api;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct FindData
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
        public uint SizeHigh, SizeLow, Tag, Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string ShortName;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr FindFirstFileW(string name, out FindData data);
    [DllImport("kernel32.dll")] static extern bool FindClose(IntPtr handle);

    // Link = Reparse Point, der auf ein anderes Ziel zeigt (Junction, Symlink: Name-Surrogate-Bit im Tag).
    // OneDrive-Ordner tragen ebenfalls einen Reparse Point (Tag 0x9000601A), sind aber keiner.
    public static bool IsLink(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0) return false;
        FindData d;
        IntPtr h = FindFirstFileW(path.TrimEnd('\\'), out d);
        if (h == new IntPtr(-1)) return true; // Tag unlesbar: vorsichtshalber wie ein Link
        FindClose(h);
        return IsLinkTag(d.Tag);
    }

    static bool IsLinkTag(uint tag) { return (tag & 0x20000000) != 0; } // Name-Surrogate-Bit

    // Ob ein Ordner zwischen root und path ein Link ist (Junction, Symlink): dann führt path womöglich aus dem Spielordner hinaus,
    // obwohl der Pfad als Text darin liegt. root selbst darf ein Link sein, etwa eine verschobene Spielbibliothek.
    static bool ThroughLink(string root, string path)
    {
        string top = Path.GetFullPath(root).TrimEnd('\\');
        for (string d = Path.GetDirectoryName(Path.GetFullPath(path)); d != null && d.Length > top.Length; d = Path.GetDirectoryName(d))
            if (Directory.Exists(d) && IsLink(d)) return true;
        return false;
    }

    static Exception LinkError(string path)
    {
        return new Exception(Lang.T("Im Spielordner ist ein Ordner ein Link (Junction oder Symlink), die App schreibt nicht hindurch: {0}", "A folder in the game folder is a link (junction or symlink); the app does not write through it: {0}", path));
    }

    // Löscht nur innerhalb des Spielordners, auch wenn die Dateiliste manipuliert ist oder ein Ordner-Link nach außen zeigt
    static void DeleteFiles(string dir, List<string> files)
    {
        string root = Path.GetFullPath(dir) + "\\";
        files = files.Where(f => Path.GetFullPath(Path.Combine(dir, f)).StartsWith(root, StringComparison.OrdinalIgnoreCase) && !ThroughLink(dir, Path.Combine(dir, f))).ToList();
        foreach (string f in files)
        {
            string full = Path.Combine(dir, f);
            if (File.Exists(full)) File.Delete(full);
        }
        // leere Ordner entfernen, tiefste zuerst
        var dirs = files.Select(Path.GetDirectoryName).Where(d => d != "")
            .SelectMany(d => { var all = new List<string>(); for (; !string.IsNullOrEmpty(d); d = Path.GetDirectoryName(d)) all.Add(d); return all; })
            .Distinct().OrderByDescending(d => d.Length);
        foreach (string d in dirs)
        {
            string full = Path.Combine(dir, d);
            if (Directory.Exists(full) && !Directory.EnumerateFileSystemEntries(full).Any()) DeleteEmptyDir(full);
        }
    }

    // Was aus dem F5-ZIP in den Spielordner gehört; Doku und Setup-Skripte nicht.
    static bool IsF5Payload(string rel)
    {
        if (rel.Split('\\').Contains("..")) return false; // sonst z. B. OptiScaler\..\ auf die Dateiliste der App
        if (string.Equals(Path.GetFileName(rel), ModelName, StringComparison.OrdinalIgnoreCase)) return false; // Modell-Datei nur über den geprüften Vorrat, in keinem Ordner aus dem Paket
        return rel == "OptiScaler.dll" || rel == "OptiScaler.ini" || rel == "nvngx.dll_dlssnr.dll"
            || rel.StartsWith(@"OptiScaler\") || rel.StartsWith(@"Licenses\");
    }

    // moved sammelt jede Verschiebung für das Zurückrollen; der Eintrag (Dateiliste, null) steht für die neu entpackten Dateien.
    static void InstallZip(string dir, string zip, string api, string proxyName, string backup, List<KeyValuePair<string, string>> moved)
    {
        string oldApi, modelSha;
        string root = Path.GetFullPath(dir) + "\\";
        string manifest = Path.Combine(dir, Manifest);
        using (var z = ZipFile.OpenRead(zip))
        {
            var entries = z.Entries.Where(e => e.Name != "" && IsF5Payload(e.FullName.Replace('/', '\\'))).ToList();
            if (!entries.Any(e => e.FullName == "OptiScaler.dll")) throw new Exception(Lang.T("Das Paket enthält keine OptiScaler.dll.", "The package contains no OptiScaler.dll."));
            if (!entries.Any(e => e.FullName == "OptiScaler.ini")) throw new Exception(Lang.T("Das Paket enthält keine OptiScaler.ini.", "The package contains no OptiScaler.ini."));
            Func<ZipArchiveEntry, string> dest = e => e.FullName == "OptiScaler.dll" ? proxyName : e.FullName.Replace('/', '\\');
            foreach (var e in entries)
                if (!Path.GetFullPath(Path.Combine(dir, dest(e))).StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    throw new Exception(Lang.T("Das Paket enthält einen Pfad außerhalb des Spielordners: {0}", "The package contains a path outside the game folder: {0}", e.FullName));
                else if (ThroughLink(dir, Path.Combine(dir, dest(e)))) throw LinkError(Path.Combine(dir, dest(e)));
            // erst prüfen, dann alte Dateien samt Liste nach backup\alt: ein unbrauchbares Paket lässt die Installation unangetastet
            string alt = Path.Combine(backup, "alt");
            var old = ReadManifest(dir, out oldApi, out modelSha).Where(f => Path.GetFullPath(Path.Combine(dir, f)).StartsWith(root, StringComparison.OrdinalIgnoreCase)).ToList();
            // Die Modell-Datei bleibt liegen und in der Liste: das Paket bringt sie nicht mit, und backup\alt wird nach der Installation gelöscht.
            bool keepModel = old.RemoveAll(f => string.Equals(f, ModelName, StringComparison.OrdinalIgnoreCase)) > 0 && File.Exists(Path.Combine(dir, ModelName));
            foreach (string f in old.Concat(new[] { Manifest }))
                if (File.Exists(Path.Combine(dir, f))) Move(dir, Path.Combine(dir, f), Path.Combine(alt, f), moved);
            DeleteFiles(dir, old); // räumt nur noch leere Ordner weg
            // Liste zuerst schreiben: bricht das Entpacken ab, kann die Deinstallation trotzdem aufräumen
            moved.Add(new KeyValuePair<string, string>(manifest, null));
            var lines = new List<string> { "api=" + api };
            lines.AddRange(entries.Select(e => "file=" + dest(e)));
            if (keepModel && modelSha != null) lines.Add("modelSha=" + modelSha);
            if (keepModel) lines.Add("file=" + ModelName);
            File.WriteAllLines(manifest, lines);
            foreach (var e in entries)
            {
                string full = Path.Combine(dir, dest(e));
                // fremde Datei, etwa aus einer Handinstallation: sichern statt überschreiben
                if (File.Exists(full)) Move(dir, full, Path.Combine(backup, "ersetzt", dest(e)), moved);
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                // vor dem Entpacken vermerken: auch eine halb geschriebene Datei wird zurückgerollt
                moved.Add(new KeyValuePair<string, string>(full, null));
                e.ExtractToFile(full);
            }
        }
    }

    static void Move(string game, string file, string to, List<KeyValuePair<string, string>> moved)
    {
        if (ThroughLink(game, file)) throw LinkError(file);
        if (ThroughLink(game, to)) throw LinkError(to);
        Directory.CreateDirectory(Path.GetDirectoryName(to));
        if (Directory.Exists(file)) Directory.Move(file, to);
        else File.Move(file, to);
        moved.Add(new KeyValuePair<string, string>(file, to));
    }

    // Fehlgeschlagene Installation: neue Dateien weg, alles Verschobene in umgekehrter Reihenfolge zurück
    static bool RollBack(string dir, List<KeyValuePair<string, string>> moved)
    {
        // Ein Pfad kann mehrmals belegt sein, etwa beim Zurückgeben einer getauschten DLL.
        string root = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
        bool complete = true;
        foreach (var m in Enumerable.Reverse(moved))
        {
            try
            {
                if (m.Value == null)
                {
                    DeleteFiles(dir, new List<string> { Path.GetFullPath(m.Key).Substring(root.Length) });
                    continue;
                }
                if (ThroughLink(dir, m.Key)) throw LinkError(m.Key);
                if (ThroughLink(dir, m.Value)) throw LinkError(m.Value);
                Directory.CreateDirectory(Path.GetDirectoryName(m.Key));
                if (Directory.Exists(m.Value)) Directory.Move(m.Value, m.Key);
                else File.Move(m.Value, m.Key);
            }
            catch (Exception e)
            {
                complete = false;
                Log("Zurückrollen fehlgeschlagen: " + m.Key + " aus " + m.Value + ": " + e.Message);
            }
        }
        return complete;
    }

    static string NextBackup(string dir)
    {
        string stamp = Path.Combine(dir, BackupDir, DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        string backup = stamp;
        for (int i = 1; Directory.Exists(backup); i++) backup = stamp + "-" + i.ToString("D3");
        return backup;
    }

    static bool ValidDllName(string name)
    {
        return name != null && name.Length > 4 && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
            && name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
            && !name.Equals(ModelName, StringComparison.OrdinalIgnoreCase)
            && !name.Equals("nvngx.dll_dlssnr.dll", StringComparison.OrdinalIgnoreCase);
    }

    static IEnumerable<KeyValuePair<string, string>> ChangedEffects(string dir, string effects)
    {
        effects = Path.GetFullPath(effects).TrimEnd('\\');
        foreach (string file in Directory.EnumerateFiles(effects, "*", SearchOption.AllDirectories))
        {
            string rel = Path.Combine("reshade-shaders", file.Substring(effects.Length + 1));
            string target = Path.Combine(dir, rel);
            if (ThroughLink(dir, target)) throw LinkError(target);
            if (File.Exists(target) && new FileInfo(file).Length == new FileInfo(target).Length && Sha256Of(file) == Sha256Of(target)) continue;
            yield return new KeyValuePair<string, string>(file, rel);
        }
    }

    public static string ReShadeConflict(string dir, Plan plan, string effects)
    {
        string name = plan.ReShadeMode == "via" ? "ReShade64.dll" : plan.ReShadeName;
        if (ValidDllName(name) && !IsFree(dir, name, true)) return name;
        return ChangedEffects(dir, effects).Select(f => f.Value).FirstOrDefault(rel => File.Exists(Path.Combine(dir, rel)));
    }

    // Liefert eine Zusammenfassung für die Anzeige. reshadeDll und effects nur bei ReShade "via" oder "separate".
    // others: Ordner der übrigen Spiele, aus denen F5 die Modell-Datei holen kann.
    public static string Install(string dir, Release latest, string package, Plan plan, string reshadeDll = null, string effects = null,
        IEnumerable<string> others = null, bool removeReShade = false)
    {
        if (!ValidDllName(plan.Proxy))
            throw new Exception(Lang.T("Ungültiger DLL-Name für OptiScaler: {0}", "Invalid DLL name for OptiScaler: {0}", plan.Proxy));
        bool withReShade = plan.ReShadeMode == "via" || plan.ReShadeMode == "separate";
        string reshadeName = plan.ReShadeMode == "via" ? "ReShade64.dll" : plan.ReShadeName;
        if (withReShade && (!ValidDllName(reshadeName) || string.Equals(reshadeName, plan.Proxy, StringComparison.OrdinalIgnoreCase)))
            throw new Exception(Lang.T("Ungültiger DLL-Name für ReShade: {0}", "Invalid DLL name for ReShade: {0}", reshadeName));
        string running = RunningProcess(dir);
        if (running != null) throw new Exception(Lang.T("Spiel läuft noch ({0}). Bitte beenden.", "The game is still running ({0}). Please close it.", running));
        RefuseSetup(dir);
        MoveOldBackups(dir);
        Source before = InstalledSource(dir);

        Proxy proxy = GetProxy(dir);
        CheckNotLoaded(proxy.File);
        string ini = Path.Combine(dir, "OptiScaler.ini");
        string backup = NextBackup(dir);
        Directory.CreateDirectory(backup);

        string oldIni = null;
        string iniBackup = Path.Combine(backup, "OptiScaler.ini");
        if (File.Exists(ini))
        {
            File.Copy(ini, iniBackup);
            oldIni = Latin1.GetString(File.ReadAllBytes(ini));
        }

        // Vorlage der zuletzt installierten Paket-INI: zeigt, welche Werte man selbst geändert hat
        string template = Path.Combine(dir, BackupDir, "template.ini");
        string leftTemplate = Path.Combine(dir, Legacy.BackupDir, "template.ini"); // Umzug gescheitert: alte Vorlage gilt noch
        string oldTemplate = File.Exists(template) ? Latin1.GetString(File.ReadAllBytes(template))
            : File.Exists(leftTemplate) ? Latin1.GetString(File.ReadAllBytes(leftTemplate)) : null;

        var parked = new List<KeyValuePair<string, string>>();
        var moved = new List<KeyValuePair<string, string>>();
        string foreign = ForeignInstalled(dir);
        bool legacy = foreign != null;
        if (legacy) foreach (string f in ForeignDlls(dir)) CheckNotLoaded(f);
        // DLSS Unlocked kommt samt getauschter DLLs ganz in die Sicherung; bei anderen bleiben getauschte DLLs wie bisher
        var swaps = foreign == Legacy.Name ? new Dictionary<string, string>() : GetSwaps(dir, proxy);
        var model = PinnedModel();
        var summary = new List<string>();
        UpdateReport report;
        try
        {
            if (removeReShade) MoveReShade(dir, Path.Combine(backup, "ReShade"), moved);
            foreach (string dll in swaps.Keys)
            {
                string to = Path.Combine(backup, "swap-" + Path.GetRandomFileName());
                Move(dir, dll, to, moved);
                parked.Add(new KeyValuePair<string, string>(dll, to));
            }

            // Platz schaffen: altes ReShade weicht dem neuen, eine OptiScaler-DLL unter altem Namen und fremde Dateien am Zielnamen kommen in die Sicherung.
            if (legacy) MoveForeign(dir, proxy.File, backup, moved, model, true);
            if (withReShade)
                foreach (string f in Directory.GetFiles(dir).Where(f => ProductOf(f) == "ReShade")) Move(dir, f, Path.Combine(backup, "ReShade-alt", Path.GetFileName(f)), moved);
            if (proxy.File != null && File.Exists(proxy.File) && !string.Equals(Path.GetFileName(proxy.File), plan.Proxy, StringComparison.OrdinalIgnoreCase))
                Move(dir, proxy.File, Path.Combine(backup, "ersetzt", Path.GetFileName(proxy.File)), moved);
            string target = Path.Combine(dir, plan.Proxy);
            if (File.Exists(target) && ProductOf(target) != "OptiScaler") Move(dir, target, Path.Combine(backup, "ersetzt", plan.Proxy), moved);

            InstallZip(dir, package, plan.Api, plan.Proxy, backup, moved);
            Proxy after = GetProxy(dir);
            // "kleiner", nicht "ungleich": Release v0.1.38 liefert eine DLL mit Dateiversion 0.1.38.1
            if (after.File == null || after.Version < latest.Version || !string.Equals(Path.GetFileName(after.File), plan.Proxy, StringComparison.OrdinalIgnoreCase))
                throw new Exception(Lang.T("Nach der Installation falsche Version oder falscher Name. Sicherung: {0}", "Wrong version or wrong name after the installation. Backup: {0}", backup));

            string newIni = File.Exists(ini) ? Latin1.GetString(File.ReadAllBytes(ini)) : null;
            // Eine INI aus einem anderen Paket passt nicht zur neuen Vorlage: nur sichern, nicht übernehmen.
            report = new UpdateReport
            {
                Source = latest.Source.Name, From = proxy.Version == null || before == null ? null : Short(proxy.Version), To = latest.Tag,
                Date = DateTime.Now.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture), Notes = latest.Notes, Page = latest.Page,
                Template = oldTemplate != null
            };
            if (oldIni != null && newIni != null && before == latest.Source)
            {
                MergeResult m = MergeIni(oldIni, newIni, oldTemplate);
                File.WriteAllBytes(ini, Latin1.GetBytes(m.Text));
                report.Merged = true;
                // LoadReshade setzt die App gleich danach selbst passend zum ReShade-Modus: kein eigener Wert
                if (withReShade) m.Changes.RemoveAll(c => string.Equals(c.Section, "Plugins", StringComparison.OrdinalIgnoreCase) && string.Equals(c.Key, "LoadReshade", StringComparison.OrdinalIgnoreCase));
                report.Changes = m.Changes;
                int own = m.Changed + m.Kept;
                if (own > 0) summary.Add(own == 1 ? Lang.T("1 eigener INI-Wert übernommen", "1 of your INI values kept") : Lang.T("{0} eigene INI-Werte übernommen", "{0} of your INI values kept", own));
                int check = m.Changes.Count(c => c.Kind == "conflict" || c.Kind == "gone");
                if (check > 0) summary.Add((check == 1 ? Lang.T("1 INI-Wert", "1 INI value") : Lang.T("{0} INI-Werte", "{0} INI values", check)) + " " + IniCheck);
            }
            else if (oldIni != null) summary.Add(Lang.T("alte INI gesichert in {0}, nicht übernommen", "old INI backed up in {0}, not kept", backup));
            if (withReShade)
            {
                int replaced = 0;
                Action<string, string> copy = (from, rel) =>
                {
                    string to = Path.Combine(dir, rel);
                    if (ThroughLink(dir, to)) throw LinkError(to);
                    if (File.Exists(to))
                    {
                        Move(dir, to, Path.Combine(backup, "ersetzt", rel), moved);
                        replaced++;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    using (var input = File.OpenRead(from))
                    using (var output = new FileStream(to, FileMode.CreateNew, FileAccess.Write))
                    {
                        moved.Add(new KeyValuePair<string, string>(to, null));
                        input.CopyTo(output);
                    }
                };
                copy(reshadeDll, reshadeName);
                // Über OptiScaler geladen braucht ReShade LoadReshade=true; getrennt würde es sonst doppelt geladen.
                if (!SetLoadReshade(ini, plan.ReShadeMode == "via"))
                    summary.Add(Lang.T("LoadReshade fehlt in der OptiScaler.ini, bitte im OptiScaler-Overlay prüfen", "LoadReshade is missing in OptiScaler.ini, please check it in the OptiScaler overlay"));
                foreach (var f in ChangedEffects(dir, effects)) copy(f.Key, f.Value);
                if (replaced > 0) summary.Add(Lang.T("Ersetzte ReShade-Dateien gesichert in {0}", "Replaced ReShade files backed up in {0}", Path.Combine(backup, "ersetzt")));
                string reshadeIni = Path.Combine(dir, "ReShade.ini");
                if (!File.Exists(reshadeIni))
                {
                    moved.Add(new KeyValuePair<string, string>(reshadeIni, null));
                    // SkipLoadingDisabledEffects: ReShade kompiliert nur die Effekte des Presets, installiert bleiben alle
                    File.WriteAllText(reshadeIni, "[GENERAL]\r\nEffectSearchPaths=.\\reshade-shaders\\Shaders\\**\r\nTextureSearchPaths=.\\reshade-shaders\\Textures\\**\r\nSkipLoadingDisabledEffects=1\r\n");
                }
                summary.Add(Lang.T("ReShade als {0} installiert", "ReShade installed as {0}", reshadeName));
            }

            foreach (var s in parked)
            {
                if (File.Exists(s.Key))
                {
                    // Bei einem späteren Fehler muss auch das bisherige Original zurück.
                    string original = swaps[s.Key];
                    if (File.Exists(original)) Move(dir, original, Path.Combine(backup, "alt", Path.GetRandomFileName()), moved);
                    Move(dir, s.Key, original, moved);
                }
                Move(dir, s.Value, s.Key, moved);
                File.SetLastWriteTime(s.Key, DateTime.Now);
            }
            if (newIni != null)
            {
                if (File.Exists(template)) Move(dir, template, Path.Combine(backup, "alt", "template.ini"), moved);
                moved.Add(new KeyValuePair<string, string>(template, null));
                File.WriteAllBytes(template, Latin1.GetBytes(newIni));
            }
        }
        catch (Exception e)
        {
            if (!RollBack(dir, moved))
                throw new IOException(e.Message + Lang.T(" Wiederherstellung unvollständig. Sicherung: {0}", " Restore incomplete. Backup: {0}", backup), e);
            throw;
        }
        // Alte Paketdateien werden nur für das Zurückrollen gebraucht
        try { if (Directory.Exists(Path.Combine(backup, "alt"))) Directory.Delete(Path.Combine(backup, "alt"), true); }
        catch (Exception) { } // etwa schreibgeschützte Datei: bleibt liegen, die Installation ist fertig
        // Nichts gesichert (Erstinstallation ohne INI): kein leerer Zeitstempel-Ordner
        try { if (!Directory.EnumerateFileSystemEntries(backup).Any()) Directory.Delete(backup); }
        catch (Exception) { } // bleibt leer liegen, die Installation ist fertig

        report.Backup = Directory.Exists(backup) ? backup : null;
        // Bericht für „Änderungen anzeigen“; scheitert das Schreiben, ist die Installation trotzdem fertig
        try { SaveReport(dir, report); } catch (Exception e) { Log("Bericht nicht gespeichert: " + e.Message); }
        if (parked.Count > 0) summary.Add(parked.Count == 1 ? Lang.T("1 getauschte DLL behalten", "1 swapped DLL kept") : Lang.T("{0} getauschte DLLs behalten", "{0} swapped DLLs kept", parked.Count));
        string modelNote = ModelStep(model, dir, others ?? new string[0]);
        if (modelNote != null) summary.Add(modelNote);
        return string.Join(", ", summary);
    }

    // false, wenn der Schlüssel fehlt
    static bool SetLoadReshade(string ini, bool on)
    {
        if (!FgRead(ini).ContainsKey("Plugins.LoadReshade")) return false;
        FgWrite(ini, new Dictionary<string, string> { { "Plugins.LoadReshade", on ? "true" : "false" } });
        return true;
    }

    // Was ein Effektpaket in die Spiele bringen darf: Shader, Texturen, LUTs und Lizenztexte (Stand der offiziellen Liste 2026-11)
    static readonly string[] EffectFileTypes = { ".fx", ".fxh", ".png", ".jpg", ".jpeg", ".dds", ".bmp", ".tga", ".cube", ".txt" };

    static bool IsEffectFile(string file)
    {
        return EffectFileTypes.Contains(Path.GetExtension(file).ToLowerInvariant());
    }

    // keep: nur diese Dateien kopieren (null = alle)
    static void CopyTree(string from, string to, Func<string, bool> keep = null)
    {
        foreach (string d in Directory.GetDirectories(from, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(to, d.Substring(from.Length + 1)));
        Directory.CreateDirectory(to);
        foreach (string f in Directory.GetFiles(from, "*", SearchOption.AllDirectories).Where(f => keep == null || keep(f)))
        {
            string target = Path.Combine(to, f.Substring(from.Length + 1));
            if (ThroughLink(Path.GetDirectoryName(to), target)) throw LinkError(target); // auch to selbst: es liegt im Spielordner
            File.Copy(f, target, true);
        }
    }

    static string Fetch(string url)
    {
        using (var web = new WebClient { Encoding = Encoding.UTF8 })
        {
            web.Headers[HttpRequestHeader.UserAgent] = "optiscaler-hub";
            return web.DownloadString(url);
        }
    }

    const long MaxDownload = 200L << 20; // 200 MB: weit über ReShade-Setup und Effektpaketen

    // Nur https, höchstens MaxDownload Bytes: eine fremde Liste soll weder file:// (Windows-Anmeldung an fremde Server)
    // noch die Platte volllaufen lassen können.
    static void Fetch(string url, string file)
    {
        Uri uri;
        if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new Exception(Lang.T("Nur https-Downloads erlaubt: {0}", "Only https downloads are allowed: {0}", url));
        var req = (HttpWebRequest)WebRequest.Create(uri);
        req.UserAgent = "optiscaler-hub";
        req.Timeout = 60000;
        using (var res = req.GetResponse())
        {
            // Umleitungen dürfen ebenfalls nur auf https führen
            if (res.ResponseUri.Scheme != Uri.UriSchemeHttps) throw new Exception(Lang.T("Download wurde auf http umgeleitet: {0}", "Download was redirected to http: {0}", url));
            if (res.ContentLength > MaxDownload) throw new Exception(Lang.T("Download zu groß: {0}", "Download too large: {0}", url));
            using (var input = res.GetResponseStream())
            using (var output = File.Create(file))
            {
                var buf = new byte[1 << 16];
                long done = 0;
                int n;
                while ((n = input.Read(buf, 0, buf.Length)) > 0)
                {
                    if ((done += n) > MaxDownload) throw new Exception(Lang.T("Download zu groß: {0}", "Download too large: {0}", url));
                    output.Write(buf, 0, n);
                }
            }
        }
    }

    // Gruppe 1: Dateiname des Add-on-Setups, Gruppe 2: Version
    static Match ReShadeSetup()
    {
        var m = Regex.Match(Fetch("https://reshade.me"), @"/downloads/(ReShade_Setup_(\d+(?:\.\d+)+)_Addon\.exe)");
        if (!m.Success) throw new Exception(Lang.T("Download-Link auf reshade.me nicht gefunden.", "Download link on reshade.me not found."));
        return m;
    }

    public static Version LatestReShade() { return ToVersion(ReShadeSetup().Groups[2].Value); }

    // Produktversion wie auf reshade.me (6.8.0); die Dateiversion hängt die Build-Nummer an (6.8.0.2155)
    public static Version ReShadeVersion(string dll) { return ToVersion(FileVersionInfo.GetVersionInfo(dll).ProductVersion); }

    // Neuestes ReShade mit Add-on-Unterstützung (für Add-ons wie RenoDX) und alle Effektpakete der offiziellen Liste.
    // Liefert { ReShade64.dll, Effekt-Ordner }.
    public static string[] GetReShade(Action<string> status)
    {
        status(Lang.T("Suche neueste ReShade-Version", "Looking for the latest ReShade version"));
        Match m = ReShadeSetup();
        string root = Path.Combine(Home, "reshade");
        string dll = Path.Combine(root, m.Groups[2].Value, "ReShade64.dll");
        if (!File.Exists(dll))
        {
            status(Lang.T("Lade ReShade {0}", "Downloading ReShade {0}", m.Groups[2].Value));
            Directory.CreateDirectory(Path.GetDirectoryName(dll));
            string setup = Path.Combine(root, m.Groups[1].Value);
            Fetch("https://reshade.me/downloads/" + m.Groups[1].Value, setup);
            string why = CheckReShadeSetup(setup);
            if (why != null) { File.Delete(setup); throw new Exception(Lang.T("ReShade-Setup abgelehnt: {0}. Nichts installiert.", "ReShade setup rejected: {0}. Nothing installed.", why)); }
            // erst unter .tmp entpacken und prüfen: ein Abbruch hinterlässt sonst eine halbe DLL, die als fertig gilt
            string tmp = dll + ".tmp";
            if (File.Exists(tmp)) File.Delete(tmp);
            byte[] data = File.ReadAllBytes(setup);
            using (var z = OpenAppendedZip(data, SignedLength(data))) z.GetEntry("ReShade64.dll").ExtractToFile(tmp);
            File.Delete(setup);
            if (FileVersionInfo.GetVersionInfo(tmp).ProductName != "ReShade") { File.Delete(tmp); throw new Exception(Lang.T("Die geladene Datei ist kein ReShade.", "The downloaded file is not ReShade.")); }
            File.Move(tmp, dll);
            foreach (string old in Directory.GetDirectories(root).Where(d => Regex.IsMatch(Path.GetFileName(d), @"^\d") && d != Path.GetDirectoryName(dll)))
                Directory.Delete(old, true);
        }
        string effects = Path.Combine(root, "effects");
        string stamp = Path.Combine(root, "effects.stand");
        // shortcut: Effekte höchstens alle 7 Tage neu laden statt bei jeder Installation; Ordner löschen erzwingt es.
        // "v2": Stand mit Dateityp-Filter (IsEffectFile); ältere Stände ohne Filter werden einmal neu gebaut
        if (!Directory.Exists(effects) || !File.Exists(stamp) || !File.ReadAllText(stamp).StartsWith("v2 ") || File.GetLastWriteTime(stamp) < DateTime.Now.AddDays(-7))
        {
            BuildEffects(effects, status);
            File.WriteAllText(stamp, "v2 " + DateTime.Now.ToString("s"));
        }
        return new[] { dll, effects };
    }

    // Fingerabdruck (SHA-1) des Zertifikats, mit dem ReShade sein Setup signiert, wie auf reshade.me veröffentlicht.
    // shortcut: fest eingetragen, wechselt ReShade das Zertifikat, braucht es ein App-Update.
    const string ReShadeThumbprint = "589690208A5E52FB96980C4A6698F50ACD47C49F";

    // null = Setup ist unverändert und mit dem ReShade-Zertifikat signiert, sonst der Grund.
    // Das Zertifikat ist selbst ausgestellt: Windows prüft den Inhalt gegen die Signatur und meldet dann
    // eine unbekannte Wurzel (0x800B0109). Das Vertrauen kommt hier aus dem Fingerabdruck.
    static string CheckReShadeSetup(string setup)
    {
        int result = VerifyTrust(setup, false);
        if (result == unchecked((int)0x800B0100)) return Lang.T("nicht signiert", "not signed");
        if (result == unchecked((int)0x80096010)) return Lang.T("Signatur passt nicht zum Inhalt (Datei verändert)", "Signature does not match the content (file modified)");
        if (result != 0 && result != unchecked((int)0x800B0109)) return Lang.T("Signatur ungültig (Code 0x{0})", "Signature invalid (code 0x{0})", result.ToString("X8"));
        string thumb;
        try { thumb = new System.Security.Cryptography.X509Certificates.X509Certificate2(System.Security.Cryptography.X509Certificates.X509Certificate.CreateFromSignedFile(setup)).Thumbprint; }
        catch (CryptographicException) { return Lang.T("Unterzeichner nicht lesbar", "Signer not readable"); }
        return string.Equals(thumb, ReShadeThumbprint, StringComparison.OrdinalIgnoreCase) ? null : Lang.T("fremdes Zertifikat ({0})", "unexpected certificate ({0})", thumb);
    }

    // Beginn der Zertifikatstabelle einer signierten exe. Was dahinter liegt, deckt die Signatur nicht ab.
    static int SignedLength(byte[] pe)
    {
        int header = BitConverter.ToInt32(pe, 0x3C);
        int securityDir = header + 24 + (BitConverter.ToUInt16(pe, header + 24) == 0x20B ? 144 : 128); // PE32+ oder PE32
        int table = BitConverter.ToInt32(pe, securityDir);
        if (table <= 0 || table > pe.Length) throw new Exception(Lang.T("Das ReShade-Setup hat keine Zertifikatstabelle.", "The ReShade setup has no certificate table."));
        return table;
    }

    // Das ReShade-Setup ist ein Programm mit angehängtem ZIP; .NET liest es nur ab dem Anfang des Archivs.
    // end: nur bis hierher suchen, damit ein hinter der Signatur angehängtes zweites Archiv nicht zählt.
    static ZipArchive OpenAppendedZip(byte[] data, int end)
    {
        int eocd = -1;
        for (int i = end - 22; i >= Math.Max(0, end - 65557) && eocd < 0; i--)
            if (data[i] == 0x50 && data[i + 1] == 0x4B && data[i + 2] == 5 && data[i + 3] == 6) eocd = i;
        if (eocd < 0) throw new Exception(Lang.T("Im ReShade-Setup wurde kein Archiv gefunden.", "No archive found in the ReShade setup."));
        int start = eocd - BitConverter.ToInt32(data, eocd + 12) - BitConverter.ToInt32(data, eocd + 16);
        if (start < 0) throw new Exception(Lang.T("Das Archiv im ReShade-Setup ist beschädigt.", "The archive in the ReShade setup is damaged."));
        return new ZipArchive(new MemoryStream(data, start, end - start), ZipArchiveMode.Read);
    }

    // Wie das ReShade-Setup: je Paket den Shaders- und Textures-Ordner aus dem ZIP an den Zielpfad der Liste kopieren.
    static void BuildEffects(string target, Action<string> status)
    {
        string list = Fetch("https://raw.githubusercontent.com/crosire/reshade-shaders/list/EffectPackages.ini");
        var packages = new List<Dictionary<string, string>>();
        foreach (string line in list.Split('\n').Select(l => l.Trim()))
        {
            if (line.StartsWith("[")) packages.Add(new Dictionary<string, string>());
            else if (packages.Count > 0 && line.Contains("=")) packages[packages.Count - 1][line.Substring(0, line.IndexOf('='))] = line.Substring(line.IndexOf('=') + 1);
        }
        string fresh = target + ".neu";
        if (Directory.Exists(fresh)) Directory.Delete(fresh, true);
        Directory.CreateDirectory(fresh);
        string root = Path.GetFullPath(fresh) + "\\";
        int done = 0, failed = 0;
        foreach (var pk in packages.Where(x => x.ContainsKey("DownloadUrl")))
        {
            string name = pk.ContainsKey("PackageName") ? pk["PackageName"] : pk["DownloadUrl"];
            status(Lang.T("Lade ReShade-Effekte ({0} von {1}): {2}", "Downloading ReShade effects ({0} of {1}): {2}", done + failed + 1, packages.Count, name));
            string zip = Path.Combine(Path.GetTempPath(), "oshub-" + Guid.NewGuid().ToString("N") + ".zip");
            string tmp = zip + ".d";
            try
            {
                // die offizielle Liste nennt nur github.com; ein anderer Host hieße, die Liste wurde verändert
                if (!pk["DownloadUrl"].StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase)) throw new Exception(Lang.T("Quelle liegt nicht auf github.com: {0}", "Source is not on github.com: {0}", pk["DownloadUrl"]));
                Fetch(pk["DownloadUrl"], zip);
                // shortcut: prüft die im ZIP angegebenen Größen, nicht die tatsächlich entpackten Bytes
                using (var z = ZipFile.OpenRead(zip))
                    if (z.Entries.Sum(e => e.Length) > 4 * MaxDownload) throw new Exception(Lang.T("Effektpaket entpackt zu groß: {0}", "Effect pack too large when unpacked: {0}", name));
                ZipFile.ExtractToDirectory(zip, tmp); // .NET weist Pfade außerhalb des Ziels ab
                string[] fx = Directory.GetFiles(tmp, "*.fx", SearchOption.AllDirectories);
                string shaders = Directory.EnumerateDirectories(tmp, "Shaders", SearchOption.AllDirectories).FirstOrDefault()
                    ?? fx.Select(Path.GetDirectoryName).OrderBy(x => x.Length).FirstOrDefault();
                string textures = Directory.EnumerateDirectories(tmp, "Textures", SearchOption.AllDirectories).FirstOrDefault()
                    ?? new[] { "*.png", "*.jpg", "*.jpeg" }.SelectMany(e => Directory.EnumerateFiles(tmp, e, SearchOption.AllDirectories))
                        .Select(Path.GetDirectoryName).OrderBy(x => x.Length).FirstOrDefault();
                if (shaders != null && pk.ContainsKey("DenyEffectFiles"))
                    foreach (string deny in pk["DenyEffectFiles"].Split(','))
                        foreach (string f in Directory.GetFiles(shaders, deny.Trim(), SearchOption.AllDirectories)) File.Delete(f);
                Func<string, string, string> dest = (key, fallback) =>
                {
                    string rel = (pk.ContainsKey(key) ? pk[key] : fallback).Replace(@".\reshade-shaders\", "").TrimStart('.', '\\');
                    string full = Path.GetFullPath(Path.Combine(fresh, rel));
                    if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new Exception(Lang.T("Zielpfad außerhalb: {0}", "Target path outside the folder: {0}", rel));
                    return full;
                };
                if (shaders != null) CopyTree(shaders, dest("InstallPath", "Shaders"), IsEffectFile);
                if (textures != null) CopyTree(textures, dest("TextureInstallPath", "Textures"), IsEffectFile);
                done++;
            }
            catch (Exception e) { failed++; Log("Effektpaket " + name + ": " + e.Message); } // ein fehlendes Paket soll die übrigen nicht verhindern
            finally
            {
                if (File.Exists(zip)) File.Delete(zip);
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            }
        }
        if (done == 0) throw new Exception(Lang.T("Keines der ReShade-Effektpakete ließ sich laden.", "None of the ReShade effect packs could be downloaded."));
        if (Directory.Exists(target)) Directory.Delete(target, true);
        Directory.Move(fresh, target);
        status(Lang.T("{0} Effektpakete geladen", "{0} effect packs downloaded", done) + (failed > 0 ? Lang.T(", {0} nicht erreichbar", ", {0} unreachable", failed) : ""));
    }

    // Groß-/Kleinschreibung egal; needle muss klein geschrieben sein.
    static bool ContainsAscii(byte[] data, byte[] needle)
    {
        for (int i = 0; i + needle.Length <= data.Length; i++)
        {
            int j = 0;
            while (j < needle.Length && (data[i + j] | 0x20) == needle[j]) j++;
            if (j == needle.Length) return true;
        }
        return false;
    }

    // Erkennt die Grafik-APIs; DX12-Spiele bringen oft das Agility SDK mit.
    // Zuerst die Import-Tabellen der Spiel-exe (auch verzögert geladene DLLs): ein Eintrag dort heißt, das Spiel lädt die API.
    // Importiert keine exe eine Grafik-API (Stub-exe, Renderer per LoadLibrary, verschlüsselte exe), sucht die App
    // den DLL-Namen als Text in allen exe- und dll-Dateien; ein Spiel, das eine API dort nur erwähnt, gilt dann als fähig.
    public static List<string> DetectApis(string dir)
    {
        string[] needles = { "d3d12.dll", "d3d11.dll", "vulkan-1.dll" }; // gleiche Reihenfolge wie Apis
        var found = new bool[3];
        bool imported = false;
        foreach (string f in ApiFiles(dir).Where(f => f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)))
            foreach (string dll in PeImports(f, false).Concat(PeImports(f, true)))
            {
                int i = Array.IndexOf(needles, dll.ToLowerInvariant());
                if (i >= 0) found[i] = imported = true;
            }
        found[0] |= File.Exists(Path.Combine(dir, @"D3D12\D3D12Core.dll"));
        if (imported) return Apis.Where((a, i) => found[i]).ToList();
        foreach (string f in ApiFiles(dir))
        {
            if (found.All(x => x)) break;
            if (new FileInfo(f).Length == 0) continue;
            byte[] data = File.ReadAllBytes(f);
            for (int i = 0; i < 3; i++)
                if (!found[i] && ContainsAscii(data, Encoding.ASCII.GetBytes(needles[i]))) found[i] = true;
        }
        return Apis.Where((a, i) => found[i]).ToList();
    }

    // Namen der DLLs aus der Import-Tabelle (delay: aus der Tabelle der verzögert geladenen DLLs) einer PE-Datei.
    // Liest nur Kopf, Abschnittstabelle und Namen; eine kaputte oder fremde Datei liefert eine leere Liste.
    public static List<string> PeImports(string file, bool delay)
    {
        var names = new List<string>();
        try
        {
            using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = new BinaryReader(fs))
            {
                if (fs.Length < 0x40 || r.ReadUInt16() != 0x5A4D) return names;
                fs.Position = 0x3C;
                long pe = r.ReadUInt32();
                if (pe + 24 > fs.Length) return names;
                fs.Position = pe;
                if (r.ReadUInt32() != 0x4550) return names;
                fs.Position = pe + 6;
                int sections = r.ReadUInt16();
                fs.Position = pe + 20;
                int optSize = r.ReadUInt16();
                long opt = pe + 24;
                fs.Position = opt;
                ushort magic = r.ReadUInt16();
                if (magic != 0x10B && magic != 0x20B) return names;
                bool pe64 = magic == 0x20B;
                fs.Position = opt + (pe64 ? 24 : 28);
                ulong imageBase = pe64 ? r.ReadUInt64() : r.ReadUInt32();
                fs.Position = opt + (pe64 ? 108 : 92);
                uint dirs = r.ReadUInt32();
                int index = delay ? 13 : 1;
                if (dirs <= index) return names;
                fs.Position = opt + (pe64 ? 112 : 96) + index * 8;
                uint tableRva = r.ReadUInt32();
                if (tableRva == 0) return names;
                var secs = new List<uint[]>(); // VirtualAddress, Größe, PointerToRawData
                for (int s = 0; s < sections && s < 96; s++)
                {
                    fs.Position = opt + optSize + s * 40 + 8;
                    uint vsize = r.ReadUInt32(), va = r.ReadUInt32(), raw = r.ReadUInt32(), ptr = r.ReadUInt32();
                    secs.Add(new[] { va, Math.Max(vsize, raw), ptr });
                }
                Func<ulong, long> off = rva =>
                {
                    foreach (var s in secs)
                        if (rva >= s[0] && rva < (ulong)s[0] + s[1]) return (long)(rva - s[0] + s[2]);
                    return -1;
                };
                long desc = off(tableRva);
                int step = delay ? 32 : 20;
                for (int n = 0; desc >= 0 && n < 4096; n++, desc += step)
                {
                    if (desc + step > fs.Length) break;
                    fs.Position = desc;
                    uint attributes = delay ? r.ReadUInt32() : 0;
                    fs.Position = desc + (delay ? 4 : 12);
                    ulong nameRva = r.ReadUInt32();
                    if (nameRva == 0) break;
                    if (delay && (attributes & 1) == 0) nameRva -= imageBase; // alte Form: Adresse statt RVA
                    long at = off(nameRva);
                    if (at < 0 || at >= fs.Length) continue;
                    fs.Position = at;
                    var sb = new StringBuilder();
                    for (int c = fs.ReadByte(); c > 0 && sb.Length < 256; c = fs.ReadByte()) sb.Append((char)c);
                    names.Add(sb.ToString());
                }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return names;
    }

    // Mitgelieferte Fremd-Bibliotheken: Streamline, XeSS, FSR, AGS und der eingebaute Chromium-Browser nennen
    // d3d12.dll oder vulkan-1.dll, ohne dass das Spiel diese API benutzt (War Thunder galt so als Vulkan-Spiel).
    static readonly string[] ApiForeign = { "nvngx", "unins", "sl.", "libxess", "amd_fidelityfx", "amd_ags", "libcef", "chrome_elf", "libglesv2", "libegl", "vk_swiftshader", "vulkan-1" };

    // Die exe- und dll-Dateien, die DetectApis durchsucht
    static IEnumerable<string> ApiFiles(string dir)
    {
        foreach (string f in Directory.GetFiles(dir))
        {
            string name = Path.GetFileName(f).ToLowerInvariant();
            if (!(name.EndsWith(".exe") || name.EndsWith(".dll")) || ApiForeign.Any(name.StartsWith)) continue;
            if (name.EndsWith(".exe") && NotGameExe(dir, f)) continue;
            if (FileVersionInfo.GetVersionInfo(f).ProductName == "OptiScaler") continue; // unsere eigene DLL zählt nicht
            yield return f;
        }
    }

    // Liefert "Fingerabdruck|DX12,DX11". Der Fingerabdruck aus Name, Größe und Änderungszeit der Dateien ändert sich
    // nach einem Spiel-Patch; bis dahin gilt der gemerkte Eintrag und die Gigabytes werden nicht erneut gelesen.
    public static string DetectApisCached(string dir, string cached)
    {
        string files = string.Join(";", ApiFiles(dir).Select(f => { var i = new FileInfo(f); return i.Name + ":" + i.Length + ":" + i.LastWriteTimeUtc.Ticks; }))
            + ";" + File.Exists(Path.Combine(dir, @"D3D12\D3D12Core.dll")) + ";imp"; // imp: Erkennung über die Import-Tabelle, ältere Einträge gelten nicht
        string print;
        using (var sha = SHA256.Create())
            print = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(files))).Replace("-", "").Substring(0, 16);
        if (cached != null && cached.StartsWith(print + "|")) return cached;
        return print + "|" + string.Join(",", DetectApis(dir));
    }

    static void ApiSelfTest(Action<bool, string> check)
    {
        string tmp = Path.Combine(Path.GetTempPath(), "oshub-selftest-api-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            File.WriteAllText(Path.Combine(tmp, "spiel.exe"), "xx D3D12.dll xx d3d11.dll xx");
            foreach (string f in new[] { "sl.common.dll", "libxess.dll", "libcef.dll", "libGLESv2.dll" })
                File.WriteAllText(Path.Combine(tmp, f), "xx vulkan-1.dll xx");
            check(string.Join(",", DetectApis(tmp)) == "DX12,DX11", "Fremd-Bibliothek zählt als Vulkan: " + string.Join(",", DetectApis(tmp)));
            File.WriteAllText(Path.Combine(tmp, "engine.dll"), "xx vulkan-1.dll xx");
            check(string.Join(",", DetectApis(tmp)) == "DX12,DX11,Vulkan", "eigene DLL mit Vulkan nicht erkannt: " + string.Join(",", DetectApis(tmp)));
            // Importiert die exe eine Grafik-API, zählt nur die Import-Tabelle, nicht der Text in exe und DLLs
            File.WriteAllBytes(Path.Combine(tmp, "spiel.exe"), FakePe("d3d11.dll", false));
            check(string.Join(",", DetectApis(tmp)) == "DX11", "Import-Tabelle nicht genutzt: " + string.Join(",", DetectApis(tmp)));
            File.WriteAllBytes(Path.Combine(tmp, "spiel.exe"), FakePe("d3d12.dll", true));
            check(string.Join(",", DetectApis(tmp)) == "DX12", "verzögerter Import nicht erkannt: " + string.Join(",", DetectApis(tmp)));
            File.WriteAllBytes(Path.Combine(tmp, "CrashReporter.exe"), FakePe("vulkan-1.dll", false));
            check(string.Join(",", DetectApis(tmp)) == "DX12", "Crash-Reporter zählt: " + string.Join(",", DetectApis(tmp)));
            File.WriteAllBytes(Path.Combine(tmp, "spiel.exe"), FakePe("kernel32.dll", false));
            check(string.Join(",", DetectApis(tmp)) == "Vulkan", "Textsuche als Rückfall fehlt: " + string.Join(",", DetectApis(tmp)));
            File.WriteAllBytes(Path.Combine(tmp, "CrashReporter.exe"), FakePe("d3d12.dll", false));
            check(string.Join(",", DetectApis(tmp)) == "Vulkan", "Crash-Reporter zählt bei der Textsuche");
            Directory.CreateDirectory(Path.Combine(tmp, "D3D12"));
            File.WriteAllText(Path.Combine(tmp, @"D3D12\D3D12Core.dll"), "x");
            File.WriteAllBytes(Path.Combine(tmp, "spiel.exe"), FakePe("d3d11.dll", false));
            check(string.Join(",", DetectApis(tmp)) == "DX12,DX11", "Agility SDK bei Import-Tabelle vergessen: " + string.Join(",", DetectApis(tmp)));
            check(PeImports(Path.Combine(tmp, "engine.dll"), false).Count == 0, "Textdatei als PE gelesen");
            string notepad = Path.Combine(Environment.SystemDirectory, "notepad.exe"); // echte exe mit beiden Tabellen
            check(PeImports(notepad, false).Contains("USER32.dll", StringComparer.OrdinalIgnoreCase) && PeImports(notepad, true).Contains("ADVAPI32.dll", StringComparer.OrdinalIgnoreCase),
                "Import-Tabelle von notepad.exe nicht gelesen");
        }
        finally { DeleteTestDir(tmp); }
    }

    // Kleinste 64-Bit-PE-Datei mit einer importierten DLL im ersten Abschnitt (RVA 0x1000, Dateiposition 0x200)
    static byte[] FakePe(string dll, bool delay)
    {
        var b = new byte[0x400];
        Action<int, int> u16 = (o, v) => BitConverter.GetBytes((ushort)v).CopyTo(b, o);
        Action<int, int> u32 = (o, v) => BitConverter.GetBytes(v).CopyTo(b, o);
        u16(0, 0x5A4D); u32(0x3C, 0x40); u32(0x40, 0x4550);
        u16(0x44, 0x8664); u16(0x46, 1); u16(0x54, 0xF0);
        int opt = 0x58;
        u16(opt, 0x20B); u32(opt + 24, 0x40000000); u32(opt + 108, 16);
        u32(opt + 112 + (delay ? 13 : 1) * 8, 0x1000);
        int sec = opt + 0xF0;
        u32(sec + 8, 0x200); u32(sec + 12, 0x1000); u32(sec + 16, 0x200); u32(sec + 20, 0x200);
        if (delay) u32(0x200, 1);
        u32(0x200 + (delay ? 4 : 12), 0x1080);
        Encoding.ASCII.GetBytes(dll).CopyTo(b, 0x280);
        return b;
    }

    // Altbestand DLSS Unlocked: alte Setups im Cache weg, Installation gilt als fremd, ihr Uninstaller läuft nie, alte Werte lesbar
    static void LegacySelfTest(Action<bool, string> check)
    {
        string tmp = Path.Combine(Path.GetTempPath(), "oshub-selftest-alt-" + Guid.NewGuid().ToString("N"));
        string home = Path.Combine(tmp, "home"), game = Path.Combine(tmp, "spiel");
        Directory.CreateDirectory(home);
        Directory.CreateDirectory(game);
        try
        {
            foreach (string f in new[] { "dlss-unlocked-setup-NR-v0.9.86.exe", "dlss-unlocked-setup-NR-v0.9.86.exe.part", "dlss-unlocked-setup-gesperrt.exe", "v0.1.38-Optiscaler-F5.zip" })
                File.WriteAllText(Path.Combine(home, f), "x");
            using (new FileStream(Path.Combine(home, "dlss-unlocked-setup-gesperrt.exe"), FileMode.Open, FileAccess.Read, FileShare.None))
                RemoveOldSetups(home);
            check(Directory.GetFiles(home).Select(Path.GetFileName).OrderBy(n => n).SequenceEqual(new[] { "dlss-unlocked-setup-gesperrt.exe", "v0.1.38-Optiscaler-F5.zip" }),
                "alte Setups falsch aufgeräumt: " + string.Join(",", Directory.GetFiles(home).Select(Path.GetFileName)));
            RemoveOldSetups(Path.Combine(tmp, "fehlt"));
            string fa = Path.Combine(tmp, "a.bin"), fb = Path.Combine(tmp, "b.bin");
            File.WriteAllText(fa, "Fassung A");
            File.WriteAllText(fb, "Fassung B");
            var m = new Model
            {
                Dir = Path.Combine(home, "modell"), Gpu = "Test", Gen = "",
                Versions = new[] { new ModelVersion { Id = "310.8-nvidia", Label = "A", Cards = "RTX 50", Sha = Sha256Of(fa) }, new ModelVersion { Id = "310.8-mod", Label = "B", Cards = "RTX 40", Sha = Sha256Of(fb) } }
            };
            File.WriteAllText(Path.Combine(game, "unins000.dat"), "Inno Setup DLSS Unlocked");
            File.WriteAllText(Path.Combine(game, "unins000.exe"), "x");
            check(InstalledSource(game) == null, "DLSS Unlocked gilt als eigene Installation");
            check(ForeignInstalled(game) == Legacy.Name && ForeignInstalled(home) == null, "Altbestand falsch erkannt");
            // Entfernen: Uninstaller unverändert in der Sicherung, nicht gestartet, Spielordner frei
            string note = Uninstall(game, m);
            string gone = Directory.GetDirectories(Path.Combine(game, BackupDir)).Single();
            check(note.StartsWith("Fremde Installation entfernt") && File.ReadAllText(Path.Combine(gone, @"altbestand\unins000.exe")) == "x"
                && !File.Exists(Path.Combine(game, "unins000.exe")) && !File.Exists(Path.Combine(game, "unins000.dat")) && ForeignInstalled(game) == null, "DLSS Unlocked nicht sauber entfernt: " + note);
            DeleteTestDir(Path.Combine(game, BackupDir));
            bool refused = false;
            try { Uninstall(game, m); } catch (Exception) { refused = true; }
            check(refused && !Directory.Exists(Path.Combine(game, BackupDir)), "Entfernen ohne Installation nicht abgelehnt");
            // Verschiebeschritt vor der F5-Installation: ein Fehler mittendrin rollt zurück, sonst liegt alles unter altbestand\ (die Modell-Datei "x" ist unbekannt)
            File.WriteAllText(Path.Combine(game, "unins000.dat"), "Inno Setup DLSS Unlocked");
            File.WriteAllText(Path.Combine(game, "unins000.exe"), "x");
            Directory.CreateDirectory(Path.Combine(game, "OptiScaler"));
            foreach (string f in new[] { @"OptiScaler\x.dll", "dxgi.dll", ModelName, "unins001.exe" }) File.WriteAllText(Path.Combine(game, f), "x");
            File.WriteAllText(Path.Combine(game, "unins001.dat"), "Inno Setup Spiel"); // eigener Uninstaller des Spiels bleibt
            string[] legacyFiles = { "unins000.dat", "unins000.exe", @"OptiScaler\x.dll", "dxgi.dll", ModelName };
            string bk = Path.Combine(tmp, "sicherung");
            var moved = new List<KeyValuePair<string, string>>();
            bool failed = false;
            using (new FileStream(Path.Combine(game, ModelName), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                try { MoveForeign(game, Path.Combine(game, "dxgi.dll"), bk, moved, m, true); } catch (IOException) { failed = true; }
            }
            RollBack(game, moved);
            // nur die eigenen Dateien zählen: ein Virenscanner legt in der Sicherung kurz eigene <NAME>.tmp-Kopien an
            check(failed && moved.Count > 0 && legacyFiles.All(f => File.Exists(Path.Combine(game, f)) && !File.Exists(Path.Combine(bk, "altbestand", f))),
                "Verschieben des Altbestands nicht zurückgerollt: im Spiel fehlt " + string.Join(",", legacyFiles.Where(f => !File.Exists(Path.Combine(game, f))))
                + "; in der Sicherung " + string.Join(",", Directory.Exists(bk) ? Directory.GetFiles(bk, "*", SearchOption.AllDirectories) : new string[0]));
            moved.Clear();
            MoveForeign(game, Path.Combine(game, "dxgi.dll"), bk, moved, m, true);
            check(legacyFiles.All(f => File.Exists(Path.Combine(bk, "altbestand", f)) && !File.Exists(Path.Combine(game, f))) && !Directory.Exists(Path.Combine(game, "OptiScaler"))
                && File.Exists(Path.Combine(game, "unins001.exe")) && ForeignInstalled(game) == null, "Altbestand nicht vollständig in der Sicherung");
            // bekannte Modell-Dateien: vorher in den Vorrat; die im Hauptordner bleibt im Spiel, die unter streamline geht mit in die Sicherung
            File.WriteAllText(Path.Combine(game, "unins000.dat"), "Inno Setup DLSS Unlocked");
            File.WriteAllText(Path.Combine(game, "unins000.exe"), "x");
            Directory.CreateDirectory(Path.Combine(game, @"OptiScaler\streamline"));
            File.Copy(fa, Path.Combine(game, ModelName));
            File.Copy(fb, Path.Combine(game, @"OptiScaler\streamline", ModelName));
            string bk2 = Path.Combine(tmp, "sicherung2");
            moved.Clear();
            MoveForeign(game, null, bk2, moved, m, true);
            check(Sha256Of(Path.Combine(game, ModelName)) == m.Versions[0].Sha && !File.Exists(Path.Combine(bk2, "altbestand", ModelName))
                && File.Exists(StoreFile(m, m.Versions[0])) && Sha256Of(StoreFile(m, m.Versions[0])) == m.Versions[0].Sha
                && File.Exists(StoreFile(m, m.Versions[1])) && Sha256Of(StoreFile(m, m.Versions[1])) == m.Versions[1].Sha
                && File.Exists(Path.Combine(bk2, @"altbestand\OptiScaler\streamline", ModelName)) && ForeignInstalled(game) == null, "bekannte Modell-Datei des Altbestands verloren");
            Directory.CreateDirectory(Path.Combine(game, "plugins"));
            File.WriteAllText(Path.Combine(game, Legacy.Asi), "x");
            check(ForeignInstalled(game) == Legacy.Name, "ASI von DLSS Unlocked nicht erkannt");
            File.WriteAllText(Path.Combine(home, "state.json"), "{\"games\":[\"E:\\\\Spiel\"],\"notified\":\"NR-v0.9.86|v0.1.38\",\"source\":\"dlss-unlocked\"}");
            State st = ReadState(Path.Combine(home, "state.json"));
            check(st != null && st.games.Single() == @"E:\Spiel" && st.notified == "NR-v0.9.86|v0.1.38", "alte state.json nicht lesbar");
            Directory.CreateDirectory(Path.Combine(game, BackupDir));
            SaveReport(game, new UpdateReport { Source = "DLSS Unlocked", To = "NR-v0.9.86" });
            check(LoadReport(game).Source == "DLSS Unlocked", "alter Update-Bericht nicht lesbar");
            // Dateiliste des F5-Setups: als dessen Installation erkannt, Installieren und Entfernen verweigert
            string setup = Path.Combine(game, SetupManifest);
            File.WriteAllText(setup, "{}");
            check(ForeignInstalled(game) == SetupName, "Installation des F5-Setups nicht erkannt");
            bool setupRefused = false;
            try { RefuseSetup(game); } catch (Exception) { setupRefused = true; }
            check(setupRefused, "Installation über das F5-Setup nicht verweigert");
            File.Delete(setup);
        }
        finally { DeleteTestDir(tmp); }
    }

    public static List<string> ApisOf(string entry)
    {
        string list = entry.Substring(entry.IndexOf('|') + 1);
        return list == "" ? new List<string>() : list.Split(',').ToList();
    }

    // Anti-Cheat-Name zu einem Datei- oder Ordnernamen; null wenn keiner
    static string AntiCheatName(string file)
    {
        return file.StartsWith("EasyAntiCheat", StringComparison.OrdinalIgnoreCase) ? "Easy Anti-Cheat"
            : file.StartsWith("EAAntiCheat", StringComparison.OrdinalIgnoreCase) ? "EA Anti-Cheat"
            : file.StartsWith("BattlEye", StringComparison.OrdinalIgnoreCase) || file.StartsWith("BEClient", StringComparison.OrdinalIgnoreCase) ? "BattlEye"
            : null;
    }

    // Steam-Spiele mit VAC: CS2, Dota 2, TF2, Left 4 Dead 2, Garry's Mod, Deadlock
    static readonly string[] VacAppIds = { "730", "570", "440", "550", "4000", "1422450" };

    // Steam-Programme, die keine Spiele sind und die Suche nicht aufnehmen soll: SteamVR, Steamworks Common Redistributables,
    // Lossless Scaling, Driver Booster, DeoVR Video Player
    public static readonly string[] SteamToolAppIds = { "250820", "228980", "993090", "920490", "837380" };

    // Anti-Cheat im Spiel-Stammordner oder eine Ebene darunter; null wenn keins gefunden
    public static string AntiCheat(string dir)
    {
        // VAC liegt nicht als Datei im Spiel: bekannte Steam-Spiele mit VAC an ihrer AppID erkennen
        SteamGame steam = null;
        try { steam = FindSteamGame(dir); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        if (steam != null && VacAppIds.Contains(steam.AppId)) return "Valve Anti-Cheat";
        string root = GameRoot(dir);
        var places = new List<string> { root };
        try { places.AddRange(Directory.GetDirectories(root)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        // ohne Steam liegt die exe oft tiefer (Binaries\Win64): noch zwei Ebenen darüber, nie das Laufwerk selbst
        if (root == dir)
        {
            var up = Directory.GetParent(dir);
            for (int i = 0; i < 2 && up != null && up.Parent != null; i++, up = up.Parent) places.Add(up.FullName);
        }
        foreach (string d in places)
        {
            try
            {
                string hit = Directory.EnumerateFileSystemEntries(d).Select(f => AntiCheatName(Path.GetFileName(f))).FirstOrDefault(n => n != null);
                if (hit != null) return hit;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return null;
    }

    // ReShade-DLL im Spielordner (dxgi.dll, d3d12.dll, ...), erkannt am Produktnamen. null, wenn keine da ist.
    public static string FindReShade(string dir)
    {
        return Directory.GetFiles(dir).FirstOrDefault(f =>
            (f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".asi", StringComparison.OrdinalIgnoreCase))
            && FileVersionInfo.GetVersionInfo(f).ProductName == "ReShade");
    }

    // Verschiebt ReShade samt Einstellungen, Shadern und Add-ons (z. B. RenoDX) in die Sicherung, löscht nichts.
    public static string RemoveReShade(string dir)
    {
        string running = RunningProcess(dir);
        if (running != null) throw new Exception(Lang.T("Spiel läuft noch ({0}). Bitte beenden.", "The game is still running ({0}). Please close it.", running));
        // vor MoveOldBackups: ohne ReShade bleibt der Ordner unangetastet
        if (FindReShade(dir) == null) throw new Exception(Lang.T("Kein ReShade in diesem Ordner.", "No ReShade in this folder."));
        MoveOldBackups(dir);
        string backup = Path.Combine(NextBackup(dir), "ReShade");
        var moved = new List<KeyValuePair<string, string>>();
        try { MoveReShade(dir, backup, moved); }
        catch { RollBack(dir, moved); throw; }
        return Lang.T("ReShade entfernt ({0} Einträge), gesichert in {1}", "ReShade removed ({0} entries), backed up in {1}", moved.Count, backup);
    }

    static void MoveReShade(string dir, string backup, List<KeyValuePair<string, string>> moved)
    {
        if (FindReShade(dir) == null) throw new Exception(Lang.T("Kein ReShade in diesem Ordner.", "No ReShade in this folder."));
        if (ThroughLink(dir, Path.Combine(backup, "x"))) throw LinkError(backup);
        Directory.CreateDirectory(backup);
        foreach (string f in Directory.GetFiles(dir))
        {
            string name = Path.GetFileName(f);
            bool dll = (name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".asi", StringComparison.OrdinalIgnoreCase))
                && FileVersionInfo.GetVersionInfo(f).ProductName == "ReShade";
            bool settings = name.StartsWith("ReShade", StringComparison.OrdinalIgnoreCase)
                && (name.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".log", StringComparison.OrdinalIgnoreCase));
            bool addon = name.EndsWith(".addon64", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".addon", StringComparison.OrdinalIgnoreCase);
            if (dll || settings || addon) Move(dir, f, Path.Combine(backup, name), moved);
        }
        foreach (string d in Directory.GetDirectories(dir, "reshade-shaders*"))
            Move(dir, d, Path.Combine(backup, Path.GetFileName(d)), moved);
    }

    static bool IsDll(string name)
    {
        return name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".asi", StringComparison.OrdinalIgnoreCase);
    }

    // Neueste Sicherung von RemoveReShade, die noch eine DLL enthält; null, wenn keine. Spätere Installationen legen eigene Zeitstempel an.
    public static string ReShadeBackup(string dir)
    {
        // beide Namen: vor dem ersten Schreibzugriff liegt die Sicherung noch im alten Ordner
        return new[] { BackupDir, Legacy.BackupDir }.Select(n => Path.Combine(dir, n)).Where(Directory.Exists)
            .SelectMany(Directory.GetDirectories).OrderByDescending(d => Path.GetFileName(d), StringComparer.Ordinal).Select(d => Path.Combine(d, "ReShade"))
            .FirstOrDefault(d => Directory.Exists(d) && Directory.GetFiles(d).Any(f => IsDll(Path.GetFileName(f))));
    }

    // Schiebt ReShade samt Einstellungen, Shadern und Add-ons zurück. Belegt OptiScaler den alten DLL-Namen,
    // kommt die DLL als ReShade64.dll zurück und OptiScaler lädt sie (LoadReshade=true). Überschreibt nichts.
    public static string RestoreReShade(string dir)
    {
        string running = RunningProcess(dir);
        if (running != null) throw new Exception(Lang.T("Spiel läuft noch ({0}). Bitte beenden.", "The game is still running ({0}). Please close it.", running));
        if (FindReShade(dir) != null) throw new Exception(Lang.T("Im Spielordner liegt schon ein ReShade.", "There is already a ReShade in the game folder."));
        MoveOldBackups(dir);
        string backup = ReShadeBackup(dir);
        if (backup == null) throw new Exception(Lang.T("Keine Sicherung mit ReShade gefunden.", "No backup containing ReShade found."));
        bool via = false;
        var moves = new List<KeyValuePair<string, string>>();
        // erst alle Ziele prüfen, dann verschieben: ein belegter Name lässt alles, wie es ist
        foreach (string f in Directory.GetFileSystemEntries(backup))
        {
            string to = Path.Combine(dir, Path.GetFileName(f));
            if (File.Exists(f) && IsDll(f) && ProductOf(to) == "OptiScaler") { to = Path.Combine(dir, "ReShade64.dll"); via = true; }
            // ReShade64.dll lädt nur OptiScaler
            if (File.Exists(f) && string.Equals(Path.GetFileName(f), "ReShade64.dll", StringComparison.OrdinalIgnoreCase)) via = true;
            if (via && GetProxy(dir).File == null)
                throw new Exception(Lang.T("ReShade wurde über OptiScaler geladen. Erst OptiScaler installieren, dann zurückholen.", "ReShade was loaded through OptiScaler. Install OptiScaler first, then restore it."));
            if (File.Exists(to) || Directory.Exists(to) || moves.Any(m => string.Equals(m.Value, to, StringComparison.OrdinalIgnoreCase)))
                throw new Exception(Lang.T("{0} liegt schon im Spielordner. Nichts zurückgeholt, Sicherung: {1}", "{0} is already in the game folder. Nothing restored, backup: {1}", Path.GetFileName(to), backup));
            moves.Add(new KeyValuePair<string, string>(f, to));
        }
        foreach (var m in moves)
        {
            if (Directory.Exists(m.Key)) Directory.Move(m.Key, m.Value);
            else File.Move(m.Key, m.Value);
        }
        // leere Sicherung aufräumen; der Zeitstempel-Ordner bleibt, wenn darin noch etwas liegt
        try { Directory.Delete(backup); Directory.Delete(Path.GetDirectoryName(backup)); }
        catch (IOException) { }
        string note = Lang.T("ReShade zurückgeholt ({0} Einträge)", "ReShade restored ({0} entries)", moves.Count);
        if (!via) return note;
        string ini = Path.Combine(dir, "OptiScaler.ini");
        return note + (File.Exists(ini) && SetLoadReshade(ini, true) ? Lang.T(", als ReShade64.dll über OptiScaler geladen", ", as ReShade64.dll, loaded through OptiScaler")
            : Lang.T(", als ReShade64.dll; LoadReshade fehlt in der OptiScaler.ini, bitte im OptiScaler-Overlay prüfen", ", as ReShade64.dll; LoadReshade is missing in OptiScaler.ini, please check it in the OptiScaler overlay"));
    }

    // Uninstaller von DLSS Unlocked (Altbestand), nur zur Erkennung, nie starten: ein GOG-Spiel hat oft einen eigenen unins000.exe.
    // Liefert die unins*.dat von DLSS Unlocked, zu denen eine gleichnamige exe liegt.
    static List<string> FindUninstallers(string dir)
    {
        var found = new List<string>();
        foreach (string dat in Directory.GetFiles(dir, "unins*.dat"))
        {
            byte[] head = new byte[4096];
            int n;
            using (var f = File.OpenRead(dat)) n = f.Read(head, 0, head.Length);
            if (Latin1.GetString(head, 0, n).Contains(Legacy.Name) && File.Exists(Path.ChangeExtension(dat, ".exe")))
                found.Add(dat);
        }
        return found;
    }

    // Fremde Installation im Ordner, nur lesend erkannt: Name für die Anzeige, null ohne.
    // Mit Dateiliste der App ist es die eigene, auch wenn daneben Fremdes liegt. Ausnahme: die Dateiliste des F5-Setups
    // geht vor, denn dessen „Remove“ träfe auch Dateien dieser App (Installieren verweigert RefuseSetup ohnehin).
    public static string ForeignInstalled(string dir)
    {
        if (File.Exists(Path.Combine(dir, SetupManifest))) return SetupName;
        if (InstalledSource(dir) != null) return null;
        if (FindUninstallers(dir).Count > 0 || File.Exists(Path.Combine(dir, Legacy.Asi))) return Legacy.Name;
        var found = ForeignDlls(dir).Select(ForeignProduct).ToList();
        return found.Contains(Enabler) ? Enabler : found.FirstOrDefault();
    }

    const string Enabler = "DLSS Enabler"; // bringt OptiScaler mit, lädt sich unter einem Proxy-Namen
    // Dateiliste von janblades OptiScaler-F5-Setup: dessen „Remove“ löscht jede gelistete Datei mit passendem Hash,
    // auch eine, die diese App darübergelegt hat. Darum hier nie installieren oder entfernen, solange sie liegt.
    public const string SetupManifest = "OptiScaler-F5.install.json", SetupName = "OptiScaler-F5 Setup";

    static void RefuseSetup(string dir)
    {
        if (File.Exists(Path.Combine(dir, SetupManifest)))
            throw new Exception(Lang.T("Dieses Spiel wurde mit dem OptiScaler-F5-Setup eingerichtet. Entferne es zuerst dort: Setup starten, Spiel wählen, „Remove“. Danach kann der Hub es installieren.",
                "This game was set up with the OptiScaler-F5 setup. Remove it there first: start the setup, pick the game, choose “Remove”. Then the Hub can install it."));
    }
    // nur Namen, die keinem Spiel gehören; amd_fidelityfx_*.dll und libxess.dll können eigene des Spiels sein
    static readonly string[] ForeignExtras = { "OptiScaler.ini", "OptiScaler.log", "Remove_OptiScaler.bat", "Remove OptiScaler.bat",
        "dlss-enabler.ini", "dlss-enabler.log", ".nodix_dlssenabler_version", "nvngx-wrapper.dll" }; // dlssg_to_fsr3_amd_is_better.dll nicht: kann zu Nukems eigener Mod gehören

    // Loader-DLLs fremder Installationen: Proxy-Namen, OptiScaler.asi, nvngx.dll (OptiScaler vor 0.9), nur mit passender Versionsinfo
    static List<string> ForeignDlls(string dir)
    {
        return ProxyNames.Concat(new[] { Legacy.Asi, "OptiScaler.asi", "nvngx.dll" }).Select(n => Path.Combine(dir, n)).Where(f => ForeignProduct(f) != null).ToList();
    }

    // OptiScaler unter jedem Namen oder DLSS Enabler; null für alles andere, etwa das dbghelp.dll von Windows
    static string ForeignProduct(string file)
    {
        if (!File.Exists(file)) return null;
        var info = FileVersionInfo.GetVersionInfo(file);
        if (info.ProductName == "OptiScaler" || string.Equals(info.OriginalFilename, "OptiScaler.dll", StringComparison.OrdinalIgnoreCase)) return "OptiScaler";
        if (info.ProductName == Enabler || string.Equals(info.OriginalFilename, "dlss-enabler.dll", StringComparison.OrdinalIgnoreCase)) return Enabler;
        return null;
    }

    // Entfernt eine fremde Installation: alles nach altbestand in der Sicherung, nichts gelöscht, kein fremder Uninstaller gestartet
    static string RemoveForeign(string dir, Model model)
    {
        string foreign = ForeignInstalled(dir);
        if (foreign == null) throw new Exception(Lang.T("Keine Installation von OptiScaler in diesem Ordner.", "No OptiScaler installation in this folder."));
        RefuseSetup(dir);
        foreach (string f in ForeignDlls(dir)) CheckNotLoaded(f);
        MoveOldBackups(dir);
        string backup = NextBackup(dir);
        var moved = new List<KeyValuePair<string, string>>();
        try { MoveForeign(dir, null, backup, moved, model ?? PinnedModel(), false); }
        catch (Exception) { RollBack(dir, moved); throw; }
        if (ForeignInstalled(dir) != null) throw new Exception(Lang.T("Entfernen unvollständig, im Spielordner liegt noch eine fremde Installation. Sicherung: {0}", "Removal incomplete, a third-party installation is still in the game folder. Backup: {0}", backup));
        return Lang.T("Fremde Installation entfernt. Die Dateien liegen in {0}", "Third-party installation removed. The files are in {0}", Path.Combine(backup, "altbestand"));
    }

    // Fremde Installation nach backup\altbestand (vor dem Entpacken oder beim Entfernen); über moved, damit ein Fehlschlag alles zurückrollt.
    // Nur die Uninstaller von DLSS Unlocked, nicht etwa den eigenen unins000.exe eines GOG-Spiels.
    // Eine bekannte Modell-Datei (Hauptordner, OptiScaler\streamline) kommt vorher in den Vorrat; bei install bleibt die im Hauptordner im Spiel.
    static void MoveForeign(string dir, string proxyFile, string backup, List<KeyValuePair<string, string>> moved, Model model, bool install)
    {
        foreach (string d in new[] { dir, Path.Combine(dir, "OptiScaler", "streamline") })
        {
            // wie ModelStep: scheitert der Vorrat, geht die Installation trotzdem weiter
            try { ModelRescue(model, d); }
            catch (Exception e) { Log("Modell-Datei in " + d + " nicht in den Vorrat: " + e.Message); }
        }
        bool keepModel;
        try { keepModel = install && KnownModel(model, Path.Combine(dir, ModelName), false) != null; }
        catch (Exception) { keepModel = false; } // unlesbar: wie eine unbekannte in die Sicherung
        string root = Path.GetFullPath(dir) + "\\";
        var files = FindUninstallers(dir).SelectMany(d => new[] { d, Path.ChangeExtension(d, ".exe") }).ToList();
        string opti = Path.Combine(dir, "OptiScaler");
        if (Directory.Exists(opti)) files.AddRange(Directory.GetFiles(opti, "*", SearchOption.AllDirectories));
        files.Add(Path.Combine(dir, Legacy.Asi));
        files.AddRange(ForeignDlls(dir));
        files.AddRange(ForeignExtras.Select(n => Path.Combine(dir, n)));
        string forwarder = Path.Combine(dir, "nvngx.dll_dlssnr.dll"); // Weiche von F5, Licenses\ bleibt: der Name kann dem Spiel gehören
        if ((ProductOf(forwarder) ?? "").StartsWith("OptiScaler")) files.Add(forwarder);
        if (proxyFile != null) files.Add(proxyFile);
        if (!keepModel) files.Add(Path.Combine(dir, ModelName));
        var rel = files.Where(File.Exists).Select(f => Path.GetFullPath(f).Substring(root.Length)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (string f in rel) Move(dir, Path.Combine(dir, f), Path.Combine(backup, "altbestand", f), moved);
        DeleteFiles(dir, rel); // räumt nur noch leere Ordner weg
    }

    // Zieht den früheren Sicherungsordner nach BackupDir um; am Anfang jeder Funktion, die im Spielordner schreibt.
    // Bricht nie ab: Gesperrtes oder schon Belegtes bleibt im alten Ordner (Log), die Aktion arbeitet mit dem neuen weiter.
    static void MoveOldBackups(string dir)
    {
        string old = Path.Combine(dir, Legacy.BackupDir), now = Path.Combine(dir, BackupDir);
        // Ausnahme vom „bricht nie ab“: ist einer der Ordner, in die die Aktionen schreiben, ein Link, bricht jede Aktion hier ab, bevor sie etwas ändert
        foreach (string d in new[] { old, now, Path.Combine(dir, "OptiScaler"), Path.Combine(dir, "reshade-shaders") })
            if (ThroughLink(dir, Path.Combine(d, "x"))) throw LinkError(d);
        try
        {
            if (!Directory.Exists(old)) return;
            if (!Directory.Exists(now))
                try { Directory.Move(old, now); return; }
                catch (Exception) { } // etwa gesperrte Datei darin: Stück für Stück
            MoveInto(old, now, true);
        }
        catch (Exception e) { Log("Alter Sicherungsordner nicht umgezogen: " + old + ": " + e.Message); }
    }

    // Verschiebt from nach to, gleichnamige Unterordner einzeln. Von template.ini und last-update.json gilt die neuere.
    static void MoveInto(string from, string to, bool top)
    {
        Directory.CreateDirectory(to);
        foreach (string d in Directory.GetDirectories(from))
        {
            string t = Path.Combine(to, Path.GetFileName(d));
            try { if (!Directory.Exists(t) && !File.Exists(t)) { Directory.Move(d, t); continue; } }
            catch (Exception) { } // einzeln weiter
            if (IsLink(d)) { Log("Sicherung ist ein Ordner-Link, nicht umgezogen: " + d); continue; } // nicht hinein: Ziel läge außerhalb
            try { MoveInto(d, t, false); }
            catch (Exception e) { Log("Sicherung nicht umgezogen: " + d + ": " + e.Message); }
        }
        foreach (string f in Directory.GetFiles(from))
        {
            string name = Path.GetFileName(f), t = Path.Combine(to, name);
            try
            {
                if (!File.Exists(t) && !Directory.Exists(t)) File.Move(f, t);
                else if (top && (name.Equals("template.ini", StringComparison.OrdinalIgnoreCase) || name.Equals("last-update.json", StringComparison.OrdinalIgnoreCase)))
                {
                    // nur die App schreibt sie, die ältere ist überholt
                    if (File.GetLastWriteTimeUtc(f) > File.GetLastWriteTimeUtc(t)) File.Copy(f, t, true);
                    File.Delete(f);
                }
                else Log("Sicherung nicht umgezogen, Name schon belegt: " + f);
            }
            catch (Exception e) { Log("Sicherung nicht umgezogen: " + f + ": " + e.Message); }
        }
        try { Directory.Delete(from); } catch (Exception) { } // nicht leer: der Rest bleibt im alten Ordner
    }

    // Ordner-Link im Spielordner: Löschen, Verschieben und Durchsuchen dürfen nicht hindurch
    static void LinkSelfTest(Action<bool, string> check)
    {
        string tmp = Path.Combine(Path.GetTempPath(), "oshub-selftest-link-" + Guid.NewGuid().ToString("N"));
        string game = Path.Combine(tmp, "game"), outside = Path.Combine(tmp, "aussen"), link = Path.Combine(game, "OptiScaler");
        string game2 = Path.Combine(tmp, "game2"), link2 = Path.Combine(game2, Legacy.BackupDir, "s");
        try
        {
            Directory.CreateDirectory(game);
            Directory.CreateDirectory(outside);
            File.WriteAllText(Path.Combine(outside, "opfer.dll"), "x");
            File.WriteAllText(Path.Combine(outside, "opfer.dlsss"), "x");
            var psi = new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + outside + "\"") { UseShellExecute = false, CreateNoWindow = true };
            using (var p = Process.Start(psi)) p.WaitForExit();
            check(Directory.Exists(link) && IsLink(link) && !IsLink(outside), "Test-Junction nicht angelegt oder nicht erkannt");
            // Tags: Junction und Mount-Point (etwa der entsperrte OneDrive-Tresor) 0xA0000003, Symlink 0xA000000C sind Links;
            // OneDrive-Cloud-Ordner (0x9000601A, 0x9000E01A) nicht. Die App selbst sieht deren Reparse Point meist gar nicht (Windows blendet ihn aus).
            check(IsLinkTag(0xA0000003) && IsLinkTag(0xA000000C) && !IsLinkTag(0x9000601A) && !IsLinkTag(0x9000E01A), "Reparse-Tag falsch eingeordnet");
            check(ThroughLink(game, Path.Combine(link, "opfer.dll")) && !ThroughLink(game, Path.Combine(game, "dxgi.dll")) && !ThroughLink(link, Path.Combine(link, "opfer.dll")), "Ordner-Link falsch erkannt");
            DeleteFiles(game, new List<string> { @"OptiScaler\opfer.dll" });
            check(File.Exists(Path.Combine(outside, "opfer.dll")), "Löschen ging durch einen Ordner-Link");
            bool refused = false;
            try { Move(game, Path.Combine(link, "opfer.dll"), Path.Combine(game, BackupDir, "1", "opfer.dll"), new List<KeyValuePair<string, string>>()); }
            catch (Exception) { refused = true; }
            check(refused && File.Exists(Path.Combine(outside, "opfer.dll")), "Verschieben ging durch einen Ordner-Link");
            check(!Walk(game, "*.dlsss", 8, false).Any() && Walk(game, "*.dlsss", 8).Any(), "Suche folgt dem Ordner-Link");
            refused = false;
            try { MoveOldBackups(game); } catch (Exception) { refused = true; }
            check(refused, "Aktion im Spielordner trotz Ordner-Link begonnen");
            string src = Path.Combine(tmp, "quelle");
            Directory.CreateDirectory(src);
            File.WriteAllText(Path.Combine(src, "opfer.dll"), "neu");
            refused = false;
            try { CopyTree(src, link); } catch (Exception) { refused = true; }
            check(refused && File.ReadAllText(Path.Combine(outside, "opfer.dll")) == "x", "Kopieren ging durch einen Ordner-Link");
            // alte Sicherung als Link, gleichnamige neue vorhanden: MoveInto darf nicht hinein
            Directory.CreateDirectory(Path.Combine(game2, Legacy.BackupDir));
            Directory.CreateDirectory(Path.Combine(game2, BackupDir, "s"));
            psi = new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link2 + "\" \"" + outside + "\"") { UseShellExecute = false, CreateNoWindow = true };
            using (var p = Process.Start(psi)) p.WaitForExit();
            MoveOldBackups(game2);
            check(Directory.Exists(link2) && File.Exists(Path.Combine(outside, "opfer.dll")), "Umzug der Sicherung ging durch einen Ordner-Link");
        }
        finally
        {
            if (Directory.Exists(link)) Directory.Delete(link); // nur den Link, nicht das Ziel
            if (Directory.Exists(link2)) Directory.Delete(link2);
            DeleteTestDir(tmp);
        }
    }

    static void BackupMoveSelfTest(Action<bool, string> check)
    {
        string tmp = Path.Combine(Path.GetTempPath(), "oshub-selftest-sicherung-" + Guid.NewGuid().ToString("N"));
        string old = Path.Combine(tmp, Legacy.BackupDir), now = Path.Combine(tmp, BackupDir);
        Func<string, string, string> put = (root, f) =>
        {
            string p = Path.Combine(root, f);
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllText(p, root == old ? "alt" : "neu");
            return p;
        };
        try
        {
            // Lesen vor dem Umzug: ReShade-Sicherung und Bericht im alten Ordner sind sichtbar
            put(old, @"20260101-000000\ReShade\dxgi.dll");
            File.WriteAllText(Path.Combine(old, "last-update.json"), new JavaScriptSerializer().Serialize(new UpdateReport { Source = "x", Backup = Path.Combine(old, "20260101-000000") }));
            check(ReShadeBackup(tmp) == Path.Combine(old, @"20260101-000000\ReShade") && LoadReport(tmp).Backup == Path.Combine(old, "20260101-000000"),
                "Sicherung im alten Ordner vor dem Umzug unsichtbar");
            // nur der alte Ordner: zieht ganz um, Pfad im Bericht zeigt danach auf den neuen
            MoveOldBackups(tmp);
            check(!Directory.Exists(old) && File.Exists(Path.Combine(now, @"20260101-000000\ReShade\dxgi.dll")) && LoadReport(tmp).Backup == Path.Combine(now, "20260101-000000")
                && ReShadeBackup(tmp) == Path.Combine(now, @"20260101-000000\ReShade"), "alter Sicherungsordner nicht umgezogen");
            DeleteTestDir(now);

            // beide Ordner, gleicher Zeitstempel: einzeln zusammenführen, Belegtes bleibt, neuere Vorlage und neuerer Bericht gewinnen
            foreach (string f in new[] { @"S\a.ini", @"S\gleich.ini", @"T\b.ini", "template.ini", "last-update.json" }) put(old, f);
            foreach (string f in new[] { @"S\c.ini", @"S\gleich.ini", "template.ini", "last-update.json" }) put(now, f);
            DateTime t0 = DateTime.UtcNow.AddHours(-2), t1 = DateTime.UtcNow.AddHours(-1);
            File.SetLastWriteTimeUtc(Path.Combine(old, "template.ini"), t1); File.SetLastWriteTimeUtc(Path.Combine(now, "template.ini"), t0);
            File.SetLastWriteTimeUtc(Path.Combine(old, "last-update.json"), t0); File.SetLastWriteTimeUtc(Path.Combine(now, "last-update.json"), t1);
            MoveOldBackups(tmp);
            Func<string, string> text = p => File.Exists(p) ? File.ReadAllText(p) : null;
            check(text(Path.Combine(now, @"S\a.ini")) == "alt" && text(Path.Combine(now, @"S\c.ini")) == "neu" && text(Path.Combine(now, @"T\b.ini")) == "alt"
                && text(Path.Combine(now, @"S\gleich.ini")) == "neu" && text(Path.Combine(old, @"S\gleich.ini")) == "alt"
                && text(Path.Combine(now, "template.ini")) == "alt" && text(Path.Combine(now, "last-update.json")) == "neu"
                && !File.Exists(Path.Combine(old, "template.ini")) && !File.Exists(Path.Combine(old, "last-update.json")) && !Directory.Exists(Path.Combine(old, "T")),
                "beide Sicherungsordner falsch zusammengeführt");
            DeleteTestDir(old);
            DeleteTestDir(now);

            // gesperrte Datei: kein Abbruch, nichts gelöscht, der Rest zieht um; sie liegt in der Reihenfolge vor der freien
            string locked = put(old, @"S\a-gesperrt.dll");
            put(old, @"S\z-frei.ini");
            using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
                MoveOldBackups(tmp);
            check((File.Exists(locked) || File.Exists(Path.Combine(now, @"S\a-gesperrt.dll"))) && File.Exists(Path.Combine(now, @"S\z-frei.ini")), "gesperrte Sicherung: Umzug falsch");
        }
        finally { DeleteTestDir(tmp); }
    }

    public static string Uninstall(string dir) { return Uninstall(dir, null); }

    // model: nur der Selbsttest gibt ein eigenes vor (Temp-Vorrat und Test-Fassungen)
    static string Uninstall(string dir, Model model)
    {
        string running = RunningProcess(dir);
        if (running != null) throw new Exception(Lang.T("Spiel läuft noch ({0}). Bitte beenden.", "The game is still running ({0}). Please close it.", running));
        Source source = InstalledSource(dir);
        if (source == null) return RemoveForeign(dir, model);
        CheckNotLoaded(GetProxy(dir).File);

        MoveOldBackups(dir);
        string backup = NextBackup(dir);
        Directory.CreateDirectory(backup);
        string ini = Path.Combine(dir, "OptiScaler.ini");
        if (File.Exists(ini)) File.Copy(ini, Path.Combine(backup, "OptiScaler.ini"));

        string api, modelSha;
        var files = ReadManifest(dir, out api, out modelSha);
        string actual = ModelRescue(model ?? PinnedModel(), dir);
        // Alte Listen belegen nicht, welche Fassung die App selbst eingesetzt hat.
        if (actual == null || !string.Equals(actual, modelSha, StringComparison.OrdinalIgnoreCase))
            files.RemoveAll(f => string.Equals(f, ModelName, StringComparison.OrdinalIgnoreCase));
        DeleteFiles(dir, files);
        File.Delete(Path.Combine(dir, Manifest));
        // Modell-Dateien, die frühere Fassungen der App beiseitegelegt haben; kein Paket kennt sie
        foreach (string aside in new[] { Path.Combine(dir, ModelName + ".ungeprueft"), Path.Combine(dir, "OptiScaler", "streamline", ModelName + ".ungeprueft"),
                Path.Combine(dir, "OptiScaler", "streamline", "sl.dlss_nr.dll.ungeprueft") })
            if (File.Exists(aside)) File.Delete(aside);
        if (GetProxy(dir).File != null) throw new Exception(Lang.T("Deinstallation unvollständig, die OptiScaler-DLL ist noch da.", "Uninstall incomplete, the OptiScaler DLL is still there."));
        return Lang.T("{0} deinstalliert. Deine INI liegt in {1}", "{0} uninstalled. Your INI is in {1}", source.Name, backup);
    }
}
