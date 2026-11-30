// Spiele aus anderen Launchern und eigenen Bibliotheksordnern. Gelesen werden die Installationseinträge der Launcher,
// nie ihre Programmordner; die Auswertung (Text hinein, Liste heraus) ist vom Lesen getrennt und im Selbsttest geprüft.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

class FoundGame
{
    public string Dir, Name, Launcher;
}

static partial class Core
{
    const StringComparison NoCase = StringComparison.OrdinalIgnoreCase;
    static readonly RegistryView[] Views = { RegistryView.Registry64, RegistryView.Registry32 };
    // liegt eine davon im Ordner (bis 2 Ebenen tief), ist er der Programmordner eines Launchers
    static readonly string[] LauncherExes = { "EpicGamesLauncher.exe", "GalaxyClient.exe", "UbisoftConnect.exe", "upc.exe", "EADesktop.exe",
        "Battle.net.exe", "Battle.net Launcher.exe", "steam.exe" };

    // Vergleichbarer Ordner: voller Pfad, \ statt /, ohne \ am Ende. null bei leerem, relativem oder ungültigem Pfad und bei Laufwerken.
    static string NormDir(string dir)
    {
        if (string.IsNullOrWhiteSpace(dir)) return null;
        dir = dir.Trim().Trim('"').Replace('/', '\\');
        if (!Path.IsPathRooted(dir)) return null;
        try { dir = Path.GetFullPath(dir).TrimEnd('\\'); }
        catch (Exception) { return null; }
        return dir.Length <= 2 ? null : dir;
    }

    static string Val(Dictionary<string, string> d, string key)
    {
        string v;
        return d.TryGetValue(key, out v) ? v : null;
    }

    // Ein Fund aus einem Installationseintrag; null, wenn der Ordner fehlt. Ohne Namen gilt der Ordnername.
    static FoundGame Found(string dir, string name, string launcher)
    {
        dir = NormDir(dir);
        if (dir == null || !Directory.Exists(dir)) return null;
        return new FoundGame { Dir = dir, Name = string.IsNullOrWhiteSpace(name) ? Path.GetFileName(dir) : name.Trim(), Launcher = launcher };
    }

    // Epic: jede .item-Datei im Manifests-Ordner ist JSON mit InstallLocation und DisplayName. null, wenn kein Spiel oder Ordner fehlt.
    public static FoundGame ParseEpicItem(string json)
    {
        Dictionary<string, object> d;
        try { d = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>; }
        catch (Exception) { return null; }
        if (d == null) return null;
        object v;
        // Unreal Engine und Plugins stehen mit eigener Kategorie in derselben Liste
        var cats = d.TryGetValue("AppCategories", out v) ? v as object[] : null;
        if (cats != null && !cats.Any(c => "games".Equals(c as string, NoCase))) return null;
        if (d.TryGetValue("bIsIncompleteInstall", out v) && true.Equals(v)) return null;
        return Found(d.TryGetValue("InstallLocation", out v) ? v as string : null, d.TryGetValue("DisplayName", out v) ? v as string : null, "Epic");
    }

    // Xbox: <Laufwerk>\.GamingRoot ist "RGBX", 4 Bytes (vermutlich die Anzahl), dann Ordner relativ zum Laufwerk als UTF-16 mit NUL dazwischen
    public static List<string> ParseGamingRoot(byte[] bytes, string drive)
    {
        var list = new List<string>();
        if (bytes == null || bytes.Length < 10 || Encoding.ASCII.GetString(bytes, 0, 4) != "RGBX") return list;
        foreach (string p in Encoding.Unicode.GetString(bytes, 8, (bytes.Length - 8) / 2 * 2).Split('\0'))
            if (p.Trim() != "" && p.IndexOfAny(Path.GetInvalidPathChars()) < 0) list.Add(Path.Combine(drive, p.TrimStart('\\')));
        return list;
    }

