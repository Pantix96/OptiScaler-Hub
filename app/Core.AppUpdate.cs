// App-Update: neue Version dieser App aus den GitHub-Releases, nur nach Rückfrage.
// Prüft die geladene exe (Prüfsumme von GitHub, Name und Version in der Datei) und tauscht dann die laufende exe:
// Windows erlaubt, eine laufende exe umzubenennen. Die alte bleibt als <exe>.update-backup, bis die neue ihr Fenster zeigt.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

static partial class Core
{
    // Asset heißt in jedem Release OptiScaler-Hub.exe; geladen wird es als OptiScaler-Hub-<Tag>.exe:
    // so gilt die gemerkte Prüfsumme (pakete.sha256) je Version, und der Name trifft nie die exe im Datenordner der früheren Selbstinstallation
    public static readonly Source Hub = new Source { Key = "hub", Name = AppName, Repo = "Pantix96/OptiScaler-Hub", Asset = new Regex(@"^OptiScaler-Hub-v\d+(\.\d+)+\.exe\z", RegexOptions.IgnoreCase) };
    const string HubAsset = "OptiScaler-Hub.exe";

    // Version, mit der verglichen wird; OSHUB_APPVER nur für Tests und nur zusammen mit OSHUB_HOME (eine lokal gebaute exe ist 0.0.0)
    public static Version CurrentAppVersion
    {
        get
        {
            Version v = Isolated ? ToVersion(Environment.GetEnvironmentVariable("OSHUB_APPVER")) : null;
            return v ?? AppVersion;
        }
    }

    // Eine GitHub-Abfrage. null = keine neuere Version oder ein lokaler Entwicklerstand (0.0.0); wirft bei Netzfehlern.
    public static Release CheckAppUpdate()
    {
        Version current = CurrentAppVersion;
        if (current.Major == 0) return null;
        return AppRelease(GitHub<Dictionary<string, object>>(Hub.Repo + "/releases/latest"), current);
    }

    static Release AppRelease(Dictionary<string, object> rel, Version current)
    {
        string tag = rel.ContainsKey("tag_name") ? rel["tag_name"] as string : null;
        // nur Tags wie v1.6.0: der Tag wird Teil eines Dateinamens
        if (tag == null || !Regex.IsMatch(tag, @"^v\d+(\.\d+){1,3}\z")) return null;
        var asset = rel.ContainsKey("assets") ? ((IEnumerable)rel["assets"]).OfType<Dictionary<string, object>>().FirstOrDefault(a => a.ContainsKey("name") && (a["name"] as string) == HubAsset) : null;
        if (asset == null) return null;
        var renamed = new Dictionary<string, object>(asset);
        renamed["name"] = "OptiScaler-Hub-" + tag + ".exe";
        var one = new Dictionary<string, object>(rel);
        one["assets"] = new[] { renamed };
        Release r = ParseRelease(Hub, one);
        return r.Url != null && r.Version > current ? r : null;
    }

