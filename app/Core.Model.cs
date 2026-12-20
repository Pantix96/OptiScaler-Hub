// Modell-Datei für Neural Rendering (nvngx_dlssnr.dll): bekannte Fassungen an der SHA-256, NVIDIA-Originale auch an der Signatur.
// Geladen wird sie aus den Releases von janblade/dlssnr-runtimes, nur nach dieser Prüfung.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

// Eine zulässige Fassung; Size 0 = Größe unbekannt, dann zählt nur die Prüfsumme.
class ModelVersion
{
    public string Id, Sha, LabelDe, LabelEn, CardsDe, CardsEn;
    public string Zip; // Paket (Asset-Name) in dlssnr-runtimes, aus dem die App diese Fassung lädt; null = nicht zu laden
    public long Size;
    // Label und Cards folgen der Sprache; ohne englische Fassung gilt die deutsche (Selbsttest)
    public string Label { get { return Lang.En && LabelEn != null ? LabelEn : LabelDe; } set { LabelDe = value; } }
    public string Cards { get { return Lang.En && CardsEn != null ? CardsEn : CardsDe; } set { CardsDe = value; } }
}

// Vorrat je Fassung unter Dir\<Kennung>\nvngx_dlssnr.dll, Merkzettel und eigene Wahl in Dir; der Selbsttest setzt kleine Temp-Dateien ein.
class Model
{
    public string Dir, Gpu, Gen; // Gen wie FgProbe.Gen: RTX50, RTX40, RTX30, RTX20, AMD, Intel oder leer
    public ModelVersion[] Versions;
    public Action<string, string> Copy; // nur im Selbsttest gesetzt: Kopierschritt von Adopt, z. B. eine verfälschte Kopie
}

static partial class Core
{
    const string ModelName = "nvngx_dlssnr.dll";
    // Eine neue veränderte Fassung wird nur durch einen neuen Eintrag freigegeben, nach Prüfung. Neuere NVIDIA-Originale
    // nimmt die App ohne Eintrag an, wenn die Signatur von NVIDIA gültig ist (FetchModel); sie stehen dann in SignedList.
    static readonly ModelVersion[] ModelVersions =
    {
        new ModelVersion { Id = "310.9.16-nvidia", Label = "NVIDIA-Original 310.9.16", LabelEn = "NVIDIA original 310.9.16", Cards = "RTX 50", Sha = "2BC19BC09A7B89DD44F73E2AC0108FCC586E2154BDD0830F242F4F040E28789F", Size = 266424944, Zip = "nvngx_dlssnr_310.9.16-nvidia.zip" },
        new ModelVersion { Id = "310.8-nvidia", Label = "NVIDIA-Original 310.8", LabelEn = "NVIDIA original 310.8", Cards = "RTX 50", Sha = "E16BCF15E16E13F527491CDF7845B2FE6521A738D8F7C9C721866A8496E1FC8E" },
        new ModelVersion { Id = "310.8-mod", Label = "veränderte Fassung 310.8", LabelEn = "Modified version 310.8", Cards = "RTX 20, 30 und 40", CardsEn = "RTX 20, 30 and 40", Sha = "E67DEE209320CDAFE0E93E45675D7AA34323A53ACC57A72B2E40A181581C989A" },
        new ModelVersion { Id = "310.9.16", Label = "veränderte Fassung 310.9.16", LabelEn = "Modified version 310.9.16", Cards = "RTX 20, 30 und 40, ersatzweise RTX 50", CardsEn = "RTX 20, 30 and 40, RTX 50 as a fallback", Sha = "CDFA6C1EC784867182164C7836F324F087B5C9F374D0C9FE46F54999FEABF3ED", Size = 276162560, Zip = "nvngx_dlssnr_310.9.16-shortfuse.zip" },
    };
    public static string ModelUnchecked { get { return Lang.T("Modell-Datei nicht geprüft", "Model file not checked"); } }
    static string ModelHint { get { return Lang.T("Modell-Datei in den Einstellungen laden oder wählen", "Download or choose the model file in Settings"); } }
    const string SignedList = "nvidia-signiert.txt"; // im Vorrat: „Kennung Prüfsumme Größe“ je geprüftem NVIDIA-Original ohne festen Eintrag
    const long MaxModelSize = 1L << 30; // größer ist keine Modell-Datei (310.9.16: 276 MB); gilt auch für die ZIP vor dem Download
    const string RejectedList = "abgelehnt.sha256"; // im Vorrat: SHA-256 von ZIPs, deren Inhalt die Prüfung nicht bestand; nicht erneut laden
    static volatile string modelFetchFailed; // Grund, warum vor der letzten Installation nichts geladen wurde; ersetzt den Hinweis in der Meldung
    static readonly object ModelLock = new object(); // ein Download zur Zeit: Installation und Einstellungen können zugleich laden
    static readonly Regex NvidiaZip = new Regex(@"^nvngx_dlssnr_(\d+(?:\.\d+)+)-nvidia\.zip$", RegexOptions.IgnoreCase); // NVIDIA-Original <Version>
    public static readonly Source Runtimes = new Source { Key = "dlssnr", Name = "dlssnr-runtimes", Repo = "janblade/dlssnr-runtimes", Asset = new Regex(@"^nvngx_dlssnr_.+\.zip$", RegexOptions.IgnoreCase) };

    static Model PinnedModel()
    {
        var m = new Model { Dir = Path.Combine(Home, "modell"), Versions = ModelVersions };
        StrongestGpu(out m.Gpu, out m.Gen);
        AddSigned(m);
        return m;
    }

    // Geprüfte NVIDIA-Originale aus SignedList als Fassungen dazu; Kennung nur „Version-nvidia“, sie ist auch ein Ordnername
    static void AddSigned(Model m)
    {
        string list = Path.Combine(m.Dir, SignedList);
        if (!File.Exists(list)) return;
        var add = new List<ModelVersion>();
        foreach (string line in File.ReadAllLines(list))
        {
            string[] p = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            long size;
            if (p.Length < 3 || !Regex.IsMatch(p[0], @"^\d+(\.\d+)+-nvidia$") || !Regex.IsMatch(p[1], "^[0-9A-Fa-f]{64}$") || !long.TryParse(p[2], out size)
                || m.Versions.Concat(add).Any(v => v.Id == p[0])) continue;
            string ver = p[0].Substring(0, p[0].Length - "-nvidia".Length);
            add.Add(new ModelVersion { Id = p[0], Label = "NVIDIA-Original " + ver, LabelEn = "NVIDIA original " + ver, Cards = "RTX 50", Sha = p[1], Size = size });
        }
        m.Versions = m.Versions.Concat(add).ToArray();
    }