    // Registry-Einträge (GOG, Ubisoft, Uninstall): Ordner unter dirKey, Name unter nameKey; publisher: nur Einträge dieses Herausgebers
    static List<FoundGame> EntryGames(IEnumerable<Dictionary<string, string>> entries, string dirKey, string nameKey, string launcher, string publisher = null)
    {
        return entries.Where(e => publisher == null || (Val(e, "Publisher") ?? "").StartsWith(publisher, NoCase))
            .Select(e => Found(Val(e, dirKey), nameKey == null ? null : Val(e, nameKey), launcher)).Where(g => g != null).ToList();
    }

    // Unterordner als Spiele (Standard-Bibliotheken ohne Installationseinträge)
    static List<FoundGame> SubfolderGames(string root, string launcher)
    {
        if (!Directory.Exists(root)) return new List<FoundGame>();
        return Directory.GetDirectories(root).Select(d => Found(d, null, launcher)).Where(g => g != null).ToList();
    }

    // Erster nicht leerer Wert von HKLM\<sub> aus der 64- und der 32-Bit-Sicht (WOW6432Node)
    static string LmValue(string sub, string name)
    {
        foreach (var view in Views)
            using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
            using (var k = root.OpenSubKey(sub))
            {
                string v = k == null ? null : k.GetValue(name) as string;
                if (!string.IsNullOrEmpty(v)) return v;
            }
        return null;
    }

    // Unterschlüssel von HKLM\<sub> aus beiden Sichten, je Schlüssel seine Textwerte
    static List<Dictionary<string, string>> LmEntries(string sub)
    {
        var list = new List<Dictionary<string, string>>();
        foreach (var view in Views)
            using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
            using (var k = root.OpenSubKey(sub))
            {
                if (k == null) continue;
                foreach (string name in k.GetSubKeyNames())
                {
                    try
                    {
                        using (var e = k.OpenSubKey(name))
                        {
                            if (e == null) continue;
                            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            foreach (string v in e.GetValueNames()) { var s = e.GetValue(v) as string; if (s != null) d[v] = s; }
                            list.Add(d);
                        }
                    }
                    catch (System.Security.SecurityException) { } // ein gesperrter Eintrag: die übrigen trotzdem lesen
                }
            }
        return list;
    }

    const string UninstallList = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    public static List<FoundGame> EpicGames()
    {
        string data = LmValue(@"SOFTWARE\Epic Games\EpicGamesLauncher", "AppDataPath")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data");
        string dir = Path.Combine(data, "Manifests");
        if (!Directory.Exists(dir)) return new List<FoundGame>();
        Func<string, FoundGame> read = f =>
        {
            try { return ParseEpicItem(File.ReadAllText(f)); }
            catch (IOException) { return null; } // gesperrt: die übrigen Spiele trotzdem finden
        };
        return Directory.GetFiles(dir, "*.item").Select(read).Where(g => g != null).ToList();
    }

    // Auch Offline-Installer von GOG schreiben diese Schlüssel
    public static List<FoundGame> GogGames() { return EntryGames(LmEntries(@"SOFTWARE\GOG.com\Games"), "path", "gameName", "GOG"); }

    public static List<FoundGame> UbisoftGames()
    {
        var list = EntryGames(LmEntries(@"SOFTWARE\Ubisoft\Launcher\Installs"), "InstallDir", null, "Ubisoft");
        // Rückfall: Standardordner games im Launcher-Ordner, nie der Launcher-Ordner selbst
        string launcher = LmValue(@"SOFTWARE\Ubisoft\Launcher", "InstallDir");
        if (launcher != null) list.AddRange(SubfolderGames(Path.Combine(launcher, "games"), "Ubisoft"));
        return list;
    }

