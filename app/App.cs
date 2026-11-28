// Oberfläche und Einstiegspunkt.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;

// ohne Zielversion gilt das Programm als .NET 4.0: neuere Bedienhilfen (Live-Regionen u. a.) blieben aus
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

class GameRow : INotifyPropertyChanged
{
    // StatusGreen ist das hellere Text-Grün; das Marken-Grün steht als "Green" in Main.xaml
    public static readonly Brush Amber = Solid(0xFF, 0xB5, 0x47), StatusGreen = Solid(0x8F, 0xD6, 0x1F), Muted = Solid(0x9A, 0xA0, 0xA6), Red = Solid(0xFF, 0x8A, 0x80),
        GreenLine = Solid(0x3E, 0x5F, 0x17), Blue = Solid(0x9C, 0xC7, 0xEE), Sub = Solid(0xB9, 0xBE, 0xC4),
        Green = Solid(0x76, 0xB9, 0x00), Ink = Solid(0x0B, 0x1A, 0x00), White = Solid(0xF5, 0xF5, 0xF7),
        RedDot = Solid(0xED, 0x1C, 0x24), Edge = Solid(0x21, 0xFF, 0xFF, 0xFF), AmberEdge = Solid(0x80, 0xFF, 0xB5, 0x47), Chosen = Solid(0x26, 0xFF, 0xFF, 0xFF);
    public static Brush Solid(byte r, byte g, byte b) { return Solid(0xFF, r, g, b); }
    public static Brush Solid(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }
    // Rauchglas wie "Panel" in Main.xaml, für Flächen aus dem Code
    public static readonly Brush Glass = Solid(0xB3, 0x0A, 0x0C, 0x0E);
    // Lagerfarbe je Technik: Grün DLSS und Streamline, Rot FSR, Blau XeSS, Grau DirectStorage
    public static Brush TechBrush(string tech) { return tech == "FSR" ? RedDot : tech == "XeSS" ? Blue : tech == "DirectStorage" ? Muted : Green; }
    public static string ApiName(string api) { return api == "Vulkan" ? "Vulkan" : "DirectX " + api.Substring(2); }

    public string Dir { get; set; }
    public string SteamName, CustomName, LauncherName;
    public string Name
    {
        get
        {
            if (CustomName != null) return CustomName;
            if (SteamName != null) return SteamName;
            return LauncherName ?? Core.FolderName(Dir);
        }
    }
    public string NameTip { get { return Name + "\n" + Dir; } }

    public Brush Cover { get; set; }
    public Visibility PlaceholderVisibility { get { return Cover == null ? Visibility.Visible : Visibility.Collapsed; } }

    public Source Source;
    public Version Installed, Latest;
    public bool Missing, Working, Busy, AnyRelease, NoUpscaler;
    public string Foreign; // fremde Installation (Name), in Read gesetzt
    public bool Checking; // GitHub-Prüfung läuft: nur Installieren, Wechseln und Entfernen von Dateien warten
    public string Note = "", Error = "", WorkText = "Wird installiert";

    public bool Outdated { get { return !Missing && Installed != null && Latest != null && Installed < Latest; } }
    public bool Absent { get { return !Missing && Installed == null; } }

    public string StatusText
    {
        get
        {
            if (Working) return WorkText;
            if (Missing) return "Ordner fehlt";
            if (Absent) return Foreign != null ? "Fremde Installation" : "Nicht installiert";
            if (Unchecked) return "Nicht geprüft";
            if (Latest == null) return "Installiert";
            return Outdated ? "Update" : "Aktuell";
        }
    }
    // Neueste Version der Quelle unbekannt (GitHub nicht erreichbar): weder "aktuell" noch "Update" behaupten
    bool Unchecked { get { return !Missing && Source != null && Installed != null && Latest == null; } }
    // Statuspunkt auf dem Cover und Kante der angehobenen Karte: Rot Fehler, Bernstein Update da, Grau nicht installiert, sonst Grün
    public Brush DotBrush { get { return Error != "" || Missing ? Red : Working ? White : PillLoad ? Amber : Absent || Unchecked ? Muted : Green; } }
    // Tooltip des Punkts mit der OptiScaler-Version: in der Markenzeile ist dafür kein Platz
    public string DotState { get { return Error != "" ? "Fehler" : PillLoad && !Outdated ? "Update da: DLSS-Dateien" : StatusText; } }
    public string DotTip
    {
        get { return Installed == null ? DotState : DotState + " · " + SourceText + " " + Core.Short(Installed) + (Outdated ? ", neu: " + Core.Short(Latest) : ""); }
    }
    // Kante in Ruhe: mit Update gedämpft bernsteinfarben, sonst weiß 13 %
    public Brush EdgeBrush { get { return PillLoad ? AmberEdge : Edge; } }
    public string UpdateHint { get { return Outdated ? Core.Short(Installed) + " → " + Core.Short(Latest) : null; } }
    public string SourceText { get { return Source != null ? Source.Name : Foreign == global::Legacy.Name ? global::Legacy.Shown : Foreign != null ? Foreign + " (nicht von dieser App)" : "Kein Paket"; } }
    // Technik-Marken unter dem Namen (Kürzel und Punktfarbe), aus dem DLL-Scan; Streamline zählt zu DLSS
    public List<KeyValuePair<string, Brush>> Techs { get; set; }
    public static List<KeyValuePair<string, Brush>> TechMarks(IEnumerable<string> found)
    {
        var set = new HashSet<string>(found.Select(t => t == "Streamline" ? "DLSS" : t));
        var marks = new[] { new KeyValuePair<string, Brush>("DLSS", Green), new KeyValuePair<string, Brush>("FSR", RedDot), new KeyValuePair<string, Brush>("XeSS", Blue) };
        return marks.Where(m => set.Contains(m.Key)).ToList();
    }
    public string LauncherText { get { return Launcher; } }

    // Kapsel unter dem Bild: „Installieren“ und „Laden“ handeln, sonst zeigt sie nur den Stand
    public bool PillInstall { get { return !Working && Absent && AnyRelease; } }
    public bool PillLoad { get { return !Working && !Missing && !PillInstall && (Outdated || DllUpdates > 0); } }
    public bool PillActive { get { return PillLoad || PillInstall; } }
    public Visibility PillVisibility { get { return PillActive ? Visibility.Visible : Visibility.Collapsed; } }
    public bool CanPill { get { return !PillActive || CanInstall; } }
    public string PillText { get { return PillLoad ? "Laden" : PillInstall ? "Installieren" : StatusText; } }
    public Brush PillBack { get { return PillLoad ? Green : Chosen; } }
    public Brush PillFore
    {
        get { return PillLoad ? Ink : PillInstall ? White : StatusText == "Aktuell" ? StatusGreen : Working ? White : Missing ? Red : Muted; }
    }
    public string PillHint
    {
        get
        {
            var lines = new[] { Outdated ? Source.Name + " " + UpdateHint : null, DllHint }.Where(s => s != null).ToList();
            return lines.Count == 0 ? null : string.Join("\n", lines);
        }
    }
    // Kurzzeile unter den Marken: was ansteht, auch ohne OptiScaler (DLLs); eine einzelne DLL ausgeschrieben, die volle Liste steht in PillHint
    public string UpdateLine
    {
        get
        {
            if (Working || Missing) return "";
            var parts = new List<string>();
            if (Outdated) parts.Add(Source.Name + " " + UpdateHint);
            if (DllUpdates == 1 && !Outdated && DllFirst != null) parts.Add(DllFirst);
            else if (DllUpdates > 0) parts.Add(DllUpdates == 1 ? "1 DLL" : DllUpdates + " DLLs");
            return string.Join(" · ", parts);
        }
    }
    public Visibility UpdateLineVisibility { get { return UpdateLine == "" ? Visibility.Collapsed : Visibility.Visible; } }
    // Namen für Screenreader: sonst hieße jeder Kartenknopf gleich
    public string PillName { get { return PillText + ": " + Name; } }
    public string MenuName { get { return "Weitere Aktionen: " + Name; } }
    public string PageName { get { return "Spielseite: " + Name; } }
    public override string ToString() { return Name; }

    // Auswahl mehrerer Spiele: MainView.SyncSelection setzt beides
    public bool Selected { get; set; }
    public static bool AnySelected; // Häkchen auf allen Karten sichtbar
    public bool Selecting { get { return AnySelected; } }
    public Visibility SelectedVisibility { get { return Selected ? Visibility.Visible : Visibility.Collapsed; } }
    public string SelectName { get { return "Auswählen: " + Name; } }
    public string SelectStatus { get { return Selected ? "gewählt" : ""; } }

    public string Launcher = "Eigene"; // Reiter der Karte
    public bool Hidden; // gehört nicht zum gewählten Reiter
    public Visibility CardVisibility { get { return Hidden ? Visibility.Collapsed : Visibility.Visible; } }
    public bool CanAct { get { return !Busy; } }
    public bool CanInstall { get { return !Busy && !Checking; } }
    public bool CanSwitch { get { return CanInstall && AnyRelease && (Source != null || Installed != null); } }
    public bool GameUpdated; // Steam-buildid weicht von der bei der letzten Installation ab
    public string NoteText
    {
        get
        {
            return Error != "" ? Error : Note != "" ? Note : GameUpdated && Installed != null ? "Spiel wurde seit der Installation aktualisiert"
                : Absent && NoUpscaler && (Techs == null || Techs.Count == 0) ? "Kein DLSS/FSR/XeSS gefunden (kann eingebaut sein)" : ""; // widerspräche sonst den Marken
        }
    }
    public Visibility NoteVisibility { get { return NoteText == "" ? Visibility.Collapsed : Visibility.Visible; } }
    public Brush NoteBrush { get { return Error != "" ? Red : Note.Contains(Core.DlssnrMissing) || Note.Contains(Core.IniCheck) || Note.Contains(Core.ModelUnchecked) ? Amber : Muted; } }

    public event PropertyChangedEventHandler PropertyChanged;
    public void Changed() { if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs(string.Empty)); }

    public void Read(Dictionary<Source, Release> latest)
    {
        AnyRelease = latest.Count > 0;
        Missing = !Directory.Exists(Dir);
        Installed = Latest = null;
        Source = null;
        Foreign = null;
        Probe = null; // nach Installation oder Prüfung neu analysieren
        HasIni = !Missing && File.Exists(System.IO.Path.Combine(Dir, "OptiScaler.ini"));
        if (Missing) return;
        try
        {
            ReadReShade();
            Source = Core.InstalledSource(Dir);
            Installed = Core.GetProxy(Dir).Version;
            Foreign = Core.ForeignInstalled(Dir);
            Release r;
            if (Source != null && latest.TryGetValue(Source, out r)) Latest = r.Version;
        }
        catch (Exception e) { Error = e.Message; }
    }

    public List<string> Apis;
    public string CustomCover;
    // Viele DX12-Spiele erwähnen auch d3d11.dll oder vulkan-1.dll: die Spielseite zeigt die wahrscheinlichste API.
    static readonly string[] Priority = { "DX12", "Vulkan", "DX11" };
    public string MainApi { get { return Priority.FirstOrDefault(a => Apis != null && Apis.Contains(a)); } }
    public Visibility CustomCoverVisibility { get { return CustomCover == null && !Picked ? Visibility.Collapsed : Visibility.Visible; } }
    public bool Picked; // Bild und Name aus der Store-Suche oder vom Nutzer gewählt
    public bool CanUninstall { get { return CanInstall && (Source != null || Foreign != null); } }
    public bool HasIni { get; private set; } // in Read gesetzt: der Getter liefe sonst bei jeder Bindung aufs Laufwerk
    public bool CanFrameGen { get { return !Busy && !Working && HasIni; } }
    public bool HasDir { get { return !Missing; } }
    public FgProbe Probe; // Spielanalyse für den Frame-Generation-Dialog, gilt bis zum nächsten Read
    public string ReShade; // Pfad der ReShade-DLL oder null
    public Version ReShadeVersion;
    public static Version ReShadeLatest; // von reshade.me bei jeder Prüfung, null = unbekannt
    public string ReShadeBackup; // Sicherung zum Zurückholen, nur wenn kein ReShade im Spiel liegt
    public string BuildId; // Steam-buildid, null außerhalb von Steam
    public Visibility ReShadeVisibility { get { return ReShade == null ? Visibility.Collapsed : Visibility.Visible; } }
    public bool ReShadeOutdated { get { return ReShadeVersion != null && ReShadeLatest != null && ReShadeVersion < ReShadeLatest; } }
    public bool CanRemoveReShade { get { return CanInstall && ReShade != null; } }
    // über den Installationsweg: braucht ein Paket dieser App
    // .asi nimmt die Installation nicht als ReShade-Namen
    public Visibility ReShadeUpdateVisibility { get { return ReShadeOutdated && Source != null && ReShade.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? Visibility.Visible : Visibility.Collapsed; } }
    public Visibility ReShadeRestoreVisibility { get { return ReShadeBackup == null ? Visibility.Collapsed : Visibility.Visible; } }
    public bool CanPrevious { get { return CanInstall && Source != null && Installed != null; } }

    // DLL-Updater: MainView.ScanDlls füllt die Werte im Hintergrund
    public int DllUpdates;
    public Dictionary<string, int> DllTechCounts = new Dictionary<string, int>(); // anstehende Updates je Technik, fürs Kartenmenü
    public string DllHint, DllAntiCheat;
    public string DllFirst; // erste anstehende DLL als „sl.common.dll 2.14.1 → 2.14.16“ für UpdateLine
    public List<DllFinding> DllFound; // alle gefundenen Dateien fürs Feld „Erkannte Dateien“, null = noch nicht gelesen
    public bool DllLocked; // ausgeschlossen oder gesperrt: nicht durchsucht
    public bool DllExcluded { get; set; }
    public bool CanDlls { get { return CanInstall && !Missing; } }

    // Läuft im Hintergrund: liest den Spielordner und die Sicherungen
    public void ReadReShade()
    {
        ReShade = Missing ? null : Core.FindReShade(Dir);
        ReShadeVersion = ReShade == null ? null : Core.ReShadeVersion(ReShade);
        ReShadeBackup = Missing || ReShade != null ? null : Core.ReShadeBackup(Dir);
    }

    // Läuft im Hintergrund: Name und Bild lesen Dateien. Die API-Erkennung folgt danach in MainView.Rebuild.
    // appId aus der Store-Suche oder vom Nutzer gewählt gilt vor dem Steam-Manifest; "" oder null = keine
    public void LoadExtras(string customCover, string appId, string storeName)
    {
        CustomCover = customCover;
        ReadReShade();
        NoUpscaler = !Missing && !Core.HasUpscaler(Dir);
        SteamGame game = Core.FindSteamGame(Dir);
        bool picked = Picked = !string.IsNullOrEmpty(appId);
        if (picked) SteamName = storeName;
        else if (game != null) SteamName = game.Name;
        BuildId = game == null || game.BuildId == "" ? null : game.BuildId;
        string file = customCover ?? (picked ? Core.FindCover(appId) : game == null ? null : Core.FindCover(game.AppId));
        Cover = null;
        if (file == null || !File.Exists(file)) return;
        var brush = new ImageBrush(LoadBitmap(file)) { Stretch = Stretch.UniformToFill };
        brush.Freeze();
        Cover = brush;
    }

    public static BitmapImage LoadBitmap(string file)
    {
        var img = new BitmapImage();
        img.BeginInit();
        img.CacheOption = BitmapCacheOption.OnLoad; // Datei nicht gesperrt halten
        img.DecodePixelHeight = 540; // nach Höhe: Querformat-Bilder werden aufs Hochformat zugeschnitten und blieben sonst unscharf
        img.UriSource = new Uri(file);
        img.EndInit();
        img.Freeze();
        return img;
    }
}

// Ein Spiel mit dem Paket und der API, die installiert werden sollen.
class Job
{
    public GameRow Row;
    public Source Source;
    public Plan Plan;
    public Release Release; // null = neuestes der Quelle
    public bool RemoveReShade;
}

partial class MainView
{
    readonly Window win;
    readonly ObservableCollection<GameRow> rows = new ObservableCollection<GameRow>();
    readonly TextBlock latestText, modelText, statusLine, emptyText, stateText, countText, selectText;
    readonly Button allButton, techButton, addButton, scanButton, libAddButton, refreshButton, navSettings, backButton, selectRunButton;
    readonly FrameworkElement countBar, selectBar, allBar;
    readonly FrameworkElement head, headBar, appName;
    readonly ScrollViewer gamesScroll;
    readonly HashSet<string> selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // gewählte Spielordner, über Reiter hinweg
    string cardSize = "normal"; // State.cardSize, schon vor dem Laden der Liste fürs Layout gebraucht
    readonly ProgressBar progress;
    readonly Button cancelButton; // Statuszeile: bricht den Paket-Download ab
    System.Threading.CancellationTokenSource downloadCancel;
    readonly TaskbarItemInfo taskbar = new TaskbarItemInfo();
    readonly ItemsControl games;
    readonly CheckBox bgSwitch, indicatorSwitch;
    bool nvOk; // NVIDIA-Karte mit nvapi64.dll: Presets und Indikator sichtbar
    bool removed; // „Alle Daten und Einträge entfernen“ ist gelaufen
    Dictionary<string, uint?> nvGlobalChoice, nvGlobalInitial; // Auswahl der globalen Presets und ihr Stand im Treiber, null = nicht gelesen
    readonly Ellipse stateDot;
    readonly FrameworkElement gamesPage, settingsPage, gamePage;
    readonly StackPanel tabs, libraryList, gameTabs, gameTabHost;
    string activeTab; // gewählter Reiter, null = „Alle“
    // Spielseite: das offene Spiel (sonst null), sein gewählter Reiter und was der Reiter bei jeder Änderung des Spiels nachzieht
    GameRow page;
    string gameTab = "overview"; // overview, optiscaler, dlls, driver, more
    Action gameRefresh;
    Func<bool> gameDirty; // Reiter OptiScaler oder Treiber: true bei ungespeicherten Änderungen
    readonly Button gameBack;
    readonly TextBlock gameSub;
    readonly Grid statusInfo; // Feld „Status“ der Spielseite
    readonly WrapPanel fileMarks; // Feld „Erkannte Dateien“
    readonly ScrollViewer gameTabContent;
    State state;
    Dictionary<Source, Release> latest = new Dictionary<Source, Release>();
    bool busy, scanning;
    FrameworkElement pressedCover;
    bool eatDouble; // Spielseite eben per Klick aufs Bild geöffnet: der zweite Klick eines Doppelklicks zählt nicht
    Grid pressedCard; // Karte unter der gedrückten linken Maustaste
    bool intro = true; // Start: neue Karten erscheinen gestaffelt
    // Windows-Einstellung „Text vergrößern“; WPF folgt ihr nicht von selbst
    static readonly double textScale = TextScale();

