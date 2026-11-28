// Dialoge im Code: Rückfrage, Paketwahl, Name ändern; dazu die Reiter Frame Generation und Treiber der Spielseite.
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
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;

partial class MainView
{
    // Frame Generation ohne Spielstart einstellen: liest und schreibt die OptiScaler.ini des Spiels.
    // Eingebettet in den Reiter OptiScaler der Spielseite (host), mit „Speichern“ am Ende
    void EditFrameGen(GameRow row, StackPanel host)
    {
        string ini = System.IO.Path.Combine(row.Dir, "OptiScaler.ini");
        if (!File.Exists(ini))
        {
            host.Children.Add(new TextBlock { Text = "Erst OptiScaler installieren, dann lässt sich Frame Generation einstellen.", Foreground = GameRow.Muted, TextWrapping = TextWrapping.Wrap });
            Status("Erst OptiScaler installieren, dann lässt sich Frame Generation einstellen.");
            return;
        }
        Dictionary<string, string> values;
        FgProbe probe;
        try
        {
            values = Core.FgRead(ini);
            if (row.Probe == null)
            {
                // nur beim ersten Öffnen: große Spiele haben Tausende Ordner
                Mouse.OverrideCursor = Cursors.Wait;
                try { row.Probe = Core.FgProbeGame(row.Dir, values); }
                finally { Mouse.OverrideCursor = null; }
            }
            probe = row.Probe;
            probe.MfgUnlock = Core.FgMfgUnlock(values); // steht in der INI und kann sich seit dem letzten Öffnen geändert haben
            probe.NrDll = File.Exists(System.IO.Path.Combine(row.Dir, "nvngx_dlssnr.dll")) || File.Exists(System.IO.Path.Combine(row.Dir, "OptiScaler", "nvngx_dlssnr.dll")); // kann der Nutzer inzwischen nachgelegt haben
        }
        catch (Exception ex)
        {
            host.Children.Add(new TextBlock { Text = ex.Message, Foreground = GameRow.Red, TextWrapping = TextWrapping.Wrap });
            Status(ex.Message, true);
            return;
        }
        var tip = Core.FgRecommend(probe);
        var muted = (Brush)win.Resources["Muted"];
        var green = GameRow.StatusGreen; // ein Grün für Text
        var amber = GameRow.Amber;
        var choice = (Style)win.Resources["Choice"];
        var wrapText = TextWrapping.Wrap;

        var panel = host; // der Name steht schon im Kopf der Spielseite
        var found = new List<string>();
        if (probe.GameDlssg) found.Add("DLSS-FG");
        if (probe.GameFsrFg) found.Add("FSR-FG");
        if (probe.GameUpscaler) found.Add("Upscaler (DLSS/FSR/XeSS)");
        panel.Children.Add(new TextBlock
        {
            Text = "Grafikkarte: " + (probe.Gpu == "" ? "nicht erkannt" : probe.Gpu) + "\nIm Spiel gefunden: " + (found.Count == 0 ? "nichts davon" : string.Join(", ", found)),
            Foreground = muted, TextWrapping = wrapText
        });
        var tipPanel = new StackPanel();
        // „Tipp“ wie an den Auswahlknöpfen; ohne Fläche, sonst wiegt er mehr als die Warnung darüber und sieht wie eine gewählte Karte aus
        tipPanel.Children.Add(new TextBlock { Text = "Tipp", FontWeight = FontWeights.SemiBold, Foreground = green });
        foreach (string r in tip.Reasons)
        {
            // hängender Einzug: Folgezeilen beginnen unter dem Text, nicht unter dem Punkt
            var item = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            var dot = new TextBlock { Text = "•", Width = 14 };
            DockPanel.SetDock(dot, Dock.Left);
            item.Children.Add(dot);
            item.Children.Add(new TextBlock { Text = r, TextWrapping = wrapText });
            tipPanel.Children.Add(item);
        }
        var apply = new Button { Content = "Tipp übernehmen", Style = (Style)win.Resources["Primary"], HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
        tipPanel.Children.Add(apply);
        panel.Children.Add(new Border
        {
            Child = tipPanel, BorderBrush = GameRow.GreenLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14), Margin = new Thickness(0, 14, 0, 4), Background = Brushes.Transparent
        });

        // Je Einstellung eine Reihe Auswahlknöpfe; nur was in dieser INI-Version vorkommt
        var present = Core.FgSettings.Where(s => values.ContainsKey(s.Id)).ToList();
        var current = new Dictionary<string, string>();
        var initial = new Dictionary<string, string>();
        var blocks = new Dictionary<string, FrameworkElement>();
        var hints = new Dictionary<string, TextBlock>();
        var radios = new Dictionary<string, List<RadioButton>>();
        var boxes = new Dictionary<string, TextBox>();
        Action refresh = () => { };
        foreach (var set in present)
        {
            string id = set.Id, v = values[id].Trim();
            if (v.Equals("auto", StringComparison.OrdinalIgnoreCase)) v = set.Default;
            var block = new StackPanel();
            block.Children.Add(new TextBlock { Text = set.Label, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 8) });
            if (set.Options == null)
            {
                var box = new TextBox
                {
                    Text = v, Width = 120, HorizontalAlignment = HorizontalAlignment.Left, Style = (Style)win.Resources["Field"]
                };
                AutomationProperties.SetName(box, set.Label);
                // "59,94" wie gewohnt eintippen, die INI braucht den Punkt
                box.TextChanged += (s, e) => { current[id] = box.Text.Trim().Replace(',', '.'); refresh(); };
                boxes[id] = box;
                block.Children.Add(box);
            }
            else
            {
                string tv;
                tip.Values.TryGetValue(id, out tv);
                var match = set.Options.FirstOrDefault(o => o.Value.Equals(v, StringComparison.OrdinalIgnoreCase));
                if (match != null) v = match.Value; // ein unbekannter Wert bleibt stehen, bis man etwas anderes wählt
                var wrap = new WrapPanel();
                radios[id] = new List<RadioButton>();
                foreach (var o in set.Options)
                {
                    var label = new StackPanel { Orientation = Orientation.Horizontal };
                    label.Children.Add(new TextBlock { Text = o.Label });
                    if (o.Value == tv) label.Children.Add(new TextBlock { Text = "Tipp", Foreground = green, FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(6, 1, 0, 0) });
                    var b = new RadioButton { GroupName = id, Style = choice, Tag = o.Value, Content = label, ToolTip = o.Hint, Margin = new Thickness(0, 0, 8, 8), IsChecked = o == match };
                    AutomationProperties.SetName(b, set.Label + ": " + o.Label);
                    string value = o.Value;
                    b.Checked += (s, e) => { current[id] = value; refresh(); };
                    radios[id].Add(b);
                    wrap.Children.Add(b);
                }
                block.Children.Add(wrap);
            }
            current[id] = initial[id] = v;
            hints[id] = new TextBlock { Foreground = muted, TextWrapping = wrapText };
            block.Children.Add(hints[id]);
            blocks[id] = block;
        }
        var settings = new StackPanel();
        string heading = null;
        foreach (var set in present)
        {
            if (set.Group != heading && (heading = set.Group) != null)
                settings.Children.Add(new TextBlock { Text = heading, FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 18, 0, 0) });
            settings.Children.Add(blocks[set.Id]);
        }
        panel.Children.Add(settings);

        Func<string, string> get = id => current.ContainsKey(id) ? current[id].ToLowerInvariant() : "";
        // FPS-Feld leer oder 0: dann setzt der Tipp ein Limit, ein eigenes bleibt stehen
        Func<string, bool> noLimit = id =>
        {
            double d;
            return current[id] == "" || (double.TryParse(current[id], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d) && d == 0);
        };
        refresh = () =>
        {
            string input = get("FrameGen.FGInput"), output = get("FrameGen.FGOutput");
            // der Unlock im Dialog zählt sofort für die Warnung am Faktor
            var live = new Dictionary<string, string>(values, StringComparer.OrdinalIgnoreCase);
            foreach (var kv in current) live[kv.Key] = kv.Value;
            probe.MfgUnlock = Core.FgMfgUnlock(live);
            var shown = new Dictionary<string, bool>
            {
                { "FrameGen.FGNvngxReplacement", output == "dlssg" || input == "nvngxfg" },
                { "DLSSG.AdaMfgUnlock", probe.Gen == "RTX40" && output == "dlssg" },
                { "MFGUnlock.RTX40", probe.Gen == "RTX40" && output == "dlssg" },
                // auf anderen Karten nur, solange er in der INI an ist, damit man ihn ausschalten kann
                { "DLSSG.AmpereMfgUnlock", probe.Gen == "RTX30" || probe.Gen == "RTX20" || probe.Gen == "" || initial.ContainsKey("DLSSG.AmpereMfgUnlock") && initial["DLSSG.AmpereMfgUnlock"] == "true" },
                { "DLSSG.InterpolationCount", output == "dlssg" || input == "dlssg" || input == "nvngxfg" },
                { "XeFG.InterpolationCount", output == "xefg" },
            };
            foreach (var set in present)
            {
                bool show;
                blocks[set.Id].Visibility = !shown.TryGetValue(set.Id, out show) || show ? Visibility.Visible : Visibility.Collapsed;
                var o = set.Options == null ? null : set.Options.FirstOrDefault(x => x.Value.Equals(current[set.Id], StringComparison.OrdinalIgnoreCase));
                string warn = Core.FgWarning(probe, set.Id, current[set.Id], get("FrameGen.FGNvngxReplacement"));
                if (set.Id == "FrameGen.Enabled" && get(set.Id) == "true" && (input == "nofg" || output == "nofg"))
                    warn = "Quelle und Ausgabe wählen, sonst erzeugt OptiScaler keine Zwischenbilder.";
                hints[set.Id].Text = (o != null ? o.Hint : set.Options == null ? "Bilder pro Sekunde, die nicht überschritten werden, inklusive erzeugter Bilder. 0 = kein Limit." : "Eigener Wert: " + current[set.Id])
                    + (warn != null ? "\nAchtung: " + warn : "");
                hints[set.Id].Foreground = warn != null ? amber : muted;
            }
            // Werte, die in dieser INI fehlen, kann der Knopf ohnehin nicht setzen
            bool active = tip.Values.All(kv => !current.ContainsKey(kv.Key) || string.Equals(current[kv.Key], kv.Value, StringComparison.OrdinalIgnoreCase)
                || (boxes.ContainsKey(kv.Key) && !noLimit(kv.Key)));
            apply.IsEnabled = !active;
            apply.Content = active ? "Tipp ist eingestellt" : "Tipp übernehmen";
        };
        refresh();
        apply.Click += (s, e) =>
        {
            foreach (var kv in tip.Values)
            {
                if (radios.ContainsKey(kv.Key))
                    foreach (var b in radios[kv.Key]) if ((string)b.Tag == kv.Value) b.IsChecked = true;
                if (boxes.ContainsKey(kv.Key) && noLimit(kv.Key)) boxes[kv.Key].Text = kv.Value;
            }
        };

        panel.Children.Add(new TextBlock
        {
            Text = "Gilt beim nächsten Spielstart. Spiel dabei geschlossen lassen: Speicherst du im OptiScaler-Overlay, überschreibt es diese Werte.",
            Foreground = muted, TextWrapping = wrapText, Margin = new Thickness(0, 14, 0, 0)
        });
        // Mit Warnung am FPS-Limit nicht speichern: der Hinweis steht schon unter dem Feld, nur dorthin scrollen
        Func<bool> blocked = () =>
        {
            if (!current.ContainsKey("Framerate.FramerateLimit") || Core.FgWarning(probe, "Framerate.FramerateLimit", current["Framerate.FramerateLimit"]) == null) return false;
            hints["Framerate.FramerateLimit"].BringIntoView();
            return true;
        };
        Func<Dictionary<string, string>> changed = () => current.Where(kv => !string.Equals(kv.Value, initial[kv.Key], StringComparison.OrdinalIgnoreCase))
            .ToDictionary(kv => kv.Key, kv => kv.Value == "" ? "auto" : kv.Value);
        Func<Task> save = async () =>
        {
            // Nur Geändertes schreiben: "auto" und eigene Werte bleiben, wenn man sie nicht anfasst
            var changes = changed();
            if (changes.Count == 0) { Status("Nichts geändert."); return; }
            // ein Preset für alle wirkt nur mit RenderPresetOverride=true
            string preset, overrideOn;
            if (changes.TryGetValue("DLSS.RenderPresetForAll", out preset) && preset != "0" && values.TryGetValue("DLSS.RenderPresetOverride", out overrideOn)
                && !overrideOn.Trim().Equals("true", StringComparison.OrdinalIgnoreCase))
                changes["DLSS.RenderPresetOverride"] = "true";
            try
            {
                Core.FgWrite(ini, changes);
                // eingebettet bleibt die Seite offen: das Geschriebene ist der neue Ausgangsstand
                foreach (var kv in changes)
                {
                    values[kv.Key] = kv.Value;
                    if (initial.ContainsKey(kv.Key)) initial[kv.Key] = current[kv.Key];
                }
                bool running = await Task.Run(() => Core.RunningProcess(row.Dir) != null);
                Status(running ? "Gespeichert. Spiel läuft: im Overlay nicht speichern, gilt nach Neustart."
                    : "Einstellungen für " + row.Name + " gespeichert. Gilt beim nächsten Spielstart.");
            }
            catch (Exception ex) { Status(ex.Message, true); }
        };

        var store = new Button { Content = "Speichern", Style = (Style)win.Resources["Primary"], HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 16, 0, 0) };
        store.SetBinding(UIElement.IsEnabledProperty, "CanFrameGen"); // gesperrt, solange das Spiel arbeitet
        bool saving = false;
        store.Click += async (s, e) =>
        {
            if (saving || blocked()) return;
            saving = true;
            try { await save(); }
            finally { saving = false; }
        };
        panel.Children.Add(store);
        gameDirty = () => changed().Count > 0;
    }

    // Dialoge ohne Hintergrundbild: einfarbig wie das Rauchglas
    static readonly Brush DialogBack = GameRow.Solid(0x0A, 0x0C, 0x0E);

    Window Dialog(string title, UIElement content, double width)
    {
        var dlg = new Window
        {
            Title = title, Owner = win, Content = content, Width = Math.Min(width * textScale, SystemParameters.WorkArea.Width), SizeToContent = SizeToContent.Height, MaxHeight = SystemParameters.WorkArea.Height,
            ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
            Background = DialogBack, Foreground = win.Foreground, FontFamily = win.FontFamily, FontSize = 13,
            Resources = win.Resources // dunkle Scrollleiste und Stile wie im Hauptfenster
        };
        dlg.SourceInitialized += (s, e) => DarkTitleBar(dlg);
        // Inhalt wächst von 0,97 auf 1 und blendet ein; Content erst hier lesen, PinButtons tauscht ihn noch aus
        dlg.Loaded += (s, e) => Appear((UIElement)dlg.Content, 0.97, 0, 0);
        Scale(dlg); // vor dem Anzeigen, damit Größe und Zentrierung schon skaliert sind
        return dlg;
    }

    // Dunkle Rückfrage statt Windows-Box; "Abbrechen" ist der Standardknopf, Enter zerstört also nichts
    bool Confirm(string title, string text, string verb)
    {
        return Confirm(title, new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, verb, 460);
    }

    bool Confirm(string title, UIElement body, string verb, double width)
    {
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(body);
        // lange Listen scrollen, die Knöpfe bleiben sichtbar
        var dlg = Dialog(title, new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, width);
        var buttons = PinButtons(dlg, verb);
        var ok = (Button)buttons.Children[0];
        ok.IsDefault = false;
        // dieselbe gefüllte Hauptaktion wie „Alle aktualisieren“; Höhe wie „Abbrechen“.
        // Entfernen und Verwerfen sind nie grün: ruhiger Knopf mit roter Schrift
        if (verb == "Verwerfen" || verb == "Entfernen" || verb == "Deinstallieren")
        {
            ok.Style = (Style)win.Resources["Quiet"];
            ok.Foreground = GameRow.Red;
        }
        else
        {
            ok.Style = (Style)win.Resources["Solid"];
            ok.Padding = new Thickness(14, 7, 14, 7);
        }
        ((Button)buttons.Children[1]).IsDefault = true;
        return dlg.ShowDialog() == true;
    }

    // Meldung im Stil von Confirm, nur mit „OK“
    void Inform(string title, string text)
    {
        Inform(title, new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, 520);
    }

    void Inform(string title, UIElement body, double width)
    {
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(body);
        var dlg = Dialog(title, new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, width);
        var buttons = PinButtons(dlg, "OK");
        buttons.Children.RemoveAt(1);
        var ok = (Button)buttons.Children[0];
        ok.Margin = new Thickness(0);
        ok.IsCancel = true;
        dlg.ShowDialog();
    }

    // Änderungen des letzten Updates: INI-Werte nach Art, dazu die Release-Notizen. Deutsch/Englisch nur hier umschaltbar.
    void ShowChanges(GameRow row)
    {
        UpdateReport r = Core.LoadReport(row.Dir);
        if (r == null)
        {
            Inform("Änderungen des letzten Updates", "Noch kein Update über " + Core.AppName + " in diesem Spiel. Nach dem nächsten Update steht hier, welche INI-Werte übernommen, geändert oder zu prüfen sind.");
            return;
        }
        var body = new StackPanel();
        bool en = false;
        Action fill = null;
        Func<string, double, TextBlock> head = (text, top) => new TextBlock { Text = text, FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 6) };
        fill = () =>
        {
            body.Children.Clear();
            var lang = new Button { Content = en ? "Deutsch" : "English", Style = (Style)win.Resources["Quiet"], HorizontalAlignment = HorizontalAlignment.Right };
            lang.Click += (s, e) => { en = !en; fill(); };
            body.Children.Add(lang);
            string version = r.Source + " " + (r.From == null ? "" : r.From + " → ") + r.To + (en ? ", on " : ", am ") + r.Date;
            body.Children.Add(new TextBlock { Text = version, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            if (r.Backup != null)
                body.Children.Add(new TextBlock { Text = (en ? "Old files backed up in " : "Alte Dateien gesichert in ") + r.Backup, Foreground = GameRow.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });

            body.Children.Add(head("OptiScaler.ini", 16));
            if (!r.Merged)
                body.Children.Add(new TextBlock { Text = en ? "Your old OptiScaler.ini was not carried over (first install or a different package). The update's file is used as is."
                    : "Deine alte OptiScaler.ini wurde nicht übernommen (Erstinstallation oder anderes Paket). Die Datei des Updates gilt unverändert.", TextWrapping = TextWrapping.Wrap });
            else if (r.Changes.Count == 0)
                body.Children.Add(new TextBlock { Text = en ? "Nothing to report: every value matches the new version." : "Nichts zu melden: alle Werte passen zur neuen Version.", TextWrapping = TextWrapping.Wrap });
            if (r.Merged && !r.Template)
                body.Children.Add(new TextBlock { Text = en ? "The defaults of the previous package are unknown (first update through this app), so possible conflicts cannot be shown this time."
                    : "Die Standardwerte des vorigen Pakets sind unbekannt (erstes Update über diese App). Mögliche Konflikte lassen sich deshalb diesmal nicht zeigen.", Foreground = GameRow.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
            foreach (string kind in Core.ChangeKinds)
            {
                var items = r.Changes.Where(c => c.Kind == kind).ToList();
                if (items.Count == 0) continue;
                var title = head(Core.ChangeGroup(kind, en) + " (" + items.Count + ")", 12);
                if (kind == "conflict" || kind == "gone") title.Foreground = GameRow.Amber;
                body.Children.Add(title);
                foreach (var c in items)
                {
                    var t = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
                    t.Inlines.Add(new Run("[" + c.Section + "] " + c.Key) { FontWeight = FontWeights.SemiBold });
                    t.Inlines.Add(new LineBreak());
                    t.Inlines.Add(new Run(Core.ChangeText(c, en)) { Foreground = GameRow.Muted });
                    body.Children.Add(t);
                    // dein Wert blieb, obwohl das Update einen anderen mitbringt: per Klick den des Updates setzen
                    if ((kind == "conflict" || kind == "own") && c.After != null && !c.Applied)
                    {
                        var use = new Button { Content = (en ? "Use update value " : "Wert des Updates nehmen: ") + c.After, Style = (Style)win.Resources["Quiet"],
                            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, -2, 0, 10) };
                        var item = c;
                        use.Click += async (s, e) =>
                        {
                            string ini = System.IO.Path.Combine(row.Dir, "OptiScaler.ini"), id = item.Section + "." + item.Key, now;
                            try
                            {
                                if (row.Working) throw new Exception(en ? "The game is busy right now. Try again afterwards." : "Am Spiel läuft gerade etwas. Danach erneut versuchen.");
                                // nur, wenn dort noch dein alter Wert steht; sonst hast du ihn inzwischen selbst geändert
                                if (!Core.FgRead(ini).TryGetValue(id, out now) || now != item.Mine)
                                    throw new Exception((en ? "Nothing changed: " + id + " is now " : "Nichts geändert: " + id + " steht inzwischen auf ") + (now ?? "–") + ".");
                                Core.FgWrite(ini, new Dictionary<string, string> { { id, item.After } });
                                item.Applied = true;
                                try { Core.SaveReport(row.Dir, r); } catch (Exception) { } // INI ist geschrieben; nur der Vermerk im Bericht fehlt dann
                                fill();
                                bool running = await Task.Run(() => Core.RunningProcess(row.Dir) != null);
                                Status(row.Name + ": " + id + " = " + item.After + (running ? ". Spiel läuft: im Overlay nicht speichern, gilt nach Neustart." : ". Gilt beim nächsten Spielstart."));
                            }
                            catch (Exception ex) { Status(ex.Message, true); Inform(en ? "Not changed" : "Nicht geändert", ex.Message); }
                        };
                        body.Children.Add(use);
                    }
                }
            }
            body.Children.Add(head(en ? "What the new version does" : "Was die neue Version neu macht", 16));
            NotesBlock(body, r.Notes, r.Page, en);
        };
        fill();
        Inform("Änderungen des letzten Updates", body, 640);
    }

    // Release-Notizen einer verfügbaren Version, vor dem Update
    void ShowNotes(Release r)
    {
        var body = new StackPanel();
        NotesBlock(body, r.Notes, r.Page, false);
        Inform(r.Source.Name + " " + Core.Short(r.Version), body, 640);
    }

    // Notizen im Original (englisch), Knöpfe zum Übersetzen und zur Release-Seite
    void NotesBlock(StackPanel body, string notes, string page, bool en)
    {
        string text = Core.NotesText(notes);
        var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        if (text != "" && !en)
        {
            bool cut;
            string url = Core.TranslateUrl(text, out cut);
            var tr = new Button { Content = "Auf Deutsch übersetzen", Style = (Style)win.Resources["Quiet"], Margin = new Thickness(0, 0, 8, 0),
                ToolTip = "Öffnet Google Übersetzer im Browser; der Text der Notizen geht dafür an Google." + (cut ? " Lange Notizen: nur der Anfang wird übersetzt." : "") };
            tr.Click += (s, e) => { try { Process.Start(url); } catch (Exception ex) { Status(ex.Message, true); } };
            bar.Children.Add(tr);
        }
        if (page != null && page.StartsWith("https://github.com/")) // Bericht liegt im Spielordner: nur GitHub-Seiten öffnen
        {
            var gh = new Button { Content = en ? "Open on GitHub" : "Auf GitHub öffnen", Style = (Style)win.Resources["Quiet"] };
            gh.Click += (s, e) => { try { Process.Start(page); } catch (Exception ex) { Status(ex.Message, true); } };
            bar.Children.Add(gh);
        }
        body.Children.Add(bar);
        body.Children.Add(new TextBlock { Text = text == "" ? (en ? "The release has no notes." : "Das Release hat keine Notizen.") : text, TextWrapping = TextWrapping.Wrap });
    }

    StackPanel Buttons(Window dlg, string okText)
    {
        var ok = new Button { Content = okText, IsDefault = true, Style = (Style)win.Resources["Primary"], Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Abbrechen", IsCancel = true, Style = (Style)win.Resources["Quiet"] };
        ok.Click += (s, e) => dlg.DialogResult = true;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        return buttons;
    }

    // Knöpfe unten angeheftet, nur der Inhalt darüber scrollt
    StackPanel PinButtons(Window dlg, string okText)
    {
        var content = (UIElement)dlg.Content;
        dlg.Content = null;
        var buttons = Buttons(dlg, okText);
        buttons.Margin = new Thickness(0);
        var bar = new Border { Child = buttons, BorderBrush = (Brush)win.Resources["Line"], BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(20, 12, 20, 20) };
        DockPanel.SetDock(bar, Dock.Bottom);
        var dock = new DockPanel();
        dock.Children.Add(bar);
        dock.Children.Add(content);
        // Skalierung aus Dialog() wandert mit, sonst blieben die Knöpfe klein
        var fe = (FrameworkElement)content;
        dock.LayoutTransform = fe.LayoutTransform;
        fe.LayoutTransform = Transform.Identity;
        dlg.Content = dock;
        return buttons;
    }

    // Fragt Paket, Grafik-API, ReShade und DLL-Namen ab. Vorbelegt mit dem Erkannten bzw. Installierten.
    Job ChoosePackage(GameRow row)
    {
        var muted = (Brush)win.Resources["Muted"];
        var choice = (Style)win.Resources["Choice"];
        Func<string, string, StackPanel> card = (title, text) =>
        {
            var p = new StackPanel();
            p.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 14 });
            p.Children.Add(new TextBlock { Text = text, Foreground = muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
            return p;
        };
        Func<string, string, string, RadioButton> radio = (group, title, text) =>
        {
            var b = new RadioButton { GroupName = group, Style = choice, Content = card(title, text) };
            // Inhalt ist ein Panel: ohne Namen läse der Screenreader nur „Optionsfeld“
            AutomationProperties.SetName(b, title);
            AutomationProperties.SetHelpText(b, text);
            return b;
        };
        Func<string, TextBlock> heading = text =>
            new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 8) };

        // Liefert GitHub gerade kein Paket, lässt sich nichts installieren
        const string offline = "Gerade nicht verfügbar: GitHub liefert kein Paket. Später oben rechts „Nach Updates suchen“.";
        bool hasF5 = latest.ContainsKey(Core.F5);
        var f5 = card("OptiScaler F5", !hasF5 ? offline
            : "DirectX 11, DirectX 12 und Vulkan. Experimentell. Die Modell-Datei nvngx_dlssnr.dll passend zur Grafikkarte kommt aus dem Vorrat oder einem anderen Spiel dazu; fehlt sie, in den Einstellungen wählen.");
        f5.Margin = new Thickness(0, 0, 0, 8);

        var apiButtons = Core.Apis.Select(api => new RadioButton
        {
            GroupName = "api", Style = choice, Tag = api, Margin = new Thickness(0, 0, 8, 0),
            Content = new TextBlock { Text = GameRow.ApiName(api) + (row.Apis != null && row.Apis.Contains(api) ? " (erkannt)" : "") }
        }).ToList();
        var apiRow = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var b in apiButtons) apiRow.Children.Add(b);
        var apiPanel = new StackPanel();
        apiPanel.Children.Add(heading("Grafik-API des Spiels"));
        apiPanel.Children.Add(apiRow);

        string existing = row.ReShade == null ? null : System.IO.Path.GetFileName(row.ReShade);
        var rsNone = radio("reshade", "Ohne ReShade", existing != null ? "Das vorhandene ReShade (" + existing + ") bleibt, wie es ist." : "Nur OptiScaler.");
        var rsVia = radio("reshade", "ReShade über OptiScaler laden (Tipp)",
            "Neuestes ReShade mit Add-on-Unterstützung als ReShade64.dll und alle Effektpakete. OptiScaler lädt es selbst (LoadReshade=true wird gesetzt), so stören sich beide nicht.");
        var rsSep = radio("reshade", "ReShade getrennt",
            "Neuestes ReShade mit allen Effektpaketen unter eigenem DLL-Namen neben OptiScaler. LoadReshade wird auf false gesetzt.");
        var remove = new CheckBox
        {
            Style = (Style)win.Resources["Switch"], Margin = new Thickness(0, 4, 0, 0),
            Content = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 440, Text = "Vorhandenes ReShade vorher entfernen (wird samt Shadern, Add-ons und Einstellungen gesichert)." }
        };
        var replaceNote = new TextBlock
        {
            Foreground = muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0),
            Text = "Die alte ReShade-DLL (" + existing + ") kommt in die Sicherung. Einstellungen, Presets und Add-ons bleiben."
        };
        var reshadePanel = new StackPanel();
        reshadePanel.Children.Add(heading("ReShade"));
        reshadePanel.Children.Add(rsNone);
        reshadePanel.Children.Add(rsVia);
        reshadePanel.Children.Add(rsSep);
        if (existing != null) { reshadePanel.Children.Add(remove); reshadePanel.Children.Add(replaceNote); }

        // DLL-Namen: Vorschlag wird nachgeführt, bis man selbst etwas einträgt oder einen Vorschlag anklickt
        Func<TextBox> nameBox = () => new TextBox { Width = 190, Style = (Style)win.Resources["Field"] };
        var optiName = nameBox();
        var rsName = nameBox();
        AutomationProperties.SetName(optiName, "DLL-Name für OptiScaler");
        AutomationProperties.SetName(rsName, "DLL-Name für ReShade");
        Func<WrapPanel> chips = () => new WrapPanel { Margin = new Thickness(100, 6, 0, 0) };
        var optiChips = chips();
        var rsChips = chips();
        Func<TextBlock> hintText = () => new TextBlock { Foreground = muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(100, 0, 0, 10) };
        var optiHint = hintText();
        var rsHint = hintText();
        Func<string, TextBox, WrapPanel, TextBlock, StackPanel> nameBlock = (label, box, chipPanel, hint) =>
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(new TextBlock { Text = label, Width = 100, VerticalAlignment = VerticalAlignment.Center });
            line.Children.Add(box);
            var block = new StackPanel();
            block.Children.Add(line);
            block.Children.Add(chipPanel);
            block.Children.Add(hint);
            return block;
        };
        Action<WrapPanel, TextBox, string[]> fillChips = (chipPanel, box, names) =>
        {
            chipPanel.Children.Clear();
            foreach (string n in names)
            {
                // der Chip zum Feldtext erscheint grün, damit man sieht, welcher Name gilt
                bool active = string.Equals(n, box.Text, StringComparison.OrdinalIgnoreCase);
                var b = new Button { Content = n, Style = (Style)win.Resources[active ? "Primary" : "Quiet"], Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 6, 6), FontSize = 12, FontWeight = FontWeights.Normal };
                string chosen = n;
                b.Click += (s, e) => box.Text = chosen;
                chipPanel.Children.Add(b);
            }
        };
        var rsNameRow = nameBlock("ReShade", rsName, rsChips, rsHint);
        var viaNote = new TextBlock { Foreground = muted, Margin = new Thickness(0, 0, 0, 8), Text = "ReShade heißt fest ReShade64.dll, unter diesem Namen lädt OptiScaler es." };
        var namesPanel = new StackPanel();
        namesPanel.Children.Add(heading("DLL-Namen"));
        namesPanel.Children.Add(nameBlock("OptiScaler", optiName, optiChips, optiHint));
        namesPanel.Children.Add(rsNameRow);
        namesPanel.Children.Add(viaNote);

        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = "Paket für " + row.Name, FontFamily = (FontFamily)win.Resources["Display"], FontSize = 20, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        string antiCheat = Core.AntiCheat(row.Dir);
        var amber = GameRow.Amber;
        if (antiCheat != null)
            panel.Children.Add(new TextBlock
            {
                Text = "Anti-Cheat gefunden (" + antiCheat + "): Online kann das zu Sperren führen. Nur offline nutzen.",
                Foreground = amber, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10)
            });
        if (row.Apis != null && row.Apis.Count == 0)
            panel.Children.Add(new TextBlock
            {
                Text = "Keine Grafik-API gefunden. Ist das der Ordner mit der Spiel-EXE?",
                Foreground = amber, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10)
            });
        panel.Children.Add(f5);
        if (hasF5)
        {
            // Blau der Palette statt Windows-Linkblau: das hätte auf dem dunklen Grund unter 4,5:1
            var guide = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run("Anleitung zur Modell-Datei (INSTALL-DLSSNR.md)")) { Foreground = GameRow.White, FocusVisualStyle = (Style)win.Resources["Ring"] }; // unterstrichen; Blau ist XeSS vorbehalten
            guide.Click += (s, e) => Process.Start(Core.DlssnrGuide);
            var guideText = new TextBlock { Margin = new Thickness(0, 0, 0, 8) };
            guideText.Inlines.Add(guide);
            panel.Children.Add(guideText);
        }
        var otherNote = new TextBlock
        {
            Text = row.Legacy ? "Die vorhandenen Dateien von " + Legacy.Name + " kommen in die Sicherung (Ordner altbestand), der Eintrag von " + Legacy.Name + " unter Windows-Apps zeigt danach ins Leere."
                : "Eine OptiScaler-Installation, die nicht von dieser App stammt, wird ersetzt. Überschriebene Dateien und die INI kommen in die Sicherung, die INI wird nicht übernommen.",
            Foreground = amber, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
            Visibility = row.Source == null && (row.Installed != null || row.Legacy) ? Visibility.Visible : Visibility.Collapsed
        };
        panel.Children.Add(otherNote);
        panel.Children.Add(apiPanel);
        panel.Children.Add(reshadePanel);
        panel.Children.Add(namesPanel);
        var scroll = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 760 };
        var dlg = Dialog(row.Installed == null ? "Installieren" : "Installation ändern (Paket, API, ReShade)", scroll, 600);
        PinButtons(dlg, "Installieren");

        string api0 = row.Source == Core.F5 ? Core.ManifestApi(row.Dir) : row.MainApi ?? "DX12";
        // unbekannte API in der Dateiliste: erster Knopf statt Absturz
        (apiButtons.FirstOrDefault(b => (string)b.Tag == api0) ?? apiButtons[0]).IsChecked = true;
        rsNone.IsChecked = true;

        bool syncing = false, optiEdited = false, rsEdited = false;
        Func<string> selApi = () => (string)apiButtons.First(b => b.IsChecked == true).Tag;
        Func<string> mode = () => selApi() == "Vulkan" ? "none" : rsVia.IsChecked == true ? "via" : rsSep.IsChecked == true ? "separate" : "none";
        Action sync = () =>
        {
            syncing = true;
            string a = selApi(), m = mode();
            bool goes = m != "none" || remove.IsChecked == true;
            // shortcut: ReShade-Option nur für DirectX; Vulkan-ReShade braucht eine systemweite Layer-Registrierung.
            reshadePanel.Visibility = a == "Vulkan" ? Visibility.Collapsed : Visibility.Visible;
            remove.Visibility = m == "none" ? Visibility.Visible : Visibility.Collapsed;
            replaceNote.Visibility = m == "none" ? Visibility.Collapsed : Visibility.Visible;
            rsNameRow.Visibility = m == "separate" ? Visibility.Visible : Visibility.Collapsed;
            viaNote.Visibility = m == "via" ? Visibility.Visible : Visibility.Collapsed;

            string[] rsChoices = Core.ReShadeNames(a);
            // Eigene Namen bleiben; nur ein Vorschlag der anderen API (d3d11/d3d12) wird ersetzt.
            if (!rsEdited || (!rsChoices.Contains(rsName.Text) && Core.ReShadeNames("DX11").Concat(Core.ReShadeNames("DX12")).Contains(rsName.Text))) rsName.Text = rsChoices[0];
            fillChips(rsChips, rsName, rsChoices);
            rsHint.Text = "Vorschlag: " + rsChoices[0] + ". Bei Problemen " + rsChoices[1] + ". Eigener Name möglich.";

            string suggestion = Core.SuggestProxy(row.Dir, Core.F5, a, m, m == "separate" ? rsName.Text : null, goes);
            if (!optiEdited) optiName.Text = suggestion;
            fillChips(optiChips, optiName, Core.ProxyNames);
            string why = a == "Vulkan" ? "Vulkan-Spiele laden kein dxgi.dll."
                : m == "separate" ? "dxgi.dll bleibt für ReShade frei."
                : "Lädt in DirectX 11 und 12 am zuverlässigsten.";
            if (m != "separate" && a != "Vulkan" && suggestion != "dxgi.dll") why = "dxgi.dll ist von einer anderen Mod belegt.";
            // " oder | im Namen: Path.Combine würfe, die Prüfung beim Speichern meldet es
            string target = (optiName.Text ?? "").IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0 ? null : System.IO.Path.Combine(row.Dir, optiName.Text ?? "");
            bool foreign = target != null && !Core.IsFree(row.Dir, optiName.Text, goes);
            optiHint.Text = "Vorschlag: " + suggestion + ". " + why + " Eigener Name möglich."
                + (foreign ? " Achtung: " + optiName.Text + " gehört einer anderen Mod und kommt in die Sicherung." : "");
            syncing = false;
        };
        foreach (var rb in new[] { rsNone, rsVia, rsSep }.Concat(apiButtons)) rb.Checked += (s, e) => sync();
        remove.Click += (s, e) => sync();
        optiName.TextChanged += (s, e) => { if (!syncing) { optiEdited = true; sync(); } };
        rsName.TextChanged += (s, e) => { if (!syncing) { rsEdited = true; sync(); } };
        sync();

        dlg.Closing += (s, e) =>
        {
            if (dlg.DialogResult != true) return;
            string o = (optiName.Text ?? "").Trim(), r = (rsName.Text ?? "").Trim();
            Func<string, bool> valid = n => n.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) && n.Length > 4 && n.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) < 0;
            string error = !hasF5 ? "Das Paket ist gerade nicht verfügbar."
                : !valid(o) ? "Der Name für OptiScaler muss auf .dll enden und darf keine Sonderzeichen wie \\ oder : enthalten."
                : mode() == "separate" && !valid(r) ? "Der Name für ReShade muss auf .dll enden und darf keine Sonderzeichen wie \\ oder : enthalten."
                : mode() == "separate" && string.Equals(o, r, StringComparison.OrdinalIgnoreCase) ? "OptiScaler und ReShade brauchen verschiedene DLL-Namen."
                : mode() == "via" && string.Equals(o, "ReShade64.dll", StringComparison.OrdinalIgnoreCase) ? "ReShade64.dll ist für ReShade reserviert."
                : null;
            if (error == null) return;
            MessageBox.Show(dlg, error, "DLL-Name prüfen", MessageBoxButton.OK, MessageBoxImage.Warning);
            e.Cancel = true;
        };

        if (dlg.ShowDialog() != true) return null;
        string chosenMode = mode();
        return new Job
        {
            Row = row, Source = Core.F5,
            Plan = new Plan { Api = selApi(), Proxy = optiName.Text.Trim(), ReShadeMode = chosenMode, ReShadeName = chosenMode == "separate" ? rsName.Text.Trim() : null },
            RemoveReShade = chosenMode == "none" && existing != null && remove.IsChecked == true
        };
    }

    // Sicherungen der DLSS-Dateien je Spiel mit Version der Sicherung und der aktuellen Datei; Zurückholen je Datei und je Spiel.
    // Zurückholen verbraucht die Sicherung.
    async Task ShowBackups(List<GameRow> list)
    {
        if (busy) return; // eine laufende Aktion schreibt gerade; SetBusy(false) unten würde sie freigeben
        var found = new List<KeyValuePair<GameRow, List<DllBackup>>>();
        SetBusy(true, "Sucht Sicherungen");
        try
        {
            foreach (var row in list)
            {
                string dir = row.Dir;
                List<DllBackup> b;
                try { b = await Task.Run(() => Core.DllBackups(dir)); }
                catch (Exception) { continue; } // Ordner fehlt: zeigt die Karte schon
                if (b.Count > 0) found.Add(new KeyValuePair<GameRow, List<DllBackup>>(row, b));
            }
        }
        finally { SetBusy(false); }

        var muted = (Brush)win.Resources["Muted"];
        var quiet = (Style)win.Resources["Quiet"];
        var panel = new StackPanel { Margin = new Thickness(20) };
        var note = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12), Visibility = Visibility.Collapsed };
        AutomationProperties.SetLiveSetting(note, AutomationLiveSetting.Polite);
        var touched = new List<GameRow>();
        Func<Version, string> ver = v => v == null ? "–" : Core.Short(v);
        Action fill = null;
        bool running = false;
        // nach jeder Aktion: Meldung oben, Sicherungen des Spiels neu lesen, Liste neu aufbauen
        Func<GameRow, Func<string>, Task> act = async (row, op) =>
        {
            if (running) return; // eine Aktion zur Zeit, sonst zeigt found veraltete Einträge
            running = true;
            string dir = row.Dir;
            try { note.Text = await Task.Run(op); note.Foreground = win.Foreground; }
            catch (Exception ex) { note.Text = row.Name + ": " + ex.Message; note.Foreground = GameRow.Red; }
            note.Visibility = Visibility.Visible;
            if (!touched.Contains(row)) touched.Add(row);
            List<DllBackup> fresh;
            try { fresh = await Task.Run(() => Core.DllBackups(dir)); }
            catch (Exception) { fresh = new List<DllBackup>(); }
            int i = found.FindIndex(kv => kv.Key == row);
            if (i >= 0) { if (fresh.Count > 0) found[i] = new KeyValuePair<GameRow, List<DllBackup>>(row, fresh); else found.RemoveAt(i); }
            fill();
            running = false;
        };
        fill = () =>
        {
            panel.Children.Clear();
            panel.Children.Add(note);
            if (found.Count == 0)
                panel.Children.Add(new TextBlock { Text = "Keine Sicherungen. Sie entstehen, wenn DLSS-Dateien aktualisiert werden.", Foreground = muted, TextWrapping = TextWrapping.Wrap });
            foreach (var kv in found)
            {
                GameRow row = kv.Key;
                var box = new StackPanel();
                var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                var all = new Button { Content = "Alle zurückholen", Style = quiet, Padding = new Thickness(12, 5, 12, 5), FontSize = 12 };
                AutomationProperties.SetName(all, "Alle zurückholen: " + row.Name);
                all.Click += async (s, e) => await act(row, () =>
                {
                    DllResult r = Core.DllRestore(row.Dir);
                    if (r.Errors.Count > 0) throw new Exception(string.Join("\n", r.Errors.Select(DllLine)));
                    return row.Name + ": " + r.Restored + (r.Restored == 1 ? " Datei" : " Dateien") + " zurückgeholt.";
                });
                DockPanel.SetDock(all, Dock.Right);
                head.Children.Add(all);
                head.Children.Add(new TextBlock { Text = row.Name, ToolTip = row.Dir, FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                box.Children.Add(head);
                foreach (DllBackup b in kv.Value)
                {
                    var line = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
                    var one = new Button { Content = "Zurückholen", Style = quiet, Padding = new Thickness(12, 4, 12, 4), FontSize = 12 };
                    AutomationProperties.SetName(one, "Zurückholen: " + b.Name + " (" + row.Name + ")");
                    DllBackup backup = b;
                    one.Click += async (s, e) => await act(row, () => { Core.DllRestoreFile(backup.Backup); return row.Name + ": " + backup.Name + " " + ver(backup.Saved) + " zurückgeholt."; });
                    DockPanel.SetDock(one, Dock.Right);
                    line.Children.Add(one);
                    var versions = new TextBlock { Text = "gesichert " + ver(b.Saved) + " · jetzt " + ver(b.Current), Foreground = muted, FontSize = 12, Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
                    DockPanel.SetDock(versions, Dock.Right);
                    line.Children.Add(versions);
                    line.Children.Add(new TextBlock { Text = b.Name, ToolTip = b.Dll, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                    box.Children.Add(line);
                }
                panel.Children.Add(new Border { Style = (Style)win.Resources["Card"], Padding = new Thickness(16), Child = box });
            }
        };
        fill();
        var dlg = Dialog("Sicherungen", new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, 620);
        var buttons = PinButtons(dlg, "Schließen");
        buttons.Children.RemoveAt(1);
        var ok = (Button)buttons.Children[0];
        ok.Margin = new Thickness(0);
        ok.IsCancel = true;
        dlg.ShowDialog();
        if (touched.Count == 0) return;
        // als Aktion: der Reiter DLSS-Dateien liest danach neu, auch wenn sich der DLL-Stand der Karte nicht ändert
        SetBusy(true, "Prüft DLLs");
        try { await ScanDlls(touched, false); }
        finally { SetBusy(false); }
    }

    // „Bild ändern“: Suche im Steam-Store mit Trefferliste. true = Treffer in hit gewählt, false = eigene Bilddatei wählen, null = Abbruch.
    bool? ChooseCover(GameRow row, out StoreHit hit)
    {
        var muted = (Brush)win.Resources["Muted"];
        var box = new TextBox { Text = row.Name, Padding = new Thickness(8, 6, 8, 6), FontSize = 14, Style = (Style)win.Resources["Field"] };
        AutomationProperties.SetName(box, "Suchbegriff");
        var search = new Button { Content = "Suchen", Style = (Style)win.Resources["Quiet"], Margin = new Thickness(8, 0, 0, 0) };
        DockPanel.SetDock(search, Dock.Right);
        var line = new DockPanel();
        line.Children.Add(search);
        line.Children.Add(box);
        var info = new TextBlock { Foreground = muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 8) };
        AutomationProperties.SetLiveSetting(info, AutomationLiveSetting.Polite);
        var list = new StackPanel();
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = "Bild und Name aus dem Steam-Store. Ein eigener Name bleibt.", Foreground = muted, Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(line);
        panel.Children.Add(info);
        panel.Children.Add(list);
        var dlg = Dialog("Bild ändern", new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, 520);
        dlg.SizeToContent = SizeToContent.Manual;
        dlg.Height = Math.Min(560 * textScale, SystemParameters.WorkArea.Height); // die Trefferliste soll das Fenster nicht springen lassen
        var buttons = PinButtons(dlg, "Übernehmen");
        var ok = (Button)buttons.Children[0];
        ok.IsEnabled = false;
        bool file = false;
        var pick = new Button { Content = "Bilddatei wählen …", Style = (Style)win.Resources["Quiet"], Margin = new Thickness(0, 0, 8, 0) };
        pick.Click += (s, e) => { file = true; dlg.DialogResult = true; };
        buttons.Children.Insert(0, pick);
        StoreHit chosen = null;
        int run = 0;
        Action find = async () =>
        {
            string term = box.Text.Trim();
            if (term == "") return;
            int mine = ++run;
            list.Children.Clear();
            chosen = null;
            ok.IsEnabled = false;
            info.Text = "Sucht im Steam-Store …";
            List<StoreHit> hits;
            try { hits = await Task.Run(() => Core.StoreSearch(term)); }
            catch (Exception ex) { if (mine == run) info.Text = "Steam-Store nicht erreichbar: " + ex.Message; return; }
            if (mine != run) return; // eine neuere Suche läuft
            info.Text = hits.Count == 0 ? "Keine Treffer." : hits.Count == 1 ? "1 Treffer" : hits.Count + " Treffer";
            foreach (StoreHit h in hits)
            {
                var text = new StackPanel();
                text.Children.Add(new TextBlock { Text = h.Name, TextTrimming = TextTrimming.CharacterEllipsis });
                text.Children.Add(new TextBlock { Text = "Steam " + h.AppId, Foreground = muted, FontSize = 12 });
                var b = new RadioButton { GroupName = "store", Style = (Style)win.Resources["Choice"], Content = text };
                AutomationProperties.SetName(b, h.Name + " (Steam " + h.AppId + ")");
                StoreHit picked = h;
                b.Checked += (s, e) => { chosen = picked; ok.IsEnabled = true; };
                list.Children.Add(b);
            }
        };
        search.Click += (s, e) => find();
        // Enter sucht, statt den leeren Treffer zu übernehmen
        box.PreviewKeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; find(); } };
        dlg.Loaded += (s, e) => { box.Focus(); box.SelectAll(); find(); };
        bool? result = dlg.ShowDialog();
        run++; // eine noch laufende Suche schreibt nicht mehr ins geschlossene Fenster
        hit = chosen;
        if (result != true) return null;
        return file ? false : (bool?)true;
    }

    // Liefert den neuen Namen, "" für den Standardnamen oder null bei Abbruch.
    string AskName(GameRow row)
    {
        var box = new TextBox
        {
            Text = row.Name, Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(8, 6, 8, 6), FontSize = 14, Style = (Style)win.Resources["Field"]
        };
        AutomationProperties.SetName(box, "Name des Spiels");
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = "Leer lassen für den Standardnamen.", Foreground = (Brush)win.Resources["Muted"] });
        panel.Children.Add(box);
        var dlg = Dialog("Name ändern", panel, 420);
        panel.Children.Add(Buttons(dlg, "Speichern"));
        dlg.Loaded += (s, e) => { box.Focus(); box.SelectAll(); };
        return dlg.ShowDialog() == true ? box.Text.Trim() : null;
    }

    // Je Art (SR, RR, FG) eine Reihe Auswahlknöpfe und darunter der Wert im Treiber. choice[Art]: null = Standard (keine eigene Einstellung)
    StackPanel NvPicker(List<NvPreset> now, Dictionary<string, uint?> choice, string group)
    {
        var panel = new StackPanel();
        foreach (NvPreset p in now)
        {
            string kind = p.Kind, label = Core.NvKindNames[kind];
            uint? current = p.Set ? p.Value : (uint?)null;
            choice[kind] = current; // ein nicht angebotener Wert bleibt, bis man etwas anderes wählt
            panel.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 8) });
            var wrap = new WrapPanel();
            foreach (uint? v in new uint?[] { null }.Concat(Core.NvOffered[kind].Select(x => (uint?)x)))
            {
                string text = v == null ? "Standard" : Core.NvPresetName(kind, v.Value);
                var b = new RadioButton { GroupName = group + kind, Style = (Style)win.Resources["Choice"], Content = text, Margin = new Thickness(0, 0, 8, 8), IsChecked = v == current };
                if (v == null) b.ToolTip = "Keine eigene Einstellung: es gilt, was der Treiber sonst nimmt.";
                AutomationProperties.SetName(b, label + ": " + text);
                uint? value = v;
                b.Checked += (s, e) => choice[kind] = value;
                wrap.Children.Add(b);
            }
            panel.Children.Add(wrap);
            panel.Children.Add(new TextBlock { Text = "Im Treiber: " + (p.Set ? Core.NvPresetName(kind, p.Value) : "nicht gesetzt"), Foreground = (Brush)win.Resources["Muted"] });
        }
        return panel;
    }

    // Schreibt die Änderungen ins Treiberprofil (exe == null: global); null heißt zurücksetzen. false bei nichts geändert oder Fehler.
    async Task<bool> NvApply(string exe, Dictionary<string, uint?> changes)
    {
        if (changes.Count == 0) { Status("Nichts geändert."); return false; }
        try
        {
            await Task.Run(() => Core.NvSave(exe, changes));
            return true;
        }
        catch (Exception ex)
        {
            Core.Log("DLSS-Preset: " + ex);
            Status(ex.Message + " Fehlen Rechte zum Schreiben ins Treiberprofil?", true);
            return false;
        }
    }

    // Reiter Treiber der Spielseite (host): exe vorschlagen (änderbar), Presets je Art, „Zurücksetzen“ entfernt die eigene Einstellung
    async Task EditNvPreset(GameRow row, StackPanel host)
    {
        // Platzhalter, solange der Treiber gelesen wird: sonst steht eine leere Glaskarte da
        host.Children.Add(new TextBlock { Text = "Treiber wird gelesen …", Foreground = GameRow.Muted });
        string exe;
        if (!state.exes.TryGetValue(row.Dir, out exe) || !File.Exists(exe)) exe = await Task.Run(() => Core.GuessExe(row.Dir));
        List<NvPreset> now;
        try { now = exe == null ? Core.NvKinds.Select(k => new NvPreset { Kind = k }).ToList() : await Task.Run(() => Core.NvRead(exe)); }
        catch (Exception ex)
        {
            host.Children.Clear();
            host.Children.Add(new TextBlock { Text = "Treiber nicht lesbar: " + ex.Message, Foreground = GameRow.Red, TextWrapping = TextWrapping.Wrap });
            Status(ex.Message, true);
            return;
        }
        // Reiter oder Seite inzwischen gewechselt: FillGameTab hat host aus der Seite genommen
        Func<bool> shown = () => gameTabHost.IsAncestorOf(host);
        if (!shown()) return;
        host.Children.Clear();
        var muted = (Brush)win.Resources["Muted"];
        var panel = host;
        panel.Children.Add(new TextBlock { Text = "Spiel-exe", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        var exeText = new TextBlock { Text = exe ?? "Keine exe gefunden. Bitte wählen.", ToolTip = exe, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var change = new Button { Content = "Ändern …", Style = (Style)win.Resources["Quiet"], Margin = new Thickness(8, 0, 0, 0) };
        AutomationProperties.SetName(change, "exe ändern");
        DockPanel.SetDock(change, Dock.Right);
        var line = new DockPanel();
        line.Children.Add(change);
        line.Children.Add(exeText);
        panel.Children.Add(line);
        var holder = new StackPanel();
        panel.Children.Add(holder);
        var choice = new Dictionary<string, uint?>();
        Dictionary<string, uint?> initial = null;
        bool saving = false;
        Action<List<NvPreset>> show = list =>
        {
            choice.Clear();
            holder.Children.Clear();
            holder.Children.Add(NvPicker(list, choice, "game"));
            initial = new Dictionary<string, uint?>(choice);
        };
        show(now);
        panel.Children.Add(new TextBlock
        {
            Text = "Gilt im NVIDIA-Treiber für dieses Spiel ab dem nächsten Start und geht dem globalen Preset vor, auch ohne OptiScaler. "
                + "Das Preset im Reiter OptiScaler wirkt dagegen nur mit OptiScaler. Eine Einstellung in der NVIDIA App kann diese überschreiben.",
            Foreground = muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 0)
        });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
        var ok = new Button { Content = "Speichern", Style = (Style)win.Resources["Primary"], Margin = new Thickness(0, 0, 8, 0) };
        var reset = new Button { Content = "Zurücksetzen", Style = (Style)win.Resources["Quiet"], Margin = new Thickness(0, 0, 8, 0), ToolTip = "Entfernt die eigene Einstellung dieses Spiels im Treiber." };
        buttons.Children.Add(ok);
        buttons.Children.Add(reset);
        panel.Children.Add(buttons);
        // während des Speicherns nicht fragen: der Schreibvorgang läuft auch nach dem Verlassen weiter
        gameDirty = () => !saving && initial != null && Core.NvKinds.Any(k => choice[k] != initial[k]);
        ok.IsEnabled = reset.IsEnabled = exe != null;
        Func<bool, Task<bool>> apply = async all =>
        {
            state.exes[row.Dir] = exe;
            Core.SaveState(state);
            var changes = all ? Core.NvKinds.ToDictionary(k => k, k => (uint?)null)
                : Core.NvKinds.Where(k => choice[k] != initial[k]).ToDictionary(k => k, k => choice[k]);
            bool done = await NvApply(exe, changes);
            if (done) Status(row.Name + ": DLSS-Preset im Treiber " + (all ? "zurückgesetzt." : "gespeichert. Gilt beim nächsten Spielstart."));
            return done;
        };
        // die Seite bleibt offen: danach den Treiber neu lesen, damit „Im Treiber“ den neuen Stand zeigt
        Func<bool, Task> run = async all =>
        {
            string target = exe;
            saving = true;
            ok.IsEnabled = reset.IsEnabled = change.IsEnabled = holder.IsEnabled = false; // kein zweiter Schreibvorgang, solange der erste läuft
            try
            {
                // fehlgeschlagen oder nichts geändert: die Auswahl bleibt stehen
                if (!await apply(all)) return;
                List<NvPreset> fresh = null;
                try { fresh = await Task.Run(() => Core.NvRead(target)); }
                catch (Exception ex) { Status(ex.Message, true); }
                // ohne neu gelesene Werte gilt die gespeicherte Auswahl als Ausgangsstand
                if (fresh != null && shown()) show(fresh);
                else initial = new Dictionary<string, uint?>(choice);
            }
            finally
            {
                saving = false;
                ok.IsEnabled = reset.IsEnabled = change.IsEnabled = holder.IsEnabled = true;
            }
        };
        ok.Click += async (s, e) => await run(false);
        reset.Click += async (s, e) => await run(true);
        change.Click += async (s, e) =>
        {
            var pick = new OpenFileDialog { Filter = "Spiel-EXE (*.exe)|*.exe", Title = "exe von " + row.Name, InitialDirectory = exe != null ? System.IO.Path.GetDirectoryName(exe) : row.Dir };
            if (pick.ShowDialog(win) != true) return;
            string picked = pick.FileName;
            ok.IsEnabled = reset.IsEnabled = false; // erst speichern, wenn die Werte der neuen exe stehen
            List<NvPreset> fresh;
            try { fresh = await Task.Run(() => Core.NvRead(picked)); }
            catch (Exception ex) { exeText.Text = "Treiber nicht lesbar: " + ex.Message; exe = null; return; }
            exe = picked;
            exeText.Text = exe;
            exeText.ToolTip = exe;
            show(fresh);
            ok.IsEnabled = reset.IsEnabled = shown();
        };
    }
}