    public static List<FoundGame> EaGames()
    {
        var list = EntryGames(LmEntries(UninstallList), "InstallLocation", "DisplayName", "EA", "Electronic Arts");
        list.AddRange(SubfolderGames(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "EA Games"), "EA"));
        return list;
    }

    public static List<FoundGame> BattleNetGames() { return EntryGames(LmEntries(UninstallList), "InstallLocation", "DisplayName", "Battle.net", "Blizzard Entertainment"); }

    // Ältere Installationen unter WindowsApps sind gesperrt und bleiben außen vor
    public static List<FoundGame> XboxGames()
    {
        var list = new List<FoundGame>();
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
        {
            string top = drive.RootDirectory.FullName, file = Path.Combine(top, ".GamingRoot");
            if (!File.Exists(file)) continue;
            foreach (string root in ParseGamingRoot(File.ReadAllBytes(file), top))
                if (Directory.Exists(root))
                    foreach (string d in Directory.GetDirectories(root))
                    {
                        if (Path.GetFileName(d).Equals("GameSave", NoCase)) continue;
                        // die Spieldateien liegen meist in <Spiel>\Content
                        string content = Path.Combine(d, "Content");
                        var g = Found(Directory.Exists(content) ? content : d, Path.GetFileName(d), "Xbox");
                        if (g != null) list.Add(g);
                    }
        }
        return list;
    }

    // Eigener Bibliotheksordner: jeder Unterordner, der DLSS, FSR oder XeSS als Datei mitbringt, ist ein Spiel (all: jeder Unterordner).
    // Kein Laufwerk (Papierkorb und Systemordner wären Spiele) und kein steamapps (eine Bibliothek, kein Spiel).
    public static List<FoundGame> LibraryGames(string folder, bool all = false)
    {
        folder = NormDir(folder);
        if (folder == null) return new List<FoundGame>();
        return SubfolderGames(folder, "Eigene").Where(g => !Path.GetFileName(g.Dir).Equals("steamapps", NoCase) && (all || HasUpscaler(g.Dir))).ToList();
    }

    // gleich oder einer liegt im anderen
    static bool Overlaps(string a, string b)
    {
        return a.Equals(b, NoCase) || a.StartsWith(b + "\\", NoCase) || b.StartsWith(a + "\\", NoCase);
    }

    // Ohne doppelte Ordner (Schreibweise, \ am Ende) und ohne Ordner, die ein bekanntes Spiel enthalten oder in einem liegen.
    // Der erste Fund gewinnt; bekannt sind Spiele der Liste (also auch Steam) und entfernte.
    public static List<FoundGame> MergeGames(IEnumerable<FoundGame> found, ICollection<string> known)
    {
        var taken = known.Select(NormDir).Where(k => k != null).ToList();
        var list = new List<FoundGame>();
        foreach (var f in found)
        {
            string dir = NormDir(f.Dir);
            if (dir == null || taken.Any(k => Overlaps(k, dir))) continue;
            taken.Add(dir);
            list.Add(new FoundGame { Dir = dir, Name = f.Name, Launcher = f.Launcher });
        }
        return list;
    }

    // Programmordner der Launcher laut Registry; ein Fund darf keiner sein und keinen enthalten
    static List<string> LauncherDirs()
    {
        var dirs = new List<string>
        {
            LmValue(@"SOFTWARE\Valve\Steam", "InstallPath"),
            LmValue(@"SOFTWARE\Ubisoft\Launcher", "InstallDir"),
            LmValue(@"SOFTWARE\GOG.com\GalaxyClient\paths", "client"),
            LmValue(@"SOFTWARE\Blizzard Entertainment\Battle.net", "InstallPath"),
            LmValue(@"SOFTWARE\Electronic Arts\EA Desktop", "InstallLocation")
        };
        // Epic: Ordner der Launcher-exe aus dem Protokoll-Symbol "…\EpicGamesLauncher.exe,0"
        var icon = Registry.GetValue(@"HKEY_CLASSES_ROOT\com.epicgames.launcher\DefaultIcon", "", null) as string;
        if (icon != null) dirs.Add(Path.GetDirectoryName(icon.Split(',')[0].Trim('"')));
        return dirs.Select(NormDir).Where(d => d != null).ToList();
    }

    static bool IsLauncherDir(string dir, List<string> launcherDirs)
    {
        return launcherDirs.Any(l => l.Equals(dir, NoCase) || l.StartsWith(dir + "\\", NoCase))
            || Walk(dir, "*.exe", 2).Any(f => LauncherExes.Contains(Path.GetFileName(f), StringComparer.OrdinalIgnoreCase));
    }

    // Alle Quellen außer Steam; wirft nie: Fehler einer Quelle stehen im Log, die übrigen zählen weiter
    public static List<FoundGame> FindLauncherGames(IEnumerable<string> libraries, bool all = false)
    {
        var sources = new List<Tuple<string, Func<List<FoundGame>>>>
        {
            Tuple.Create("Epic", (Func<List<FoundGame>>)EpicGames), Tuple.Create("GOG", (Func<List<FoundGame>>)GogGames),
            Tuple.Create("Ubisoft", (Func<List<FoundGame>>)UbisoftGames), Tuple.Create("EA", (Func<List<FoundGame>>)EaGames),
            Tuple.Create("Battle.net", (Func<List<FoundGame>>)BattleNetGames), Tuple.Create("Xbox", (Func<List<FoundGame>>)XboxGames)
        };
        foreach (string lib in libraries) { string l = lib; sources.Add(Tuple.Create("Bibliotheksordner " + l, (Func<List<FoundGame>>)(() => LibraryGames(l, all)))); }
        var found = new List<FoundGame>();
        foreach (var s in sources)
        {
            try { found.AddRange(s.Item2()); }
            catch (Exception e) { Log("Spielesuche " + s.Item1 + ": " + e.Message); }
        }
        var launcherDirs = new List<string>();
        try { launcherDirs = LauncherDirs(); }
        catch (Exception e) { Log("Spielesuche Launcher-Ordner: " + e.Message); }
        // Steam-Ordner deckt die Steam-Suche ab (EA führt Steam-Käufe auch als Uninstall-Eintrag)
        return MergeGames(found.Where(g => g.Dir.IndexOf(@"\steamapps\", NoCase) < 0 && !IsLauncherDir(g.Dir, launcherDirs)), new string[0]);
    }

    static void LauncherSelfTest(Action<bool, string> check)
    {
        string tmp = Path.Combine(Path.GetTempPath(), "oshub-selftest-" + Guid.NewGuid().ToString("N"));
        string a = Path.Combine(tmp, "Spiel A"), b = Path.Combine(tmp, "Spiel B");
        Directory.CreateDirectory(Path.Combine(a, "bin"));
        Directory.CreateDirectory(b);
        try
        {
            File.WriteAllText(Path.Combine(a, @"bin\nvngx_dlss.dll"), "x");
            File.WriteAllText(Path.Combine(a, "a.exe"), "x");
            File.WriteAllText(Path.Combine(b, "b.exe"), "x");
            var js = new JavaScriptSerializer();
            var epic = ParseEpicItem("{\"DisplayName\":\"Spiel A (Epic)\",\"InstallLocation\":" + js.Serialize(a + "\\") + ",\"AppCategories\":[\"public\",\"games\",\"applications\"]}");
            check(epic != null && epic.Dir == a && epic.Name == "Spiel A (Epic)" && epic.Launcher == "Epic", "Epic-Eintrag nicht gelesen");
            check(ParseEpicItem("{\"DisplayName\":\"X\",\"InstallLocation\":\"\"}") == null && ParseEpicItem("{\"DisplayName\":\"X\"}") == null
                && ParseEpicItem("{\"DisplayName\":") == null && ParseEpicItem("[]") == null
                && ParseEpicItem("{\"InstallLocation\":" + js.Serialize(Path.Combine(tmp, "fehlt")) + "}") == null
                && ParseEpicItem("{\"InstallLocation\":" + js.Serialize(a) + ",\"AppCategories\":[\"engines\"]}") == null, "ungültiger Epic-Eintrag als Spiel");
            // das 28-Byte-Beispiel von C:\.GamingRoot
            var gr = new byte[] { 0x52, 0x47, 0x42, 0x58, 1, 0, 0, 0 }.Concat(Encoding.Unicode.GetBytes("XboxGames\0")).ToArray();
            var roots = ParseGamingRoot(gr, @"C:\");
            check(gr.Length == 28 && roots.Count == 1 && roots[0] == @"C:\XboxGames", ".GamingRoot falsch gelesen");
            check(ParseGamingRoot(new byte[] { 0x52, 0x47, 0x42 }, @"C:\").Count == 0 && ParseGamingRoot(Encoding.ASCII.GetBytes("XXXX\0\0\0\0a\0"), @"C:\").Count == 0,
                "kaputte .GamingRoot gelesen");
            Func<string, string, string, Dictionary<string, string>> entry = (k1, v1, pub) => new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                { { k1, v1 }, { "gameName", "B" }, { "DisplayName", "A" }, { "Publisher", pub } };
            var gog = EntryGames(new[] { entry("path", b.Replace('\\', '/') + "/", ""), entry("path", "", ""), entry("path", Path.Combine(tmp, "fehlt"), "") }, "path", "gameName", "GOG");
            check(gog.Count == 1 && gog[0].Dir == b && gog[0].Name == "B", "GOG-Eintrag falsch gelesen");
            var ubi = EntryGames(new[] { entry("InstallDir", a.Replace('\\', '/') + "/", "") }, "InstallDir", null, "Ubisoft");
            check(ubi.Count == 1 && ubi[0].Dir == a && ubi[0].Name == "Spiel A", "Ubisoft-Eintrag falsch gelesen");
            var ea = EntryGames(new[] { entry("InstallLocation", a, "Electronic Arts, Inc."), entry("InstallLocation", b, "Andere") }, "InstallLocation", "DisplayName", "EA", "Electronic Arts");
            check(ea.Count == 1 && ea[0].Dir == a && ea[0].Name == "A", "Uninstall-Eintrag nach Herausgeber falsch gefiltert");
            var merged = MergeGames(new[]
            {
                new FoundGame { Dir = a + "\\", Name = "A", Launcher = "Epic" },
                new FoundGame { Dir = a.ToUpperInvariant(), Name = "A", Launcher = "GOG" },
                new FoundGame { Dir = @"E:\S\steamapps\common\Spiel", Name = "S", Launcher = "EA" },
                new FoundGame { Dir = @"E:\Games\Neu", Name = "N", Launcher = "Eigene" }
            }, new[] { @"e:\s\SteamApps\common\Spiel\Binaries\Win64\" });
            check(merged.Count == 2 && merged[0].Dir == a && merged[0].Launcher == "Epic" && merged[1].Dir == @"E:\Games\Neu", "doppelte Ordner nicht zusammengeführt");
            Directory.CreateDirectory(Path.Combine(tmp, @"SteamApps\common\S"));
            File.WriteAllText(Path.Combine(tmp, @"SteamApps\common\S\nvngx_dlss.dll"), "x");
            var lib = LibraryGames(tmp + "\\");
            check(LibraryGames(Path.GetPathRoot(tmp)).Count == 0, "Laufwerk als Bibliotheksordner");
            check(lib.Count == 1 && lib[0].Dir == a && lib[0].Launcher == "Eigene", "Bibliotheksordner: Spiel ohne DLL aufgenommen oder Spiel mit DLL fehlt");
            var every = LibraryGames(tmp + "\\", true);
            check(every.Count > lib.Count && every.Any(g => g.Dir == a) && every.All(g => !Path.GetFileName(g.Dir).Equals("steamapps", NoCase)), "Bibliotheksordner: Spiele ohne DLL fehlen trotz allGames");
            check(IsLauncherDir(tmp, new List<string> { Path.Combine(tmp, @"Launcher\Portal\Binaries\Win64") }) && !IsLauncherDir(a, new List<string> { tmp })
                && !IsLauncherDir(b, new List<string>()), "Launcher-Programmordner falsch erkannt");
            File.WriteAllText(Path.Combine(b, "Battle.net Launcher.exe"), "x");
            check(IsLauncherDir(b, new List<string>()), "Launcher-exe nicht erkannt");
            check(NormDir(@"C:\") == null && NormDir("") == null && NormDir(@"relativ\x") == null, "Laufwerk oder relativer Pfad als Ordner");
        }
        finally { DeleteTestDir(tmp); }
    }
}