    static MainView()
    {
        // lange Tooltips verschwinden sonst nach 5 Sekunden
        ToolTipService.ShowDurationProperty.OverrideMetadata(typeof(DependencyObject), new FrameworkPropertyMetadata(int.MaxValue));
    }

    static double TextScale()
    {
        try { return Math.Max(1, new Windows.UI.ViewManagement.UISettings().TextScaleFactor); }
        catch (Exception) { return 1; } // WinRT nicht verfügbar: normale Größe
    }

    // Vergrößert Inhalt und Mindestgröße; Kontextmenüs und Tooltips bleiben klein
    static void Scale(Window w)
    {
        if (textScale <= 1) return;
        ((FrameworkElement)w.Content).LayoutTransform = new ScaleTransform(textScale, textScale);
        // nie größer als der Arbeitsbereich, sonst ragt das Fenster über den Bildschirmrand
        w.MinWidth = Math.Min(w.MinWidth * textScale, SystemParameters.WorkArea.Width);
        w.MinHeight = Math.Min(w.MinHeight * textScale, SystemParameters.WorkArea.Height);
    }

    public MainView()
    {
        using (var xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
            win = (Window)XamlReader.Load(xaml);
        Scale(win);
        Find<Border>("Backdrop").Background = LoadBackdrop();
        latestText = Find<TextBlock>("LatestText");
        modelText = Find<TextBlock>("ModelText");
        statusLine = Find<TextBlock>("StatusLine");
        emptyText = Find<TextBlock>("EmptyText");
        stateText = Find<TextBlock>("StateText");
        countText = Find<TextBlock>("CountText");
        selectText = Find<TextBlock>("SelectText");
        selectRunButton = Find<Button>("SelectRunButton");
        countBar = Find<FrameworkElement>("CountBar");
        selectBar = Find<FrameworkElement>("SelectBar");
        allBar = Find<FrameworkElement>("AllBar");
        head = Find<FrameworkElement>("Head");
        headBar = Find<FrameworkElement>("HeadBar");
        appName = Find<FrameworkElement>("AppName");
        head.SizeChanged += (s, e) => FitHead();
        allButton = Find<Button>("AllButton");
        techButton = Find<Button>("TechButton");
        // jeder Öffnungsweg (Klick, Rechtsklick, Menütaste, Umschalt+F10) zeigt die gespeicherte Auswahl
        techButton.ContextMenu.Opened += (s, e) =>
        {
            foreach (MenuItem m in techButton.ContextMenu.Items) m.IsChecked = state.dllTechs == null || state.dllTechs.Contains((string)m.Header);
        };
        addButton = Find<Button>("AddButton");
        scanButton = Find<Button>("ScanButton");
        libAddButton = Find<Button>("LibAddButton");
        refreshButton = Find<Button>("RefreshButton");
        navSettings = Find<Button>("NavSettings");
        backButton = Find<Button>("BackButton");
        progress = Find<ProgressBar>("Progress");
        cancelButton = Find<Button>("CancelButton");
        bgSwitch = Find<CheckBox>("BackgroundSwitch");
        indicatorSwitch = Find<CheckBox>("IndicatorSwitch");
        Find<TextBlock>("VersionText").Text = "Version " + Core.AppVersion;
        tabs = Find<StackPanel>("Tabs");
        libraryList = Find<StackPanel>("LibraryList");
        var tabScroll = Find<ScrollViewer>("TabScroll");
        // Mausrad schiebt die Reiter waagerecht, wenn sie nicht ganz hineinpassen
        tabScroll.PreviewMouseWheel += (s, e) => { tabScroll.ScrollToHorizontalOffset(tabScroll.HorizontalOffset - e.Delta / 2.0); e.Handled = true; };
        stateDot = Find<Ellipse>("StateDot");
        gamesPage = Find<FrameworkElement>("GamesPage");
        settingsPage = Find<FrameworkElement>("SettingsPage");
        gamePage = Find<FrameworkElement>("GamePage");
        gameBack = Find<Button>("GameBack");
        gameSub = Find<TextBlock>("GameSub");
        gameTabs = Find<StackPanel>("GameTabs");
        gameTabHost = Find<StackPanel>("GameTabHost");
        gameTabContent = Find<ScrollViewer>("GameTabContent");
        statusInfo = Find<Grid>("StatusInfo");
        fileMarks = Find<WrapPanel>("FileMarks");
        // Spielseite bei geringer Höhe: Kopf in einer Zeile, ohne linke Spalte und Felder, damit der Reiterinhalt mindestens die halbe Fensterhöhe bekommt.
        // Die Seitenhöhe hängt nicht vom Kopf ab: der Wechsel schaukelt beim Ziehen nicht hin und her.
        var gameRoot = Find<FrameworkElement>("GameRoot");
        var gameHead = Find<FrameworkElement>("GameHead");
        var wide = new[] { Find<UIElement>("GameSide"), Find<UIElement>("GameFields") };
        var narrow = new[] { Find<UIElement>("GameCover"), Find<UIElement>("GameTitle") };
        bool compactHead = false;
        gamePage.SizeChanged += (s, e) =>
        {
            bool c = e.NewSize.Height < 560; // Fenster unter rund 640 hoch
            if (e.NewSize.Height == 0 || c == compactHead) return;
            compactHead = c;
            foreach (var x in wide) x.Visibility = c ? Visibility.Collapsed : Visibility.Visible;
            foreach (var x in narrow) x.Visibility = c ? Visibility.Visible : Visibility.Collapsed;
            gameHead.Margin = new Thickness(0, 0, 0, c ? 8 : 14);
            gameRoot.Margin = new Thickness(26, c ? 10 : 18, 26, 0);
            // die Übersicht zeigt im breiten Aufbau weniger Zeilen (FillOverview)
            if (page != null && gameTab == "overview") FillGameTab();
        };
        var gameTabScroll = Find<ScrollViewer>("GameTabScroll");
        gameTabScroll.PreviewMouseWheel += (s, e) => { gameTabScroll.ScrollToHorizontalOffset(gameTabScroll.HorizontalOffset - e.Delta / 2.0); e.Handled = true; };
        games = Find<ItemsControl>("Games");
        games.ItemsSource = rows;
        // beim Start die ersten 12 Karten gestaffelt; der Container entsteht beim Einfügen sofort (WrapPanel ohne Virtualisierung)
        rows.CollectionChanged += (s, e) =>
        {
            if (!intro || e.Action != System.Collections.Specialized.NotifyCollectionChangedAction.Add || e.NewStartingIndex >= 12) return;
            var c = games.ItemContainerGenerator.ContainerFromIndex(e.NewStartingIndex) as UIElement;
            if (c != null) Appear(c, 1, 8, e.NewStartingIndex * 30);
        };
        // Spiel aus der Liste entfernt: seine Seite schließt
        rows.CollectionChanged += (s, e) => { if (page != null && !rows.Contains(page)) CloseGame(); };
        var scroll = gamesScroll = Find<ScrollViewer>("GamesScroll");
        // eine Raste rund 180 px statt 48: eine Kartenreihe ist über 300 px hoch
        scroll.PreviewMouseWheel += (s, e) => { scroll.ScrollToVerticalOffset(scroll.VerticalOffset - e.Delta * 1.5); e.Handled = true; };
        scroll.SizeChanged += (s, e) => SizeCards();
        ShowPage(gamesPage);
        // Größe und Lage vom letzten Mal, aber nur, wenn das Fenster ganz auf den Bildschirmen liegt
        try
        {
            State b = Core.LoadState();
            cardSize = b.cardSize;
            var screens = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
            // unsichtbarer Rahmen von Windows 10/11: bündig am Rand liegt das Fenster rund 7 px außerhalb
            screens.Inflate(8, 8);
            if (b.width > 0 && screens.Contains(new Rect(b.left, b.top, b.width, b.height)))
            {
                win.WindowStartupLocation = WindowStartupLocation.Manual;
                win.Left = b.left; win.Top = b.top; win.Width = b.width; win.Height = b.height;
            }
            if (b.max) win.WindowState = WindowState.Maximized;
        }
        catch (Exception) { } // Start meldet eine kaputte Liste selbst
        MarkCardSize();
        win.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnClick));
        // Kartenmenü: Einträge je Technik beim Öffnen frisch einsetzen
        EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent, new RoutedEventHandler((s, e) => TechEntries((ContextMenu)s)));
        // Kontextmenüs liegen in eigenem Popup-Fenster, ihre Klicks erreichen das Hauptfenster nicht.
        EventManager.RegisterClassHandler(typeof(MenuItem), MenuItem.ClickEvent, new RoutedEventHandler(OnClick));
        // Doppelklick aufs Bild: der zweite Klick träfe sonst einen Knopf der eben geöffneten Spielseite, etwa Laden im Kopf
        win.PreviewMouseLeftButtonDown += (s, e) =>
        {
            if (eatDouble && e.ClickCount > 1) e.Handled = true;
            eatDouble = false;
        };
        win.AddHandler(UIElement.MouseLeftButtonDownEvent, new MouseButtonEventHandler((s, e) =>
        {
            pressedCover = CoverAt(e.OriginalSource);
            Press(CardOf(e.OriginalSource));
        }), true);
        // Karten heben sich unter der Maus (Lift); MouseEnter/-Leave sind direkte Ereignisse, daher Klassen-Handler
        EventManager.RegisterClassHandler(typeof(Grid), UIElement.MouseEnterEvent, new MouseEventHandler((s, e) => Lift(s as Grid)));
        EventManager.RegisterClassHandler(typeof(Grid), UIElement.MouseLeaveEvent, new MouseEventHandler((s, e) => Lift(s as Grid)));
        // Häkchen per Tab erreicht: Lift blendet es ein, solange es den Tastaturfokus hat
        win.AddHandler(Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((s, e) => Lift(CardOf(e.NewFocus))), true);
        win.AddHandler(Keyboard.LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((s, e) => Lift(CardOf(e.OldFocus))), true);
        win.PreviewKeyDown += (s, e) =>
        {
            // Tab folgt der Reihenfolge im WrapPanel, die ZIndex umsortiert: eine von der Maus angehobene Karte käme sonst zuletzt dran
            if (e.Key == Key.Tab)
                foreach (var r in rows)
                {
                    var c = games.ItemContainerGenerator.ContainerFromItem(r) as UIElement;
                    if (c != null) Panel.SetZIndex(c, 0);
                }
            // Esc schließt die Spielseite, sonst beendet es die Auswahl
            if (e.Key == Key.Escape && page != null)
            {
                if (LeaveTab()) CloseGame();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Escape && selected.Count > 0)
            {
                selected.Clear();
                SyncSelection();
                e.Handled = true;
            }
        };
        // Loslassen in einem Dialog erreicht das Fenster nicht
        win.Activated += (s, e) => Press(null);
        win.AddHandler(UIElement.MouseLeftButtonUpEvent, new MouseButtonEventHandler(OnCardUp), true);
        bgSwitch.Click += OnSwitch;
        bgSwitch.IsEnabled = !Core.Isolated; // Testinstanz: echte Aufgabe und Registry bleiben unangetastet
        indicatorSwitch.Click += OnIndicator;
        win.Closing += (s, e) =>
        {
            if (removed) return; // Daten entfernt: keine neue state.json für die Fensterlage
            if (rows.Any(r => r.Working))
            {
                e.Cancel = true;
                Status("Installation läuft, bitte warten.", true);
                return;
            }
            // frisch laden und nur die Fensterfelder ändern: ein Aufruf mit --update kann die Liste inzwischen geändert haben
            try
            {
                State s2 = Core.LoadState();
                if (s2.warning != null) return;
                Rect r2 = win.RestoreBounds;
                s2.left = r2.Left; s2.top = r2.Top; s2.width = r2.Width; s2.height = r2.Height;
                s2.max = win.WindowState == WindowState.Maximized;
                Core.SaveState(s2);
            }
            catch (Exception) { } // Fensterlage ist Komfort, das Schließen geht vor
        };
        win.TaskbarItemInfo = taskbar;
        win.Activated += (s, e) => { if (taskbar.ProgressState == TaskbarItemProgressState.Error) taskbar.ProgressState = TaskbarItemProgressState.None; };
        win.SourceInitialized += (s, e) => DarkTitleBar(win);
        win.Loaded += async (s, e) => await Start();
    }

    T Find<T>(string name) where T : class { return (T)win.FindName(name); }

    // Hintergrundbild aus der exe: einmal dekodiert und eingefroren, sonst ruckelt das Scrollen; null, wenn es fehlt
    public static ImageBrush LoadBackdrop()
    {
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("hintergrund.png"))
        {
            if (s == null) return null;
            var img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.StreamSource = s;
            img.EndInit();
            img.Freeze();
            var brush = new ImageBrush(img) { Stretch = Stretch.UniformToFill };
            brush.Freeze();
            return brush;
        }
    }

    // Kopfzeile: passt die Leiste nicht zwischen Namen und „Alle aktualisieren“, rückt sie in eine eigene Zeile darunter
    void FitHead()
    {
        if (head.ActualWidth == 0) return;
        foreach (var e in new[] { appName, headBar, allBar }) e.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        // 32: Abstände der Leiste zu beiden Seiten; DesiredSize enthält den Rand des jetzigen Zustands, er wird abgezogen, sonst kippt die Zeile hin und her
        double bar = headBar.DesiredSize.Width - headBar.Margin.Left - headBar.Margin.Right;
        bool wrap = appName.DesiredSize.Width + bar + allBar.DesiredSize.Width + 32 > head.ActualWidth;
        // die Messung ohne Grenze darf nicht stehen bleiben: die Reiter würden sonst nicht mehr scrollen
        foreach (var e in new[] { appName, headBar, allBar }) e.InvalidateMeasure();
        Grid.SetRow(headBar, wrap ? 1 : 0);
        Grid.SetColumn(headBar, wrap ? 0 : 1);
        Grid.SetColumnSpan(headBar, wrap ? 3 : 1);
        headBar.HorizontalAlignment = wrap ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        headBar.Margin = wrap ? new Thickness(0, 10, 0, 0) : new Thickness(16, 0, 16, 0);
    }
    public Window Window { get { return win; } }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    static void DarkTitleBar(Window w)
    {
        IntPtr h = new WindowInteropHelper(w).Handle;
        int on = 1, caption = 0x00000000; // COLORREF ist BGR: #000000
        DwmSetWindowAttribute(h, 20, ref on, 4);
        DwmSetWindowAttribute(h, 35, ref caption, 4);
    }

    // Spieleliste, Einstellungen oder Spielseite
    void ShowPage(FrameworkElement show)
    {
        // kurzer Übergang nur beim echten Wechsel, nicht beim Aufbau des Fensters
        bool change = win.IsLoaded && show.Visibility != Visibility.Visible;
        if (change) Appear(show, 1, 6, 0);
        foreach (var p in new[] { gamesPage, settingsPage, gamePage }) p.Visibility = p == show ? Visibility.Visible : Visibility.Collapsed;
        // per Tastatur gewechselt: der gedrückte Knopf verschwindet mit der Seite, Fokus auf das Gegenstück (sonst fängt Tab oben an); Maus lässt den Fokus
        if (change && InputManager.Current.MostRecentInputDevice is KeyboardDevice)
            win.Dispatcher.BeginInvoke(new Action(() => (show == gamePage ? gameBack : show == settingsPage ? backButton : (UIElement)navSettings).Focus()), DispatcherPriority.Loaded);
        // Spielseite verlassen: das Spiel loslassen
        if (show != gamePage && page != null)
        {
            page.PropertyChanged -= OnPageChanged;
            page = null;
            gameRefresh = null;
            gameDirty = null;
            gameTabHost.Children.Clear();
            gamePage.DataContext = null;
        }
    }

    // Klick aufs Bild: öffnet die Spielseite; im Auswahlmodus wählt er aus
    void OpenCard(GameRow row)
    {
        if (selected.Count == 0) { ShowGame(row); return; }
        if (!selected.Remove(row.Dir)) selected.Add(row.Dir);
        SyncSelection();
    }

    void ShowGame(GameRow row)
    {
        if (page != null) page.PropertyChanged -= OnPageChanged;
        page = row;
        gameTab = "overview";
        gamePage.DataContext = row;
        row.PropertyChanged += OnPageChanged;
        gameTabs.Children.Clear();
        string[] keys = { "overview", "optiscaler", "dlls", "driver", "more" }, labels = { "Übersicht", "OptiScaler", "DLSS-Dateien", "Treiber", "Mehr" };
        for (int i = 0; i < keys.Length; i++)
        {
            if (keys[i] == "driver" && !nvOk) continue;
            var b = new Button { Content = labels[i], Tag = "game-tab", CommandParameter = keys[i], Style = (Style)win.Resources["Tab"] };
            AutomationProperties.SetName(b, "Spielreiter: " + labels[i]);
            gameTabs.Children.Add(b);
        }
        FillGameTab();
        ShowPage(gamePage);
    }

    // Zurück zur Liste; die Scrollposition der Liste bleibt
    void CloseGame()
    {
        var cp = page == null ? null : games.ItemContainerGenerator.ContainerFromItem(page) as ContentPresenter;
        var card = cp == null ? null : cp.ContentTemplate.FindName("Open", cp) as UIElement;
        ShowPage(gamesPage);
        // per Tastatur zurück: Fokus auf die Karte des Spiels statt auf „Einstellungen“, nach ShowPage eingereiht
        if (card != null && InputManager.Current.MostRecentInputDevice is KeyboardDevice)
            win.Dispatcher.BeginInvoke(new Action(() => card.Focus()), DispatcherPriority.Loaded);
    }

    // Reiter färben und den Inhalt des gewählten neu bauen
    void FillGameTab()
    {
        foreach (Button b in gameTabs.Children)
        {
            bool on = (string)b.CommandParameter == gameTab;
            b.Background = on ? GameRow.Chosen : Brushes.Transparent;
            b.Foreground = on ? GameRow.White : GameRow.Muted;
            AutomationProperties.SetItemStatus(b, on ? "gewählt" : "");
        }
        gameTabHost.Children.Clear();
        gameRefresh = null;
        gameDirty = null;
        gameTabContent.ScrollToTop();
        if (gameTab == "overview") FillOverview();
        else if (gameTab == "more") FillMore();
        else if (gameTab == "dlls") FillDlls();
        else if (gameTab == "optiscaler") FillFrameGen();
        else if (gameTab == "driver")
        {
            // ohne Spielordner gesperrt (HasDir)
            bool missing = page.Missing;
            if (missing) gameTabHost.Children.Add(new TextBlock { Text = "Der Spielordner fehlt.", Foreground = GameRow.Muted, TextWrapping = TextWrapping.Wrap });
            else
            {
                // eigenes Panel: liest der Treiber noch, wenn der Reiter wechselt, hängt EditNvPreset nichts mehr an
                var task = EditNvPreset(page, GlassBox());
            }
            gameRefresh = () => { if (page.Missing != missing) FillGameTab(); };
        }
        RefreshGame();
    }

    // Frame Generation und Bildqualität (EditFrameGen); solange CanFrameGen falsch ist, der Grund als Text.
    // Baut neu, wenn CanFrameGen wechselt (liest danach die INI neu, etwa nach einem Update); ungespeicherte Änderungen bleiben stehen, dann sperrt die Bindung nur „Speichern“
    void FillFrameGen()
    {
        bool can = page.CanFrameGen;
        if (can) EditFrameGen(page, GlassBox());
        else gameTabHost.Children.Add(new TextBlock
        {
            Text = page.Missing ? "Der Spielordner fehlt." : !page.HasIni ? "Erst OptiScaler installieren, dann lässt sich Frame Generation einstellen."
                : "Gerade läuft eine Aktion. Danach lässt sich Frame Generation hier einstellen.",
            Foreground = GameRow.Muted, TextWrapping = TextWrapping.Wrap
        });
        gameRefresh = () => { if (page.CanFrameGen != can && (gameDirty == null || !gameDirty())) FillGameTab(); };
    }

    // Reiter OptiScaler und Treiber: Inhalt auf Rauchglas, sonst liegt Hinweistext bei kleinem Fenster auf der hellen grünen Bahn
    StackPanel GlassBox()
    {
        var box = new StackPanel();
        gameTabHost.Children.Add(new Border { Style = (Style)win.Resources["Card"], Margin = new Thickness(0), Child = box });
        return box;
    }

    // Reiterwechsel, „Zurück“ und Esc: ungespeicherte Änderungen nicht still verwerfen
    bool LeaveTab()
    {
        return gameDirty == null || !gameDirty() || Confirm("Änderungen verwerfen?", "Die Änderungen in diesem Reiter sind nicht gespeichert.", "Verwerfen");
    }

    void OnPageChanged(object sender, PropertyChangedEventArgs e) { RefreshGame(); }

    // Kopf und Reiter zeigen den neuen Stand; Knöpfe bleiben stehen, damit der Fokus nicht verloren geht
    void RefreshGame()
    {
        var r = page;
        if (r == null) return;
        // API der Installation wie in CurrentJob; ohne eigenes Paket die erkannte
        string installedApi = r.Source == null ? null : GameRow.ApiName(Core.ManifestApi(r.Dir) ?? "DX12");
        gameSub.Text = (r.Installed == null ? r.StatusText : r.SourceText + " " + Core.Short(r.Installed)) + " · "
            + (installedApi ?? (r.Apis == null ? "API wird erkannt" : r.MainApi == null ? "Keine API" : GameRow.ApiName(r.MainApi)));
        FillStatus(r, installedApi);
        FillFileMarks(r);
        if (gameRefresh != null) gameRefresh();
    }

    // Feld „Status“: Paket, Version, Zustand (mit dem Punkt der Karte) und die API der Installation bzw. die, die der Installieren-Dialog vorwählt
    // (wie InstallDialog); alle erkannten APIs stehen in der Übersicht
    void FillStatus(GameRow r, string installedApi)
    {
        string api = installedApi ?? (r.Apis == null ? "Wird erkannt" : GameRow.ApiName(r.MainApi ?? "DX12"));
        string[] labels = { "Paket", "Version", "Zustand", installedApi != null ? "Installiert für" : "Vorschlag" };
        string[] values = { r.SourceText, r.Installed == null ? "–" : Core.Short(r.Installed) + (r.Outdated ? ", neu: " + Core.Short(r.Latest) : ""), r.DotState, api };
        statusInfo.Children.Clear();
        statusInfo.RowDefinitions.Clear();
        for (int i = 0; i < labels.Length; i++)
        {
            statusInfo.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var top = i == 0 ? 0 : 5;
            var l = new TextBlock { Text = labels[i], Foreground = GameRow.Muted, FontSize = 12, Margin = new Thickness(0, top, 14, 0) };
            var v = new TextBlock { Text = values[i], FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0) };
            if (i == 2) v.Inlines.InsertBefore(v.Inlines.FirstInline, new InlineUIContainer(new Ellipse { Width = 7, Height = 7, Fill = r.DotBrush, Margin = new Thickness(0, 0, 6, 1) }));
            Grid.SetRow(l, i);
            Grid.SetRow(v, i);
            Grid.SetColumn(v, 1);
            statusInfo.Children.Add(l);
            statusInfo.Children.Add(v);
        }
    }

    // Feld „Erkannte Dateien“: je Technik eine Marke wie auf der Karte, mit der höchsten gefundenen Version
    void FillFileMarks(GameRow r)
    {
        fileMarks.Children.Clear();
        string none = r.Missing ? "Der Spielordner fehlt." : r.DllFound == null ? "Wird gelesen …" : r.Techs == null ? "Nicht durchsucht: Lesefehler im Spielordner." : r.DllLocked ? "Nicht durchsucht: ausgeschlossen oder gesperrt."
            : r.DllFound.Count == 0 ? "Keine DLSS-, FSR-, XeSS-, Streamline- oder DirectStorage-Dateien gefunden." : null;
        if (none != null) { fileMarks.Children.Add(new TextBlock { Text = none, Foreground = GameRow.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap }); return; }
        foreach (var g in r.DllFound.GroupBy(f => f.Tech).OrderBy(g => Array.IndexOf(Core.DllTechs, g.Key)))
        {
            var have = g.Where(f => f.Have != null).Select(f => f.Have).DefaultIfEmpty().Max();
            var mark = new StackPanel { Orientation = Orientation.Horizontal };
            mark.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = GameRow.TechBrush(g.Key), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 6, 0) });
            mark.Children.Add(new TextBlock { Text = g.Key, FontSize = 12, FontWeight = FontWeights.SemiBold });
            if (have != null) mark.Children.Add(new TextBlock { Text = " " + Core.Short(have), FontSize = 12, Foreground = (Brush)win.Resources["Sub"] });
            fileMarks.Children.Add(new Border
            {
                Child = mark, BorderBrush = GameRow.Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7),
                Padding = new Thickness(8, 2, 9, 3), Margin = new Thickness(0, 0, 6, 6), ToolTip = string.Join("\n", g.Select(f => f.Name + (f.Have == null ? "" : " " + Core.Short(f.Have))))
            });
        }
    }

    // Karte wie in den Einstellungen: Titel und Erklärung links, Knopf rechts. enabled, visible: Eigenschaften des Spiels (GameRow)
    Border PageAction(string tag, string title, string button, string hint, string enabled, string visible = null)
    {
        var b = new Button { Content = button, Tag = tag, Style = (Style)win.Resources["Quiet"], VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(b, title);
        if (enabled != null) b.SetBinding(UIElement.IsEnabledProperty, enabled);
        DockPanel.SetDock(b, Dock.Right);
        var text = new StackPanel { Margin = new Thickness(0, 0, 20, 0) };
        text.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold });
        text.Children.Add(new TextBlock { Text = hint, Foreground = GameRow.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        var card = new Border { Style = (Style)win.Resources["Card"], Child = new DockPanel { Children = { b, text } } };
        if (visible != null) card.SetBinding(UIElement.VisibilityProperty, visible);
        gameTabHost.Children.Add(card);
        return card;
    }

    void FillOverview()
    {
        var info = new Grid();
        info.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        info.ColumnDefinitions.Add(new ColumnDefinition());
        var values = new Dictionary<string, TextBlock>();
        var labels = new List<string> { "Paket", "Erkannte APIs", "ReShade", "Ordner", "Launcher", "Hinweis" };
        // breiter Aufbau: Paket steht im Feld „Status“, der Ordner unter dem Cover; MainView baut beim Umschalten neu
        if (Find<UIElement>("GameFields").Visibility == Visibility.Visible) { labels.Remove("Paket"); labels.Remove("Ordner"); }
        for (int i = 0; i < labels.Count; i++)
        {
            info.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var top = new Thickness(0, i == 0 ? 0 : 8, 24, 0);
            var l = new TextBlock { Text = labels[i], Foreground = GameRow.Muted, Margin = top };
            var v = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top.Top, 0, 0) };
            Grid.SetRow(l, i);
            Grid.SetRow(v, i);
            Grid.SetColumn(v, 1);
            info.Children.Add(l);
            info.Children.Add(v);
            values[labels[i]] = v;
        }
        // Zeilen, die im breiten Aufbau fehlen, laufen ins Leere
        var spare = new TextBlock();
        Func<string, TextBlock> row = k => values.ContainsKey(k) ? values[k] : spare;
        gameTabHost.Children.Add(new Border { Style = (Style)win.Resources["Card"], Child = info });
        // Installieren nur ohne Paket; „pill“ installiert, solange PillInstall gilt (Freigabe unten)
        var install = PageAction("pill", "Installieren", "Installieren", "OptiScaler in dieses Spiel bringen. Paket, Grafik-API und ReShade wählst du davor.", null);
        var change = PageAction("switch", "Installation ändern (Paket, API, ReShade)", "Ändern", "Anderes Paket, andere Grafik-API oder ReShade dazu oder weg.", "CanSwitch");
        var prev = PageAction("previous", "Vorherige Version installieren", "Installieren", "Eine ältere Version desselben Pakets, falls die neue Probleme macht. Die OptiScaler.ini wird vorher gesichert.", "CanPrevious");
        PageAction("changes", "Änderungen des letzten Updates", "Anzeigen", "Welche INI-Werte übernommen, vom Update geändert oder zu prüfen sind, und was die Version neu macht. Deutsch oder Englisch.", "HasDir");
        PageAction("open", "Ordner öffnen", "Öffnen", "Zeigt den Spielordner im Explorer.", "HasDir");
        var uninstall = PageAction("uninstall", "Deinstallieren", "Deinstallieren", "Entfernt OptiScaler aus dem Spiel, auch eine fremde Installation wie DLSS Enabler oder DLSS Unlocked. Die OptiScaler.ini wird vorher gesichert, das Spiel bleibt in der Liste.", "CanUninstall");
        ((Button)((DockPanel)uninstall.Child).Children[0]).Foreground = GameRow.Red;
        var installButton = (Button)((DockPanel)install.Child).Children[0];
        gameRefresh = () =>
        {
            var r = page;
            row("Paket").Text = r.Installed == null ? r.StatusText
                : r.SourceText + ": installiert " + Core.Short(r.Installed) + (r.Latest == null ? "" : ", verfügbar " + Core.Short(r.Latest)) + " · " + r.StatusText;
            row("Erkannte APIs").Text = r.Apis == null ? "Wird erkannt" : r.Apis.Count == 0 ? "Keine gefunden. Ist das der Ordner mit der Spiel-EXE?" : string.Join(", ", r.Apis.Select(GameRow.ApiName));
            row("ReShade").Text = r.ReShade == null ? (r.ReShadeBackup != null ? "Nicht installiert, Sicherung vorhanden" : "Nicht installiert")
                : "Installiert als " + System.IO.Path.GetFileName(r.ReShade) + (r.ReShadeVersion == null ? "" : ", Version " + Core.Short(r.ReShadeVersion))
                    + (r.ReShadeOutdated ? ", neu: " + Core.Short(GameRow.ReShadeLatest) : "");
            row("Ordner").Text = r.Dir + (r.Missing ? " (fehlt)" : "");
            row("Launcher").Text = r.Launcher;
            row("Hinweis").Text = r.NoteText == "" ? "Keiner" : r.NoteText;
            row("Hinweis").Foreground = r.NoteText == "" ? GameRow.Muted : r.NoteBrush;
            install.Visibility = r.Absent ? Visibility.Visible : Visibility.Collapsed;
            change.Visibility = prev.Visibility = r.Absent ? Visibility.Collapsed : Visibility.Visible;
            installButton.IsEnabled = r.PillInstall && r.CanInstall;
        };
    }

    void FillMore()
    {
        PageAction("rename", "Name ändern", "Ändern", "Eigener Name in der Liste. Leer lassen: wieder der Name aus Steam oder dem Ordner.", null);
        PageAction("cover", "Bild ändern", "Ändern", "Bild aus dem Steam-Store suchen oder eine eigene Bilddatei wählen.", "CanAct");
        PageAction("cover-reset", "Standardbild verwenden", "Zurücksetzen", "Verwirft das gewählte Bild und den Namen aus dem Store.", "CanAct", "CustomCoverVisibility");
        PageAction("reshade-update", "ReShade aktualisieren", "Aktualisieren", "Neueste ReShade-Version unter dem bisherigen Dateinamen, zusammen mit einem anstehenden OptiScaler-Update.", "CanInstall", "ReShadeUpdateVisibility");
        PageAction("reshade-restore", "ReShade wiederherstellen", "Wiederherstellen", "Holt das zuletzt entfernte ReShade aus der Sicherung zurück.", "CanInstall", "ReShadeRestoreVisibility");
        PageAction("reshade", "ReShade entfernen", "Entfernen", "Verschiebt ReShade samt Shadern, Add-ons und Einstellungen in die Sicherung.", "CanRemoveReShade", "ReShadeVisibility");
        PageAction("remove", "Aus der Liste entfernen", "Entfernen", "Installierte Dateien bleiben im Spiel. Zurück in die Liste: „Spiel hinzufügen“ und die EXE wählen.", "CanAct");
    }

    // Alle Dateien des Spiels mit Versionen; liest im Hintergrund neu, wenn eine Aktion endet oder sich der DLL-Stand der Karte ändert
    void FillDlls()
    {
        var note = new TextBlock { Foreground = GameRow.Amber, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12), Visibility = Visibility.Collapsed };
        gameTabHost.Children.Add(note);
        var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        Func<string, string, string, Button> add = (tag, label, enabled) =>
        {
            var b = new Button { Content = label, Tag = tag, Style = (Style)win.Resources["Quiet"], Margin = new Thickness(0, 0, 8, 8) };
            if (enabled != null) b.SetBinding(UIElement.IsEnabledProperty, enabled);
            bar.Children.Add(b);
            return b;
        };
        var all = add("dlls", "Alle aktualisieren", null);
        add("dlls-restore", "Zurückholen", "CanDlls");
        add("backups", "Sicherungen anzeigen", "HasDir");
        gameTabHost.Children.Add(bar);
        var skip = new CheckBox { Tag = "dll-skip", Style = (Style)win.Resources["Switch"], VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(skip, "Von DLL-Updates ausschließen");
        skip.SetBinding(ToggleButton.IsCheckedProperty, new System.Windows.Data.Binding("DllExcluded") { Mode = System.Windows.Data.BindingMode.OneWay });
        skip.SetBinding(UIElement.IsEnabledProperty, "CanAct");
        DockPanel.SetDock(skip, Dock.Right);
        var text = new StackPanel { Margin = new Thickness(0, 0, 20, 0) };
        text.Children.Add(new TextBlock { Text = "Von DLL-Updates ausschließen", FontSize = 14, FontWeight = FontWeights.SemiBold });
        text.Children.Add(new TextBlock { Text = "„Alle aktualisieren“ und das Laden über die Karte lassen die Dateien dieses Spiels dann aus.", Foreground = GameRow.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        gameTabHost.Children.Add(new Border { Style = (Style)win.Resources["Card"], Child = new DockPanel { Children = { skip, text } } });
        var files = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        files.Children.Add(new TextBlock { Text = "Liest die Dateien …", Foreground = GameRow.Muted });
        gameTabHost.Children.Add(files);

        int pending = 0; // Updates in den gewählten Techniken, wie sie „Alle aktualisieren“ ersetzen würde
        string key = null; // Stand der Karte beim letzten Lesen
        bool reading = false, again = false, busyBefore = false;
        Action refresh = null;
        Action read = null;
        read = async () =>
        {
            if (reading) { again = true; return; }
            reading = true;
            var r = page;
            string dir = r.Dir, ac = null, error = null;
            bool blocked = false, excluded = state.dllSkip.Contains(dir, StringComparer.OrdinalIgnoreCase);
            var techs = state.dllTechs;
            List<DllFinding> found = null;
            await Task.Run(() =>
            {
                try
                {
                    found = Core.DllScan(dir, null);
                    ac = Core.AntiCheat(dir);
                    blocked = Core.DllBlocked(dir);
                }
                catch (Exception e) { error = e.Message; }
            });
            reading = false;
            if (gameRefresh != refresh) return; // Reiter oder Seite inzwischen gewechselt
            if (again) { again = false; read(); return; }
            files.Children.Clear();
            bool locked = excluded || blocked;
            // ohne Update kein rot-grünes „alt → neu“: die Karte zeigt die Version und den Grund in Grau
            if (locked && found != null) foreach (var f in found.Where(f => f.Skip == null)) f.Skip = blocked ? "gesperrt" : "ausgeschlossen";
            pending = locked || found == null ? 0 : found.Count(f => f.Skip == null && (techs == null || techs.Contains(f.Tech)));
            var notes = new List<string>();
            if (ac != null) notes.Add("Anti-Cheat erkannt: " + ac + ". Online kann eine veränderte Spieldatei zu einer Sperre führen; vor dem Aktualisieren kommt eine Rückfrage.");
            if (blocked) notes.Add("Das Spiel steht auf der Sperrliste von DLSS Updater: Dateien werden nicht ersetzt.");
            else if (excluded) notes.Add("Von DLL-Updates ausgeschlossen: Dateien werden nicht ersetzt.");
            note.Text = string.Join("\n", notes);
            note.Visibility = notes.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (error != null) files.Children.Add(new TextBlock { Text = error, Foreground = GameRow.Red, TextWrapping = TextWrapping.Wrap });
            else if (found.Count == 0) files.Children.Add(new TextBlock { Text = "Keine DLSS-, FSR-, XeSS-, Streamline- oder DirectStorage-Dateien gefunden.", Foreground = GameRow.Muted, TextWrapping = TextWrapping.Wrap });
            else DllCards(files, null, found, (tech, list) =>
            {
                if (locked || !list.Any(f => f.Skip == null)) return null;
                var b = new Button { Content = "Aktualisieren", Tag = "dlls-tech", CommandParameter = tech, Style = (Style)win.Resources["Quiet"], Padding = new Thickness(12, 4, 12, 4) };
                AutomationProperties.SetName(b, "Aktualisieren: " + tech);
                b.SetBinding(UIElement.IsEnabledProperty, "CanDlls");
                return b;
            });
            refresh();
        };
        refresh = () =>
        {
            var r = page;
            all.Content = "Alle aktualisieren (" + pending + ")";
            all.IsEnabled = r.CanDlls && pending > 0;
            // neu lesen, sobald eine Aktion endet oder sich der DLL-Stand der Karte ändert; währenddessen nicht.
            // Erstes Lesen auch während einer Aktion an einem anderen Spiel (Busy gilt für alle Karten), sonst bliebe „Liest die Dateien …“ stehen
            if (r.Working || (r.Busy && key != null)) { busyBefore = true; return; }
            string now = r.DllExcluded + "|" + r.DllHint + "|" + r.Installed + "|" + r.Missing;
            if (now == key && !busyBefore) return;
            key = now;
            busyBefore = false;
            read();
        };
        gameRefresh = refresh;
    }

    // Reiter „Alle“ und je Launcher mit Spielen; blendet Karten anderer Launcher aus und erneuert die Zähler
    void ApplyTab()
    {
        var names = rows.Select(r => r.Launcher).Distinct().OrderBy(n => n == "Steam" ? 0 : n == "Eigene" ? 2 : 1).ThenBy(n => n).ToList();
        if (activeTab != null && !names.Contains(activeTab)) activeTab = null;
        names.Insert(0, "Alle");
        if (!tabs.Children.Cast<Button>().Select(b => (string)b.Content).SequenceEqual(names))
        {
            tabs.Children.Clear();
            foreach (string n in names)
            {
                var b = new Button { Content = n, Tag = "tab", Style = (Style)win.Resources["Tab"] };
                AutomationProperties.SetName(b, "Reiter: " + n);
                tabs.Children.Add(b);
            }
        }
        foreach (Button b in tabs.Children)
        {
            bool on = (string)b.Content == (activeTab ?? "Alle");
            b.Background = on ? GameRow.Chosen : Brushes.Transparent;
            b.Foreground = on ? GameRow.White : GameRow.Muted;
            AutomationProperties.SetItemStatus(b, on ? "gewählt" : "");
        }
        foreach (var r in rows)
        {
            bool hide = activeTab != null && r.Launcher != activeTab;
            if (hide != r.Hidden) { r.Hidden = hide; r.Changed(); }
        }
        SyncSelection();
    }

    // Spalten bündig bis zum rechten Rand: Platz für die Bildlaufleiste bleibt immer frei (WPF macht sie systembreit,
    // nicht 8 px), sonst springt die Spaltenzahl, sobald sie erscheint; der Kartenabstand (14) darf darunter
    void SizeCards()
    {
        double w = Core.CardWidth(Math.Floor(gamesScroll.ActualWidth) - 8 - SystemParameters.VerticalScrollBarWidth + 14, cardSize); // 8: linker Rand der Liste
        win.Resources["CardW"] = w;
        win.Resources["CoverH"] = Math.Round((w - 16) * 248 / 178); // 16: Rahmen samt Innenabstand links und rechts
    }

    // Kartengröße in den Einstellungen: die gewählte wie ein Reiter färben
    void MarkCardSize()
    {
        foreach (Button b in Find<StackPanel>("CardSizes").Children)
        {
            bool on = (string)b.CommandParameter == cardSize;
            b.Background = on ? GameRow.Chosen : Brushes.Transparent;
            b.Foreground = on ? GameRow.White : GameRow.Muted;
            AutomationProperties.SetItemStatus(b, on ? "gewählt" : "");
        }
    }

    // Häkchen und Leiste folgen der Auswahl; Spiele, die nicht mehr in der Liste stehen, fallen heraus
    void SyncSelection()
    {
        selected.RemoveWhere(d => !rows.Any(r => string.Equals(r.Dir, d, StringComparison.OrdinalIgnoreCase)));
        GameRow.AnySelected = selected.Count > 0;
        foreach (var r in rows) { r.Selected = selected.Contains(r.Dir); r.Changed(); }
        // Häkchen aller Karten folgen dem Auswahlmodus (Lift)
        foreach (var r in rows)
        {
            var cp = games.ItemContainerGenerator.ContainerFromItem(r) as ContentPresenter;
            // nie gezeigte Karten (anderer Reiter) haben noch keine Vorlage: dort gilt der Trigger
            if (cp != null && VisualTreeHelper.GetChildrenCount(cp) > 0) Lift(cp.ContentTemplate.FindName("Card", cp) as Grid);
        }
        UpdateSummary();
    }

    // Kartenmenü: unter „DLSS-Dateien aktualisieren“ je Technik mit anstehenden Updates „nur <Technik> (N)“
    void TechEntries(ContextMenu menu)
    {
        var row = menu.DataContext as GameRow;
        if (row == null) return;
        foreach (var old in menu.Items.OfType<MenuItem>().Where(m => "dlls-tech".Equals(m.Tag)).ToList()) menu.Items.Remove(old);
        int at = menu.Items.IndexOf(menu.Items.OfType<MenuItem>().First(m => "dlls".Equals(m.Tag)));
        foreach (string t in Core.DllTechs.Where(row.DllTechCounts.ContainsKey).Reverse())
            menu.Items.Insert(at + 1, new MenuItem
            {
                Header = "nur " + t + " (" + row.DllTechCounts[t] + ")", Tag = "dlls-tech", CommandParameter = t, IsEnabled = row.CanDlls,
                Style = (Style)win.Resources["MenuEntry"], Margin = new Thickness(14, 0, 0, 0)
            });
    }

    // „Alle aktualisieren“ und „Auswahl aktualisieren“: Vorschau, OptiScaler-Jobs, dann die DLLs. false = in der Vorschau oder beim Download abgebrochen
    async Task<bool> UpdateMany(List<GameRow> list)
    {
        var jobs = list.Where(r => r.Outdated).Select(CurrentJob).ToList();
        // Anti-Cheat-Spiele kommen mit, DllUpdate überspringt und nennt sie
        var dlls = list.Where(r => r.DllUpdates > 0).ToList();
        if (dlls.Count > 0 && !await PreviewDlls(dlls, false,
                jobs.Count == 0 ? null : "OptiScaler-Update:\n" + string.Join("\n", jobs.Select(j => j.Row.Name)))) return false;
        if (jobs.Count > 0 && !await Run(jobs)) return false; // Download abgebrochen: auch keine DLLs, die Auswahl bleibt
        if (dlls.Count > 0) await UpdateDlls(dlls, false, jobs.Count > 0 ? "OptiScaler: " + statusLine.Text : null);
        return true;
    }

    // Bewegung nur über RenderTransform und Opacity, nie über das Layout.
    // Wunsch des Nutzers: Bewegung immer, auch wenn Windows-Animationen aus sind
    static bool Motion { get { return true; } }
    static readonly KeySpline easeOut = new KeySpline(0.23, 1, 0.32, 1); // kräftiges Ease-out, ohne Überschwingen

    // ohne Startwert: beginnt beim aktuellen Wert, schnelles Rein und Raus springt nicht
    static void To(IAnimatable target, DependencyProperty p, double value, int ms)
    {
        var a = new DoubleAnimationUsingKeyFrames();
        a.KeyFrames.Add(new SplineDoubleKeyFrame(value, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), easeOut));
        target.BeginAnimation(p, a);
    }

    // Erscheinen: blendet nach delay ms ein und gleitet bzw. wächst in die Ruhelage; danach gilt wieder der eigene Wert
    static void Appear(UIElement e, double scale, double y, int delay)
    {
        if (!Motion) return;
        var s = new ScaleTransform();
        var t = new TranslateTransform();
        e.RenderTransformOrigin = new Point(0.5, 0.5);
        e.RenderTransform = new TransformGroup { Children = { s, t } };
        Action<IAnimatable, DependencyProperty, double, double> run = (target, p, from, to) =>
        {
            var a = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay))));
            a.KeyFrames.Add(new SplineDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay + 220)), easeOut));
            target.BeginAnimation(p, a);
        };
        run(e, UIElement.OpacityProperty, 0, 1);
        run(s, ScaleTransform.ScaleXProperty, scale, 1);
        run(s, ScaleTransform.ScaleYProperty, scale, 1);
        run(t, TranslateTransform.YProperty, y, 0);
    }

    static Grid CardOf(object source)
    {
        for (var d = source as DependencyObject; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
        {
            var g = d as Grid;
            if (g != null && "card".Equals(g.Tag)) return g;
        }
        return null;
    }

    void Press(Grid card)
    {
        var old = pressedCard;
        pressedCard = card;
        Lift(old);
        Lift(card);
    }

    // Karte angehoben (Maus darüber): nur das Bild hebt sich im Rahmen (4 px, 1,03) mit Schatten; gedrückt: kleiner
    void Lift(Grid card)
    {
        var cp = card == null || !"card".Equals(card.Tag) ? null : VisualTreeHelper.GetParent(card) as ContentPresenter;
        if (cp == null) return;
        bool up = card.IsMouseOver;
        bool down = up && card == pressedCard && Mouse.LeftButton == MouseButtonState.Pressed;
        Func<string, FrameworkElement> part = n => (FrameworkElement)cp.ContentTemplate.FindName(n, cp);
        var cover = part("Cover");
        if (!(cover.RenderTransform is TransformGroup)) cover.RenderTransform = new TransformGroup { Children = { new ScaleTransform(), new TranslateTransform() } };
        var parts = (TransformGroup)cover.RenderTransform;
        bool move = Motion;
        int ms = down ? 150 : 200;
        double scale = !move ? 1 : down ? 0.98 : up ? 1.03 : 1;
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) To(parts.Children[0], p, scale, ms);
        To(parts.Children[1], TranslateTransform.YProperty, move && up && !down ? -4 : 0, ms);
        To(part("Shadow"), UIElement.OpacityProperty, up ? (down ? 0.5 : 1) : 0, ms);
        // Kante in der Farbe des Zustands
        To(part("Edge"), UIElement.OpacityProperty, up ? 1 : 0, ms);
        // Häkchen bei Maus, Auswahl oder Tastaturfokus darauf; das Launcher-Schild rückt dafür nach rechts.
        // Nur Fokus per Tastatur: ein Klick lässt den Fokus im Häkchen, es bliebe sonst nach dem Wegziehen stehen
        bool check = card.IsMouseOver || GameRow.AnySelected || (part("Check").IsKeyboardFocused && InputManager.Current.MostRecentInputDevice is KeyboardDevice);
        var badge = part("Badges");
        if (badge.ReadLocalValue(UIElement.RenderTransformProperty) == DependencyProperty.UnsetValue)
            badge.RenderTransform = new TranslateTransform(badge.RenderTransform.Value.OffsetX, 0); // Trigger-Wert übernehmen, sonst springt es
        To(badge.RenderTransform, TranslateTransform.XProperty, check ? 30 : 0, ms);
        To(part("Check"), UIElement.OpacityProperty, check ? 1 : 0, ms);
        // über den Nachbarn, damit Schatten und Rand nicht unter deren Karte verschwinden
        Panel.SetZIndex(cp, up ? 1 : 0);
    }

    void Status(string text, bool error = false)
    {
        statusLine.Text = text;
        statusLine.ToolTip = text == "" ? null : text;
        statusLine.Foreground = error ? GameRow.Red : (Brush)win.Resources["Muted"];
        if (error) Core.Log(text);
        // Screenreader liest die Zeile vor (LiveSetting im XAML)
        var peer = UIElementAutomationPeer.CreatePeerForElement(statusLine);
        if (text != "" && peer != null) peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    void SetBusy(bool value, string label = "Bereit", bool checking = false)
    {
        busy = value;
        // eine Quelle fehlt (GitHub oder unbekanntes Release-Format): nicht grün "Bereit" behaupten
        bool limited = !value && latest.Count < Core.Sources.Length;
        stateText.Text = limited ? "Eingeschränkt" : label;
        // Bernstein heißt „Update da“ oder Warnung; laufende Arbeit ist weiß
        stateDot.Fill = limited ? GameRow.Amber : value ? GameRow.White : (Brush)win.Resources["Green"];
        addButton.IsEnabled = scanButton.IsEnabled = libAddButton.IsEnabled = refreshButton.IsEnabled = !value;
        // ein voller Balken im Leerlauf läse sich wie "fertig"
        progress.IsIndeterminate = value;
        progress.Visibility = value ? Visibility.Visible : Visibility.Hidden;
        foreach (var r in rows) { r.Busy = value && !checking; r.Checking = value && checking; r.Changed(); }
        UpdateSummary();
    }

    void UpdateSummary()
    {
        // Spiele mit OptiScaler- oder DLL-Update; Anti-Cheat-Spiele überspringt „Alle“ bei den DLLs. Gilt für alle Reiter.
        Func<GameRow, bool> pending = r => r.Outdated || (r.DllUpdates > 0 && r.DllAntiCheat == null);
        int all = rows.Count(pending);
        allButton.Content = all > 0 ? "Alle aktualisieren (" + all + ")" : "Alle aktualisieren";
        allButton.IsEnabled = !busy && all > 0;
        // mit Auswahl ersetzt die Auswahl-Leiste die Zählerzeile; gezählt wie bei „Alle“
        int chosen = rows.Count(r => selected.Contains(r.Dir) && pending(r));
        selectBar.Visibility = selected.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        countBar.Visibility = selected.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
        // Hidden statt Collapsed: die Kopfzeile behält ihre Aufteilung
        allBar.Visibility = selected.Count > 0 ? Visibility.Hidden : Visibility.Visible;
        selectText.Text = selected.Count + " gewählt";
        selectRunButton.Content = chosen > 0 ? "Auswahl aktualisieren (" + chosen + ")" : "Auswahl aktualisieren";
        selectRunButton.IsEnabled = !busy && chosen > 0;
        // Zähler des gewählten Reiters, gezählt wie die Kapseln auf den Karten
        var shown = rows.Where(r => !r.Hidden).ToList();
        var parts = new List<string> { shown.Count == 1 ? "1 Spiel" : shown.Count + " Spiele" };
        Action<int, string> add = (n, label) => { if (n > 0) parts.Add(n + label); };
        add(shown.Count(r => r.PillText == "Aktuell"), " aktuell");
        add(shown.Count(r => r.PillLoad), " mit Updates");
        add(shown.Count(r => r.Absent), " nicht installiert");
        countText.Text = string.Join(" · ", parts);
        FitHead(); // Reiter und Zahl im Knopf ändern die Breiten
        emptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        emptyText.Text = scanning ? "Suche Spiele …" : "Keine Spiele in der Liste. Füge ein Spiel hinzu oder suche in den Einstellungen nach Spielen.";
    }

    // Vorhandene Karten bleiben, nur neue werden geladen; read: neue Karten gleich prüfen statt auf Refresh zu warten
    async Task Rebuild(bool read)
    {
        var fresh = new List<GameRow>();
        for (int i = 0; i < state.games.Count; i++)
        {
            string g = state.games[i];
            var r = rows.FirstOrDefault(x => string.Equals(x.Dir, g, StringComparison.OrdinalIgnoreCase));
            if (r == null)
            {
                string name, launcherName;
                state.names.TryGetValue(g, out name);
                state.launcherNames.TryGetValue(g, out launcherName);
                r = new GameRow { Dir = g, CustomName = name, LauncherName = launcherName, Apis = null, DllExcluded = state.dllSkip.Contains(g, StringComparer.OrdinalIgnoreCase), Launcher = Core.LauncherOf(state.launchers, g) };
                fresh.Add(r);
                rows.Insert(i, r);
            }
            else if (rows.IndexOf(r) != i) rows.Move(rows.IndexOf(r), i);
        }
        // nicht mehr in der Liste (etwa umgezogen): stehen jetzt hinten
        while (rows.Count > state.games.Count) rows.RemoveAt(rows.Count - 1);
        if (read)
        {
            var known = latest;
            await Task.Run(() => { foreach (var r in fresh) r.Read(known); });
            foreach (var r in fresh) r.Changed();
        }
        ApplyTab();
        // erst alle Bilder, dann die langsame API-Erkennung
        foreach (var r in fresh) await LoadExtras(r);
        await FindStoreIds(fresh);
        foreach (var r in fresh.Where(x => x.Apis == null)) await DetectApis(r);
        // beim Start sucht Start() selbst, nach dem Laden der Liste
        if (read) await ScanDlls(fresh, false);
    }

    // Zählt die anstehenden DLL-Updates je Karte; online: Versions- und Sperrliste vorher neu laden
    async Task ScanDlls(List<GameRow> list, bool online)
    {
        var techs = state.dllTechs;
        if (online) await Task.Run(() => Core.DllManifest(true)); // Fehler protokolliert DllManifest selbst
        foreach (var r in list)
        {
            string dir = r.Dir;
            bool excluded = state.dllSkip.Contains(dir, StringComparer.OrdinalIgnoreCase);
            await Task.Run(() =>
            {
                try
                {
                    // alle Techniken für die Marken auf der Karte, gezählt nur die gewählten
                    // ausgeschlossene und gesperrte Spiele nicht durchsuchen (InUse öffnet DLLs exklusiv); ihre Karte bleibt ohne Marken
                    r.DllLocked = excluded || Core.DllBlocked(dir);
                    var all = r.DllLocked ? new List<DllFinding>() : Core.DllScan(dir, null);
                    r.Techs = GameRow.TechMarks(all.Select(f => f.Tech));
                    r.DllFound = all;
                    var found = all.Where(f => f.Skip == null && (techs == null || techs.Contains(f.Tech))).ToList();
                    r.DllAntiCheat = Core.AntiCheat(dir);
                    r.DllHint = found.Count == 0 ? null : string.Join("\n", found.Select(f => f.Tech + " " + f.Name + ": " + Core.Short(f.Have) + " → " + Core.Short(f.Want)));
                    r.DllFirst = found.Count == 0 ? null : found[0].Name + " " + Core.Short(found[0].Have) + " → " + Core.Short(found[0].Want);
                    r.DllUpdates = found.Count;
                    r.DllTechCounts = found.GroupBy(f => f.Tech).ToDictionary(g => g.Key, g => g.Count());
                }
                catch (Exception) { r.DllUpdates = 0; r.DllTechCounts = new Dictionary<string, int>(); r.Techs = null; r.DllFound = new List<DllFinding>(); } // Techs null: FillFileMarks meldet den Lesefehler statt „Keine … gefunden“
            });
            r.DllExcluded = excluded;
            r.Changed();
        }
        UpdateSummary();
    }

    // Führt die DLL-Aktion je Spiel aus und zeigt danach eine Zusammenfassung; intro steht oben im Dialog
    async Task RunDlls(List<GameRow> list, string label, string done, Func<string, Action<string>, DllResult> op, string intro = null)
    {
        SetBusy(true, label);
        int count = 0;
        var skipped = new List<string>();
        var errors = new List<string>();
        var doneLines = new List<string>();
        var changed = new List<KeyValuePair<string, List<DllFinding>>>(); // je Spiel die ersetzten Dateien
        foreach (var row in list)
        {
            string dir = row.Dir, name = row.Name;
            Status(label + ": " + name);
            Action<string> progress = t => win.Dispatcher.BeginInvoke(new Action(() => Status(name + ": " + DllLine(t))));
            try
            {
                DllResult r = await Task.Run(() => op(dir, progress));
                count += r.Updated + r.Restored;
                if (r.Changed.Count > 0) changed.Add(new KeyValuePair<string, List<DllFinding>>(name, r.Changed));
                else doneLines.AddRange(r.Done.Select(s => name + ": " + DllLine(s)));
                skipped.AddRange(r.Skipped.Select(s => name + ": " + DllLine(s)));
                errors.AddRange(r.Errors.Select(s => name + ": " + DllLine(s)));
            }
            catch (Exception e) { errors.Add(name + ": " + e.Message); }
        }
        SetBusy(false);
        string line = count + (count == 1 ? " Datei " : " Dateien ") + done + ", " + skipped.Count + " übersprungen, " + errors.Count + " Fehler.";
        Status(line, errors.Count > 0);
        var panel = new StackPanel();
        Action<string, Brush> say = (t, brush) => panel.Children.Add(new TextBlock { Text = t, Foreground = brush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14) });
        say((intro == null ? "" : intro + "\n\n") + "DLSS-Dateien: " + line, GameRow.White);
        foreach (var kv in changed) DllCards(panel, kv.Key, kv.Value);
        if (doneLines.Count > 0) say(char.ToUpper(done[0]) + done.Substring(1) + ":\n" + string.Join("\n", doneLines), GameRow.White);
        if (skipped.Count > 0) say("Übersprungen:\n" + string.Join("\n", skipped), GameRow.Muted);
        if (errors.Count > 0) say("Fehler:\n" + string.Join("\n", errors), GameRow.Red);
        await ScanDlls(list, false);
        Inform("DLSS-Dateien", panel, 560);
    }

    // Zeigt vor dem Ersetzen jede Datei mit alter und neuer Version; head: Zeilen, die davor stehen (OptiScaler-Updates). false = abgebrochen
    async Task<bool> PreviewDlls(List<GameRow> list, bool evenWithAntiCheat, string head = null, ICollection<string> only = null)
    {
        SetBusy(true, "Prüft DLLs");
        await Task.Run(() => Core.DllManifest(true));
        var techs = only ?? state.dllTechs;
        // je Spiel: Dateien, die ersetzt würden; Value == null: Spiel wird übersprungen, Key ist dann der Hinweis
        var found = await Task.Run(() => list.Select(row =>
        {
            if (!evenWithAntiCheat && row.DllAntiCheat != null)
                return new KeyValuePair<string, List<DllFinding>>(row.Name + ": wird übersprungen (Anti-Cheat " + row.DllAntiCheat + ")", null);
            try { return new KeyValuePair<string, List<DllFinding>>(row.Name, Core.DllScan(row.Dir, techs).Where(f => f.Skip == null).ToList()); }
            catch (Exception) { return new KeyValuePair<string, List<DllFinding>>(row.Name, new List<DllFinding>()); } // Ordner fehlt: meldet der Lauf danach
        }).Where(kv => kv.Value == null || kv.Value.Count > 0).ToList());
        SetBusy(false);
        if (found.Count == 0 && head == null) return true;

        var panel = new StackPanel();
        if (head != null) panel.Children.Add(new TextBlock { Text = head, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14) });
        foreach (var kv in found)
        {
            if (kv.Value == null)
            {
                panel.Children.Add(new TextBlock { Text = kv.Key, Foreground = GameRow.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
                continue;
            }
            DllCards(panel, kv.Key, kv.Value);
        }
        panel.Children.Add(new TextBlock { Text = "Jede ersetzte Datei bleibt gesichert und lässt sich zurückholen.", Foreground = GameRow.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        if (Confirm("Aktualisieren?", panel, "Aktualisieren", 560)) return true;
        Status("Abgebrochen. Nichts geändert.");
        return false;
    }

    // Spielname, darunter eine Karte je Technik mit farbigem Rand; alte Version als Nebentext (Rot heißt FSR und Fehler), neue grün (Vorschau, Zusammenfassung, Reiter DLSS-Dateien).
    // game == null: ohne Namen; head: Knopf rechts im Kopf je Technik oder null; übersprungene Dateien zeigen Version und Grund in Grau
    static void DllCards(StackPanel panel, string game, IEnumerable<DllFinding> files, Func<string, IEnumerable<DllFinding>, UIElement> head = null)
    {
        if (game != null) panel.Children.Add(new TextBlock { Text = game, FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 8) });
        {
            foreach (var g in files.GroupBy(f => f.Tech).OrderBy(g => Array.IndexOf(Core.DllTechs, g.Key)))
            {
                var box = new StackPanel();
                int n = g.Count();
                var title = new TextBlock { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
                title.Inlines.Add(g.Key);
                title.Inlines.Add(new System.Windows.Documents.Run("   " + n + (n == 1 ? " Datei" : " Dateien")) { Foreground = GameRow.Muted, FontWeight = FontWeights.Normal, FontSize = 12 });
                var button = head == null ? null : head(g.Key, g);
                if (button == null) box.Children.Add(title);
                else
                {
                    DockPanel.SetDock(button, Dock.Right);
                    box.Children.Add(new DockPanel { Children = { button, title } });
                }
                foreach (DllFinding f in g.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
                {
                    var line = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
                    var ver = new TextBlock { Margin = new Thickness(12, 0, 0, 0) };
                    if (f.Skip != null)
                        ver.Inlines.Add(new System.Windows.Documents.Run((f.Have == null ? "" : Core.Short(f.Have) + "  ") + f.Skip) { Foreground = GameRow.Muted });
                    else
                    {
                        ver.Inlines.Add(new System.Windows.Documents.Run(Core.Short(f.Have)) { Foreground = GameRow.Sub });
                        ver.Inlines.Add(new System.Windows.Documents.Run("  →  ") { Foreground = GameRow.Muted });
                        ver.Inlines.Add(new System.Windows.Documents.Run(Core.Short(f.Want)) { Foreground = GameRow.StatusGreen });
                    }
                    DockPanel.SetDock(ver, Dock.Right);
                    line.Children.Add(ver);
                    line.Children.Add(new TextBlock { Text = f.Name, ToolTip = f.Path, TextTrimming = TextTrimming.CharacterEllipsis });
                    box.Children.Add(line);
                }
                // Rauchglas wie die übrigen Flächen; die Technik trägt ein Punkt in Lagerfarbe vor dem Namen
                title.Inlines.InsertBefore(title.Inlines.FirstInline, new InlineUIContainer(new Ellipse { Width = 7, Height = 7, Fill = GameRow.TechBrush(g.Key), Margin = new Thickness(0, 0, 8, 1) }));
                panel.Children.Add(new Border
                {
                    Background = GameRow.Glass, CornerRadius = new CornerRadius(14), BorderBrush = GameRow.Edge, BorderThickness = new Thickness(1),
                    Padding = new Thickness(14, 10, 14, 12), Margin = new Thickness(0, 0, 0, 8), Child = box
                });
            }
        }
    }

    // Ein Spiel: Anti-Cheat-Rückfrage, Vorschau, dann ersetzen (Menüeintrag und Kapsel „Laden“); only: nur diese Techniken
    async Task DllsOf(GameRow row, ICollection<string> only = null)
    {
        SetBusy(true, "Aktualisiert DLLs");
        string ac = await Task.Run(() => Core.AntiCheat(row.Dir));
        if (ac != null && !Confirm("Anti-Cheat gefunden", "In " + row.Name + " steckt " + ac + ". Online kann eine veränderte Spieldatei zu einer Sperre führen.\n\nDLSS-Dateien trotzdem aktualisieren?",
                "Trotzdem aktualisieren")) { SetBusy(false); return; }
        if (!await PreviewDlls(new List<GameRow> { row }, true, null, only)) return;
        await UpdateDlls(new List<GameRow> { row }, true, null, only);
    }

    async Task UpdateDlls(List<GameRow> list, bool evenWithAntiCheat, string intro = null, ICollection<string> only = null)
    {
        // schon während des Downloads gesperrt, sonst startet parallel eine zweite Aktion im selben Ordner
        SetBusy(true, "Aktualisiert DLLs");
        if ((await Task.Run(() => Core.DllManifest(true))).Count == 0)
        {
            SetBusy(false);
            Status("Keine DLL-Liste: Download fehlgeschlagen und keine gespeicherte Liste vorhanden.", true);
            return;
        }
        var techs = only ?? state.dllTechs;
        await RunDlls(list, "Aktualisiert DLLs", "aktualisiert", (dir, progress) => Core.DllUpdate(dir, techs, evenWithAntiCheat, progress), intro);
    }

    // Core meldet „<Pfad>: <Text>“: in der Zusammenfassung reicht der Dateiname
    static string DllLine(string s)
    {
        int i = s.IndexOf(": ");
        return i > 2 && s[1] == ':' && s[2] == '\\' ? System.IO.Path.GetFileName(s.Substring(0, i)) + s.Substring(i) : s;
    }

    // Erkennung nur nach einem Spiel-Patch wiederholen: state.apis merkt Fingerabdruck und Ergebnis
    async Task DetectApis(GameRow r)
    {
        string dir = r.Dir, cached;
        state.apis.TryGetValue(dir, out cached);
        try
        {
            string entry = await Task.Run(() => Directory.Exists(dir) ? Core.DetectApisCached(dir, cached) : null);
            if (entry == null) return; // fehlender Ordner zeigt schon "Ordner fehlt"
            r.Apis = Core.ApisOf(entry);
            // nur Zwischenspeicher: Fehlschlag kostet nur eine erneute Erkennung
            if (entry != cached) { state.apis[dir] = entry; try { Core.SaveState(state); } catch (Exception) { } }
        }
        catch (Exception) { r.Apis = new List<string>(); }
        r.Changed();
    }

    async Task LoadExtras(GameRow r)
    {
        string custom, appId, storeName;
        state.covers.TryGetValue(r.Dir, out custom);
        state.appids.TryGetValue(r.Dir, out appId);
        state.storeNames.TryGetValue(r.Dir, out storeName);
        // ohne Cover bleibt der Name als Platzhalter
        try
        {
            await Task.Run(() => r.LoadExtras(custom, appId, storeName));
            string build;
            r.GameUpdated = r.BuildId != null && state.builds.TryGetValue(r.Dir, out build) && build != r.BuildId;
            if (r.Note.StartsWith("Bild/Infos nicht geladen")) r.Note = "";
        }
        // fehlender Ordner zeigt schon "Ordner fehlt"
        catch (Exception e) { if (Directory.Exists(r.Dir)) r.Note = "Bild/Infos nicht geladen: " + e.Message; }
        r.Changed();
    }

    // Spiele außerhalb von Steam: einmal je Ordner im Steam-Store nach dem Namen suchen. Treffer wie Fehlschlag ("")
    // bleiben in state.appids, nur ein Netzfehler versucht es beim nächsten Start wieder.
    async Task FindStoreIds(IEnumerable<GameRow> list)
    {
        foreach (var r in list.ToList())
        {
            if (Core.SteamFolder(r.Dir) != null || state.appids.ContainsKey(r.Dir) || !Directory.Exists(r.Dir)) continue;
            string dir = r.Dir, name = r.Name;
            List<StoreHit> hits;
            try { hits = await Task.Run(() => Core.StoreSearch(name)); }
            catch (Exception e) { Core.Log("Store-Suche nach " + name + ": " + e.Message); continue; }
            if (state.appids.ContainsKey(dir)) continue; // inzwischen im Dialog gewählt
            // gleicher Name vor einem kürzeren, der nur ein Anfang davon ist
            StoreHit hit = hits.FirstOrDefault(h => Core.NameSimilar(name, h.Name) && Core.NameSimilar(h.Name, name)) ?? hits.FirstOrDefault(h => Core.NameSimilar(name, h.Name));
            state.appids[dir] = hit == null ? "" : hit.AppId;
            if (hit != null) state.storeNames[dir] = hit.Name;
            try { Core.SaveState(state); } catch (Exception) { }
            if (hit != null) await LoadExtras(r);
        }
    }

    async Task Start()
    {
        try
        {
            state = Core.LoadState();
            ShowLibraries();
            Task nvidia = ShowNvidia();
            string notice = state.warning;
            // gespeicherte Spiele gleich zeigen, die Einrichtung läuft derweil
            Task covers = state.games.Count > 0 ? Rebuild(false) : null;
            if (!Core.Isolated)
            {
                // Reste der früheren Selbstinstallation; Fehler landen nur im Protokoll
                string moved = await Task.Run(() => Core.CleanSelfInstall());
                if (moved != null) notice = (notice == null ? "" : notice + " ") + moved;
            }
            bool pointsToSelf;
            bgSwitch.IsChecked = !Core.Isolated && await Task.Run(() => Core.TaskExists(out pointsToSelf));
            if (state.games.Count == 0) await Scan();
            if (covers == null) covers = Rebuild(false);
            intro = false; // alle Karten des Starts sind eingefügt
            await Refresh();
            if (notice != null) Status(notice, true); // erst nach Refresh, das die Zeile leert
            await covers;
            await ScanDlls(rows.ToList(), true);
            await nvidia;
        }
        catch (Exception e) { Status(e.Message, true); }
    }

    // Vorrat der Modell-Datei und erkannte Grafikkarte; der erste Blick liest bis zu 276 MB je Fassung, darum im Hintergrund
    async Task ShowModel()
    {
        try { modelText.Text = await Task.Run(() => Core.ModelStatus()); }
        catch (Exception e) { modelText.Text = "Vorrat nicht lesbar: " + e.Message; }
    }

    // DLSS-Presets und Indikator nur mit NVIDIA-Karte; Treiberwerte nur lesen
    async Task ShowNvidia()
    {
        try
        {
            nvOk = await Task.Run(() => Core.NvAvailable());
            if (!nvOk) return;
            indicatorSwitch.IsChecked = await Task.Run(() => Core.DlssIndicator()) == true;
            Find<FrameworkElement>("IndicatorCard").Visibility = Visibility.Visible;
            Find<FrameworkElement>("NvCard").Visibility = Visibility.Visible;
            await ShowNvGlobal();
        }
        catch (Exception e) { Status(e.Message, true); }
    }

    // Globale Presets aus dem Basisprofil lesen und die Auswahlknöpfe neu aufbauen
    async Task ShowNvGlobal()
    {
        var panel = Find<StackPanel>("NvGlobal");
        nvGlobalChoice = null;
        List<NvPreset> now;
        try { now = await Task.Run(() => Core.NvRead(null)); }
        catch (Exception e)
        {
            panel.Children.Clear();
            panel.Children.Add(new TextBlock { Text = "Treiberwerte nicht lesbar: " + e.Message, Foreground = GameRow.Amber, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) });
            return;
        }
        var choice = new Dictionary<string, uint?>();
        panel.Children.Clear();
        panel.Children.Add(NvPicker(now, choice, "global"));
        nvGlobalChoice = choice;
        nvGlobalInitial = new Dictionary<string, uint?>(choice);
    }

    // Liefert die Zahl der neu gefundenen Ordner ohne Upscaler und ohne OptiScaler.ini, die übersprungen wurden
    async Task<int> Scan()
    {
        SetBusy(true, "Sucht Spiele");
        scanning = true;
        UpdateSummary();
        // Steam zuerst: derselbe Ordner aus einem anderen Launcher gilt dann als bekannt
        try { int skipped = await ScanSteam(); return skipped + await ScanLaunchers(); }
        finally { scanning = false; SetBusy(false); }
    }

    // Andere Launcher und Bibliotheksordner, mit derselben Bedingung wie bei Steam; merkt den Launcher je Ordner
    async Task<int> ScanLaunchers()
    {
        int skipped = 0;
        var libraries = state.libraries.ToList();
        var known = state.games.Concat(state.removed).ToList();
        var found = await Task.Run(() => Core.MergeGames(Core.FindLauncherGames(libraries), known));
        foreach (var f in found)
        {
            // Bibliotheksordner prüft LibraryGames schon auf Upscaler
            if (f.Launcher != "Eigene" && !await Task.Run(() => Core.HasUpscaler(f.Dir))) { skipped++; continue; }
            string dir = await Task.Run(() => Core.GameExeDir(f.Dir));
            if (dir == null || state.removed.Contains(dir, StringComparer.OrdinalIgnoreCase) || state.games.Contains(dir, StringComparer.OrdinalIgnoreCase)) continue;
            try { dir = Core.AddGame(state, dir); state.launchers[dir] = f.Launcher; state.launcherNames[dir] = f.Name; } catch (Exception) { }
        }
        Core.SaveState(state);
        return skipped;
    }

    // „Spiele suchen“ und neuer Bibliotheksordner: suchen, neue Karten laden, Ergebnis in die Statuszeile
    async Task ScanAndReport()
    {
        int before = state.games.Count;
        int skipped = await Scan();
        await Rebuild(true);
        int found = state.games.Count - before;
        Status((found == 0 ? "Keine neuen Spiele" : found == 1 ? "1 neues Spiel" : found + " neue Spiele") + " gefunden."
            + (skipped > 0 ? " " + skipped + " ohne Upscaler übersprungen." : ""));
    }

    // Liste „Bibliotheksordner“ in den Einstellungen
    void ShowLibraries()
    {
        libraryList.Children.Clear();
        foreach (string lib in state.libraries)
        {
            var remove = new Button { Content = "Entfernen", Tag = "lib-remove", CommandParameter = lib, Style = (Style)win.Resources["Quiet"],
                Padding = new Thickness(12, 4, 12, 4), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(remove, "Entfernen: " + lib);
            DockPanel.SetDock(remove, Dock.Right);
            var line = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            line.Children.Add(remove);
            line.Children.Add(new TextBlock { Text = lib, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, ToolTip = lib });
            libraryList.Children.Add(line);
        }
    }

    async Task<int> ScanSteam()
    {
        int skipped = 0;
        var found = await Task.Run(() => Core.FindSteamGames());
        foreach (string g in found)
        {
            if (state.removed.Contains(g, StringComparer.OrdinalIgnoreCase) || state.games.Contains(g, StringComparer.OrdinalIgnoreCase)) continue;
            string tail = Core.SteamTail(g), folder = Core.SteamFolder(g);
            // anderer Unterordner desselben Steam-Spiels, etwa von Hand hinzugefügt: nicht doppelt
            if (folder != null && state.games.Any(x => Directory.Exists(x) && string.Equals(Core.SteamFolder(x), folder, StringComparison.OrdinalIgnoreCase))) continue;
            // in eine andere Steam-Bibliothek verschoben: alten Eintrag samt Name und Bild umziehen
            int moved = tail == null ? -1 : state.games.FindIndex(x => !Directory.Exists(x) && string.Equals(Core.SteamTail(x), tail, StringComparison.OrdinalIgnoreCase));
            if (moved >= 0)
            {
                string old = state.games[moved], v;
                state.games[moved] = g;
                if (state.names.TryGetValue(old, out v)) { state.names.Remove(old); state.names[g] = v; }
                if (state.covers.TryGetValue(old, out v)) { state.covers.Remove(old); state.covers[g] = v; }
                if (state.appids.TryGetValue(old, out v)) { state.appids.Remove(old); state.appids[g] = v; }
                if (state.storeNames.TryGetValue(old, out v)) { state.storeNames.Remove(old); state.storeNames[g] = v; }
                continue;
            }
            // nur neue Ordner: Tools wie Lossless Scaling haben keinen Upscaler, Spiele schon in der Liste bleiben
            string game = g;
            if (!File.Exists(System.IO.Path.Combine(g, "OptiScaler.ini")) && !await Task.Run(() => Core.HasUpscaler(game))) { skipped++; continue; }
            try { Core.AddGame(state, g); } catch (Exception) { } // INI ohne exe daneben ist kein Spielordner
        }
        Core.SaveState(state);
        return skipped;
    }

    async Task Refresh()
    {
        // Frame Generation, Bild und Liste bleiben währenddessen bedienbar
        SetBusy(true, "Prüfe GitHub", true);
        Status("");
        var found = new Dictionary<Source, Release>();
        var lines = new List<Inline>();
        // Abfragen gleichzeitig, Auswertung in fester Reihenfolge
        var queries = Core.Sources.ToDictionary(s => s, s => Task.Run(() => Core.GetLatest(s)));
        var reshadeQuery = Task.Run(() => Core.LatestReShade()); // reshade.me, nicht GitHub
        foreach (Source src in Core.Sources)
        {
            try
            {
                Release r = await queries[src];
                found[src] = r;
                // Klick zeigt die Release-Notizen samt Übersetzen-Knopf, der Tooltip ihren Anfang
                string notes = Core.NotesPreview(r.Notes);
                var link = new Hyperlink(new Run(src.Name + " " + Core.Short(r.Version)))
                {
                    Foreground = latestText.Foreground,
                    FocusVisualStyle = (Style)win.Resources["Ring"], // der Windows-Rahmen ist schwarz gepunktet, auf Dunkel unsichtbar
                    ToolTip = new TextBlock { Text = (notes == "" ? "" : notes + "\n\n") + "Klicken: Neuerungen dieser Version anzeigen", MaxWidth = 420, TextWrapping = TextWrapping.Wrap }
                };
                link.Click += (s, e) => ShowNotes(r);
                var entry = new Span(link);
                string info = Core.ReleaseInfo(r, DateTime.UtcNow);
                if (info != "") { entry.Inlines.Add(new LineBreak()); entry.Inlines.Add(new Run(info)); }
                lines.Add(entry);
            }
            catch (Exception e)
            {
                // Netzfehler (auch abgebrochene Antwort): Wiederholen hilft. Sonst passen Tag oder Paketname nicht mehr.
                bool net = e is WebException || e is IOException;
                lines.Add(new Run(src.Name + (net ? ": nicht erreichbar" : ": Paket nicht erkannt")));
                // Core nennt die Quelle meist schon selbst
                string why = e.Message.TrimEnd('.');
                Status(net ? src.Name + " auf GitHub nicht erreichbar: " + e.Message + " Mit „Nach Updates suchen“ oben rechts wiederholen."
                    : (why.StartsWith(src.Name) ? "" : src.Name + ": ") + "Release-Format unbekannt (" + why + "). Updater muss angepasst werden.", true);
            }
        }
        latest = found;
        latestText.Inlines.Clear();
        foreach (var line in lines)
        {
            if (latestText.Inlines.Count > 0) latestText.Inlines.Add(new LineBreak());
            latestText.Inlines.Add(line);
        }
        // Fehler hier löschen, nicht in Read: dort verschwände ein frischer Installationsfehler sofort
        // im Hintergrund: ein langsames oder getrenntes Laufwerk friert sonst das Fenster ein
        var all = rows.ToList();
        await Task.Run(() => { foreach (var r in all) { r.Error = ""; r.Read(found); } });
        foreach (var r in all) r.Changed();
        SetBusy(false);
        // erst nach GitHub: eine langsame reshade.me hält die Karten nicht auf
        try
        {
            GameRow.ReShadeLatest = await reshadeQuery;
            foreach (var r in rows) r.Changed();
        }
        catch (Exception) { } // nicht erreichbar: Abzeichen bleibt wie bei der letzten Prüfung
    }

    // Paket und API des installierten Pakets.
    // Update: gleiches Paket, gleiche API, gleicher DLL-Name; ReShade bleibt unangetastet.
    static Job CurrentJob(GameRow row)
    {
        string api = Core.ManifestApi(row.Dir) ?? "DX12";
        Proxy proxy = Core.GetProxy(row.Dir);
        string name = proxy.File != null ? proxy.File.Substring(row.Dir.Length + 1)
            : Core.SuggestProxy(row.Dir, row.Source, api, null, null, false);
        return new Job { Row = row, Source = row.Source, Plan = new Plan { Api = api, Proxy = name } };
    }

    // Statuszeile je Spiel: „2 von 8 · Name: Aktualisiere OptiScaler F5 0.1.37 → 0.1.38“; Neuinstallation oder ältere Version: „Installiere … 0.1.38“
    public static string StepText(GameRow row, Job job, int i, int n)
    {
        Version want = job.Release.Version;
        bool update = row.Source == job.Source && row.Installed != null && row.Installed < want;
        string what = update ? "Aktualisiere " + job.Source.Name + " " + Core.Short(row.Installed) + " → " + Core.Short(want)
            : "Installiere " + job.Source.Name + " " + Core.Short(want);
        return (n > 1 ? i + " von " + n + " · " : "") + row.Name + ": " + what;
    }

    // false = Download abgebrochen: Aufrufer hängen dann keine weitere Arbeit (DLL-Updates) an
    async Task<bool> Run(List<Job> jobs)
    {
        foreach (var j in jobs.Where(j => j.Row.Apis == null))
        {
            await DetectApis(j.Row);
            if (j.Row.Apis == null) j.Row.Apis = new List<string>();
        }
        var mismatch = jobs.Where(j => !j.Row.Apis.Contains(j.Plan.Api)).ToList();
        if (mismatch.Count > 0 && !Confirm("Grafik-API nicht erkannt",
                string.Join("\n", mismatch.Select(j => j.Row.Name + ": " + GameRow.ApiName(j.Plan.Api) + " nicht gefunden" +
                    (j.Row.Apis.Count > 0 ? ", erkannt: " + string.Join(", ", j.Row.Apis.Select(GameRow.ApiName)) : ""))) +
                "\n\nMit der falschen API lädt das Spiel OptiScaler nicht. Trotzdem installieren?" +
                (jobs.Count > mismatch.Count ? "\n\nAbbrechen überspringt nur diese Spiele, die übrigen werden aktualisiert." : ""), "Trotzdem installieren"))
        {
            // "Abbrechen" gilt nur für diese Spiele, die übrigen werden trotzdem aktualisiert
            jobs = jobs.Except(mismatch).ToList();
            if (jobs.Count == 0) return true;
        }

        SetBusy(true, "Lädt Paket");
        // reine Updates (gleiches Paket wie installiert) vorher ermitteln: Read setzt die Quelle nach jeder Installation neu
        bool updates = jobs.All(j => j.Row.Source == j.Source && j.Row.Outdated);
        bool failedAny = false, cancelled = false;
        try
        {
            foreach (var j in jobs.Where(j => j.Release == null))
            {
                if (!latest.TryGetValue(j.Source, out j.Release)) throw new Exception("Kein Paket von " + j.Source.Name + " verfügbar. Grund steht in den Einstellungen unter Paketversionen.");
            }
            var packages = new Dictionary<Release, string>();
            downloadCancel = new System.Threading.CancellationTokenSource();
            var token = downloadCancel.Token;
            cancelButton.IsEnabled = true;
            cancelButton.Visibility = Visibility.Visible;
            foreach (Release rel in jobs.Select(j => j.Release).Distinct())
            {
                progress.IsIndeterminate = false;
                progress.Value = 0;
                taskbar.ProgressState = TaskbarItemProgressState.Normal;
                taskbar.ProgressValue = 0;
                Status("Lade " + rel.Name);
                int last = -1;
                // nur bei neuer ganzer Prozentzahl melden, sonst flutet jeder Block die Oberfläche
                packages[rel] = await Task.Run(() => Core.GetPackage(rel, f =>
                {
                    int pct = (int)(f * 100);
                    if (pct == last) return;
                    last = pct;
                    win.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        progress.Value = pct;
                        taskbar.ProgressValue = pct / 100.0;
                        Status("Lade " + rel.Name + ": " + pct + " %");
                    }));
                }, token));
            }
            // ein Klick nach dem letzten Datenblock (Prüfsumme, Cache) zählt auch; Klick und Prüfung laufen beide im UI-Thread
            token.ThrowIfCancellationRequested();
            cancelButton.Visibility = Visibility.Collapsed;
            progress.IsIndeterminate = true;
            taskbar.ProgressState = TaskbarItemProgressState.Indeterminate;
            string[] reshade = null;
            if (jobs.Any(j => j.Plan.ReShadeMode == "via" || j.Plan.ReShadeMode == "separate"))
                reshade = await Task.Run(() => Core.GetReShade(t => win.Dispatcher.BeginInvoke(new Action(() => Status(t)))));

            int failed = 0, done = 0;
            foreach (var job in jobs)
            {
                var row = job.Row;
                stateText.Text = "Wird installiert";
                row.Working = true;
                row.Error = row.Note = "";
                row.Changed();
                string step = StepText(row, job, done + failed + 1, jobs.Count);
                Status(step);
                try
                {
                    string dir = row.Dir, pkg = packages[job.Release];
                    Plan plan = job.Plan;
                    Release rel = job.Release;
                    // ReShade zuerst: scheitert das, ist das alte Paket noch da
                    if (job.RemoveReShade)
                    {
                        Status("Entferne ReShade aus " + row.Name);
                        await Task.Run(() => Core.RemoveReShade(dir));
                        row.ReShade = null;
                    }
                    Status(step);
                    var others = rows.Select(r => r.Dir).ToList();
                    row.Note = await Task.Run(() => Core.Install(dir, rel, pkg, plan, reshade == null ? null : reshade[0], reshade == null ? null : reshade[1], others));
                    done++;
                    string build = await Task.Run(() => Core.SteamBuild(dir));
                    if (build != null) state.builds[dir] = build;
                    row.GameUpdated = false;
                }
                catch (Exception e) { row.Error = e.Message; failed++; }
                row.Working = false;
                row.Read(latest);
                row.Changed();
            }
            failedAny = failed > 0;
            // nur für den Hinweis auf Spiel-Updates: ein Fehler kostet nur diesen Hinweis
            if (done > 0) try { Core.SaveState(state); } catch (Exception) { }
            if (failed > 0 && jobs.Count == 1) Status(jobs[0].Row.Name + ": " + jobs[0].Row.Error, true);
            else if (failed > 0) Status(failed + " von " + jobs.Count + " fehlgeschlagen, Grund steht rot auf der Karte.", true);
            else Status((done == 1 ? "1 Spiel " : done + " Spiele ") + (updates ? "aktualisiert." : "installiert."));
        }
        catch (OperationCanceledException) { Status("Download abgebrochen. Nichts installiert."); cancelled = true; }
        catch (Exception e) { Status(e.Message, true); failedAny = true; }
        cancelButton.Visibility = Visibility.Collapsed;
        progress.IsIndeterminate = false;
        progress.Value = 100;
        // Fehler in der Taskleiste nur, wenn man gerade woanders ist; Activated setzt ihn zurück
        taskbar.ProgressState = failedAny && !win.IsActive ? TaskbarItemProgressState.Error : TaskbarItemProgressState.None;
        if (failedAny) taskbar.ProgressValue = 1;
        SetBusy(false);
        return !cancelled;
    }

    async Task<bool> Uninstall(GameRow row)
    {
        SetBusy(true, "Wird deinstalliert");
        row.Working = true; row.WorkText = "Wird deinstalliert"; row.Error = row.Note = ""; row.Changed();
        bool ok = false;
        try
        {
            string target = row.Dir;
            row.Note = await Task.Run(() => Core.Uninstall(target));
            ok = true;
        }
        catch (Exception ex) { row.Error = ex.Message; Status(ex.Message, true); }
        row.Working = false;
        row.WorkText = "Wird installiert";
        row.Read(latest);
        SetBusy(false);
        return ok;
    }

    async void OnClick(object sender, RoutedEventArgs e)
    {
        var el = e.OriginalSource as FrameworkElement;
        if (el == null || !(el.Tag is string)) return;
        var row = el.DataContext as GameRow;
        try
        {
            switch ((string)el.Tag)
            {
                case "nav-games": ShowPage(gamesPage); break;
                case "nav-settings":
                    ShowPage(settingsPage);
                    await ShowModel();
                    break;
                case "game": OpenCard(row); break;
                case "game-back": if (LeaveTab()) CloseGame(); break;
                case "cancel-download":
                    cancelButton.IsEnabled = false;
                    Status("Breche den Download ab …");
                    if (downloadCancel != null) downloadCancel.Cancel();
                    break;
                case "game-tab":
                    if (!LeaveTab()) break;
                    gameTab = (string)((Button)el).CommandParameter;
                    FillGameTab();
                    break;
                case "refresh": await Refresh(); await ScanDlls(rows.ToList(), true); break;
                case "all": await UpdateMany(rows.ToList()); break;
                case "select":
                    if (!selected.Remove(row.Dir)) selected.Add(row.Dir);
                    SyncSelection();
                    break;
                case "select-all":
                    foreach (var r in rows.Where(r => !r.Hidden)) selected.Add(r.Dir);
                    SyncSelection();
                    break;
                case "select-done":
                    selected.Clear();
                    SyncSelection();
                    break;
                case "select-run":
                    SyncSelection(); // entfernte Spiele fallen vorher heraus
                    if (!await UpdateMany(rows.Where(r => selected.Contains(r.Dir)).ToList())) break;
                    selected.Clear();
                    SyncSelection();
                    break;
                case "dlls": await DllsOf(row); break;
                case "dlls-tech": await DllsOf(row, new[] { (string)((ICommandSource)el).CommandParameter }); break;
                case "backups": await ShowBackups(row != null ? new List<GameRow> { row } : rows.ToList()); break;
                case "cardsize":
                    cardSize = state.cardSize = (string)((Button)el).CommandParameter;
                    Core.SaveState(state);
                    SizeCards();
                    MarkCardSize();
                    break;
                case "tab":
                    string tab = (string)((Button)el).Content;
                    activeTab = tab == "Alle" ? null : tab;
                    ApplyTab();
                    Find<ScrollViewer>("GamesScroll").ScrollToTop();
                    Appear(games, 1, 6, 0);
                    break;
                case "pill":
                    // Installieren wie bisher; Laden: erst OptiScaler, dann die DLLs wie im Menü; sonst zeigt die Kapsel nur den Stand
                    if (row.PillInstall)
                    {
                        Job job = ChoosePackage(row);
                        if (job != null) await Run(new List<Job> { job });
                        break;
                    }
                    if (!row.PillLoad) break;
                    bool dllsToo = row.DllUpdates > 0;
                    if (row.Outdated && !await Run(new List<Job> { CurrentJob(row) })) break; // abgebrochen: auch keine DLLs
                    if (dllsToo) await DllsOf(row);
                    break;
                case "dlls-restore":
                    await RunDlls(new List<GameRow> { row }, "Holt DLLs zurück", "zurückgeholt", (dir, progress) => Core.DllRestore(dir));
                    break;
                case "dll-skip":
                    // IsChecked hat der Schalter auf der Spielseite schon umgeschaltet
                    state.dllSkip.RemoveAll(g => string.Equals(g, row.Dir, StringComparison.OrdinalIgnoreCase));
                    if (((CheckBox)el).IsChecked == true) state.dllSkip.Add(row.Dir);
                    Core.SaveState(state);
                    await ScanDlls(new List<GameRow> { row }, false);
                    break;
                case "techs":
                    var techMenu = techButton.ContextMenu;
                    techMenu.PlacementTarget = techButton;
                    techMenu.Placement = PlacementMode.Bottom;
                    // nochmals drücken schließt: so kommt auch UI-Automation ohne Tastatur wieder heraus
                    techMenu.IsOpen = !techMenu.IsOpen;
                    break;
                case "tech":
                    var on = techButton.ContextMenu.Items.Cast<MenuItem>().Where(m => m.IsChecked).Select(m => (string)m.Header).ToList();
                    state.dllTechs = on.Count == Core.DllTechs.Length ? null : on;
                    Core.SaveState(state);
                    await ScanDlls(rows.ToList(), false);
                    break;
                case "switch":
                    Job choice = ChoosePackage(row);
                    if (choice == null) break;
                    await Run(new List<Job> { choice });
                    break;
                case "open": Process.Start("explorer.exe", "\"" + row.Dir + "\""); break;
                case "changes": ShowChanges(row); break;
                case "open-home":
                    Directory.CreateDirectory(Core.Home);
                    Process.Start("explorer.exe", "\"" + Core.Home + "\"");
                    break;
                case "nv-global":
                    var nvButton = (Button)el;
                    nvButton.IsEnabled = false; // kein zweiter Schreibvorgang, solange der erste läuft
                    try
                    {
                        // Werte nicht lesbar: nur neu lesen, nichts schreiben
                        if (nvGlobalChoice != null)
                        {
                            var nvChanges = Core.NvKinds.Where(k => nvGlobalChoice[k] != nvGlobalInitial[k]).ToDictionary(k => k, k => nvGlobalChoice[k]);
                            if (await NvApply(null, nvChanges)) Status("DLSS-Presets im Treiber gespeichert. Gilt beim nächsten Spielstart.");
                        }
                        await ShowNvGlobal();
                    }
                    finally { nvButton.IsEnabled = true; }
                    break;
                case "github-f5": Process.Start(Core.F5.Url); break;
                case "dlssnr-guide": Process.Start(Core.DlssnrGuide); break;
                case "remove-all":
                    if (rows.Any(r => r.Working)) { Status("Installation läuft, bitte warten.", true); break; }
                    if (!Confirm("Alle Daten und Einträge entfernen?",
                        "Gelöscht werden: die Spieleliste, der Paket- und DLL-Cache, der Vorrat der Modell-Datei (eine veränderte Modell-Datei muss danach neu ausgewählt werden), " +
                        "die geplante Aufgabe der Windows-Meldung und die Registry-Einträge der App.\n\n" +
                        (Core.SelfInHome(Core.Home, Core.SelfPath)
                            ? "Es bleiben: die Spiele mit ihren Mods und Sicherungen. Diese exe liegt im Datenordner und wird mit gelöscht. Die App beendet sich danach."
                            : "Es bleiben: die Spiele mit ihren Mods und Sicherungen und diese exe selbst. Die App beendet sich danach."), "Entfernen")) break;
                    try { await Task.Run(() => Core.UninstallApp()); }
                    catch (Exception ex) { Status(ex.Message, true); break; }
                    removed = true;
                    Application.Current.Shutdown();
                    break;
                case "model-pick":
                    var pickModel = new OpenFileDialog { Filter = "Modell-Datei (nvngx_dlssnr.dll)|nvngx_dlssnr.dll|DLL (*.dll)|*.dll", Title = "Modell-Datei nvngx_dlssnr.dll wählen" };
                    if (pickModel.ShowDialog(win) != true) break;
                    var modelButton = (Button)el;
                    modelButton.IsEnabled = false; // Kopie und Prüfsumme dauern bei 276 MB einige Sekunden
                    try
                    {
                        Status("Prüfe die Modell-Datei …");
                        string picked = pickModel.FileName;
                        Status(await Task.Run(() => Core.PickModel(picked)));
                    }
                    finally { modelButton.IsEnabled = true; }
                    await ShowModel();
                    break;
                case "menu":
                    // das Menü hängt an der Karte, damit auch ein Rechtsklick es öffnet
                    var owner = (FrameworkElement)VisualTreeHelper.GetParent(el);
                    while (owner.ContextMenu == null) owner = (FrameworkElement)VisualTreeHelper.GetParent(owner);
                    var menu = owner.ContextMenu;
                    // nochmals drücken schließt, wie beim Technik-Menü: so kommt UI-Automation wieder heraus
                    if (menu.IsOpen) { menu.IsOpen = false; break; }
                    menu.PlacementTarget = el;
                    menu.Placement = PlacementMode.Bottom;
                    // danach wieder an der Maus öffnen, wenn per Rechtsklick
                    RoutedEventHandler reset = null;
                    reset = (s, a) => { menu.ClearValue(ContextMenu.PlacementTargetProperty); menu.ClearValue(ContextMenu.PlacementProperty); menu.Closed -= reset; };
                    menu.Closed += reset;
                    menu.IsOpen = true;
                    break;
                case "cover":
                    StoreHit chosen;
                    bool? fromStore = ChooseCover(row, out chosen);
                    if (fromStore == null) break;
                    if (fromStore == false) { await PickCoverFile(row); break; }
                    state.appids[row.Dir] = chosen.AppId;
                    state.storeNames[row.Dir] = chosen.Name;
                    SetCustomCover(row, null); // speichert; ein eigenes Bild würde das gewählte verdecken
                    await LoadExtras(row);
                    Status(row.Name + ": Bild und Name aus Steam übernommen.");
                    break;
                case "covers-redo":
                    var redo = (Button)el;
                    redo.IsEnabled = false; // kein zweiter Lauf mit doppelten Store-Anfragen
                    try
                    {
                        Core.ClearCoverMarks();
                        foreach (string dir in state.appids.Where(kv => kv.Value == "").Select(kv => kv.Key).ToList()) state.appids.Remove(dir);
                        Core.SaveState(state);
                        Status("Ordnet Bilder neu zu");
                        foreach (var r in rows.ToList()) await LoadExtras(r);
                        await FindStoreIds(rows);
                        Status("Bilder neu zugeordnet.");
                    }
                    finally { redo.IsEnabled = true; }
                    break;
                case "cover-reset":
                    state.appids[row.Dir] = ""; // "" statt entfernen: die automatische Suche wählt nicht wieder
                    state.storeNames.Remove(row.Dir);
                    SetCustomCover(row, null); // speichert
                    await LoadExtras(row);
                    break;
                case "rename":
                    string name = AskName(row);
                    if (name == null) break;
                    // Leer = wieder den Namen aus Steam bzw. dem Ordner verwenden
                    if (name == "") state.names.Remove(row.Dir); else state.names[row.Dir] = name;
                    Core.SaveState(state);
                    row.CustomName = name == "" ? null : name;
                    row.Changed();
                    break;
                case "reshade":
                    if (!Confirm("ReShade entfernen", "ReShade aus " + row.Name + " entfernen?\n\nReShade wird samt Shadern, Add-ons und Einstellungen in .optiscaler-hub-backups verschoben, nicht gelöscht.",
                            "Entfernen")) break;
                    string rsDir = row.Dir;
                    SetBusy(true, "Entfernt ReShade");
                    try
                    {
                        row.Note = await Task.Run(() => Core.RemoveReShade(rsDir));
                        await Task.Run(() => row.ReadReShade()); // bietet gleich „ReShade wiederherstellen“ an
                        row.Changed();
                    }
                    finally { SetBusy(false); }
                    Status(row.Name + ": ReShade entfernt.");
                    break;
                case "reshade-restore":
                    string rrDir = row.Dir;
                    SetBusy(true, "Holt ReShade zurück");
                    try
                    {
                        row.Note = await Task.Run(() => Core.RestoreReShade(rrDir));
                        await Task.Run(() => row.ReadReShade());
                        row.Changed();
                    }
                    finally { SetBusy(false); }
                    Status(row.Name + ": ReShade wiederhergestellt.");
                    break;
                case "reshade-update":
                    // wie ein Update, dazu das neueste ReShade unter dem bisherigen Namen
                    if (row.Outdated && !Confirm("ReShade aktualisieren", "Dabei wird auch " + row.Source.Name + " von " + Core.Short(row.Installed) + " auf " + Core.Short(row.Latest) + " aktualisiert. Fortfahren?", "Aktualisieren")) break;
                    Job rsJob = CurrentJob(row);
                    string rsFile = System.IO.Path.GetFileName(row.ReShade);
                    bool rsVia = string.Equals(rsFile, "ReShade64.dll", StringComparison.OrdinalIgnoreCase);
                    rsJob.Plan.ReShadeMode = rsVia ? "via" : "separate";
                    rsJob.Plan.ReShadeName = rsVia ? null : rsFile;
                    await Run(new List<Job> { rsJob });
                    break;
                case "previous":
                    Source prevSrc = row.Source;
                    Version prevFrom = row.Installed;
                    Release prev;
                    SetBusy(true, "Sucht vorherige Version");
                    try { prev = await Task.Run(() => Core.GetPrevious(prevSrc, prevFrom)); }
                    finally { SetBusy(false); }
                    if (prev == null)
                    {
                        Status(row.Name + ": Unter den letzten 10 Releases von " + prevSrc.Name + " ist keine ältere Version mit passendem Paket.", true);
                        break;
                    }
                    if (!Confirm("Vorherige Version installieren", prevSrc.Name + " " + Core.Short(prev.Version) + " statt " + Core.Short(prevFrom) + " in " + row.Name + " installieren?"
                            + "\n\nDie OptiScaler.ini wird vorher gesichert. Zurück zur neuesten Version: „Aktualisieren“ auf der Karte.", "Installieren")) break;
                    Job prevJob = CurrentJob(row);
                    prevJob.Release = prev;
                    await Run(new List<Job> { prevJob });
                    break;
                case "uninstall":
                    // Über OptiScaler geladenes ReShade läuft ohne OptiScaler nicht mehr: mit wegräumen
                    bool viaOpti = row.ReShade != null && row.ReShade.EndsWith("ReShade64.dll", StringComparison.OrdinalIgnoreCase);
                    if (!Confirm("Deinstallieren", row.SourceText + " aus " + row.Name + " entfernen?\n\n"
                            + (row.Source != null ? "Die OptiScaler.ini wird vorher in .optiscaler-hub-backups gesichert."
                                : "Ihre Dateien (auch eine OptiScaler.ini) kommen nach .optiscaler-hub-backups (Ordner altbestand), nichts wird gelöscht. Ein fremder Uninstaller wird nicht gestartet"
                                    + (row.Foreign == Legacy.Name ? ", der Eintrag von " + Legacy.Name + " unter Windows-Apps zeigt danach ins Leere." : "."))
                            + " Das Spiel bleibt in der Liste."
                            + (viaOpti ? "\n\nReShade wird nur über OptiScaler geladen und kommt mit in die Sicherung." : ""),
                            "Deinstallieren")) break;
                    if (!await Uninstall(row)) break;
                    if (viaOpti)
                    {
                        string unDir = row.Dir;
                        await Task.Run(() => Core.RemoveReShade(unDir));
                        await Task.Run(() => row.ReadReShade());
                        row.Changed();
                    }
                    Status(row.Name + ": deinstalliert.");
                    break;
                case "remove":
                    // Name und Bild bleiben gespeichert: beim erneuten Hinzufügen sind sie wieder da
                    state.games.RemoveAll(g => string.Equals(g, row.Dir, StringComparison.OrdinalIgnoreCase));
                    state.removed.Add(row.Dir);
                    Core.SaveState(state);
                    rows.Remove(row);
                    selected.Remove(row.Dir);
                    Status(row.Name + " aus der Liste entfernt. Installierte Dateien bleiben. Zurückholen: „Spiel hinzufügen“ und die EXE wählen.");
                    ApplyTab();
                    break;
                case "add":
                    var dlg = new OpenFileDialog { Filter = "Spiel-EXE (*.exe)|*.exe", Title = "EXE des Spiels auswählen (Unreal:…\\Binaries\\Win64\\…-Shipping.exe)" };
                    if (dlg.ShowDialog(win) == true)
                    {
                        int count = state.games.Count;
                        string added = Core.AddGame(state, dlg.FileName);
                        string moved = string.Equals(added, System.IO.Path.GetDirectoryName(dlg.FileName), StringComparison.OrdinalIgnoreCase) ? ""
                            : " Ordner der Shipping-EXE übernommen: " + added;
                        if (state.games.Count == count)
                        {
                            var known = rows.FirstOrDefault(r => string.Equals(r.Dir, added, StringComparison.OrdinalIgnoreCase));
                            Status((known != null ? known.Name : System.IO.Path.GetFileName(added)) + " ist schon in der Liste." + moved);
                            break;
                        }
                        state.removed.RemoveAll(g => string.Equals(g, added, StringComparison.OrdinalIgnoreCase));
                        Core.SaveState(state);
                        await Rebuild(true);
                        var fresh = rows.FirstOrDefault(r => string.Equals(r.Dir, added, StringComparison.OrdinalIgnoreCase));
                        if (fresh == null) break;
                        // neue Karte in einem anderen Reiter: auf „Alle“, damit sie zu sehen ist
                        if (fresh.Hidden) { activeTab = null; ApplyTab(); }
                        Status(fresh.Name + " hinzugefügt." + moved);
                        var card = games.ItemContainerGenerator.ContainerFromItem(fresh) as FrameworkElement;
                        if (card != null) card.BringIntoView();
                    }
                    break;
                case "scan":
                    ShowPage(gamesPage); // die gefundenen Spiele erscheinen auf der Spieleseite
                    await ScanAndReport();
                    break;
                case "lib-add":
                    // Dateidialog als Ordnerwahl: WPF hat keinen eigenen Ordnerdialog
                    var pickLib = new OpenFileDialog { Title = "Bibliotheksordner wählen: den Ordner öffnen, in dem die Spielordner liegen", FileName = "Ordner wählen",
                        CheckFileExists = false, ValidateNames = false };
                    if (pickLib.ShowDialog(win) != true) break;
                    string lib = System.IO.Path.GetDirectoryName(pickLib.FileName);
                    if (!Directory.Exists(lib)) { Status("Ordner nicht gefunden: " + lib, true); break; }
                    if (lib.TrimEnd('\\').Length <= 2) { Status("Ein ganzes Laufwerk geht nicht: bitte den Ordner öffnen, in dem die Spielordner liegen.", true); break; }
                    if (state.libraries.Any(l => string.Equals(l.TrimEnd('\\'), lib.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) { Status(lib + " steht schon in der Liste."); break; }
                    state.libraries.Add(lib);
                    Core.SaveState(state);
                    ShowLibraries();
                    await ScanAndReport();
                    break;
                case "lib-remove":
                    state.libraries.Remove((string)((Button)el).CommandParameter);
                    Core.SaveState(state);
                    ShowLibraries();
                    Status("Bibliotheksordner entfernt. Seine Spiele bleiben in der Liste.");
                    break;
            }
        }
        catch (Exception ex) { Status(ex.Message, true); }
    }

    // Klick aufs Spielbild öffnet die Spielseite, Knöpfe darauf behalten ihre eigene Aufgabe
    static FrameworkElement CoverAt(object source)
    {
        for (var d = source as DependencyObject; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
        {
            if (d is ButtonBase) return null;
            var fe = d as FrameworkElement;
            if (fe != null && "game".Equals(fe.Tag)) return fe;
        }
        return null;
    }

    // Nur wenn Drücken und Loslassen auf demselben Bild liegen: der zweite Klick eines Doppelklicks im Dateidialog zählt nicht
    void OnCardUp(object sender, MouseButtonEventArgs e)
    {
        Press(null);
        var fe = CoverAt(e.OriginalSource);
        bool same = fe != null && fe == pressedCover;
        pressedCover = null;
        if (!same) return;
        var row = fe.DataContext as GameRow;
        if (row == null) return;
        OpenCard(row);
        eatDouble = page == row;
    }

    async Task PickCoverFile(GameRow row)
    {
        var pick = new OpenFileDialog { Filter = "Bilder (*.jpg;*.jpeg;*.png;*.bmp;*.webp)|*.jpg;*.jpeg;*.png;*.bmp;*.webp", Title = "Bild für " + row.Name };
        if (pick.ShowDialog(win) != true) return;
        string covers = System.IO.Path.Combine(Core.Home, "covers");
        Directory.CreateDirectory(covers);
        // Kopie, damit das Bild bleibt, auch wenn das Original verschoben wird
        string copy = System.IO.Path.Combine(covers, "custom-" + Guid.NewGuid().ToString("N") + System.IO.Path.GetExtension(pick.FileName));
        File.Copy(pick.FileName, copy);
        // vorher testweise laden: ein kaputtes Bild (oder .webp ohne Windows-Codec) ersetzt nicht das alte
        try { GameRow.LoadBitmap(copy); }
        catch (Exception)
        {
            File.Delete(copy);
            Status("Bild lässt sich nicht laden: " + pick.FileName, true);
            return;
        }
        SetCustomCover(row, copy);
        await LoadExtras(row);
    }

    void SetCustomCover(GameRow row, string file)
    {
        string old;
        if (state.covers.TryGetValue(row.Dir, out old))
        {
            try { File.Delete(old); } catch (IOException) { } // gesperrt: bleibt liegen, stört nicht
            state.covers.Remove(row.Dir);
        }
        if (file != null) state.covers[row.Dir] = file;
        Core.SaveState(state);
    }

    // HKLM braucht Administratorrechte: die eigene exe einmal erhöht mit --dlss-indicator starten, danach neu lesen
    async void OnIndicator(object sender, RoutedEventArgs e)
    {
        bool on = indicatorSwitch.IsChecked == true;
        indicatorSwitch.IsEnabled = false;
        try
        {
            var start = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, "--dlss-indicator " + (on ? "on" : "off"))
            {
                Verb = "runas", UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden
            };
            using (var p = Process.Start(start)) await Task.Run(() => p.WaitForExit());
            bool now = await Task.Run(() => Core.DlssIndicator()) == true;
            indicatorSwitch.IsChecked = now;
            if (now == on) Status("DLSS-Indikator " + (on ? "eingeschaltet" : "ausgeschaltet") + ". Gilt nach einem Neustart des Spiels.");
            else Status("DLSS-Indikator wurde nicht geändert.", true);
        }
        catch (Win32Exception ex)
        {
            indicatorSwitch.IsChecked = !on;
            Status(ex.NativeErrorCode == 1223 ? "Abgebrochen: Ohne Administratorrechte bleibt der DLSS-Indikator, wie er ist." : ex.Message, true);
        }
        catch (Exception ex) { indicatorSwitch.IsChecked = !on; Status(ex.Message, true); }
        finally { indicatorSwitch.IsEnabled = true; }
    }

    async void OnSwitch(object sender, RoutedEventArgs e)
    {
        bool on = bgSwitch.IsChecked == true;
        // kein zweiter Klick, solange die geplante Aufgabe noch angelegt oder gelöscht wird
        bgSwitch.IsEnabled = false;
        try
        {
            await Task.Run(() => Core.SetBackgroundCheck(on));
            Status(on ? "Windows-Meldung eingeschaltet." : "Windows-Meldung ausgeschaltet.");
        }
        catch (Exception ex)
        {
            bgSwitch.IsChecked = !on;
            Status(ex.Message, true);
        }
        finally { bgSwitch.IsEnabled = true; }
    }
}

static class Program
{
    [DllImport("kernel32.dll")]
    static extern bool AttachConsole(int pid);
    [DllImport("user32.dll")]
    static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")]
    static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr h);

    // Kartenzeile und Statuszeile: was ein Update tauscht
    static void UpdateInfoSelfTest()
    {
        Action<string, string> eq = (got, want) => { if (got != want) throw new Exception("SELFTEST FEHLER: erwartet „" + want + "“, war „" + got + "“"); };
        var r = new GameRow { CustomName = "Spiel", Source = Core.F5, Installed = new Version(0, 1, 37, 0), Latest = new Version(0, 1, 38, 0), DllUpdates = 3 };
        eq(r.UpdateLine, "OptiScaler F5 0.1.37 → 0.1.38 · 3 DLLs");
        r.Latest = r.Installed;
        r.DllUpdates = 1;
        r.DllFirst = "sl.common.dll 2.14.1 → 2.14.16";
        eq(r.UpdateLine, "sl.common.dll 2.14.1 → 2.14.16");
        r.DllUpdates = 0;
        eq(r.UpdateLine, "");
        r.Installed = null; // ohne OptiScaler: DLL-Updates stehen trotzdem auf der Karte
        r.DllUpdates = 2;
        eq(r.UpdateLine, "2 DLLs");
        r.Installed = r.Latest;
        var job = new Job { Row = r, Source = Core.F5, Release = new Release { Source = Core.F5, Version = new Version(0, 1, 38, 0) } };
        eq(MainView.StepText(r, job, 2, 8), "2 von 8 · Spiel: Aktualisiere OptiScaler F5 0.1.37 → 0.1.38");
        r.Installed = null;
        eq(MainView.StepText(r, job, 1, 1), "Spiel: Installiere OptiScaler F5 0.1.38");
    }

    [STAThread]
    static int Main(string[] args)
    {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls13;
        if (!Core.Isolated) Core.RemoveOldSetups(Core.Home);
        if (args.Length > 0) return Cli(args);
        // Ein Fenster je Home-Ordner: Tests mit eigenem OSHUB_HOME laufen neben der installierten App
        bool first;
        using (new System.Threading.Mutex(true, GuiMutex, out first))
        {
            if (!first)
            {
                // z. B. Klick auf den Toast: das schon offene Fenster nach vorn holen
                Process me = Process.GetCurrentProcess();
                // die portable exe kann anders heißen als die alte Kopie im Datenordner
                foreach (Process p in Process.GetProcessesByName(me.ProcessName).Concat(Process.GetProcessesByName(System.IO.Path.GetFileNameWithoutExtension(Core.LegacyExe))))
                {
                    IntPtr h = p.Id != me.Id ? p.MainWindowHandle : IntPtr.Zero;
                    if (h == IntPtr.Zero) continue;
                    Version other = null;
                    try { other = AssemblyName.GetAssemblyName(p.MainModule.FileName).Version; } catch (Exception) { } // nicht lesbar: wie bisher nach vorn holen
                    // frühere Zählung 1.0.<Tage>.<Sekunden> (Datum als Build-Nummer): immer älter, auch wenn die Zahl größer ist als ein Release ab 1.1.0
                    bool dated = other != null && other.Major == 1 && other.Minor == 0 && other.Build > 1000;
                    if (other != null && (other < Core.AppVersion || dated))
                    {
                        MessageBox.Show("Eine ältere Version von " + Core.AppName + " läuft noch. Bitte schließen und neu starten.", Core.AppName, MessageBoxButton.OK, MessageBoxImage.Information);
                        return 1;
                    }
                    if (IsIconic(h)) ShowWindow(h, 9);
                    SetForegroundWindow(h);
                    break;
                }
                return 0;
            }
            var app = new Application();
            // Auffangnetz: ein übersehener Fehler beendet die App nicht, sondern landet im Protokoll
            app.DispatcherUnhandledException += (s, e) =>
            {
                Core.Log("Unerwarteter Fehler: " + e.Exception);
                MessageBox.Show("Unerwarteter Fehler: " + e.Exception.Message + "\n\nDetails stehen in " + System.IO.Path.Combine(Core.Home, "log.txt") + ".",
                    Core.AppName, MessageBoxButton.OK, MessageBoxImage.Error);
                e.Handled = true;
            };
            // der Fensteraufbau läuft vor app.Run: dessen Fehler erreicht das Auffangnetz nicht
            MainView view;
            try { view = new MainView(); }
            catch (Exception e)
            {
                Core.Log("Start fehlgeschlagen: " + e);
                MessageBox.Show("Start fehlgeschlagen: " + e.Message + "\n\nDetails stehen in " + System.IO.Path.Combine(Core.Home, "log.txt") + ".",
                    Core.AppName, MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
            return app.Run(view.Window);
        }
    }

    static string GuiMutex { get { return Core.AppId + ".GUI." + Core.Home.ToLowerInvariant().Replace('\\', '/'); } }

    static int DllSummary(DllResult r, string done)
    {
        foreach (string s in r.Skipped) Console.WriteLine("übersprungen: " + s);
        foreach (string e in r.Errors) Console.WriteLine("Fehler: " + e);
        Console.WriteLine((r.Updated + r.Restored) + " " + done + ", " + r.Skipped.Count + " übersprungen, " + r.Errors.Count + " Fehler");
        return r.Errors.Count > 0 ? 1 : 0;
    }

    // --notify ist der Aufruf der geplanten Aufgabe, die übrigen dienen Tests und Skripten.
    static int Cli(string[] args)
    {
        AttachConsole(-1);
        try
        {
            switch (args[0])
            {
                case "--selftest":
                    Core.SelfTest();
                    if (MainView.LoadBackdrop() == null) throw new Exception("SELFTEST FEHLER: Hintergrundbild fehlt in der exe");
                    if (string.Join(",", GameRow.TechMarks(new[] { "XeSS", "Streamline", "DirectStorage", "FSR", "DLSS" }).Select(m => m.Key)) != "DLSS,FSR,XeSS")
                        throw new Exception("SELFTEST FEHLER: Technik-Marken falsch");
                    UpdateInfoSelfTest();
                    new MainView(); // lädt Main.xaml und alle benannten Elemente: fängt XAML-Fehler ohne Fenster ab
                    Console.WriteLine("Selbsttest OK");
                    return 0;
                case "--notify":
                    Core.Notify();
                    return 0;
                case "--find-games": // nur lesend, ohne Steam: eine Zeile je Fund „Launcher<TAB>Name<TAB>Ordner“
                    foreach (var g in Core.FindLauncherGames(Core.LoadState().libraries)) Console.WriteLine(g.Launcher + "\t" + g.Name + "\t" + g.Dir);
                    return 0;
                case "--nv-read": // --nv-read [exe]: nur lesend, eine Zeile je Art „SR Preset K“; ohne exe das Basisprofil
                    if (!Core.NvAvailable()) { Console.WriteLine("Kein NVIDIA-Treiber mit NVIDIA-Karte."); return 1; }
                    foreach (NvPreset np in Core.NvRead(args.Length > 1 ? args[1] : null))
                        Console.WriteLine(np.Kind + " " + (np.Set ? Core.NvPresetName(np.Kind, np.Value) : "nicht gesetzt"));
                    return 0;
                case "--dlss-indicator": // --dlss-indicator on|off: schreibt den HKLM-Wert; nur über den erhöhten Selbststart aus der App
                    if (args.Length < 2 || (args[1] != "on" && args[1] != "off")) { Console.WriteLine("Aufruf: --dlss-indicator on|off"); return 2; }
                    Core.SetDlssIndicator(args[1] == "on");
                    return 0;
                case "--uninstall-app": // wie „Alle Daten und Einträge entfernen“ in den Einstellungen, ohne Fenster
                    // offenes Fenster: die laufende exe und state.json würden bleiben. Ohne Konsole, daher MessageBox
                    System.Threading.Mutex gui;
                    if (System.Threading.Mutex.TryOpenExisting(GuiMutex, out gui))
                    {
                        gui.Dispose();
                        MessageBox.Show("Bitte zuerst das Fenster von " + Core.AppName + " schließen.", Core.AppName, MessageBoxButton.OK, MessageBoxImage.Information);
                        return 1;
                    }
                    Core.UninstallApp();
                    Console.WriteLine("App entfernt. Die Spiele behalten ihre Mods.");
                    return 0;
                case "--fg": // --fg <Ordner> [Sektion.Schlüssel=Wert ...]: zeigt Erkanntes und Empfehlung, schreibt die Werte
                    string fgIni = System.IO.Path.Combine(args[1], "OptiScaler.ini");
                    var fgValues = Core.FgRead(fgIni);
                    FgProbe fp = Core.FgProbeGame(args[1], fgValues);
                    Console.WriteLine("GPU " + fp.Gpu + " (" + fp.Gen + ") | Spiel: DLSS-FG " + fp.GameDlssg + ", FSR-FG " + fp.GameFsrFg + ", Upscaler " + fp.GameUpscaler
                        + " | Ausgabe: DLSSG " + fp.OutDlssg + ", FSR " + fp.OutFsrFg + ", XeFG " + fp.OutXeFg + ", Nukems " + fp.Nukems + ", Arturs " + fp.Arturs + ", Unlock " + fp.MfgUnlock);
                    FgTip ft = Core.FgRecommend(fp);
                    foreach (var kv in ft.Values) Console.WriteLine("Tipp " + kv.Key + "=" + kv.Value);
                    foreach (string r in ft.Reasons) Console.WriteLine("  " + r);
                    var fgSet = args.Skip(2).Select(a => a.Split(new[] { '=' }, 2)).ToDictionary(a => a[0], a => a[1]);
                    if (fgSet.Count > 0) { Core.FgWrite(fgIni, fgSet); Console.WriteLine("geschrieben: " + fgSet.Count); }
                    return 0;
                case "--update": // --update <Ordner> [f5] [DX12|DX11|Vulkan] [DLL-Name] [none|via|separate] [ReShade-DLL]
                    Source src = args.Length > 2 ? Core.Sources.FirstOrDefault(x => string.Equals(x.Key, args[2], StringComparison.OrdinalIgnoreCase)) : null;
                    string api = args.Length > 3 ? Core.Apis.FirstOrDefault(x => string.Equals(x, args[3], StringComparison.OrdinalIgnoreCase)) : null;
                    string mode = args.Length > 5 ? new[] { "none", "via", "separate" }.FirstOrDefault(x => string.Equals(x, args[5], StringComparison.OrdinalIgnoreCase)) : null;
                    if (args.Length < 2 || (args.Length > 2 && src == null) || (args.Length > 3 && api == null) || (args.Length > 5 && mode == null))
                    {
                        Console.WriteLine("Aufruf: --update <Ordner> [f5] [DX12|DX11|Vulkan] [DLL-Name] [none|via|separate] [ReShade-DLL]");
                        return 2;
                    }
                    State s = Core.LoadState();
                    string dir = Core.AddGame(s, args[1]);
                    Core.SaveState(s);
                    // ohne Angabe: die API der Installation
                    if (src == null) src = Core.F5;
                    var plan = new Plan { Api = api ?? Core.ManifestApi(dir) ?? "DX12", ReShadeMode = mode, ReShadeName = args.Length > 6 ? args[6] : null };
                    Release rel = Core.GetLatest(src);
                    Proxy proxy = Core.GetProxy(dir);
                    // eine alte ASI-Installation (plugins\dlss-unlocked.asi) gibt keinen DLL-Namen vor
                    plan.Proxy = args.Length > 4 ? args[4] : proxy.File != null && proxy.File.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? System.IO.Path.GetFileName(proxy.File)
                        : Core.SuggestProxy(dir, src, plan.Api, plan.ReShadeMode, plan.ReShadeName, false);
                    string[] rs = plan.ReShadeMode == "via" || plan.ReShadeMode == "separate" ? Core.GetReShade(Console.WriteLine) : new string[2];
                    Console.WriteLine(Core.Install(dir, rel, Core.GetPackage(rel, f => { }), plan, rs[0], rs[1], s.games));
                    string build = Core.SteamBuild(dir);
                    if (build != null) { s.builds[dir] = build; Core.SaveState(s); }
                    return 0;
                case "--dlls-scan": // --dlls-scan <Ordner> [Technik ...]: zeigt, welche DLLs ein Update bekämen
                case "--dlls": // --dlls <Ordner> [Technik ...]: aktualisiert sie, Rückgabe 1 bei Fehlern
                    var techs = args.Skip(2).Select(a => Core.DllTechs.FirstOrDefault(t => string.Equals(t, a, StringComparison.OrdinalIgnoreCase))).ToList();
                    if (args.Length < 2 || techs.Contains(null))
                    {
                        Console.WriteLine("Aufruf: " + args[0] + " <Ordner> [" + string.Join("|", Core.DllTechs) + " ...]");
                        return 2;
                    }
                    if (Core.DllManifest(true).Count == 0)
                    {
                        Console.WriteLine("Keine DLL-Liste: Download fehlgeschlagen und keine gespeicherte Liste vorhanden.");
                        return 1;
                    }
                    // ein ausdrücklich genannter Ordner gilt wie ein bestätigtes Einzel-Update: Anti-Cheat hält nicht auf
                    // (die Temp-Ordner der Tests liegen unter %LOCALAPPDATA%, wo oft ein BattlEye-Ordner liegt)
                    if (args[0] == "--dlls") return DllSummary(Core.DllUpdate(args[1], techs.Count == 0 ? null : techs, true, Console.WriteLine), "aktualisiert");
                    foreach (DllFinding f in Core.DllScan(args[1], techs.Count == 0 ? null : techs))
                        Console.WriteLine(f.Tech + " " + f.Name + " " + (f.Have == null ? "?" : f.Have.ToString()) + " -> " + f.Want + (f.Skip == null ? "" : " [" + f.Skip + "]"));
                    return 0;
                case "--dlls-restore": // --dlls-restore <Ordner>: holt die Sicherungen des DLL-Updaters zurück
                    if (args.Length < 2) { Console.WriteLine("Aufruf: --dlls-restore <Ordner>"); return 2; }
                    return DllSummary(Core.DllRestore(args[1]), "zurückgeholt");
                case "--dlls-backups": // --dlls-backups <Ordner>: eine Zeile je Sicherung „Name Gesichert Aktuell“
                    if (args.Length < 2) { Console.WriteLine("Aufruf: --dlls-backups <Ordner>"); return 2; }
                    foreach (DllBackup b in Core.DllBackups(args[1]))
                        Console.WriteLine(b.Name + " " + (b.Saved == null ? "?" : b.Saved.ToString()) + " " + (b.Current == null ? "?" : b.Current.ToString()));
                    return 0;
                case "--dlls-restore-file": // --dlls-restore-file <Sicherung>: holt eine einzelne Sicherung zurück
                    if (args.Length < 2) { Console.WriteLine("Aufruf: --dlls-restore-file <Sicherung>"); return 2; }
                    Core.DllRestoreFile(args[1]);
                    Console.WriteLine("1 zurückgeholt");
                    return 0;
                case "--uninstall": // --uninstall <Ordner>: wie „Deinstallieren“, auch für eine fremde Installation
                    if (args.Length < 2) { Console.WriteLine("Aufruf: --uninstall <Ordner>"); return 2; }
                    Console.WriteLine(Core.Uninstall(args[1]));
                    return 0;
            }
            Console.WriteLine("Unbekannter Befehl: " + args[0]);
            return 2;
        }
        catch (Exception e)
        {
            Core.Log(args[0] + ": " + e);
            Console.WriteLine("FEHLER: " + e.Message);
            return 1;
        }
    }
}
