// Modell-Datei für Neural Rendering (nvngx_dlssnr.dll): nur drei bekannte Fassungen, erkannt an der SHA-256. Die App lädt sie nie.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

// Eine zulässige Fassung; Size 0 = Größe unbekannt, dann zählt nur die Prüfsumme.
class ModelVersion
{
    public string Id, Sha, LabelDe, LabelEn, CardsDe, CardsEn;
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
    // Eine neue Fassung wird nur durch einen neuen Eintrag freigegeben, nach Prüfung.
    static readonly ModelVersion[] ModelVersions =
    {
        new ModelVersion { Id = "310.8-nvidia", Label = "NVIDIA-Original 310.8", LabelEn = "NVIDIA original 310.8", Cards = "RTX 50", Sha = "E16BCF15E16E13F527491CDF7845B2FE6521A738D8F7C9C721866A8496E1FC8E" },
        new ModelVersion { Id = "310.8-mod", Label = "veränderte Fassung 310.8", LabelEn = "Modified version 310.8", Cards = "RTX 20, 30 und 40", CardsEn = "RTX 20, 30 and 40", Sha = "E67DEE209320CDAFE0E93E45675D7AA34323A53ACC57A72B2E40A181581C989A" },
        new ModelVersion { Id = "310.9.16", Label = "Fassung 310.9.16", LabelEn = "Version 310.9.16", Cards = "RTX 20 bis 50, als Ersatz", CardsEn = "RTX 20 to 50, as a fallback", Sha = "CDFA6C1EC784867182164C7836F324F087B5C9F374D0C9FE46F54999FEABF3ED", Size = 276162560 },
    };
    public static string ModelUnchecked { get { return Lang.T("Modell-Datei nicht geprüft", "Model file not checked"); } }
    static string ModelHint { get { return Lang.T("Modell-Datei in den Einstellungen wählen (zu bekommen im Discord von RenoDX)", "Choose the model file in Settings (you can get it in the RenoDX Discord)"); } }

    static Model PinnedModel()
    {
        var m = new Model { Dir = Path.Combine(Home, "modell"), Versions = ModelVersions };
        StrongestGpu(out m.Gpu, out m.Gen);
        return m;
    }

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

    // Fassungen für diese Karte, beste zuerst; ohne erkannte RTX-Karte nur die zuletzt gewählte, sonst keine.
    static ModelVersion[] Wanted(Model m)
    {
        string choice = Path.Combine(m.Dir, "gewaehlt.txt");
        string[] ids = m.Gen == "RTX50" ? new[] { "310.8-nvidia", "310.9.16" }
            : m.Gen == "RTX40" || m.Gen == "RTX30" || m.Gen == "RTX20" ? new[] { "310.8-mod", "310.9.16" }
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
        if (want.Length == 0) return DlssnrMissing + Lang.T(": Grafikkarte nicht erkannt, ", ": graphics card not detected, ") + ModelHint;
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
            if (use == null) return DlssnrMissing + Lang.T(": keine passende Fassung im Vorrat oder in einem anderen Spiel, ", ": no matching version in the model store or in another game, ") + ModelHint;
        }
        CopyVia(StoreFile(m, use), file);
        string done = Lang.T("Modell-Datei {0} eingesetzt ({1})", "Model file {0} installed ({1})", ModelName, use.Label);
        // in die Dateiliste: die Deinstallation von F5 entfernt sie mit (vorher kommt sie in den Vorrat, ModelRescue)
        try { File.AppendAllLines(Path.Combine(dir, Manifest), new[] { "file=" + ModelName }); }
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
    static void ModelRescue(Model m, string dir)
    {
        MoveOldStore(m);
        string file = Path.Combine(dir, ModelName);
        var v = KnownModel(m, file, false);
        if (v != null && !StoreHas(m, v)) Adopt(m, file);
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
            check(Want("RTX50") == "310.8-nvidia,310.9.16" && Want("RTX40") == "310.8-mod,310.9.16" && Want("RTX30") == "310.8-mod,310.9.16"
                && Want("RTX20") == "310.8-mod,310.9.16" && Want("AMD") == "" && Want("") == "", "Wahl nach Grafikkarte");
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
            ZipFile.CreateFromDirectory(pkg, zip);
            File.WriteAllText(Path.Combine(upd, "dxgi.dll"), "alt");
            File.Copy(nv, Path.Combine(upd, ModelName));
            File.WriteAllLines(Path.Combine(upd, Manifest), new[] { "api=DX12", "file=dxgi.dll", "file=" + ModelName });
            InstallZip(upd, zip, "DX12", "dxgi.dll", Path.Combine(upd, "sicherung"), new List<KeyValuePair<string, string>>());
            check(Sha256Of(Path.Combine(upd, ModelName)) == V("310.8-nvidia").Sha && File.ReadAllText(Path.Combine(upd, "dxgi.dll")) == "neu"
                && File.ReadAllLines(Path.Combine(upd, Manifest)).Contains("file=" + ModelName), "F5-Update entfernt Modell-Datei");
            // 15. Deinstallation von F5: die Modell-Datei steht in der Dateiliste und fehlt im Vorrat, sie kommt vor dem Löschen hinein
            string gone = Path.Combine(tmp, "f5weg");
            Directory.CreateDirectory(gone);
            File.Copy(mod, Path.Combine(gone, ModelName));
            File.WriteAllLines(Path.Combine(gone, Manifest), new[] { "api=DX12", "file=" + ModelName });
            if (File.Exists(Store("310.8-mod"))) File.Delete(Store("310.8-mod"));
            try { Uninstall(gone, m); } catch (Exception) { } // ohne OptiScaler-DLL meldet sie am Ende nur „unvollständig“
            check(!File.Exists(Path.Combine(gone, ModelName)) && File.Exists(Store("310.8-mod")) && Sha256Of(Store("310.8-mod")) == V("310.8-mod").Sha,
                "Deinstallation löscht die einzige Modell-Datei");
        }
        finally { DeleteTestDir(tmp); }
    }
}
