// Sprache der Oberfläche: Deutsch oder Englisch. Gewählt beim ersten Start, umstellbar in den Einstellungen, gilt ab dem nächsten Start.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Xml.Linq;

static partial class Lang
{
    public static bool En; // in Main vor dem ersten Text gesetzt, danach fest

    public static string T(string de, string en) { return En ? en : de; }

    // Platzhalter {0}, {1} … wie string.Format
    public static string T(string de, string en, params object[] args) { return string.Format(En ? en : de, args); }

    // Gespeicherte Wahl ("de", "en") oder null. Testinstanz (OSHUB_HOME): OSHUB_LANG, sonst Deutsch, nie der Dialog.
    public static string Saved()
    {
        if (Core.Isolated) return Environment.GetEnvironmentVariable("OSHUB_LANG") == "en" ? "en" : "de";
        string l = Core.LoadState().lang;
        return l == "de" || l == "en" ? l : null;
    }

    public static string Picked; // Wahl im Dialog beim ersten Start; MainView speichert sie in state.json

    // Für den Dialog ohne Wahl: Deutsch bei deutschem Windows, sonst Englisch
    public static string Default() { return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de" ? "de" : "en"; }

    // Texte aus Main.xaml (deutsch -> englisch); Lang.Xaml.cs füllt Xaml
    static readonly string[] XamlAttributes = { "Text", "Content", "ToolTip", "Title", "Header", "AutomationProperties.Name" };

    // Englisch: alle festen Texte des Fensters ersetzen. Deutsch: nichts zu tun.
    public static void Translate(DependencyObject root)
    {
        if (!En) return;
        Hook();
        Walk(root, new HashSet<DependencyObject>());
    }

    static bool hooked;

    // Vorlagen (Karten der Spieleliste samt Kontextmenü) entstehen erst später und hängen nicht im Fensterbaum:
    // jedes Element übersetzt sich beim Laden, ein Menü beim Öffnen. Gebundene Texte (Code liefert sie schon übersetzt) bleiben unberührt.
    static void Hook()
    {
        if (hooked) return;
        hooked = true;
        EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, e) => One(s as DependencyObject, new HashSet<DependencyObject>())));
        EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent, new RoutedEventHandler((s, e) => Walk((DependencyObject)s, new HashSet<DependencyObject>())));
    }

    static string Tr(string s) { string en; return s != null && Xaml.TryGetValue(s, out en) ? en : s; }

    static bool Bound(DependencyObject o, DependencyProperty p) { return System.Windows.Data.BindingOperations.IsDataBound(o, p); }

    // nur dieses Element, ohne Kinder
    static void One(DependencyObject o, HashSet<DependencyObject> seen)
    {
        if (o == null) return;
        var w = o as Window;
        if (w != null) w.Title = Tr(w.Title);
        var tb = o as TextBlock;
        // Text nur ohne gemischte Inlines: ein Setzen von Text würde Hyperlinks und Läufe ersetzen
        if (tb != null && tb.Inlines.Count <= 1 && tb.Inlines.All(i => i is Run)) { if (!Bound(tb, TextBlock.TextProperty)) tb.Text = Tr(tb.Text); }
        else if (tb != null) foreach (Inline i in tb.Inlines.ToList()) Walk(i, seen);
        var run = o as Run;
        if (run != null && !Bound(run, Run.TextProperty)) run.Text = Tr(run.Text);
        var cc = o as ContentControl;
        if (cc != null && cc.Content is string && !Bound(cc, ContentControl.ContentProperty)) cc.Content = Tr((string)cc.Content);
        var hc = o as HeaderedContentControl;
        if (hc != null && hc.Header is string && !Bound(hc, HeaderedContentControl.HeaderProperty)) hc.Header = Tr((string)hc.Header);
        var hi = o as HeaderedItemsControl;
        if (hi != null && hi.Header is string && !Bound(hi, HeaderedItemsControl.HeaderProperty)) hi.Header = Tr((string)hi.Header);
        var fe = o as FrameworkElement;
        if (fe != null && fe.ToolTip is string && !Bound(fe, FrameworkElement.ToolTipProperty)) fe.ToolTip = Tr((string)fe.ToolTip);
        var fce = o as FrameworkContentElement;
        if (fce != null && fce.ToolTip is string && !Bound(fce, FrameworkContentElement.ToolTipProperty)) fce.ToolTip = Tr((string)fce.ToolTip);
        string name = AutomationProperties.GetName(o);
        if (!string.IsNullOrEmpty(name) && !Bound(o, AutomationProperties.NameProperty)) AutomationProperties.SetName(o, Tr(name));
    }

    static void Walk(DependencyObject o, HashSet<DependencyObject> seen)
    {
        if (o == null || !seen.Add(o)) return;
        One(o, seen);
        var span = o as Span;
        if (span != null) foreach (Inline i in span.Inlines.ToList()) Walk(i, seen);
        var fe = o as FrameworkElement;
        if (fe != null && fe.ToolTip is DependencyObject) Walk((DependencyObject)fe.ToolTip, seen);
        foreach (object child in LogicalTreeHelper.GetChildren(o).Cast<object>().ToList())
            if (child is DependencyObject) Walk((DependencyObject)child, seen);
    }

    // Jeder Text in Main.xaml mit einem Buchstaben braucht eine englische Fassung; Symbole (Segoe MDL2) und Bindungen nicht
    static List<string> XamlTexts()
    {
        XDocument doc;
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
            doc = XDocument.Load(s);
        var texts = new List<string>();
        foreach (XElement e in doc.Descendants())
            foreach (XAttribute a in e.Attributes())
            {
                string n = a.Name.LocalName;
                if (!XamlAttributes.Contains(n) || a.Value.StartsWith("{") || !a.Value.Any(char.IsLetter)) continue;
                texts.Add(a.Value);
            }
        return texts.Distinct().ToList();
    }

    public static void SelfTest(Action<bool, string> check)
    {
        var missing = XamlTexts().Where(t => !Xaml.ContainsKey(t)).ToList();
        check(missing.Count == 0, "Main.xaml-Texte ohne englische Fassung: " + string.Join(" | ", missing.Take(10)));
        var german = Xaml.Where(p => p.Value.Any(c => "äöüÄÖÜß".IndexOf(c) >= 0)).Select(p => p.Value).ToList();
        check(german.Count == 0, "Englische Fassung mit Umlaut: " + string.Join(" | ", german.Take(10)));
        bool was = En;
        try
        {
            En = true;
            check(T("Ja", "Yes") == "Yes" && T("{0} Spiele", "{0} games", 3) == "3 games", "T liefert auf Englisch nicht Englisch");
            En = false;
            check(T("Ja", "Yes") == "Ja" && T("{0} Spiele", "{0} games", 3) == "3 Spiele", "T liefert auf Deutsch nicht Deutsch");
        }
        finally { En = was; }
    }
}