    static bool IsRtx(string gen) { return gen == "RTX50" || gen == "RTX40" || gen == "RTX30" || gen == "RTX20"; }

    static string StoreFile(Model m, ModelVersion v) { return Path.Combine(m.Dir, v.Id, ModelName); }

    // Prüfsumme mit Merkzettel neben dem Vorrat: je Pfad, Größe und Änderungszeit wird eine Datei nur einmal gelesen.
    // shortcut: der Merkzettel wächst um eine Zeile je neuer Datei; erst kürzen, wenn er spürbar groß wird.
    static string ModelHash(Model m, string file)
    {
        var i = new FileInfo(file);
        string key = i.FullName + "|" + i.Length + "|" + i.LastWriteTimeUtc.Ticks + "|";
        string memo = Path.Combine(m.Dir, "pruefsummen.txt");
        string hit = File.Exists(memo) ? File.ReadLines(memo).FirstOrDefault(l => l.StartsWith(key, StringComparison.OrdinalIgnoreCase)) : null;
        if (hit != null) return hit.Substring(key.Length);
        string sha = Sha256Of(file);
        Directory.CreateDirectory(m.Dir);
        File.AppendAllLines(memo, new[] { key + sha });
        return sha;
    }

    // Welche bekannte Fassung die Datei ist, sonst null. Größe zuerst, wo bekannt; fresh: ohne Merkzettel gelesen.
    static ModelVersion KnownModel(Model m, string file, bool fresh)
    {
        if (!File.Exists(file)) return null;
        long length = new FileInfo(file).Length;
        var fit = m.Versions.Where(v => v.Size == 0 || v.Size == length).ToList();
        if (fit.Count == 0) return null;
        string sha = fresh ? Sha256Of(file) : ModelHash(m, file);
        return fit.FirstOrDefault(v => string.Equals(v.Sha, sha, StringComparison.OrdinalIgnoreCase));
    }

    static bool StoreHas(Model m, ModelVersion v) { return KnownModel(m, StoreFile(m, v), false) == v; }

    // Einziger Weg in den Vorrat: Kopie nach .tmp, die KOPIE frisch prüfen, nur eine bekannte Fassung per File.Move übernehmen.
    // Wirft mit dem Grund; eine .tmp bleibt nie liegen, eine bekannte Datei im Vorrat wird nie gelöscht.
    static ModelVersion Adopt(Model m, string from)
    {
        Directory.CreateDirectory(m.Dir);
        // Reste abgebrochener Läufe; die Erstellungszeit, weil File.Copy die Änderungszeit der Quelle übernimmt
        foreach (string old in Directory.GetFiles(m.Dir, ModelName + ".*.tmp").Where(f => File.GetCreationTimeUtc(f) < DateTime.UtcNow.AddDays(-1)))
        {
            try { File.Delete(old); } catch (Exception e) { Log("Alte Kopie im Vorrat nicht gelöscht: " + old + ": " + e.Message); }
        }
        // shortcut: die Fassung steht erst nach dem Prüfen fest, darum liegt die .tmp in Dir statt im Fassungsordner (gleiches Laufwerk, Move bleibt ein Umbenennen)
        // eigener Name je Lauf: ein zweiter Lauf (Einstellungen und Installation zugleich) überschreibt die Kopie nicht zwischen Prüfen und Move
        string tmp = Path.Combine(m.Dir, ModelName + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            if (m.Copy != null) m.Copy(from, tmp);
            else File.Copy(from, tmp, true);
            var v = KnownModel(m, tmp, true);
            if (v == null) throw new Exception(Lang.T("Prüfsumme von {0} passt zu keiner bekannten Fassung, nicht übernommen", "Checksum of {0} matches no known version, not adopted", from));
            string to = StoreFile(m, v);
            var there = KnownModel(m, to, false);
            if (there == v) return v;
            if (there == null && File.Exists(to)) File.Delete(to); // unbekannte Datei im Fassungsordner
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            File.Move(tmp, to);
            return v;
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }

    // Alter Vorrat (eine Datei direkt in Dir): eine bekannte Fassung zieht in ihren Ordner, eine unbekannte bleibt liegen.
    static void MoveOldStore(Model m)
    {
        string old = Path.Combine(m.Dir, ModelName);
        try
        {
            // frisch gelesen: eine andere Datei mit gleicher Größe und Änderungszeit trifft sonst den Eintrag im Merkzettel
            var v = KnownModel(m, old, true);
            if (v == null || File.Exists(StoreFile(m, v))) return;
            Directory.CreateDirectory(Path.GetDirectoryName(StoreFile(m, v)));
            File.Move(old, StoreFile(m, v));
        }
        catch (Exception e) { Log("Alter Vorrat " + old + ": " + e.Message); }
    }

    // Fassungen für diese Karte, neueste zuerst; ohne erkannte RTX-Karte nur die zuletzt gewählte, sonst keine.
    // RTX 50: alle NVIDIA-Originale, ersatzweise die veränderte 310.9.16 (verhält sich dort laut F5 wie das Original).
    static ModelVersion[] Wanted(Model m)
    {
        string choice = Path.Combine(m.Dir, "gewaehlt.txt");
        string[] ids = m.Gen == "RTX50" ? m.Versions.Where(v => v.Id.EndsWith("-nvidia")).OrderByDescending(v => ToVersion(v.Id)).Select(v => v.Id).Concat(new[] { "310.9.16" }).ToArray()
            : IsRtx(m.Gen) ? new[] { "310.9.16", "310.8-mod" }
            : File.Exists(choice) ? new[] { File.ReadAllText(choice).Trim() } : new string[0];
        return ids.Select(id => m.Versions.FirstOrDefault(v => v.Id == id)).Where(v => v != null).ToArray();
    }

    // Nach einer Installation: Zeile für die Zusammenfassung oder null. Scheitert nie, die Installation ist schon fertig.
    static string ModelStep(Model m, string dir, IEnumerable<string> others)
    {
        try
        {
            MoveOldStore(m);
            return ModelForF5(m, dir, others);
        }
        catch (Exception e)
        {
            Log("Modell-Datei in " + dir + ": " + e);
            return (File.Exists(Path.Combine(dir, ModelName)) ? ModelUnchecked : DlssnrMissing) + ": " + e.Message;
        }
    }

    // F5 liefert keine Modell-Datei: aus dem Vorrat oder aus einem anderen Spiel der Liste. Eine vorhandene wird nie ausgetauscht.
    static string ModelForF5(Model m, string dir, IEnumerable<string> others)
    {
        string file = Path.Combine(dir, ModelName);
        if (File.Exists(file))
        {
            var have = KnownModel(m, file, false);
            if (have == null) return Lang.T("andere Fassung von {0} vorhanden, nicht ersetzt", "another version of {0} is present, not replaced", ModelName);
            // geprüft und bekannt: ein Fehler ab hier betrifft nur den Vorrat, nicht die Datei im Spiel
            try { if (!StoreHas(m, have)) Adopt(m, file); }
            catch (Exception e)
            {
                Log("Modell-Datei " + file + " nicht in den Vorrat: " + e);
                return Lang.T("bekannte {0} ({1}) nicht in den Vorrat übernommen: {2}", "known {0} ({1}) not added to the model store: {2}", ModelName, have.Label, e.Message);
            }
            return null;
        }
        var want = Wanted(m);
        if (want.Length == 0) return DlssnrMissing + Lang.T(": Grafikkarte nicht erkannt, ", ": graphics card not detected, ") + (modelFetchFailed ?? ModelHint);
        var use = want.FirstOrDefault(v => StoreHas(m, v));
        if (use == null)
        {
            string self = Path.GetFullPath(dir).TrimEnd('\\');
            foreach (string d in others.Where(d => !string.Equals(Path.GetFullPath(d).TrimEnd('\\'), self, StringComparison.OrdinalIgnoreCase)))
            {
                string f = Path.Combine(d, ModelName);
                if (!File.Exists(f)) continue;
                // eine unlesbare oder fremde Datei zählt nur nicht; jede bekannte Fassung kommt in den Vorrat
                try { Adopt(m, f); }
                catch (Exception e) { Log("Modell-Datei " + f + ": " + e.Message); }
                if (StoreHas(m, want[0])) break;
            }
            use = want.FirstOrDefault(v => StoreHas(m, v));
            if (use == null) return DlssnrMissing + Lang.T(": keine passende Fassung im Vorrat oder in einem anderen Spiel, ", ": no matching version in the model store or in another game, ") + (modelFetchFailed ?? ModelHint);
        }
        CopyVia(StoreFile(m, use), file);
        string done = Lang.T("Modell-Datei {0} eingesetzt ({1})", "Model file {0} installed ({1})", ModelName, use.Label);
        // in die Dateiliste: die Deinstallation von F5 entfernt sie mit (vorher kommt sie in den Vorrat, ModelRescue)
        try { File.AppendAllLines(Path.Combine(dir, Manifest), new[] { "modelSha=" + use.Sha, "file=" + ModelName }); }
        catch (Exception e)
        {
            Log("Dateiliste in " + dir + ": " + e);
            return done + Lang.T(", aber nicht in die Dateiliste eingetragen: ", ", but not added to the file list: ") + e.Message;
        }
        return done;
    }

    // über eine Temp-Datei: ein Abbruch hinterlässt nie eine halbe Datei unter dem Zielnamen
    static void CopyVia(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to));
        string tmp = to + ".tmp";
        try
        {
            File.Copy(from, tmp, true);
            File.Move(tmp, to);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }

    // Vor der Deinstallation von F5: eine bekannte Fassung im Spielordner, die im Vorrat fehlt, kommt erst dorthin. Sie ist nirgends zu laden.
    static string ModelRescue(Model m, string dir)
    {
        MoveOldStore(m);
        string file = Path.Combine(dir, ModelName);
        var v = KnownModel(m, file, true);
        if (v == null) return null;
        if (!StoreHas(m, v)) Adopt(m, file);
        return v.Sha;
    }

    // Datei, die der Nutzer in den Einstellungen wählt: geprüft in den Vorrat, gilt danach bei nicht erkannter Karte. Wirft mit dem Grund.
    public static string PickModel(string file) { return PickModel(PinnedModel(), file); }

    static string PickModel(Model m, string file)
    {
        MoveOldStore(m);
        var v = Adopt(m, file);
        File.WriteAllText(Path.Combine(m.Dir, "gewaehlt.txt"), v.Id);
        return Lang.T("{0} erkannt (für {1}) und in den Vorrat übernommen", "{0} detected (for {1}) and added to the model store", v.Label, v.Cards);
    }

    // Paket in dlssnr-runtimes für diese Karte (ein Release je Paket, AddRelease), null = keins. RTX 50: das neueste
    // NVIDIA-Original (nvngx_dlssnr_<Version>-nvidia.zip), RTX 20/30/40: die neueste veränderte Fassung mit festem Eintrag.
    // id = Kennung der Fassung, die das Paket liefern soll.
    static Release ModelRelease(Model m, IEnumerable<Release> rels, out string id)
    {
        id = null;
        var offered = rels.Where(r => r.Url != null && r.Name != null).ToList();
        if (m.Gen == "RTX50")
        {
            var best = offered.Select(r => new { r, v = NvidiaZip.Match(r.Name) }).Where(x => x.v.Success)
                .OrderByDescending(x => ToVersion(x.v.Groups[1].Value)).FirstOrDefault();
            if (best == null) return null;
            id = best.v.Groups[1].Value + "-nvidia";
            return best.r;
        }
        if (!IsRtx(m.Gen)) return null;
        foreach (var v in Wanted(m).Where(v => v.Zip != null))
        {
            var r = offered.FirstOrDefault(x => string.Equals(x.Name, v.Zip, StringComparison.OrdinalIgnoreCase));
            if (r != null) { id = v.Id; return r; }
        }
        return null;
    }