    // null = die laufende exe lässt sich ersetzen, sonst der Grund (z. B. ein Ordner unter Programme ohne Schreibrecht)
    public static string SelfNotReplaceable()
    {
        string dir = Path.GetDirectoryName(SelfPath);
        string probe = Path.Combine(dir, ".optiscaler-hub-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return null;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return Lang.T("Der Ordner der App ({0}) ist nicht beschreibbar. Die App kann sich dort nicht selbst ersetzen.", "The app's folder ({0}) is not writable. The app cannot replace itself there.", dir);
    }

    // Sicherung der alten exe: eigener Name, damit nie eine fremde Datei gelöscht wird
    static string BackupOf(string self) { return self + ".update-backup"; }
    // Zwischendateien mit eindeutigem Namen je Vorgang: treffen nie eine vorhandene Datei, und am Namen ist klar, dass sie von hier stammen
    static string TempOf(string self, string kind) { return self + ".update-" + Guid.NewGuid().ToString("N") + "." + kind; }
    static readonly Regex TempName = new Regex(@"\.update-[0-9a-f]{32}\.(new|failed)\z");

    // true, wenn file eine ältere Fassung dieser App ist (nur Metadaten gelesen)
    static bool OlderSelf(string file, Version than)
    {
        try
        {
            AssemblyName n = AssemblyName.GetAssemblyName(file);
            return n.Name == typeof(Core).Assembly.GetName().Name && n.Version != null && n.Version < than;
        }
        catch (Exception) { return false; } // keine .NET-exe: nicht unsere
    }

    // Prüft die geladene Datei und setzt sie an die Stelle von self. Die alte exe bleibt als Sicherung. Wirft mit dem Grund; dann ist self unverändert.
    public static void ApplyAppUpdate(Release r, string file) { ApplyAppUpdate(r, file, SelfPath, CopyVia); }

    static void ApplyAppUpdate(Release r, string file, string self, Action<string, string> copy)
    {
        AssemblyName n;
        try { n = AssemblyName.GetAssemblyName(file); } // liest nur die Metadaten, führt nichts aus
        catch (Exception) { throw new Exception(Lang.T("Die geladene Datei ist keine Version dieser App. Nichts geändert.", "The downloaded file is not a version of this app. Nothing changed.")); }
        Version want = r.Version;
        if (n.Name != typeof(Core).Assembly.GetName().Name || n.Version == null || n.Version != want)
            throw new Exception(Lang.T("Die geladene Datei ist {0} {1}, erwartet {2} {3}. Nichts geändert.", "The downloaded file is {0} {1}, expected {2} {3}. Nothing changed.", n.Name, n.Version, typeof(Core).Assembly.GetName().Name, want));
        string old = BackupOf(self), staged = TempOf(self, "new");
        // eine vorhandene Sicherung wird nur ersetzt, wenn sie älter ist als die laufende Fassung dieser App; Fremdes oder Neueres bleibt, das Update bricht ab
        if (File.Exists(old) && !OlderSelf(old, AppVersion))
            throw new Exception(Lang.T("Neben der App liegt schon {0}, und es ist keine ältere Fassung dieser App. Datei verschieben oder umbenennen, dann erneut versuchen. Nichts geändert.",
                "{0} already exists next to the app and is not an older version of it. Move or rename the file, then try again. Nothing changed.", old));
        // erst die neue exe vollständig neben die alte legen; danach bleiben nur zwei Umbenennungen, in denen ein Abbruch schaden kann
        try
        {
            copy(file, staged);
            if (!string.Equals(Sha256Of(staged), r.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new Exception(Lang.T("Die Kopie der neuen exe ist beschädigt. Nichts geändert.", "The copy of the new exe is damaged. Nothing changed."));
            if (File.Exists(old)) File.Delete(old); // ältere Fassung aus einem früheren Update; gesperrt: dann scheitert das Update hier, bevor etwas umbenannt ist
            File.Move(self, old);
            try { File.Move(staged, self); }
            catch (Exception e)
            {
                RestoreBackup(self, e, false); // self ist hier nicht die neue exe: liegt dort etwas, ist es fremd und bleibt
                throw;
            }
        }
        finally
        {
            // ohne exe an self bleibt die geprüfte neue Fassung liegen: sonst wäre gar keine mehr da
            try { if (File.Exists(staged) && File.Exists(self)) File.Delete(staged); }
            catch (Exception e) { Log("App-Update: " + staged + " nicht gelöscht: " + e.Message); }
        }
    }

    // Sicherung zurück an ihren Platz; die neue exe weicht erst, wenn das klappt. Scheitert es, sagt die Meldung, welche Datei wo liegt.
    // selfIsNew: an self liegt die neue exe (nach dem Tausch); sonst wird eine Datei dort nie angefasst.
    static void RestoreBackup(string self, Exception cause, bool selfIsNew)
    {
        string backup = BackupOf(self), failed = null;
        if (!File.Exists(backup))
            throw new RestoreFailedException(cause.Message + (selfIsNew && File.Exists(self)
                ? Lang.T(" Die Sicherung der vorigen Version fehlt ({0}); die neue Version bleibt unter {1}.", " The backup of the previous version is missing ({0}); the new version stays at {1}.", backup, self)
                : Lang.T(" Die Sicherung der vorigen Version fehlt ({0}).", " The backup of the previous version is missing ({0}).", backup)));
        try
        {
            if (File.Exists(self))
            {
                if (!selfIsNew) throw new IOException(Lang.T("{0} ist von anderer Seite neu angelegt worden", "{0} was created by something else", self));
                failed = TempOf(self, "failed");
                File.Move(self, failed);
            }
            try { File.Move(backup, self); }
            catch (Exception)
            {
                if (failed != null) { File.Move(failed, self); failed = null; }
                throw;
            }
        }
        catch (Exception e)
        {
            Log("App-Update: alte exe nicht zurückgestellt: " + e);
            throw new RestoreFailedException(cause.Message + Lang.T(" Die vorige Version ließ sich nicht zurückstellen ({0}). Sie liegt als {1}; in {2} umbenennen, um sie zu nutzen.",
                " The previous version could not be put back ({0}). It is at {1}; rename it to {2} to use it.", e.Message, backup, Path.GetFileName(self)));
        }
        try { if (failed != null) File.Delete(failed); }
        catch (Exception e) { Log("App-Update: " + failed + " nicht gelöscht: " + e.Message); } // räumt RemoveOldSelf beim nächsten Start weg
    }

    // Neue exe starten; scheitert das, kommt die alte zurück. Die neue wartet mit --after-update, bis dieser Prozess beendet ist,
    // endet also nicht von selbst: ist sie nach 3 s schon weg (Virenscanner, Ladefehler), gilt das Update als gescheitert.
    public static void StartUpdatedApp() { StartUpdatedApp(SelfPath); }

    static void StartUpdatedApp(string self)
    {
        try
        {
            using (var p = Process.Start(new ProcessStartInfo(self, "--after-update " + Process.GetCurrentProcess().Id) { UseShellExecute = false }))
                if (p.WaitForExit(3000))
                    throw new Exception(Lang.T("Die neue Version hat sich gleich nach dem Start beendet (Code {0}).", "The new version exited right after starting (code {0}).", p.ExitCode));
        }
        catch (Exception e)
        {
            RestoreBackup(self, e, true);
            throw;
        }
    }

    // Mit --after-update: warten, bis die alte App beendet ist (sie hält sonst das Fenster), höchstens 30 s
    public static void WaitForOldApp(int pid)
    {
        try
        {
            using (var p = Process.GetProcessById(pid)) p.WaitForExit(30000);
        }
        catch (Exception) { } // schon beendet oder nicht zu öffnen: dann wartet der Mutex in Main
    }

    // Nach dem ersten Fensteraufbau: Sicherung eines Updates löschen. Bis dahin bleibt sie als Rückweg, falls die neue Version nicht startet.
    // Nur Dateien, die nachweislich eine ältere Version dieser App sind; Fremdes mit gleichem Namen bleibt.
    public static void RemoveOldSelf() { RemoveOldSelf(SelfPath, AppVersion); }

    static void RemoveOldSelf(string self, Version current)
    {
        List<string> files;
        try { files = Directory.GetFiles(Path.GetDirectoryName(self), Path.GetFileName(self) + ".update-*").Where(f => TempName.IsMatch(f)).ToList(); }
        catch (Exception e) { Log("Reste des App-Updates nicht lesbar: " + e.Message); return; } // Ordner nicht auflistbar: der Start geht vor
        if (OlderSelf(BackupOf(self), current)) files.Add(BackupOf(self));
        foreach (string f in files)
            try { File.Delete(f); }
            catch (Exception e) { Log("Rest des App-Updates nicht gelöscht: " + f + ": " + e.Message); }
    }

    // Für die Meldung „Start fehlgeschlagen“: Pfad der Sicherung, falls es eine gibt
    public static string UpdateBackup() { string b = BackupOf(SelfPath); return OlderSelf(b, AppVersion) ? b : null; } // nur eine nachweislich ältere Fassung dieser App empfehlen

    static void AppUpdateSelfTest(Action<bool, string> check)
    {
        // 1. Release lesen: nur Tags vX.Y[.Z], nur das Asset OptiScaler-Hub.exe, nur neuere Versionen; Name je Version
        Func<string, string, Dictionary<string, object>> Rel = (tag, asset) => new Dictionary<string, object>
        {
            { "tag_name", tag }, { "html_url", "https://github.com/Pantix96/OptiScaler-Hub/releases/tag/" + tag },
            { "assets", new ArrayList { new Dictionary<string, object> { { "name", "OptiScaler-Hub.exe.sha256" }, { "browser_download_url", "https://x/y.sha256" }, { "digest", "sha256:11" }, { "size", 85 } },
                new Dictionary<string, object> { { "name", asset }, { "browser_download_url", "https://github.com/Pantix96/OptiScaler-Hub/releases/download/" + tag + "/" + asset }, { "digest", "sha256:AB" }, { "size", 2000000 } } } }
        };
        var cur = new Version(1, 5, 1, 0);
        Release r = AppRelease(Rel("v1.6.0", "OptiScaler-Hub.exe"), cur);
        check(r != null && r.Name == "OptiScaler-Hub-v1.6.0.exe" && r.Version == new Version(1, 6, 0, 0) && r.Sha256 == "AB" && r.Url.EndsWith("/v1.6.0/OptiScaler-Hub.exe")
            && Hub.Asset.IsMatch(r.Name) && !Hub.Asset.IsMatch(HubAsset), "App-Release falsch gelesen");
        check(AppRelease(Rel("v1.5.1", "OptiScaler-Hub.exe"), cur) == null && AppRelease(Rel("v1.5.0", "OptiScaler-Hub.exe"), cur) == null, "gleiche oder ältere App-Version angeboten");
        check(AppRelease(Rel("v1.6.0", "Setup.exe"), cur) == null && AppRelease(Rel("v1.6.0/../x", "OptiScaler-Hub.exe"), cur) == null
            && AppRelease(Rel("1.6.0", "OptiScaler-Hub.exe"), cur) == null && AppRelease(new Dictionary<string, object> { { "tag_name", "v1.6.0" } }, cur) == null, "fremdes App-Release angeboten");

        // 2. Tauschen: nur eine exe mit passendem Namen und passender Version; bei einem Fehler bleibt die alte
        string tmp = Path.Combine(Path.GetTempPath(), "oshub-selftest-appupdate-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            string me = typeof(Core).Assembly.Location, self = Path.Combine(tmp, "Hub.exe"), other = Path.Combine(tmp, "x.exe");
            string old = BackupOf(self);
            File.WriteAllText(self, "alte exe");
            File.WriteAllText(other, "keine exe");
            var mine = new Release { Version = typeof(Core).Assembly.GetName().Version, Sha256 = Sha256Of(me) };
            Func<Action, string> Why = a => { try { a(); return null; } catch (Exception e) { return e.Message; } };
            Func<string, int> temps = x => Directory.GetFiles(tmp, Path.GetFileName(x) + ".update-*").Count(f => TempName.IsMatch(f));
            Func<bool> untouched = () => File.ReadAllText(self) == "alte exe" && !File.Exists(old) && temps(self) == 0;
            string why = Why(() => ApplyAppUpdate(mine, other, self, CopyVia));
            check(why != null && why.Contains("keine Version") && untouched(), "Nicht-exe übernommen: " + why);
            var wrong = new Release { Version = new Version(mine.Version.Major, mine.Version.Minor, mine.Version.Build + 1, 0), Sha256 = mine.Sha256 };
            why = Why(() => ApplyAppUpdate(wrong, me, self, CopyVia));
            check(why != null && why.Contains("erwartet") && untouched(), "falsche App-Version übernommen: " + why);
            why = Why(() => ApplyAppUpdate(mine, me, self, (a, b) => { File.WriteAllText(b, "halb"); throw new IOException("voll"); }));
            check(why == "voll" && untouched(), "gescheiterte Kopie hat die exe angefasst: " + why);
            why = Why(() => ApplyAppUpdate(mine, me, self, (a, b) => File.WriteAllText(b, "kaputt")));
            check(why != null && why.Contains("beschädigt") && untouched(), "beschädigte Kopie übernommen: " + why);
            // fremde Datei unter dem Namen der Sicherung: Update bricht ab, die Datei bleibt
            File.WriteAllText(old, "fremd");
            why = Why(() => ApplyAppUpdate(mine, me, self, CopyVia));
            check(why != null && why.Contains("keine ältere Fassung") && File.ReadAllText(old) == "fremd" && File.ReadAllText(self) == "alte exe" && temps(self) == 0, "fremde Sicherung überschrieben: " + why);
            File.Delete(old);
            // eine fremde Datei mit altem Namen bleibt
            File.WriteAllText(self + ".old", "fremd");
            ApplyAppUpdate(mine, me, self, CopyVia);
            check(Sha256Of(self) == Sha256Of(me) && File.ReadAllText(old) == "alte exe" && temps(self) == 0 && File.ReadAllText(self + ".old") == "fremd", "App-Update nicht getauscht");
            // neue Version beendet sich sofort (hier whoami mit unbekanntem Argument): alte exe zurück
            string quick = Path.Combine(tmp, "Schnell.exe");
            File.Copy(Path.Combine(Environment.SystemDirectory, "whoami.exe"), quick);
            File.WriteAllText(BackupOf(quick), "alte exe");
            why = Why(() => StartUpdatedApp(quick));
            check(why != null && why.Contains("gleich nach dem Start") && File.ReadAllText(quick) == "alte exe" && !File.Exists(BackupOf(quick)) && temps(quick) == 0, "sofort beendete neue Version nicht zurückgestellt: " + why);
            // Sicherung fehlt beim Zurückstellen: die neue exe bleibt, eigene Meldung mit Pfad statt „bisherige Version bleibt“
            File.Copy(Path.Combine(Environment.SystemDirectory, "whoami.exe"), quick, true);
            Exception lost = null;
            try { StartUpdatedApp(quick); } catch (Exception e) { lost = e; }
            check(lost is RestoreFailedException && lost.Message.Contains("fehlt") && lost.Message.Contains(BackupOf(quick)) && File.Exists(quick), "fehlende Sicherung: " + (lost == null ? "" : lost.Message));
            // Sicherung gesperrt: die neue exe bleibt an ihrem Platz, die Meldung nennt die Sicherung
            File.WriteAllText(BackupOf(quick), "alte exe");
            lost = null;
            using (new FileStream(BackupOf(quick), FileMode.Open, FileAccess.Read, FileShare.None))
                try { StartUpdatedApp(quick); } catch (Exception e) { lost = e; }
            check(lost is RestoreFailedException && lost.Message.Contains("nicht zurückstellen") && File.Exists(quick) && File.ReadAllText(BackupOf(quick)) == "alte exe" && temps(quick) == 0,
                "gesperrte Sicherung: " + (lost == null ? "" : lost.Message));
            // Tausch gescheitert und an self liegt plötzlich etwas Fremdes: es bleibt, die Sicherung auch
            string foreign = Path.Combine(tmp, "F.exe");
            File.WriteAllText(foreign, "fremd");
            File.WriteAllText(BackupOf(foreign), "alte exe");
            lost = null;
            try { RestoreBackup(foreign, new IOException("Tausch"), false); } catch (Exception e) { lost = e; }
            check(lost is RestoreFailedException && File.ReadAllText(foreign) == "fremd" && File.ReadAllText(BackupOf(foreign)) == "alte exe" && temps(foreign) == 0, "fremde Datei beim Zurückstellen angefasst: " + (lost == null ? "" : lost.Message));
            // Aufräumen nach dem Start: Zwischendateien immer, die Sicherung nur als ältere Fassung dieser App
            string keep = Path.Combine(tmp, "K.exe"), leftover = TempOf(keep, "new");
            File.WriteAllText(BackupOf(keep), "fremd");
            File.Copy(me, leftover);
            RemoveOldSelf(keep, mine.Version);
            check(File.Exists(BackupOf(keep)) && !File.Exists(leftover), "Aufräumen: fremde Sicherung gelöscht oder Zwischendatei geblieben");
            File.Copy(me, BackupOf(keep), true);
            RemoveOldSelf(keep, mine.Version);
            check(File.Exists(BackupOf(keep)), "gleich alte Fassung beim Aufräumen gelöscht");
            RemoveOldSelf(keep, new Version(99, 0, 0, 0));
            check(!File.Exists(BackupOf(keep)), "ältere eigene Fassung nicht aufgeräumt");
        }
        finally { DeleteTestDir(tmp); }
    }
}

// Update gescheitert und die vorige exe ließ sich nicht zurückstellen: die Oberfläche darf dann nicht „bisherige Version bleibt“ sagen
class RestoreFailedException : Exception
{
    public RestoreFailedException(string message) : base(message) { }
}
