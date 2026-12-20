// DLSS-Presets im NVIDIA-Treiberprofil (über nvapi64.dll) und der DLSS-Indikator (HKLM).
// IDs, Setting-Nummern und Strukturgrößen stammen aus eigener Recherche, kein fremder Code.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

class NvPreset
{
    public string Kind; // "SR", "RR", "FG"
    public uint Value;
    public bool Set;    // false: im Profil steht nichts, es gilt der Treiber-Standard
}

static partial class Core
{
    // Art -> (Schalter „Override an“, Preset-Wert); Werte: 1..26 = Preset A..Z,
    // 0xFFFFFF = empfohlen (SR, RR) bzw. neuestes (FG), 0xFFFFFE = empfohlen (FG)
    public static readonly string[] NvKinds = { "SR", "RR", "FG" };
    // „Modell-Voreinstellungen“ der NVIDIA App: 1 = Empfohlen, 2 = Benutzerdefiniert. Ohne 2 beachten manche Spiele den Buchstaben nicht.
    const uint NvPresetProfile = 0x00634291;
    static readonly Dictionary<string, uint[]> NvIds = new Dictionary<string, uint[]>
    {
        { "SR", new uint[] { 0x10E41E01, 0x10E41DF3 } },
        { "RR", new uint[] { 0x10E41E02, 0x10E41DF7 } },
        { "FG", new uint[] { 0x10E41E03, 0x10E41DF1 } },
    };
    public static readonly Dictionary<string, uint[]> NvOffered = new Dictionary<string, uint[]>
    {
        { "SR", new uint[] { 0xFFFFFF, 1, 2, 3, 4, 5, 6, 10, 11, 12, 13 } }, // A-F (CNN), J-M (Transformer); G-I ungenutzt
        { "RR", new uint[] { 0xFFFFFF, 4, 6 } },           // D, F
        { "FG", new uint[] { 0xFFFFFE, 1, 2, 3 } },        // Empfohlen wie in der NVIDIA App; A, B, C
    };
    public static readonly Dictionary<string, string> NvKindNames = new Dictionary<string, string>
    {
        { "SR", "Super Resolution" }, { "RR", "Ray Reconstruction" }, { "FG", "Frame Generation" },
    };

    public static string NvPresetName(string kind, uint value)
    {
        if (value == 0) return Lang.T("Aus", "Off");
        if (value == 0xFFFFFF) return kind == "FG" ? Lang.T("Neuestes", "Latest") : Lang.T("Empfohlen", "Recommended");
        if (value == 0xFFFFFE) return Lang.T("Empfohlen", "Recommended");
        if (value >= 1 && value <= 26) return "Preset " + (char)('A' + value - 1);
        return "0x" + value.ToString("X");
    }