    // Holt die neueste passende Fassung in den Vorrat. Meldung für den Nutzer; wirft mit dem Grund.
    // download: lädt das Release und liefert den Pfad zur ZIP (GetPackage prüft sie gegen die Prüfsumme von GitHub).
    static string FetchModel(Model m, IEnumerable<Release> rels, Func<Release, string> download)
    {
        if (!IsRtx(m.Gen)) return Lang.T("Keine NVIDIA-RTX-Karte erkannt: die App lädt keine Modell-Datei. Bei Bedarf selbst wählen.", "No NVIDIA RTX card detected: the app downloads no model file. Choose one yourself if needed.");
        string id;
        Release rel = ModelRelease(m, rels, out id);
        if (rel == null) throw new Exception(Lang.T("dlssnr-runtimes bietet keine passende Modell-Datei für {0} an.", "dlssnr-runtimes offers no matching model file for {0}.", m.Gpu));
        var have = m.Versions.FirstOrDefault(v => v.Id == id);
        if (have != null && StoreHas(m, have)) return Lang.T("Neueste passende Modell-Datei liegt schon im Vorrat: {0}", "The newest matching model file is already in the model store: {0}", have.Label);
        if (rel.Size > MaxModelSize) throw new Exception(Lang.T("{0} ist zu groß für eine Modell-Datei. Nicht geladen.", "{0} is too large for a model file. Not downloaded.", rel.Name));
        string rejected = Path.Combine(m.Dir, RejectedList);
        // sonst lädt jede Installation dasselbe abgelehnte Paket erneut; ein ersetztes Release (andere Prüfsumme) wird wieder geprüft
        if (!string.IsNullOrEmpty(rel.Sha256) && File.Exists(rejected) && File.ReadLines(rejected).Any(l => string.Equals(l.Trim(), rel.Sha256, StringComparison.OrdinalIgnoreCase)))
            throw new Exception(Lang.T("{0} hat die Prüfung schon einmal nicht bestanden. Nicht erneut geladen.", "{0} already failed the check once. Not downloaded again.", rel.Name));
        string zip = download(rel);
        try
        {
            var v = AdoptZip(m, zip, id);
            return Lang.T("{0} aus dlssnr-runtimes geladen, geprüft und in den Vorrat übernommen", "{0} downloaded from dlssnr-runtimes, checked and added to the model store", v.Label);
        }
        catch (InvalidDataException)
        {
            // nur Inhaltsfehler merken, keine Lese- oder Netzfehler
            if (!string.IsNullOrEmpty(rel.Sha256)) File.AppendAllLines(rejected, new[] { rel.Sha256.ToLowerInvariant() });
            throw;
        }
        finally
        {
            // die ZIP wird nicht mehr gebraucht, die geprüfte Datei liegt im Vorrat
            try { File.Delete(zip); } catch (Exception e) { Log("Modell-ZIP nicht gelöscht: " + zip + ": " + e.Message); }
        }
    }