partial class MainView
{
    // Erster Start: Sprache wählen. Fenster schließen = Windows-Sprache, ohne zu speichern (der Dialog kommt beim nächsten Start wieder).
    public static string AskLanguage()
    {
        Window main;
        using (var xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
            main = (Window)XamlReader.Load(xaml); // nur für Stile und Farben
        string pick = null, def = Lang.Default();
        var panel = new StackPanel { Margin = new Thickness(24) };
        panel.Children.Add(new TextBlock { Text = "Sprache · Language", FontFamily = (System.Windows.Media.FontFamily)main.Resources["Display"], FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        panel.Children.Add(new TextBlock { Text = "Sprache der Oberfläche. Später in den Einstellungen änderbar.\nInterface language. You can change it later in Settings.",
            Foreground = GameRow.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 18) });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var dlg = new Window
        {
            Title = Core.AppName, Content = panel, Width = Math.Min(440 * textScale, SystemParameters.WorkArea.Width), SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Background = DialogBack, Foreground = main.Foreground, FontFamily = main.FontFamily, FontSize = 13, Resources = main.Resources
        };
        foreach (var l in new[] { new { Id = "de", Text = "Deutsch" }, new { Id = "en", Text = "English" } })
        {
            string id = l.Id;
            var b = new Button { Content = l.Text, Style = (Style)main.Resources[id == def ? "Primary" : "Quiet"], IsDefault = id == def, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(18, 7, 18, 7) };
            AutomationProperties.SetName(b, l.Text);
            b.Click += (s, e) => { pick = id; dlg.Close(); };
            buttons.Children.Add(b);
        }
        panel.Children.Add(buttons);
        dlg.SourceInitialized += (s, e) => DarkTitleBar(dlg);
        Scale(dlg);
        try { dlg.ShowDialog(); }
        finally { main.Close(); } // nie gezeigt, zählt aber in Application.Windows: offen hielte es den Prozess nach dem Schließen des Hauptfensters am Leben
        Lang.Picked = pick;
        return pick ?? def;
    }
}