    [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
    static extern IntPtr NvQuery(uint id);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvCall();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvOpen(out IntPtr session);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvSession(IntPtr session);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvProfileOut(IntPtr session, out IntPtr profile);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvByName(IntPtr session, IntPtr name, out IntPtr profile);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvCreate(IntPtr session, IntPtr data, out IntPtr profile);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvFindApp(IntPtr session, IntPtr exe, out IntPtr profile, IntPtr app);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvOnProfile(IntPtr session, IntPtr profile, IntPtr data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvGet(IntPtr session, IntPtr profile, uint id, IntPtr setting);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvGet2(IntPtr session, IntPtr profile, uint id, IntPtr setting, ref uint extra);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvSet2(IntPtr session, IntPtr profile, IntPtr setting, uint a, uint b);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvDelete(IntPtr session, IntPtr profile, uint id);

    const int NvSettingSize = 12320, NvSettingVersion = 0x00013020, NvProfileSize = 4116, NvProfileVersion = 0x00011014,
        NvAppSize = 20492, NvAppVersion = 0x0004500C, NvValueAt = 8220;

    static T NvFn<T>(uint id) where T : class
    {
        IntPtr p = NvQuery(id);
        if (p == IntPtr.Zero) throw new Exception(Lang.T("NVIDIA-Treiber: Funktion 0x{0} fehlt. Treiber zu alt?", "NVIDIA driver: function 0x{0} is missing. Driver too old?", id.ToString("X8")));
        return (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T));
    }

    static void Nv(int status, string what)
    {
        if (status == 0) return;
        string why = status == -6 ? Lang.T("keine NVIDIA-Karte gefunden", "no NVIDIA graphics card found")
            : status == -9 || status == -161 ? Lang.T("Treiber passt nicht zu dieser App", "driver does not match this app")
            : status == -137 ? Lang.T("fehlende Rechte", "missing permissions") : Lang.T("Code {0}", "code {0}", status);
        throw new Exception(Lang.T("NVIDIA-Treiber: {0} fehlgeschlagen ({1}).", "NVIDIA driver: {0} failed ({1}).", what, why));
    }

    static bool? nvAvailable;

    // nvapi64.dll vorhanden und eine NVIDIA-Karte meldet sich; nur einmal je Programmlauf geprüft
    public static bool NvAvailable()
    {
        if (nvAvailable != null) return nvAvailable.Value;
        bool ok = false;
        try
        {
            if (File.Exists(Path.Combine(Environment.SystemDirectory, "nvapi64.dll")))
            {
                ok = NvFn<NvCall>(0x0150E828)() == 0;
                if (ok) NvFn<NvCall>(0xD22BDD7E)();
            }
        }
        catch (Exception e) { Log("NVAPI nicht nutzbar: " + e.Message); ok = false; }
        nvAvailable = ok;
        return ok;
    }

    // Eine DRS-Sitzung je Vorgang; work bekommt Sitzung und Basisprofil. Sitzung und NVAPI werden immer freigegeben.
    static T NvRun<T>(Func<IntPtr, IntPtr, T> work)
    {
        try { Nv(NvFn<NvCall>(0x0150E828)(), Lang.T("Start", "start")); }
        catch (DllNotFoundException) { throw new Exception(Lang.T("nvapi64.dll fehlt: kein NVIDIA-Treiber installiert.", "nvapi64.dll is missing: no NVIDIA driver installed.")); }
        IntPtr s = IntPtr.Zero;
        try
        {
            Nv(NvFn<NvOpen>(0x0694D52E)(out s), Lang.T("Sitzung öffnen", "open session"));
            Nv(NvFn<NvSession>(0x375DBD6B)(s), Lang.T("Profile laden", "load profiles"));
            IntPtr baseProfile;
            Nv(NvFn<NvProfileOut>(0xDA8466A0)(s, out baseProfile), Lang.T("Basisprofil öffnen", "open base profile"));
            return work(s, baseProfile);
        }
        finally
        {
            if (s != IntPtr.Zero) NvFn<NvSession>(0xDAD9CFF8)(s);
            NvFn<NvCall>(0xD22BDD7E)();
        }
    }

    // Puffer der Struktur, genullt, mit Version am Anfang; der Aufrufer gibt ihn frei
    static IntPtr NvBuffer(int size, int version)
    {
        IntPtr p = Marshal.AllocHGlobal(size);
        Marshal.Copy(new byte[size], 0, p, size);
        Marshal.WriteInt32(p, 0, version);
        return p;
    }

    // UTF-16, höchstens 2047 Zeichen plus Null, an Stelle at
    static void NvText(IntPtr buf, int at, string text)
    {
        char[] c = text.Substring(0, Math.Min(text.Length, 2047)).ToCharArray();
        Marshal.Copy(c, 0, buf + at, c.Length);
    }

    // Profil, dem der Treiber diese exe zuordnet; IntPtr.Zero, wenn keines
    static IntPtr NvProfileOf(IntPtr s, string exe)
    {
        IntPtr name = NvBuffer(4096, 0), app = NvBuffer(NvAppSize, NvAppVersion);
        try
        {
            NvText(name, 0, exe);
            IntPtr profile;
            int st = NvFn<NvFindApp>(0xEEE566B2)(s, name, out profile, app);
            if (st == -166 || st == -163) return IntPtr.Zero;
            Nv(st, Lang.T("Profil der exe suchen", "find profile of the exe"));
            return profile;
        }
        finally { Marshal.FreeHGlobal(name); Marshal.FreeHGlobal(app); }
    }

    // Nur fürs Schreiben: eigenes Profil „OptiScaler Hub - <exe>“ anlegen (oder wiederverwenden) und die exe eintragen
    static IntPtr NvCreateProfile(IntPtr s, string exe)
    {
        string title = Path.GetFileNameWithoutExtension(exe);
        string name = AppName + " - " + title;
        IntPtr text = NvBuffer(4096, 0), data = NvBuffer(NvProfileSize, NvProfileVersion), app = NvBuffer(NvAppSize, NvAppVersion);
        try
        {
            NvText(text, 0, name);
            IntPtr profile;
            int st = NvFn<NvByName>(0x7E4A9A0B)(s, text, out profile);
            if (st == -163)
            {
                NvText(data, 4, name);
                Marshal.WriteInt32(data, 4100, 1); // gpuSupport: GeForce
                Nv(NvFn<NvCreate>(0xCC176068)(s, data, out profile), Lang.T("Profil anlegen", "create profile"));
            }
            else Nv(st, Lang.T("Profil suchen", "find profile"));
            NvText(app, 8, Path.GetFileName(exe)); // der Treiber ordnet über den Dateinamen zu
            NvText(app, 4104, title);
            Nv(NvFn<NvOnProfile>(0x4347A9DE)(s, profile, app), Lang.T("exe ins Profil eintragen", "add exe to profile"));
            return profile;
        }
        finally { Marshal.FreeHGlobal(text); Marshal.FreeHGlobal(data); Marshal.FreeHGlobal(app); }
    }

    // optional: Kennt der Treiber die Einstellung in dieser Sitzung nicht (-160), wird sie ausgelassen statt zu scheitern.
    static void NvSetDword(IntPtr s, IntPtr profile, uint id, uint value, bool optional = false)
    {
        IntPtr buf = NvBuffer(NvSettingSize, NvSettingVersion);
        try
        {
            Marshal.WriteInt32(buf, 4100, (int)id);
            Marshal.WriteInt32(buf, 4104, 0); // DWORD
            Marshal.WriteInt32(buf, NvValueAt, (int)value);
            // Neuere Treiber: eigene Schreibfunktion mit zwei Zusatzparametern (0, 0); nur sie kennt NvPresetProfile.
            IntPtr f = NvQuery(0x8A2CF5F5);
            int st = f != IntPtr.Zero ? ((NvSet2)Marshal.GetDelegateForFunctionPointer(f, typeof(NvSet2)))(s, profile, buf, 0, 0)
                : NvFn<NvOnProfile>(0x577DD202)(s, profile, buf);
            if (st == -160 && optional) { Log("NVIDIA-Treiber: Einstellung 0x" + id.ToString("X8") + " nicht schreibbar (-160), ausgelassen."); return; }
            Nv(st, Lang.T("Wert setzen", "set value"));
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    // Eigener Wert dieses Profils; null, wenn nichts gesetzt oder nur vom Basisprofil geerbt
    static uint? NvOwn(IntPtr s, IntPtr profile, uint id)
    {
        IntPtr buf = NvBuffer(NvSettingSize, NvSettingVersion);
        try
        {
            // Neuere Treiber: eigene Lesefunktion mit einem Zusatzparameter
            IntPtr f = NvQuery(0xEA99498D);
            uint extra = 0;
            int st = f != IntPtr.Zero ? ((NvGet2)Marshal.GetDelegateForFunctionPointer(f, typeof(NvGet2)))(s, profile, id, buf, ref extra)
                : NvFn<NvGet>(0x73BF8338)(s, profile, id, buf);
            // settingLocation (4108) != 0: vom Basisprofil geerbt, keine eigene Einstellung dieses Profils
            if (st == 0 && Marshal.ReadInt32(buf, 4108) == 0) return (uint)Marshal.ReadInt32(buf, NvValueAt);
            if (st != 0 && st != -165 && st != -160) Nv(st, Lang.T("Preset lesen", "read preset"));
            return null;
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    // exe == null: Basisprofil (alle Spiele). Nur lesend.
    public static List<NvPreset> NvRead(string exe)
    {
        return NvRun((s, baseProfile) =>
        {
            IntPtr profile = exe == null ? baseProfile : NvProfileOf(s, exe);
            var list = new List<NvPreset>();
            foreach (string kind in NvKinds)
            {
                var p = new NvPreset { Kind = kind };
                uint? v = profile == IntPtr.Zero ? null : NvOwn(s, profile, NvIds[kind][1]);
                if (v != null) { p.Set = true; p.Value = v.Value; }
                list.Add(p);
            }
            return list;
        });
    }

    // Alle Änderungen in einer Sitzung, gespeichert wird einmal am Ende: schlägt etwas fehl, bleibt der Treiber unverändert.
    // Wert: Override an und Preset setzen; null: eigene Einstellung entfernen (Preset und Schalter). Profile bleiben, auch die von NVIDIA.
    public static void NvSave(string exe, Dictionary<string, uint?> changes)
    {
        NvRun((s, baseProfile) =>
        {
            IntPtr profile = exe == null ? baseProfile : NvProfileOf(s, exe);
            if (profile == IntPtr.Zero)
            {
                if (changes.Values.All(v => v == null)) return 0; // kein Profil: nichts eingestellt
                profile = NvCreateProfile(s, exe);
            }
            foreach (var kv in changes)
            {
                if (kv.Value != null)
                {
                    NvSetDword(s, profile, NvIds[kv.Key][0], 1);
                    NvSetDword(s, profile, NvIds[kv.Key][1], kv.Value.Value);
                    continue;
                }
                foreach (uint id in new[] { NvIds[kv.Key][1], NvIds[kv.Key][0] })
                {
                    int st = NvFn<NvDelete>(0xE4A26362)(s, profile, id);
                    if (st != -165 && st != -160) Nv(st, Lang.T("Zurücksetzen", "reset"));
                }
            }
            // Solange ein Preset gesetzt ist: Benutzerdefiniert. Ohne Preset bleibt der Schalter stehen, er bewirkt dann nichts.
            if (NvKinds.Any(k => NvOwn(s, profile, NvIds[k][1]) != null)) NvSetDword(s, profile, NvPresetProfile, 2, true);
            Nv(NvFn<NvSession>(0xFCBC7E14)(s), Lang.T("Speichern", "save"));
            return 0;
        });
    }

    // Vorschlag für die exe eines Spiels: die größte, ohne Starter, Crash-Reporter, Deinstaller und Hilfsprogramme
    public static string GuessExe(string dir)
    {
        return Walk(dir, "*.exe", 5).Where(f => !NotGameExe(dir, f))
            .OrderByDescending(f => new FileInfo(f).Length).ThenBy(f => f, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
    }

    const string NgxKey = @"SOFTWARE\NVIDIA Corporation\Global\NGXCore";

    // true: Indikator an (Wert 0x400), false: anderer Wert, null: Schlüssel oder Wert fehlt
    public static bool? DlssIndicator()
    {
        using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
        using (var k = hklm.OpenSubKey(NgxKey))
        {
            object v = k == null ? null : k.GetValue("ShowDlssIndicator");
            return v is int ? (int)v == 0x400 : (bool?)null;
        }
    }

    // Braucht Administratorrechte: die App startet dafür reg.exe aus System32 erhöht, nicht sich selbst.
    // So läuft nie Code aus dem vom Nutzer beschreibbaren Ordner der exe (etwa eine dort abgelegte .config) mit Adminrechten.
    // Aus schreibt 0 statt zu löschen: so stand es nach der Treiberinstallation da.
    public static ProcessStartInfo DlssIndicatorCommand(bool on)
    {
        return new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "reg.exe"),
            "add \"HKLM\\" + NgxKey + "\" /v ShowDlssIndicator /t REG_DWORD /d " + (on ? 0x400 : 0) + " /f /reg:64")
        { Verb = "runas", UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden };
    }

    static void NvSelfTest(Action<bool, string> check)
    {
        var cmd = DlssIndicatorCommand(true);
        check(string.Equals(cmd.FileName, Path.Combine(Environment.SystemDirectory, "reg.exe"), StringComparison.OrdinalIgnoreCase) && cmd.Verb == "runas"
            && cmd.Arguments == @"add ""HKLM\SOFTWARE\NVIDIA Corporation\Global\NGXCore"" /v ShowDlssIndicator /t REG_DWORD /d 1024 /f /reg:64"
            && DlssIndicatorCommand(false).Arguments.Contains(" /d 0 /f"), "Befehl für den DLSS-Indikator falsch: " + cmd.Arguments);
        check(NvPresetName("SR", 0x0B) == "Preset K" && NvPresetName("RR", 4) == "Preset D" && NvPresetName("FG", 1) == "Preset A"
            && NvPresetName("SR", 0xFFFFFF) == "Empfohlen" && NvPresetName("FG", 0xFFFFFF) == "Neuestes"
            && NvPresetName("FG", 0xFFFFFE) == "Empfohlen" && NvPresetName("RR", 0) == "Aus"
            && NvPresetName("SR", 26) == "Preset Z" && NvPresetName("SR", 27) == "0x1B", "Preset-Name falsch");
        check(NvKinds.All(k => NvOffered[k].All(v => !NvPresetName(k, v).StartsWith("0x"))), "angebotenes Preset ohne Namen");
        string tmp = Path.Combine(Path.GetTempPath(), "oshub-selftest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(tmp, @"Engine\Binaries"));
        try
        {
            Action<string, int> make = (name, size) => File.WriteAllBytes(Path.Combine(tmp, name), new byte[size]);
            make("Spiel.exe", 300);
            make("klein.exe", 10);
            make("Launcher.exe", 900);
            make("CrashReportClient.exe", 900);
            make("unins000.exe", 900);
            make(@"Engine\Binaries\UnrealCEFSubProcess.exe", 900);
            Directory.CreateDirectory(Path.Combine(tmp, "OptiScaler"));
            make(@"OptiScaler\nr_kernels_kit.exe", 900); // Hilfsprogramm aus dem F5-Paket
            check(GuessExe(tmp) == Path.Combine(tmp, "Spiel.exe"), "exe-Vorschlag falsch: " + GuessExe(tmp));
            make(@"Engine\Binaries\Spiel-Win64-Shipping.exe", 800);
            check(GuessExe(tmp) == Path.Combine(tmp, @"Engine\Binaries\Spiel-Win64-Shipping.exe"), "größte exe im Unterordner nicht vorgeschlagen");
            check(GuessExe(Path.Combine(tmp, "fehlt")) == null, "exe in fehlendem Ordner vorgeschlagen");
        }
        finally { DeleteTestDir(tmp); }
    }
}