    // Packt genau eine nvngx_dlssnr.dll aus und prüft sie: bekannte Prüfsumme oder, nur für id „…-nvidia“, gültige NVIDIA-Signatur
    // mit passender Dateiversion. Erst dann über Adopt in den Vorrat. Wirft mit dem Grund; nichts Ungeprüftes bleibt liegen.
    static ModelVersion AdoptZip(Model m, string zip, string id)
    {
        Directory.CreateDirectory(m.Dir);
        // Name wie bei Adopt: Reste räumt Adopt nach einem Tag weg
        string tmp = Path.Combine(m.Dir, ModelName + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var z = ZipFile.OpenRead(zip))
            {
                var hits = z.Entries.Where(e => string.Equals(e.Name, ModelName, StringComparison.OrdinalIgnoreCase)).ToList();
                if (hits.Count != 1) throw new InvalidDataException(Lang.T("Das Paket enthält nicht genau eine {0}. Nichts übernommen.", "The package does not contain exactly one {0}. Nothing adopted.", ModelName));
                if (hits[0].Length > MaxModelSize) throw new InvalidDataException(Lang.T("{0} im Paket ist zu groß. Nichts übernommen.", "{0} in the package is too large. Nothing adopted.", ModelName));
                // eigener Pfad statt Name aus dem Paket: kein Ordner aus der ZIP kann den Ziel-Ordner verlassen
                using (var input = hits[0].Open())
                using (var output = File.Create(tmp))
                {
                    var buf = new byte[1 << 20];
                    long total = 0;
                    int n;
                    while ((n = input.Read(buf, 0, buf.Length)) > 0)
                    {
                        total += n;
                        if (total > MaxModelSize) throw new InvalidDataException(Lang.T("{0} im Paket ist zu groß. Nichts übernommen.", "{0} in the package is too large. Nothing adopted.", ModelName));
                        output.Write(buf, 0, n);
                    }
                }
            }
            if (KnownModel(m, tmp, true) == null)
            {
                if (!id.EndsWith("-nvidia")) throw new InvalidDataException(Lang.T("Prüfsumme der geladenen {0} passt zu keiner bekannten Fassung. Nichts übernommen.", "Checksum of the downloaded {0} matches no known version. Nothing adopted.", ModelName));
                string why = CheckSignature(tmp, "DLSS", true);
                if (why != null) throw new InvalidDataException(Lang.T("Geladene {0}: {1}. Nichts übernommen.", "Downloaded {0}: {1}. Nothing adopted.", ModelName, why));
                // eine andere signierte NVIDIA-DLL unter diesem Namen oder eine ältere unter neuem Paketnamen: ablehnen.
                // 310.9.16 trägt InternalName „DLSSNR“ und FileVersion „310,9,16,0“ (Kommas), darum die Zahlenfelder
                var info = FileVersionInfo.GetVersionInfo(tmp);
                var fileVer = new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart);
                string ver = id.Substring(0, id.Length - "-nvidia".Length);
                if (!string.Equals(info.InternalName, "DLSSNR", StringComparison.OrdinalIgnoreCase) || fileVer != ToVersion(ver))
                    throw new InvalidDataException(Lang.T("Geladene {0} ist laut Dateiangaben {1} {2}, erwartet DLSSNR {3}. Nichts übernommen.", "Downloaded {0} is {1} {2} according to its file details, expected DLSSNR {3}. Nothing adopted.", ModelName, info.InternalName, fileVer, ver));
                File.AppendAllLines(Path.Combine(m.Dir, SignedList), new[] { id + " " + Sha256Of(tmp) + " " + new FileInfo(tmp).Length });
                AddSigned(m);
            }
            var v = Adopt(m, tmp);
            // sonst lädt jede Installation dasselbe Release erneut
            if (v.Id != id) throw new InvalidDataException(Lang.T("Das Release enthält {0} statt der erwarteten Fassung; in den Vorrat übernommen, aber nicht als neueste.", "The release contains {0} instead of the expected version; added to the model store, but not as the newest.", v.Label));
            return v;
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }

    // Für den Knopf in den Einstellungen und vor Installationen: eine GitHub-Abfrage, ein Download nur, wenn die Fassung im Vorrat fehlt.
    public static string FetchModel(Action<double> progress, CancellationToken cancel = default(CancellationToken))
    {
        // abbrechbar warten: lädt gerade der Knopf in den Einstellungen, soll Abbrechen der Installation trotzdem wirken
        while (!Monitor.TryEnter(ModelLock, 500)) cancel.ThrowIfCancellationRequested();
        try
        {
            var m = PinnedModel();
            MoveOldStore(m);
            if (!IsRtx(m.Gen)) return FetchModel(m, new Release[0], null);
            // shortcut: nur die neuesten 100 Releases; das Repo enthält nur Modell-Dateien, erst bei mehr Releases auch ältere Seiten lesen
            var rels = new List<Release>();
            foreach (var r in GitHub<List<Dictionary<string, object>>>(Runtimes.Repo + "/releases?per_page=100")
                .Where(r => !true.Equals(r.ContainsKey("prerelease") ? r["prerelease"] : null)))
                AddRelease(rels, r);
            return FetchModel(m, rels, r => GetPackage(r, progress, cancel));
        }
        finally { Monitor.Exit(ModelLock); }
    }

    // Ein Release enthält mehrere Pakete (je Fassung eine ZIP): je passendes Paket ein Release mit genau diesem Paket.
    // Ein unlesbares Paket (etwa eine Versionszahl über Int32 im Namen) darf die Suche nicht abbrechen und nur sich selbst kosten.
    static void AddRelease(List<Release> rels, Dictionary<string, object> r)
    {
        IEnumerable<object> assets;
        try { assets = ((System.Collections.IEnumerable)r["assets"]).Cast<object>().ToList(); }
        catch (Exception e) { Log("dlssnr-runtimes: Release übersprungen: " + e.Message); return; }
        foreach (object o in assets)
        {
            try
            {
                var a = (Dictionary<string, object>)o;
                string name = (string)a["name"];
                if (!Runtimes.Asset.IsMatch(name)) continue;
                var nv = NvidiaZip.Match(name);
                if (nv.Success) ToVersion(nv.Groups[1].Value); // wirft bei unlesbarer Version, ModelRelease sortiert danach ungeschützt
                var one = new Dictionary<string, object>(r);
                one["assets"] = new[] { a };
                rels.Add(ParseRelease(Runtimes, one));
            }
            catch (Exception e) { Log("dlssnr-runtimes: Paket übersprungen: " + e.Message); }
        }
    }

    // Vor einer F5-Installation: nur wenn einem der Ordner die Modell-Datei fehlt. null = nichts zu tun oder erledigt,
    // sonst der Grund, warum nichts geladen wurde. Wirft nur bei Abbruch; ohne Netz greift danach der Vorrat wie bisher.
    public static string ModelBeforeInstall(IEnumerable<string> dirs, Action<double> progress, CancellationToken cancel = default(CancellationToken))
    {
        if (dirs.All(d => File.Exists(Path.Combine(d, ModelName)))) return null;
        modelFetchFailed = null;
        try
        {
            string note = FetchModel(progress, cancel);
            Log("Modell-Datei vor der Installation: " + note);
            return null;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception e)
        {
            Log("Modell-Datei vor der Installation nicht geladen: " + e);
            // steht danach in der Meldung jedes Spiels, dem die Modell-Datei fehlt
            modelFetchFailed = Lang.T("aus dlssnr-runtimes nicht geladen: ", "not downloaded from dlssnr-runtimes: ") + e.Message.TrimEnd('.') + Lang.T("; in den Einstellungen laden oder wählen", "; download or choose it in Settings");
            return Lang.T("Modell-Datei nicht geladen: ", "Model file not downloaded: ") + e.Message;
        }
    }

    // Für die Einstellungen: je Fassung, ob sie im Vorrat liegt, dazu die erkannte Grafikkarte und was F5 bekommt.
    public static string ModelStatus()
    {
        var m = PinnedModel();
        MoveOldStore(m);
        var lines = m.Versions.Select(v => Lang.T("{0} (für {1}): ", "{0} (for {1}): ", v.Label, v.Cards) + (StoreHas(m, v) ? Lang.T("im Vorrat", "in the model store") : Lang.T("nicht im Vorrat", "not in the model store"))).ToList();
        var want = Wanted(m);
        lines.Add(Lang.T("Grafikkarte: ", "Graphics card: ") + (m.Gpu == "" ? Lang.T("nicht erkannt", "not detected") : m.Gpu) + ". "
            + (want.Length > 0 ? Lang.T("F5 bekommt ", "F5 gets ") + string.Join(Lang.T(", ersatzweise ", ", as a fallback "), want.Select(v => v.Label)) + "." : Lang.T("Grafikkarte nicht erkannt, Modell-Datei wählen.", "Graphics card not detected, choose a model file.")));
        return string.Join("\n", lines);
    }

    static void ModelSelfTest(Action<bool, string> check)
    {
        string tmp = Path.Combine(Path.GetTempPath(), "oshub-selftest-model-" + Guid.NewGuid().ToString("N"));
        string nv = Path.Combine(tmp, "a.bin"), mod = Path.Combine(tmp, "b.bin"), old = Path.Combine(tmp, "c.bin"), bad = Path.Combine(tmp, "x.bin");
        string game = Path.Combine(tmp, "spiel"), other = Path.Combine(tmp, "anderes");
        Directory.CreateDirectory(game);
        Directory.CreateDirectory(other);
        try
        {
            File.WriteAllText(nv, "Fassung A");
            File.WriteAllText(mod, "Fassung B");
            File.WriteAllText(old, "Fassung C");
            File.WriteAllText(bad, "Fassung X"); // gleiche Länge wie C, andere Prüfsumme
            // die Dateien haben oft dieselbe Änderungszeit; sonst antwortet für eine Kopie am selben Pfad der Merkzettel
            int age = 0;
            foreach (string f in new[] { nv, mod, old, bad }) File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddDays(--age));
            var m = new Model
            {
                Dir = Path.Combine(tmp, "home", "modell"), Gpu = "Test", Gen = "",
                Versions = new[]
                {
                    new ModelVersion { Id = "310.8-nvidia", Label = "A", Cards = "RTX 50", Sha = Sha256Of(nv) },
                    new ModelVersion { Id = "310.8-mod", Label = "B", Cards = "RTX 20, 30 und 40", Sha = Sha256Of(mod) },
                    new ModelVersion { Id = "310.9.16", Label = "C", Cards = "alle", Sha = Sha256Of(old), Size = new FileInfo(old).Length },
                }
            };
            Func<string, ModelVersion> V = id => m.Versions.First(v => v.Id == id);
            Func<string, string> Store = id => StoreFile(m, V(id));
            Func<string> Step = () => ModelStep(m, game, new[] { game, other });
            Func<string, string> Want = gen => { m.Gen = gen; return string.Join(",", Wanted(m).Select(v => v.Id)); };
            string mf = Path.Combine(game, Manifest), target = Path.Combine(game, ModelName);
            File.WriteAllText(mf, "api=DX12\r\n");

            // 1. Wahl nach Grafikkarte; AMD, Intel und nicht erkannte Karten bekommen ohne eigene Wahl nichts
            check(Want("RTX50") == "310.8-nvidia,310.9.16" && Want("RTX40") == "310.9.16,310.8-mod" && Want("RTX30") == "310.9.16,310.8-mod"
                && Want("RTX20") == "310.9.16,310.8-mod" && Want("AMD") == "" && Want("") == "", "Wahl nach Grafikkarte");
            string note = Step();
            check(note.StartsWith(DlssnrMissing) && note.Contains("Grafikkarte nicht erkannt") && !File.Exists(target), "Karte unbekannt: " + note);
            // 2. Prüfen nach der Kopie: eine falsche Datei wird abgelehnt, keine .tmp, nichts im Vorrat, keine Wahl gemerkt
            string why = null;
            try { PickModel(m, bad); } catch (Exception e) { why = e.Message; }
            check(why != null && why.Contains("keiner bekannten Fassung") && !Directory.GetFiles(m.Dir, "*.tmp", SearchOption.AllDirectories).Any()
                && !m.Versions.Any(v => File.Exists(StoreFile(m, v))) && Want("") == "", "falsche Datei übernommen: " + why);
            // Prüfen der KOPIE: die Quelle ist bekannt, die Kopie verfälscht; wer die Quelle hasht, übernimmt die falsche Datei
            m.Copy = (from, to) => File.Copy(bad, to, true);
            why = null;
            try { PickModel(m, mod); } catch (Exception e) { why = e.Message; }
            m.Copy = null;
            check(why != null && why.Contains("keiner bekannten Fassung") && !m.Versions.Any(v => File.Exists(StoreFile(m, v))), "verfälschte Kopie übernommen: " + why);
            // 3. eigene Wahl gilt bei nicht erkannter Karte; dabei gehen Reste alter Läufe (älter als ein Tag), ein laufender Rest bleibt
            string staleTmp = Path.Combine(m.Dir, ModelName + ".alt.tmp"), freshTmp = Path.Combine(m.Dir, ModelName + ".neu.tmp");
            File.WriteAllText(staleTmp, "x");
            File.WriteAllText(freshTmp, "x");
            File.SetCreationTimeUtc(staleTmp, DateTime.UtcNow.AddDays(-2));
            note = PickModel(m, mod);
            check(note.StartsWith("B erkannt") && Sha256Of(Store("310.8-mod")) == V("310.8-mod").Sha && Want("") == "310.8-mod", "Wahl: " + note);
            check(!File.Exists(staleTmp) && File.Exists(freshTmp), "alte Kopien im Vorrat falsch aufgeräumt");
            File.Delete(freshTmp);
            note = Step();
            check(note.Contains("eingesetzt") && Sha256Of(target) == V("310.8-mod").Sha && File.ReadAllLines(mf).Contains("file=" + ModelName), "Wahl eingesetzt: " + note);
            // 4. bekannte Datei im Spiel bleibt, auch wenn sie nicht zur Karte passt; fehlt sie im Vorrat, kommt eine Kopie hinein
            File.Delete(Store("310.8-mod"));
            m.Gen = "RTX50";
            note = Step();
            check(note == null && Sha256Of(target) == V("310.8-mod").Sha && Sha256Of(Store("310.8-mod")) == V("310.8-mod").Sha, "bekannte Datei: " + note);
            // 5. RTX 50 ohne das NVIDIA-Original: Ersatz 310.9.16 aus dem Vorrat
            File.Delete(target);
            Directory.CreateDirectory(Path.GetDirectoryName(Store("310.9.16")));
            File.Copy(old, Store("310.9.16"));
            note = Step();
            check(note.Contains("eingesetzt (C)") && Sha256Of(target) == V("310.9.16").Sha, "Ersatz: " + note);
            // 6. aus einem anderen Spiel; der Vorrat wird gefüllt, das andere Spiel behält seine Datei
            File.Delete(target);
            File.Delete(Store("310.9.16"));
            File.Copy(nv, Path.Combine(other, ModelName));
            note = Step();
            check(note.Contains("eingesetzt (A)") && Sha256Of(target) == V("310.8-nvidia").Sha && Sha256Of(Store("310.8-nvidia")) == V("310.8-nvidia").Sha
                && File.Exists(Path.Combine(other, ModelName)), "anderes Spiel: " + note);
            // 7. unbekannte Datei im Spiel bleibt unangetastet
            File.Copy(bad, target, true);
            note = Step();
            check(note.Contains("nicht ersetzt") && Sha256Of(target) == Sha256Of(bad), "fremde Fassung ersetzt: " + note);
            // 8. Prüfsumme wird gemerkt: der Merkzettel wächst beim zweiten Blick nicht
            string memo = Path.Combine(m.Dir, "pruefsummen.txt");
            int lines = File.ReadAllLines(memo).Length;
            KnownModel(m, target, false);
            check(File.ReadAllLines(memo).Length == lines, "Prüfsumme erneut berechnet");
            // 9. alter Vorratspfad: eine bekannte Datei zieht in ihren Ordner, eine unbekannte bleibt liegen
            string oldStore = Path.Combine(m.Dir, ModelName);
            File.Copy(old, oldStore);
            KnownModel(m, oldStore, false); // Merkzettel kennt jetzt Pfad, Größe und Zeit von C
            MoveOldStore(m);
            check(!File.Exists(oldStore) && Sha256Of(Store("310.9.16")) == V("310.9.16").Sha, "alter Vorrat nicht umgezogen");
            // gleiche Größe und gleiche Änderungszeit wie C am selben Pfad: nur frisches Lesen erkennt sie als unbekannt
            File.Delete(Store("310.9.16"));
            File.Copy(bad, oldStore);
            File.SetLastWriteTimeUtc(oldStore, File.GetLastWriteTimeUtc(old));
            MoveOldStore(m);
            check(File.Exists(oldStore) && Sha256Of(oldStore) == Sha256Of(bad) && !File.Exists(Store("310.9.16")), "unbekannte Datei im alten Vorrat angefasst");
            // 10. Deinstallation: eine bekannte Datei, die im Vorrat fehlt, kommt vorher hinein
            File.Delete(Store("310.8-mod"));
            File.Copy(mod, target, true);
            ModelRescue(m, game);
            check(Sha256Of(Store("310.8-mod")) == V("310.8-mod").Sha && File.Exists(target), "Deinstallation rettet die Modell-Datei nicht");
            // bekannte Datei im Spiel, Vorrat nicht beschreibbar (Datei statt Fassungsordner): Meldung nennt den Vorrat, nicht „nicht geprüft“
            DeleteTestDir(Path.GetDirectoryName(Store("310.8-mod")));
            File.WriteAllText(Path.GetDirectoryName(Store("310.8-mod")), "x");
            note = Step();
            File.Delete(Path.GetDirectoryName(Store("310.8-mod")));
            check(note != null && note.Contains("nicht in den Vorrat") && !note.Contains(ModelUnchecked) && File.Exists(target), "Vorrat voll: " + note);
            // 11. ein gesperrtes anderes Spiel bricht die Suche nicht ab
            File.Delete(target);
            File.Delete(Store("310.8-nvidia"));
            File.Delete(Store("310.9.16"));
            string locked = Path.Combine(tmp, "gesperrt");
            Directory.CreateDirectory(locked);
            File.Copy(nv, Path.Combine(locked, ModelName));
            using (File.Open(Path.Combine(locked, ModelName), FileMode.Open, FileAccess.Read, FileShare.None))
                note = ModelStep(m, game, new[] { locked, other });
            check(note.Contains("eingesetzt (A)") && Sha256Of(target) == V("310.8-nvidia").Sha, "gesperrtes Spiel: " + note);
            // 12. nichts Passendes: Hinweis auf die Einstellungen
            File.Delete(target);
            File.Delete(Store("310.8-nvidia"));
            File.Delete(Path.Combine(other, ModelName));
            note = Step();
            check(note.StartsWith(DlssnrMissing) && note.Contains("Einstellungen") && !File.Exists(target), "nichts Passendes: " + note);
            // 13. Kopie ins Spiel scheitert (Ordner auf dem Zielnamen): Meldung, dass die Datei fehlt.
            // Nicht über den Namen <Ziel>.tmp: ein Virenscanner legt dort kurz eigene <NAME>.tmp-Kopien an
            File.Copy(nv, Path.Combine(other, ModelName));
            Directory.CreateDirectory(target);
            note = Step();
            check(note.StartsWith(DlssnrMissing) && !File.Exists(target), "Kopie scheitert: " + note);
            DeleteTestDir(target);
            // 14. F5-Update: die Modell-Datei bleibt liegen und in der Dateiliste
            string pkg = Path.Combine(tmp, "paket"), zip = Path.Combine(tmp, "paket.zip"), upd = Path.Combine(tmp, "f5spiel");
            Directory.CreateDirectory(pkg);
            Directory.CreateDirectory(upd);
            File.WriteAllText(Path.Combine(pkg, "OptiScaler.dll"), "neu");
            File.WriteAllText(Path.Combine(pkg, "OptiScaler.ini"), "[Plugins]");
            ZipFile.CreateFromDirectory(pkg, zip);
            File.WriteAllText(Path.Combine(upd, "dxgi.dll"), "alt");
            File.WriteAllLines(Path.Combine(upd, Manifest), new[] { "api=DX12", "file=dxgi.dll" });
            m.Gen = "RTX50";
            ModelStep(m, upd, new[] { other });
            InstallZip(upd, zip, "DX12", "dxgi.dll", Path.Combine(upd, "sicherung"), new List<KeyValuePair<string, string>>());
            check(Sha256Of(Path.Combine(upd, ModelName)) == V("310.8-nvidia").Sha && File.ReadAllText(Path.Combine(upd, "dxgi.dll")) == "neu"
                && File.ReadAllLines(Path.Combine(upd, Manifest)).Contains("file=" + ModelName)
                && File.ReadAllLines(Path.Combine(upd, Manifest)).Contains("modelSha=" + V("310.8-nvidia").Sha), "F5-Update verliert Modell-Datei oder Prüfsumme");
            File.Copy(mod, Path.Combine(upd, ModelName), true);
            Uninstall(upd, m);
            check(File.Exists(Path.Combine(upd, ModelName)) && Sha256Of(Path.Combine(upd, ModelName)) == V("310.8-mod").Sha, "Ausgetauschte Modell-Datei gelöscht");
            // 15. Deinstallation von F5: die Modell-Datei steht in der Dateiliste und fehlt im Vorrat, sie kommt vor dem Löschen hinein
            string gone = Path.Combine(tmp, "f5weg");
            Directory.CreateDirectory(gone);
            m.Gen = "RTX40";
            Adopt(m, mod);
            ModelStep(m, gone, new string[0]);
            check(File.Exists(Path.Combine(gone, ModelName)), "Modell-Datei für Deinstallation fehlt");
            if (File.Exists(Store("310.8-mod"))) File.Delete(Store("310.8-mod"));
            Uninstall(gone, m);
            check(!File.Exists(Path.Combine(gone, ModelName)) && File.Exists(Store("310.8-mod")) && Sha256Of(Store("310.8-mod")) == V("310.8-mod").Sha,
                "Deinstallation löscht die einzige Modell-Datei");
            File.Copy(bad, Path.Combine(gone, ModelName));
            File.WriteAllLines(Path.Combine(gone, Manifest), new[] { "api=DX12", "file=" + ModelName });
            Uninstall(gone, m);
            check(File.Exists(Path.Combine(gone, ModelName)), "Alte Dateiliste ohne Prüfsumme löscht fremde Modell-Datei");
            // 16. Laden aus dlssnr-runtimes, ohne Netz: Releases und Download vorgegeben; jede ZIP wird nach dem Laden gelöscht.
            // Ein Release mit mehreren Paketen wird je Paket ein Release; fremde Dateien zählen nicht
            DeleteTestDir(m.Dir);
            V("310.9.16").Zip = "nvngx_dlssnr_310.9.16-shortfuse.zip";
            Func<string, Dictionary<string, object>> Asset = name => new Dictionary<string, object> { { "name", name }, { "browser_download_url", "https://example.invalid/" + name }, { "digest", "sha256:00" }, { "size", 1 } };
            var split = new List<Release>();
            AddRelease(split, new Dictionary<string, object> { { "tag_name", "310.9.16" }, { "assets", new[] { Asset("SHA256SUMS.txt"), Asset("nvngx_dlssnr_v7.zip"), Asset("nvngx_dlssnr_3100000000.1-nvidia.zip"), Asset("nvngx_dlssnr_310.9.16-nvidia.zip") } } });
            check(split.Count == 2 && split[0].Name == "nvngx_dlssnr_v7.zip" && split[1].Name == "nvngx_dlssnr_310.9.16-nvidia.zip"
                && split[1].Url.EndsWith("/nvngx_dlssnr_310.9.16-nvidia.zip") && split.All(r => r.Tag == "310.9.16"), "Pakete eines Releases: " + string.Join(",", split.Select(r => r.Name)));
            Func<string, Release> Rel = name => new Release { Tag = "310.9.16", Name = name, Url = "https://example.invalid/" + name };
            // 311.0 ohne „-nvidia“: höhere Nummer, aber kein NVIDIA-Original; RTX 50 darf es nicht wählen
            var rels = new[] { Rel("nvngx_dlssnr_v7.zip"), Rel("nvngx_dlssnr_310.9.16-nvidia.zip"), Rel("nvngx_dlssnr_310.9.16-shortfuse.zip"), Rel("nvngx_dlssnr_310.10.2-nvidia.zip"), Rel("nvngx_dlssnr_311.0-shortfuse.zip") };
            string fetched = null, lastZip = null;
            Func<string[], Func<Release, string>> Dl = srcs => r =>
            {
                fetched = r.Name;
                lastZip = Path.Combine(tmp, "dlssnr-" + Guid.NewGuid().ToString("N") + ".zip");
                using (var z = ZipFile.Open(lastZip, ZipArchiveMode.Create))
                    for (int i = 0; i < srcs.Length; i++) z.CreateEntryFromFile(srcs[i], "ordner" + i + "/" + ModelName);
                return lastZip;
            };
            Func<Func<string>, string> Why = f => { try { f(); return null; } catch (Exception e) { return e.Message; } };
            m.Gen = "RTX40";
            note = FetchModel(m, rels, Dl(new[] { old }));
            check(fetched == "nvngx_dlssnr_310.9.16-shortfuse.zip" && note.Contains("geladen") && StoreHas(m, V("310.9.16")) && !File.Exists(lastZip), "RTX 40 aus dlssnr-runtimes: " + note);
            fetched = null;
            note = FetchModel(m, rels, Dl(new[] { old }));
            check(fetched == null && note.Contains("schon im Vorrat"), "zweiter Abruf lädt erneut: " + note);
            // falscher Inhalt im Paket der festen Fassung, zwei DLLs in einer ZIP: abgelehnt, nichts im Vorrat, keine .tmp, ZIP gelöscht
            File.Delete(Store("310.9.16"));
            why = Why(() => FetchModel(m, rels, Dl(new[] { bad })));
            check(why != null && why.Contains("keiner bekannten Fassung") && !File.Exists(Store("310.9.16")) && !File.Exists(lastZip)
                && Settles(() => !Directory.GetFiles(m.Dir, "*.tmp", SearchOption.AllDirectories).Any()), "falsche Datei aus dlssnr-runtimes: " + why);
            why = Why(() => FetchModel(m, rels, Dl(new[] { old, old })));
            check(why != null && why.Contains("nicht genau eine") && !File.Exists(Store("310.9.16")), "zwei DLLs in der ZIP: " + why);
            // RTX 50: das neueste NVIDIA-Original; ohne gültige Signatur abgelehnt (Textdatei: Code 0x800B0003) und nicht als signiert gemerkt
            m.Gen = "RTX50";
            why = Why(() => FetchModel(m, rels, Dl(new[] { bad })));
            check(fetched == "nvngx_dlssnr_310.10.2-nvidia.zip" && why != null && why.StartsWith("Geladene " + ModelName) && !File.Exists(Path.Combine(m.Dir, SignedList))
                && !Directory.Exists(Path.Combine(m.Dir, "310.10.2-nvidia")), "unsigniertes Original übernommen: " + why);
            // abgelehnter Inhalt wird gemerkt und nicht erneut geladen; ein zu großes Paket wird gar nicht geladen
            m.Gen = "RTX40";
            rels[2].Sha256 = "AB12";
            why = Why(() => FetchModel(m, rels, Dl(new[] { bad })));
            fetched = null;
            string again = Why(() => FetchModel(m, rels, Dl(new[] { old })));
            check(why != null && again != null && again.Contains("schon einmal nicht bestanden") && fetched == null, "abgelehntes Paket erneut geladen: " + again);
            rels[2].Sha256 = "CD34";
            rels[2].Size = MaxModelSize + 1;
            why = Why(() => FetchModel(m, rels, Dl(new[] { old })));
            check(why != null && why.Contains("zu groß") && fetched == null, "zu großes Paket geladen: " + why);
            rels[2].Sha256 = null;
            rels[2].Size = 0;
            // AMD, Intel, nicht erkannt: nichts laden
            fetched = null;
            m.Gen = "AMD";
            note = FetchModel(m, rels, Dl(new[] { old }));
            check(fetched == null && note.Contains("Keine NVIDIA-RTX-Karte"), "AMD lädt: " + note);
            // gemerkte signierte Fassung: gilt für RTX 50 vor den festen; unzulässige Kennungen und doppelte Zeilen zählen nicht
            File.WriteAllLines(Path.Combine(m.Dir, SignedList), new[] { "310.10.2-nvidia " + Sha256Of(nv) + " 9", "..\\x-nvidia " + Sha256Of(nv) + " 9",
                "310.10.2-nvidia " + Sha256Of(mod) + " 9", "310.8-nvidia " + Sha256Of(mod) + " 9", "310.11-nvidia kaputt 9" });
            AddSigned(m);
            check(Want("RTX50") == "310.10.2-nvidia,310.8-nvidia,310.9.16" && m.Versions.Count(v => v.Id == "310.10.2-nvidia") == 1
                && V("310.10.2-nvidia").Sha == Sha256Of(nv) && V("310.8-nvidia").Sha != Sha256Of(mod), "gemerkte Signaturen: " + Want("RTX50"));
        }
        finally { DeleteTestDir(tmp); }
    }
}
