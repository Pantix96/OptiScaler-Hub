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
    // Eingebettet in den Reiter Grafik der Spielseite (host); gespeichert wird über die Leiste unter dem Reiter (gameSave)
    void EditFrameGen(GameRow row, StackPanel host)
    {
        string ini = System.IO.Path.Combine(row.Dir, "OptiScaler.ini");
        if (!File.Exists(ini))
        {
            host.Children.Add(new TextBlock { Text = Lang.T("Erst OptiScaler installieren, dann lässt sich Frame Generation einstellen.", "Install OptiScaler first, then you can set up Frame Generation."), Foreground = GameRow.Muted, TextWrapping = TextWrapping.Wrap });
            Status(Lang.T("Erst OptiScaler installieren, dann lässt sich Frame Generation einstellen.", "Install OptiScaler first, then you can set up Frame Generation."));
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
            probe.MfgUnlock = Core.FgMfgUnlock(values, probe.Gen); // steht in der INI und kann sich seit dem letzten Öffnen geändert haben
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
        string tipMark = Lang.T("Empfohlen", "Recommended");

        var panel = host; // der Name steht schon im Kopf der Spielseite
        var found = new List<string>();
        if (probe.GameDlssg) found.Add("DLSS-FG");
        if (probe.GameFsrFg) found.Add("FSR-FG");
        if (probe.GameUpscaler) found.Add("Upscaler (DLSS/FSR/XeSS)");
        // Kopf: was erkannt wurde; rechts der Schalter für alle Einstellungen
        var expert = new CheckBox { Style = (Style)win.Resources["Switch"], IsChecked = state.expert, Content = Lang.T("Alle Einstellungen", "All settings"), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(16, 0, 0, 0) };
        AutomationProperties.SetName(expert, Lang.T("Alle Einstellungen zeigen", "Show all settings"));
        expert.ToolTip = Lang.T("Aus: nur die Einstellungen, die man meistens braucht. Ein: auch die für Fachleute.", "Off: only the settings you usually need. On: the expert ones too.");
        DockPanel.SetDock(expert, Dock.Right);
        var head = new DockPanel();
        head.Children.Add(expert);
        head.Children.Add(new TextBlock
        {
            Text = Lang.T("Grafikkarte: ", "Graphics card: ") + (probe.Gpu == "" ? Lang.T("nicht erkannt", "not detected") : probe.Gpu) + Lang.T("\nIm Spiel gefunden: ", "\nFound in the game: ") + (found.Count == 0 ? Lang.T("nichts davon", "none of these") : string.Join(", ", found)),
            Foreground = muted, TextWrapping = wrapText
        });
        panel.Children.Add(head);

        // Je Einstellung Titel, Auswahl und Erklärung; nur was in dieser INI-Version vorkommt
        // Append-Schlüssel auch ohne Eintrag, solange ihre Sektion da ist: F5 legt sie erst beim Speichern im Overlay an
        var present = Core.FgSettings.Where(s => values.ContainsKey(s.Id) || (s.Append && values.Keys.Any(k => k.StartsWith(s.Id.Substring(0, s.Id.IndexOf('.') + 1), StringComparison.OrdinalIgnoreCase)))).ToList();
        bool f5lowKnown = values.Keys.Any(k => k.StartsWith("F5Low.", StringComparison.OrdinalIgnoreCase)); // ältere F5-Builds kennen die Ausgabe nicht
        Func<FgSetting, FgOption[]> offered = set => set.Options.Where(o => o.Value != "f5low" || f5lowKnown).ToArray();

        // Tipp: oben eine Zeile mit dem Ergebnis, die Gründe erst auf Klick
        Func<string, string> tipLabel = id =>
        {
            string v;
            var set = present.FirstOrDefault(x => x.Id == id);
            if (set == null || !tip.Values.TryGetValue(id, out v)) return null;
            var o = set.Options == null ? null : set.Options.FirstOrDefault(x => Core.FgSame(x.Value, v));
            return o == null ? v : o.Label;
        };
        string tipOn, tipOut;
        tip.Values.TryGetValue("FrameGen.Enabled", out tipOn);
        tip.Values.TryGetValue("FrameGen.FGOutput", out tipOut);
        var parts = new List<string>();
        string plain = null; // Hauptaussage ohne Fachbegriffe, die Werte stehen klein darunter
        if (tipOn == "false" && probe.GameDlssg && probe.DlssFgCapable) parts.Add(Lang.T("DLSS-FG im Spiel einschalten, OptiScaler-FG bleibt aus", "Turn on DLSS-FG in the game, OptiScaler FG stays off"));
        else if (tipOut == "nofg") parts.Add(Lang.T("Keine Frame Generation möglich, FG-Dateien fehlen", "No Frame Generation possible, FG files are missing"));
        else
        {
            plain = Lang.T("Flüssigeres Bild: OptiScaler erzeugt zusätzliche Zwischenbilder.", "Smoother picture: OptiScaler adds generated in-between frames.");
            string outLabel = tipLabel("FrameGen.FGOutput");
            if (outLabel != null) parts.Add(Lang.T("Ausgabe ", "Output ") + outLabel);
            parts.Add(tipLabel("DLSSG.InterpolationCount") ?? tipLabel("XeFG.InterpolationCount"));
        }
        string cap; // das FPS-Limit hängt in refresh() an: ein eigenes bleibt beim Übernehmen stehen und wird dann nicht genannt
        tip.Values.TryGetValue("Framerate.FramerateLimit", out cap);
        var tipPanel = new StackPanel();
        tipPanel.Children.Add(new TextBlock { Text = Lang.T("Empfohlen für dieses Spiel", "Recommended for this game"), FontWeight = FontWeights.SemiBold, Foreground = green });
        if (plain != null) tipPanel.Children.Add(new TextBlock { Text = plain, TextWrapping = wrapText, Margin = new Thickness(0, 4, 0, 0) });
        var tipValues = new TextBlock { TextWrapping = wrapText, Margin = new Thickness(0, plain != null ? 2 : 4, 0, 0) };
        if (plain != null) tipValues.Foreground = muted;
        tipPanel.Children.Add(tipValues);
        var reasons = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 0) };
        foreach (string r in tip.Reasons)
        {
            // hängender Einzug: Folgezeilen beginnen unter dem Text, nicht unter dem Punkt
            var item = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            var dot = new TextBlock { Text = "•", Width = 14 };
            DockPanel.SetDock(dot, Dock.Left);
            item.Children.Add(dot);
            item.Children.Add(new TextBlock { Text = r, TextWrapping = wrapText });
            reasons.Children.Add(item);
        }
        var tipButtons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        var apply = new Button { Content = Lang.T("Empfehlung übernehmen", "Use recommended"), Style = (Style)win.Resources["Primary"], Margin = new Thickness(0, 0, 8, 0) };
        var chevron = new TextBlock { Text = "\uE70D", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 10, Margin = new Thickness(8, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var whyText = new StackPanel { Orientation = Orientation.Horizontal };
        whyText.Children.Add(new TextBlock { Text = Lang.T("Warum?", "Why?") });
        whyText.Children.Add(chevron);
        var why = new Button { Content = whyText, Style = (Style)win.Resources["Quiet"] };
        AutomationProperties.SetName(why, Lang.T("Warum diese Empfehlung?", "Why this recommendation?"));
        AutomationProperties.SetItemStatus(why, Lang.T("zugeklappt", "collapsed"));
        why.Click += (s, e) =>
        {
            bool open = reasons.Visibility != Visibility.Visible;
            reasons.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            chevron.Text = open ? "\uE70E" : "\uE70D";
            AutomationProperties.SetItemStatus(why, open ? Lang.T("aufgeklappt", "expanded") : Lang.T("zugeklappt", "collapsed"));
        };
        tipButtons.Children.Add(apply);
        tipButtons.Children.Add(why);
        tipPanel.Children.Add(tipButtons);
        tipPanel.Children.Add(reasons);
        // ohne Fläche, sonst wiegt der Tipp mehr als eine Warnung und sieht wie eine gewählte Karte aus
        panel.Children.Add(new Border
        {
            Child = tipPanel, BorderBrush = GameRow.GreenLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14), Margin = new Thickness(0, 14, 0, 4), Background = Brushes.Transparent
        });

        var current = new Dictionary<string, string>();
        var initial = new Dictionary<string, string>();
        var blocks = new Dictionary<string, FrameworkElement>();
        var hints = new Dictionary<string, TextBlock>();
        var select = new Dictionary<string, Action<string>>(); // setzt die Auswahl einer Einstellung auf einen Wert (für „Empfehlung übernehmen“)
        var boxes = new Dictionary<string, TextBox>();
        Action refresh = () => { };
        foreach (var set in present)
        {
            string id = set.Id, v = values.ContainsKey(id) ? values[id].Trim() : "auto";
            if (v.Equals("auto", StringComparison.OrdinalIgnoreCase)) v = set.Default;
            var block = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
            block.Children.Add(new TextBlock { Text = set.Label, Style = (Style)win.Resources["SettingTitle"], Margin = new Thickness(0, 0, 0, 8) });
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
                var opts = offered(set);
                var match = opts.FirstOrDefault(o => Core.FgSame(o.Value, v));
                if (match != null) v = match.Value; // ein unbekannter Wert bleibt stehen, bis man etwas anderes wählt
                if (opts.Length <= 3)
                {
                    // wenige Werte: alle sichtbar, ein Klick
                    var wrap = new WrapPanel();
                    var radios = new List<RadioButton>();
                    foreach (var o in opts)
                    {
                        var label = new StackPanel { Orientation = Orientation.Horizontal };
                        label.Children.Add(new TextBlock { Text = o.Label });
                        if (o.Value == tv) label.Children.Add(new TextBlock { Text = tipMark, Foreground = green, FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(6, 1, 0, 0) });
                        var b = new RadioButton { GroupName = id, Style = choice, Tag = o.Value, Content = label, ToolTip = o.Hint, Margin = new Thickness(0, 0, 8, 8), IsChecked = o == match };
                        AutomationProperties.SetName(b, set.Label + ": " + o.Label);
                        string value = o.Value;
                        b.Checked += (s, e) => { current[id] = value; refresh(); };
                        radios.Add(b);
                        wrap.Children.Add(b);
                    }
                    select[id] = val => { foreach (var b in radios) if ((string)b.Tag == val) b.IsChecked = true; };
                    block.Children.Add(wrap);
                }
                else
                {
                    // viele Werte: Auswahlliste statt einer langen Knopfreihe
                    var list = new ComboBox { Style = (Style)win.Resources["Picker"], Margin = new Thickness(0, 0, 0, 8) };
                    AutomationProperties.SetName(list, set.Label);
                    var vals = new List<string>();
                    if (match == null) { vals.Add(v); list.Items.Add(new ComboBoxItem { Content = Lang.T("Eigener Wert: ", "Custom value: ") + v }); }
                    foreach (var o in opts)
                    {
                        vals.Add(o.Value);
                        list.Items.Add(new ComboBoxItem { Content = o.Label, ToolTip = o.Hint, Tag = o.Value == tv ? tipMark : null });
                    }
                    list.SelectedIndex = vals.IndexOf(v);
                    list.SelectionChanged += (s, e) => { if (list.SelectedIndex >= 0) { current[id] = vals[list.SelectedIndex]; refresh(); } };
                    select[id] = val => { int i = vals.IndexOf(val); if (i >= 0) list.SelectedIndex = i; };
                    block.Children.Add(list);
                }
            }
            current[id] = initial[id] = v;
            hints[id] = new TextBlock { Style = (Style)win.Resources["SettingHint"], Margin = new Thickness(0) };
            block.Children.Add(hints[id]);
            blocks[id] = block;
        }
        // Gruppen mit Überschrift und Trennlinie; eine Gruppe verschwindet mit ihrem letzten sichtbaren Block
        var settings = new StackPanel();
        var headings = new Dictionary<string, FrameworkElement>();
        string heading = null;
        foreach (var set in present)
        {
            if (set.Group != heading && (heading = set.Group) != null && !headings.ContainsKey(heading))
            {
                var h = new StackPanel();
                h.Children.Add(new Border { Style = (Style)win.Resources["Divider"], Margin = new Thickness(0, 22, 0, 0) });
                h.Children.Add(new TextBlock { Text = heading, Style = (Style)win.Resources["SectionHead"], Margin = new Thickness(0, 18, 0, 0) });
                settings.Children.Add(headings[heading] = h);
            }
            settings.Children.Add(blocks[set.Id]);
        }
        panel.Children.Add(settings);
        var hidden = new TextBlock { Foreground = muted, TextWrapping = wrapText, Margin = new Thickness(0, 18, 0, 0) };
        panel.Children.Add(hidden);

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
            bool xe = output == "xefg" || output == "f5low", nrOn = get("DlssNr.Enabled") == "true", all = expert.IsChecked == true;
            // der Unlock im Reiter zählt sofort für die Warnung am Faktor
            var live = new Dictionary<string, string>(values, StringComparer.OrdinalIgnoreCase);
            foreach (var kv in current) live[kv.Key] = kv.Value;
            probe.MfgUnlock = Core.FgMfgUnlock(live, probe.Gen);
            var shown = new Dictionary<string, bool>
            {
                { "FrameGen.FGNvngxReplacement", output == "dlssg" || input == "nvngxfg" },
                { "F5Low.FrameGenerator", output == "f5low" },
                { "DLSSG.AdaMfgUnlock", probe.Gen == "RTX40" && output == "dlssg" },
                { "MFGUnlock.RTX40", probe.Gen == "RTX40" && output == "dlssg" },
                // auf anderen Karten nur, solange er in der INI an ist, damit man ihn ausschalten kann
                { "DLSSG.AmpereMfgUnlock", probe.Gen == "RTX30" || probe.Gen == "RTX20" || probe.Gen == "" || initial.ContainsKey("DLSSG.AmpereMfgUnlock") && initial["DLSSG.AmpereMfgUnlock"] == "true" },
                { "MFGUnlock.RTX2030", (probe.Gen == "RTX30" || probe.Gen == "RTX20") && output == "dlssg" || initial.ContainsKey("MFGUnlock.RTX2030") && initial["MFGUnlock.RTX2030"] != "false" },
                { "DLSSG.InterpolationCount", output == "dlssg" || input == "dlssg" || input == "nvngxfg" },
                { "XeFG.InterpolationCount", xe },
                { "DLSSG.Preset", output == "dlssg" || output == "f5low" && get("F5Low.FrameGenerator") == "dlssg" },
                { "FrameGen.MotionSource", input == "upscaler" && xe },
                { "OptiFG.HUDFix", input == "upscaler" },
                { "XeFG.LowLatencyOutput", xe },
                { "Sharpness.Sharpness", get("CAS.Enabled") == "true" },
                { "Menu.FpsOverlayType", get("Menu.ShowFps") == "true" },
                { "DlssNr.DetailReuseInterval", nrOn && get("DlssNr.DetailReuse") == "true" },
                { "DlssNr.DetailReuseSpread", nrOn && get("DlssNr.DetailReuse") == "true" },
                { "DlssNr.SuperiorScalingPreset", nrOn && get("DlssNr.Transfer") == "11" },
            };
            // die übrigen NR-Einstellungen nur, solange Neural Rendering an ist
            foreach (var set in present)
                if (set.Group == "Neural Rendering" && !shown.ContainsKey(set.Id)) shown[set.Id] = nrOn;
            int more = 0;
            foreach (var set in present)
            {
                bool show;
                bool fits = !shown.TryGetValue(set.Id, out show) || show;
                var o = set.Options == null ? null : set.Options.FirstOrDefault(x => Core.FgSame(x.Value, current[set.Id]));
                string warn = Core.FgWarning(probe, set.Id, current[set.Id], get("FrameGen.FGNvngxReplacement"));
                if (set.Id == "FrameGen.Enabled" && get(set.Id) == "true" && (input == "nofg" || output == "nofg"))
                    warn = Lang.T("Quelle und Ausgabe wählen, sonst erzeugt OptiScaler keine Zwischenbilder.", "Choose a source and an output, otherwise OptiScaler will not generate any frames in between.");
                if (set.Id == "HDR.Enabled" && get(set.Id) == "true" && get("FrameGen.Enabled") == "true"
                    && (output == "dlssg" || input == "dlssg" || output == "f5low" && get("F5Low.FrameGenerator") == "dlssg"))
                    warn = Lang.T("HDR geht nicht zusammen mit DLSS-FG.", "HDR does not work together with DLSS-FG.");
                bool overlays = set.Id == "Hotfix.DisableOverlays";
                if (overlays && Core.FgBlocksSteamInput(live))
                    warn = Lang.T("Steam Input ist mit Quelle „Upscaler“ aus. Reagiert dein Controller im Spiel nicht, „Erlauben“ wählen.", "Steam Input is off with the source “Upscaler”. If your controller does not respond in the game, choose “Allow”.");
                // Fachleute-Einstellungen nur mit „Alle Einstellungen“; eine Warnung zeigt sie trotzdem, sonst sucht man den Fehler
                // Steam Input bleibt bei Quelle Upscaler stehen, sonst verschwände der Schalter mit dem Klick auf „Erlauben“
                bool visible = fits && (all || !set.Advanced || warn != null || overlays && input == "upscaler");
                if (fits && !visible) more++;
                blocks[set.Id].Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                hints[set.Id].Text = (o != null ? o.Hint : set.Options == null ? Lang.T("Bilder pro Sekunde, die nicht überschritten werden, inklusive erzeugter Bilder. 0 = kein Limit.", "Frames per second that will not be exceeded, including generated frames. 0 = no limit.") : Lang.T("Eigener Wert: ", "Custom value: ") + current[set.Id])
                    + (warn != null ? Lang.T("\nAchtung: ", "\nWarning: ") + warn : "");
                hints[set.Id].Foreground = warn != null ? amber : muted;
            }
            foreach (var h in headings)
                h.Value.Visibility = present.Any(x => x.Group == h.Key && blocks[x.Id].Visibility == Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;
            hidden.Text = Lang.T("{0} weitere Einstellungen für Fachleute: oben „Alle Einstellungen“ einschalten.", "{0} more settings for experts: turn on “All settings” at the top.", more);
            hidden.Visibility = more > 0 ? Visibility.Visible : Visibility.Collapsed;
            // Werte, die in dieser INI fehlen, kann der Knopf ohnehin nicht setzen
            bool active = tip.Values.All(kv => !current.ContainsKey(kv.Key) || Core.FgSame(current[kv.Key], kv.Value)
                || (boxes.ContainsKey(kv.Key) && !noLimit(kv.Key)));
            apply.IsEnabled = !active;
            bool capShown = cap != null && boxes.ContainsKey("Framerate.FramerateLimit") && noLimit("Framerate.FramerateLimit"); // ohne Feld kann der Knopf es nicht setzen
            tipValues.Text = string.Join(" · ", parts.Where(x => x != null).Concat(capShown ? new[] { Lang.T("FPS-Limit ", "FPS limit ") + cap } : new string[0]));
            apply.Content = active ? Lang.T("Empfehlung ist eingestellt", "Recommended is set") : Lang.T("Empfehlung übernehmen", "Use recommended");
            SyncSaveBar();
        };
        // Checked/Unchecked statt Click: auch Umschalten per Bildschirmleser (UI Automation) löst keinen Click aus
        RoutedEventHandler flip = (s, e) =>
        {
            state.expert = expert.IsChecked == true;
            Core.SaveState(state);
            refresh();
        };
        expert.Checked += flip;
        expert.Unchecked += flip;
        apply.Click += (s, e) =>
        {
            foreach (var kv in tip.Values)
            {
                if (select.ContainsKey(kv.Key)) select[kv.Key](kv.Value);
                if (boxes.ContainsKey(kv.Key) && noLimit(kv.Key)) boxes[kv.Key].Text = kv.Value;
            }
        };

        panel.Children.Add(new TextBlock
        {
            Text = Lang.T("Gilt beim nächsten Spielstart. Spiel dabei geschlossen lassen: Speicherst du im OptiScaler-Overlay, überschreibt es diese Werte.", "Applies the next time you start the game. Keep the game closed meanwhile: if you save in the OptiScaler overlay, it overwrites these values."),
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
        bool saving = false;
        gameSave = async () =>
        {
            if (saving || blocked()) return;
            // Nur Geändertes schreiben: "auto" und eigene Werte bleiben, wenn man sie nicht anfasst
            var changes = changed();
            if (changes.Count == 0) { Status(Lang.T("Nichts geändert.", "Nothing changed.")); return; }
            // ein Preset für alle wirkt nur mit RenderPresetOverride=true
            string preset, overrideOn, cas;
            if (changes.TryGetValue("DLSS.RenderPresetForAll", out preset) && preset != "0" && values.TryGetValue("DLSS.RenderPresetOverride", out overrideOn)
                && !overrideOn.Trim().Equals("true", StringComparison.OrdinalIgnoreCase))
                changes["DLSS.RenderPresetOverride"] = "true";
            // die gewählte Stärke wirkt nur mit OverrideSharpness=true, sonst nimmt RCAS den Wert des Spiels (oft 0)
            // nur wenn Nachschärfen danach an ist: eine ausgeblendete, geänderte Stärke allein zählt nicht
            if (!changes.TryGetValue("CAS.Enabled", out cas)) values.TryGetValue("CAS.Enabled", out cas);
            bool casOn = cas != null && cas.Trim().Equals("true", StringComparison.OrdinalIgnoreCase);
            if (casOn && (changes.ContainsKey("Sharpness.Sharpness") || changes.ContainsKey("CAS.Enabled")) && values.TryGetValue("Sharpness.OverrideSharpness", out overrideOn)
                && !overrideOn.Trim().Equals("true", StringComparison.OrdinalIgnoreCase))
                changes["Sharpness.OverrideSharpness"] = "true";
            saving = true;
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
                Status(running ? Lang.T("Gespeichert. Spiel läuft: im Overlay nicht speichern, gilt nach Neustart.", "Saved. The game is running: do not save in the overlay, it applies after a restart.")
                    : Lang.T("Einstellungen für {0} gespeichert. Gilt beim nächsten Spielstart.", "Settings for {0} saved. Applies the next time you start the game.", row.Name));
            }
            catch (Exception ex) { Status(ex.Message, true); }
            finally { saving = false; }
        };
        gameCanSave = () => page != null && page.CanFrameGen && !saving; // gesperrt, solange das Spiel arbeitet
        gameDirty = () => changed().Count > 0;
        refresh();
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
        if (verb == Lang.T("Verwerfen", "Discard") || verb == Lang.T("Entfernen", "Remove") || verb == Lang.T("Deinstallieren", "Uninstall"))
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
            Inform(Lang.T("Änderungen des letzten Updates", "What's new in the last update"), Lang.T("Noch kein Update über {0} in diesem Spiel. Nach dem nächsten Update steht hier, welche INI-Werte übernommen, geändert oder zu prüfen sind.", "No update through {0} in this game yet. After the next update, this shows which INI values were kept, changed or need a look.", Core.AppName));
            return;
        }
        var body = new StackPanel();
        bool en = Lang.En;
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
                body.Children.Add(new TextBlock { Text = en ? "Your old OptiScaler.ini was not carried over (first install, or a third-party installation before). The update's file is used as is."
                    : "Deine alte OptiScaler.ini wurde nicht übernommen (Erstinstallation oder vorher eine fremde Installation). Die Datei des Updates gilt unverändert.", TextWrapping = TextWrapping.Wrap });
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
                                Status(row.Name + ": " + id + " = " + item.After + (running ? Lang.T(". Spiel läuft: im Overlay nicht speichern, gilt nach Neustart.", ". The game is running: do not save in the overlay, it applies after a restart.") : Lang.T(". Gilt beim nächsten Spielstart.", ". Applies the next time you start the game.")));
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
        Inform(Lang.T("Änderungen des letzten Updates", "What's new in the last update"), body, 640);
    }

    // Release-Notizen einer verfügbaren Version, vor dem Update
    void ShowNotes(Release r)
    {
        var body = new StackPanel();
        NotesBlock(body, r.Notes, r.Page, Lang.En);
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
        var cancel = new Button { Content = Lang.T("Abbrechen", "Cancel"), IsCancel = true, Style = (Style)win.Resources["Quiet"] };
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
        string offline = Lang.T("Gerade nicht verfügbar: GitHub liefert kein Paket. Später oben rechts „Nach Updates suchen“.", "Not available right now: GitHub returns no package. Later, use “Check for updates” at the top right.");
        bool hasF5 = latest.ContainsKey(Core.F5);
        var f5 = card("OptiScaler F5", !hasF5 ? offline
            : Lang.T("DirectX 11, DirectX 12 und Vulkan. Experimentell. Die Modell-Datei nvngx_dlssnr.dll passend zur Grafikkarte lädt die App aus dlssnr-runtimes und prüft sie; sonst kommt sie aus dem Vorrat oder einem anderen Spiel.", "DirectX 11, DirectX 12 and Vulkan. Experimental. The app downloads the model file nvngx_dlssnr.dll matching your graphics card from dlssnr-runtimes and checks it; otherwise it comes from the model store or another game."));
        f5.Margin = new Thickness(0, 0, 0, 8);

        var apiButtons = Core.Apis.Select(api => new RadioButton
        {
            GroupName = "api", Style = choice, Tag = api, Margin = new Thickness(0, 0, 8, 0),
            Content = new TextBlock { Text = GameRow.ApiName(api) + (row.Apis != null && row.Apis.Contains(api) ? Lang.T(" (erkannt)", " (detected)") : "") }
        }).ToList();
        var apiRow = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var b in apiButtons) apiRow.Children.Add(b);
        var apiPanel = new StackPanel();
        apiPanel.Children.Add(heading(Lang.T("Grafik-API des Spiels", "The game's graphics API")));
        apiPanel.Children.Add(apiRow);

        string existing = row.ReShade == null ? null : System.IO.Path.GetFileName(row.ReShade);
        var rsNone = radio("reshade", Lang.T("Ohne ReShade", "Without ReShade"), existing != null ? Lang.T("Das vorhandene ReShade ({0}) bleibt, wie es ist.", "The existing ReShade ({0}) stays as it is.", existing) : Lang.T("Nur OptiScaler.", "OptiScaler only."));
        var rsVia = radio("reshade", Lang.T("ReShade über OptiScaler laden (Tipp)", "Load ReShade through OptiScaler (recommended)"),
            Lang.T("Neuestes ReShade mit Add-on-Unterstützung als ReShade64.dll und alle Effektpakete. OptiScaler lädt es selbst (LoadReshade=true wird gesetzt), so stören sich beide nicht.", "Latest ReShade with add-on support as ReShade64.dll, plus all effect packs. OptiScaler loads it itself (LoadReshade=true is set), so the two do not interfere."));
        var rsSep = radio("reshade", Lang.T("ReShade getrennt", "ReShade on its own"),
            Lang.T("Neuestes ReShade mit allen Effektpaketen unter eigenem DLL-Namen neben OptiScaler. LoadReshade wird auf false gesetzt.", "Latest ReShade with all effect packs under its own DLL name next to OptiScaler. LoadReshade is set to false."));
        var remove = new CheckBox
        {
            Style = (Style)win.Resources["Switch"], Margin = new Thickness(0, 4, 0, 0),
            Content = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 440, Text = Lang.T("Vorhandenes ReShade vorher entfernen (wird samt Shadern, Add-ons und Einstellungen gesichert).", "Remove the existing ReShade first (it is backed up together with shaders, add-ons and settings).") }
        };
        var replaceNote = new TextBlock
        {
            Foreground = muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0),
            Text = Lang.T("Die alte ReShade-DLL ({0}) kommt in die Sicherung. Einstellungen, Presets und Add-ons bleiben.", "The old ReShade DLL ({0}) goes into the backup. Settings, presets and add-ons stay.", existing)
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
        AutomationProperties.SetName(optiName, Lang.T("DLL-Name für OptiScaler", "DLL name for OptiScaler"));
        AutomationProperties.SetName(rsName, Lang.T("DLL-Name für ReShade", "DLL name for ReShade"));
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
        var viaNote = new TextBlock { Foreground = muted, Margin = new Thickness(0, 0, 0, 8), Text = Lang.T("ReShade heißt fest ReShade64.dll, unter diesem Namen lädt OptiScaler es.", "ReShade is always named ReShade64.dll; OptiScaler loads it under that name.") };
        var namesPanel = new StackPanel();
        namesPanel.Children.Add(heading(Lang.T("DLL-Namen", "DLL names")));
        namesPanel.Children.Add(nameBlock("OptiScaler", optiName, optiChips, optiHint));
        namesPanel.Children.Add(rsNameRow);
        namesPanel.Children.Add(viaNote);

        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = Lang.T("OptiScaler F5 für {0}", "OptiScaler F5 for {0}", row.Name), FontFamily = (FontFamily)win.Resources["Display"], FontSize = 20, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        string antiCheat = Core.AntiCheat(row.Dir);
        var amber = GameRow.Amber;
        if (antiCheat != null)
            panel.Children.Add(new TextBlock
            {
                Text = Lang.T("Anti-Cheat gefunden ({0}): Online kann das zu Sperren führen. Nur offline nutzen.", "Anti-cheat found ({0}): online this can lead to bans. Use offline only.", antiCheat),
                Foreground = amber, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10)
            });
        if (row.Apis != null && row.Apis.Count == 0)
            panel.Children.Add(new TextBlock
            {
                Text = Lang.T("Keine Grafik-API gefunden. Ist das der Ordner mit der Spiel-EXE?", "No graphics API found. Is this the folder with the game EXE?"),
                Foreground = amber, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10)
            });
        panel.Children.Add(f5);
        if (hasF5)
        {
            // Blau der Palette statt Windows-Linkblau: das hätte auf dem dunklen Grund unter 4,5:1
            var guide = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(Lang.T("Anleitung zur Modell-Datei (INSTALL-DLSSNR.md)", "Guide to the model file (INSTALL-DLSSNR.md)"))) { Foreground = GameRow.White, FocusVisualStyle = (Style)win.Resources["Ring"] }; // unterstrichen; Blau ist XeSS vorbehalten
            guide.Click += (s, e) => Process.Start(Core.DlssnrGuide);
            var guideText = new TextBlock { Margin = new Thickness(0, 0, 0, 8) };
            guideText.Inlines.Add(guide);
            panel.Children.Add(guideText);
        }
        var otherNote = new TextBlock
        {
            Text = Lang.T("Die vorhandenen Dateien der fremden Installation (nicht von dieser App) kommen in die Sicherung (Ordner altbestand), die INI wird nicht übernommen.", "The existing files of the third-party installation (not from this app) go into the backup (folder altbestand); the INI is not carried over.")
                + (row.Foreign == Legacy.Name ? Lang.T(" Ihr Eintrag unter Windows-Apps zeigt danach ins Leere.", " Its entry under Windows apps will point to nothing afterwards.") : ""),
            Foreground = amber, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
            Visibility = row.Foreign != null ? Visibility.Visible : Visibility.Collapsed
        };
        panel.Children.Add(otherNote);
        panel.Children.Add(apiPanel);
        panel.Children.Add(reshadePanel);
        panel.Children.Add(namesPanel);
        var scroll = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 760 };
        var dlg = Dialog(row.Installed == null ? Lang.T("Installieren", "Install") : Lang.T("Installation ändern (API, ReShade)", "Change installation (API, ReShade)"), scroll, 600);
        PinButtons(dlg, Lang.T("Installieren", "Install"));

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
            rsHint.Text = Lang.T("Vorschlag: {0}. Bei Problemen {1}. Eigener Name möglich.", "Suggestion: {0}. If there are problems, use {1}. You can also enter your own name.", rsChoices[0], rsChoices[1]);

            string suggestion = Core.SuggestProxy(row.Dir, Core.F5, a, m, m == "separate" ? rsName.Text : null, goes);
            if (!optiEdited) optiName.Text = suggestion;
            fillChips(optiChips, optiName, Core.ProxyNames);
            string why = a == "Vulkan" ? Lang.T("Vulkan-Spiele laden kein dxgi.dll.", "Vulkan games do not load dxgi.dll.")
                : m == "separate" ? Lang.T("dxgi.dll bleibt für ReShade frei.", "dxgi.dll stays free for ReShade.")
                : Lang.T("Lädt in DirectX 11 und 12 am zuverlässigsten.", "Loads most reliably in DirectX 11 and 12.");
            if (m != "separate" && a != "Vulkan" && suggestion != "dxgi.dll") why = Lang.T("dxgi.dll ist von einer anderen Mod belegt.", "dxgi.dll is used by another mod.");
            // " oder | im Namen: Path.Combine würfe, die Prüfung beim Speichern meldet es
            string target = (optiName.Text ?? "").IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0 ? null : System.IO.Path.Combine(row.Dir, optiName.Text ?? "");
            bool foreign = target != null && !Core.IsFree(row.Dir, optiName.Text, goes);
            optiHint.Text = Lang.T("Vorschlag: {0}. {1} Eigener Name möglich.", "Suggestion: {0}. {1} You can also enter your own name.", suggestion, why)
                + (foreign ? Lang.T(" Achtung: {0} gehört einer anderen Mod und kommt in die Sicherung.", " Warning: {0} belongs to another mod and goes into the backup.", optiName.Text) : "");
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
            string error = !hasF5 ? Lang.T("Das Paket ist gerade nicht verfügbar.", "The package is not available right now.")
                : !valid(o) ? Lang.T("Der Name für OptiScaler muss auf .dll enden und darf keine Sonderzeichen wie \\ oder : enthalten.", "The name for OptiScaler must end in .dll and must not contain special characters such as \\ or :.")
                : mode() == "separate" && !valid(r) ? Lang.T("Der Name für ReShade muss auf .dll enden und darf keine Sonderzeichen wie \\ oder : enthalten.", "The name for ReShade must end in .dll and must not contain special characters such as \\ or :.")
                : mode() == "separate" && string.Equals(o, r, StringComparison.OrdinalIgnoreCase) ? Lang.T("OptiScaler und ReShade brauchen verschiedene DLL-Namen.", "OptiScaler and ReShade need different DLL names.")
                : mode() == "via" && string.Equals(o, "ReShade64.dll", StringComparison.OrdinalIgnoreCase) ? Lang.T("ReShade64.dll ist für ReShade reserviert.", "ReShade64.dll is reserved for ReShade.")
                : null;
            if (error == null) return;
            MessageBox.Show(dlg, error, Lang.T("DLL-Name prüfen", "Check DLL name"), MessageBoxButton.OK, MessageBoxImage.Warning);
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
        SetBusy(true, Lang.T("Sucht Sicherungen", "Looking for backups"));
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
                panel.Children.Add(new TextBlock { Text = Lang.T("Keine Sicherungen. Sie entstehen, wenn DLSS-Dateien aktualisiert werden.", "No backups. They are created when DLSS files are updated."), Foreground = muted, TextWrapping = TextWrapping.Wrap });
            foreach (var kv in found)
            {
                GameRow row = kv.Key;
                var box = new StackPanel();
                var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                var all = new Button { Content = Lang.T("Alle zurückholen", "Restore all"), Style = quiet, Padding = new Thickness(12, 5, 12, 5), FontSize = 12 };
                AutomationProperties.SetName(all, Lang.T("Alle zurückholen: {0}", "Restore all: {0}", row.Name));
                all.Click += async (s, e) => await act(row, () =>
                {
                    DllResult r = Core.DllRestore(row.Dir);
                    if (r.Errors.Count > 0) throw new Exception(string.Join("\n", r.Errors.Select(DllLine)));
                    return Lang.T("{0}: {1} {2} zurückgeholt.", "{0}: {1} {2} restored.", row.Name, r.Restored, r.Restored == 1 ? Lang.T("Datei", "file") : Lang.T("Dateien", "files"));
                });
                DockPanel.SetDock(all, Dock.Right);
                head.Children.Add(all);
                head.Children.Add(new TextBlock { Text = row.Name, ToolTip = row.Dir, FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                box.Children.Add(head);
                foreach (DllBackup b in kv.Value)
                {
                    var line = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
                    var one = new Button { Content = Lang.T("Zurückholen", "Restore"), Style = quiet, Padding = new Thickness(12, 4, 12, 4), FontSize = 12 };
                    AutomationProperties.SetName(one, Lang.T("Zurückholen: {0} ({1})", "Restore: {0} ({1})", b.Name, row.Name));
                    DllBackup backup = b;
                    one.Click += async (s, e) => await act(row, () => { Core.DllRestoreFile(backup.Backup); return Lang.T("{0}: {1} {2} zurückgeholt.", "{0}: {1} {2} restored.", row.Name, backup.Name, ver(backup.Saved)); });
                    DockPanel.SetDock(one, Dock.Right);
                    line.Children.Add(one);
                    var versions = new TextBlock { Text = Lang.T("gesichert {0} · jetzt {1}", "backed up {0} · now {1}", ver(b.Saved), ver(b.Current)), Foreground = muted, FontSize = 12, Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
                    DockPanel.SetDock(versions, Dock.Right);
                    line.Children.Add(versions);
                    line.Children.Add(new TextBlock { Text = b.Name, ToolTip = b.Dll, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                    box.Children.Add(line);
                }
                panel.Children.Add(new Border { Style = (Style)win.Resources["Card"], Padding = new Thickness(16), Child = box });
            }
        };
        fill();
        var dlg = Dialog(Lang.T("Sicherungen", "Backups"), new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, 620);
        var buttons = PinButtons(dlg, Lang.T("Schließen", "Close"));
        buttons.Children.RemoveAt(1);
        var ok = (Button)buttons.Children[0];
        ok.Margin = new Thickness(0);
        ok.IsCancel = true;
        dlg.ShowDialog();
        if (touched.Count == 0) return;
        // als Aktion: der Reiter DLSS-Dateien liest danach neu, auch wenn sich der DLL-Stand der Karte nicht ändert
        SetBusy(true, Lang.T("Prüft DLLs", "Checking DLLs"));
        try { await ScanDlls(touched, false); }
        finally { SetBusy(false); }
    }

    // „Bild ändern“: Suche im Steam-Store mit Trefferliste. true = Treffer in hit gewählt, false = eigene Bilddatei wählen, null = Abbruch.
    bool? ChooseCover(GameRow row, out StoreHit hit)
    {
        var muted = (Brush)win.Resources["Muted"];
        var box = new TextBox { Text = row.Name, Padding = new Thickness(8, 6, 8, 6), FontSize = 14, Style = (Style)win.Resources["Field"] };
        AutomationProperties.SetName(box, Lang.T("Suchbegriff", "Search term"));
        var search = new Button { Content = Lang.T("Suchen", "Search"), Style = (Style)win.Resources["Quiet"], Margin = new Thickness(8, 0, 0, 0) };
        DockPanel.SetDock(search, Dock.Right);
        var line = new DockPanel();
        line.Children.Add(search);
        line.Children.Add(box);
        var info = new TextBlock { Foreground = muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 8) };
        AutomationProperties.SetLiveSetting(info, AutomationLiveSetting.Polite);
        var list = new StackPanel();
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = Lang.T("Bild und Name aus dem Steam-Store. Ein eigener Name bleibt.", "Cover image and name from the Steam store. A custom name is kept."), Foreground = muted, Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(line);
        panel.Children.Add(info);
        panel.Children.Add(list);
        var dlg = Dialog(Lang.T("Bild ändern", "Change cover image"), new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, 520);
        dlg.SizeToContent = SizeToContent.Manual;
        dlg.Height = Math.Min(560 * textScale, SystemParameters.WorkArea.Height); // die Trefferliste soll das Fenster nicht springen lassen
        var buttons = PinButtons(dlg, Lang.T("Übernehmen", "Apply"));
        var ok = (Button)buttons.Children[0];
        ok.IsEnabled = false;
        bool file = false;
        var pick = new Button { Content = Lang.T("Bilddatei wählen …", "Choose image file …"), Style = (Style)win.Resources["Quiet"], Margin = new Thickness(0, 0, 8, 0) };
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
            info.Text = Lang.T("Sucht im Steam-Store …", "Searching the Steam store …");
            List<StoreHit> hits;
            try { hits = await Task.Run(() => Core.StoreSearch(term)); }
            catch (Exception ex) { if (mine == run) info.Text = Lang.T("Steam-Store nicht erreichbar: {0}", "Steam store not reachable: {0}", ex.Message); return; }
            if (mine != run) return; // eine neuere Suche läuft
            info.Text = hits.Count == 0 ? Lang.T("Keine Treffer.", "No results.") : hits.Count == 1 ? Lang.T("1 Treffer", "1 result") : hits.Count + Lang.T(" Treffer", " results");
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
        AutomationProperties.SetName(box, Lang.T("Name des Spiels", "Game name"));
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = Lang.T("Leer lassen für den Standardnamen.", "Leave empty for the default name."), Foreground = (Brush)win.Resources["Muted"] });
        panel.Children.Add(box);
        var dlg = Dialog(Lang.T("Name ändern", "Change name"), panel, 420);
        panel.Children.Add(Buttons(dlg, Lang.T("Speichern", "Save")));
        dlg.Loaded += (s, e) => { box.Focus(); box.SelectAll(); };
        return dlg.ShowDialog() == true ? box.Text.Trim() : null;
    }

    // Je Art (SR, RR, FG) eine Auswahlliste und darunter der Wert im Treiber. choice[Art]: null = Standard (keine eigene Einstellung); changed: nach jeder Wahl
    StackPanel NvPicker(List<NvPreset> now, Dictionary<string, uint?> choice, Action changed = null)
    {
        var panel = new StackPanel();
        foreach (NvPreset p in now)
        {
            string kind = p.Kind, label = Core.NvKindNames[kind];
            uint? current = p.Set ? p.Value : (uint?)null;
            choice[kind] = current;
            panel.Children.Add(new TextBlock { Text = label, Style = (Style)win.Resources["SettingTitle"], Margin = new Thickness(0, 16, 0, 8) });
            var vals = new List<uint?> { null };
            vals.AddRange(Core.NvOffered[kind].Select(x => (uint?)x));
            if (current != null && !vals.Contains(current)) vals.Add(current); // ein nicht angebotener Wert bleibt wählbar, bis man etwas anderes wählt
            var list = new ComboBox { Style = (Style)win.Resources["Picker"], Margin = new Thickness(0, 0, 0, 6) };
            AutomationProperties.SetName(list, label);
            foreach (uint? v in vals)
                list.Items.Add(new ComboBoxItem
                {
                    Content = v == null ? Lang.T("Standard", "Default") : Core.NvPresetName(kind, v.Value),
                    ToolTip = v == null ? Lang.T("Keine eigene Einstellung: es gilt, was der Treiber sonst nimmt.", "No custom setting: whatever the driver would use otherwise applies.") : null
                });
            list.SelectedIndex = vals.IndexOf(current);
            list.SelectionChanged += (s, e) => { if (list.SelectedIndex >= 0) { choice[kind] = vals[list.SelectedIndex]; if (changed != null) changed(); } };
            panel.Children.Add(list);
            panel.Children.Add(new TextBlock { Text = Lang.T("Im Treiber: ", "In the driver: ") + (p.Set ? Core.NvPresetName(kind, p.Value) : Lang.T("nicht gesetzt", "not set")), Style = (Style)win.Resources["SettingHint"], Margin = new Thickness(0) });
        }
        return panel;
    }

    // Schreibt die Änderungen ins Treiberprofil (exe == null: global); null heißt zurücksetzen. false bei nichts geändert oder Fehler.
    async Task<bool> NvApply(string exe, Dictionary<string, uint?> changes)
    {
        if (changes.Count == 0) { Status(Lang.T("Nichts geändert.", "Nothing changed.")); return false; }
        try
        {
            await Task.Run(() => Core.NvSave(exe, changes));
            return true;
        }
        catch (Exception ex)
        {
            Core.Log("DLSS-Preset: " + ex);
            Status(ex.Message + Lang.T(" Fehlen Rechte zum Schreiben ins Treiberprofil?", " Are permissions to write to the driver profile missing?"), true);
            return false;
        }
    }

    // Reiter NVIDIA-Treiber der Spielseite (host): exe vorschlagen (änderbar), Presets je Art; gespeichert wird über die Leiste (gameSave),
    // „Zurücksetzen“ entfernt die eigene Einstellung
    async Task EditNvPreset(GameRow row, StackPanel host)
    {
        // Platzhalter, solange der Treiber gelesen wird: sonst steht eine leere Glaskarte da
        host.Children.Add(new TextBlock { Text = Lang.T("Treiber wird gelesen …", "Reading the driver …"), Foreground = GameRow.Muted });
        string exe;
        if (!state.exes.TryGetValue(row.Dir, out exe) || !File.Exists(exe)) exe = await Task.Run(() => Core.GuessExe(row.Dir));
        List<NvPreset> now;
        try { now = exe == null ? Core.NvKinds.Select(k => new NvPreset { Kind = k }).ToList() : await Task.Run(() => Core.NvRead(exe)); }
        catch (Exception ex)
        {
            host.Children.Clear();
            host.Children.Add(new TextBlock { Text = Lang.T("Treiber nicht lesbar: {0}", "Cannot read the driver: {0}", ex.Message), Foreground = GameRow.Red, TextWrapping = TextWrapping.Wrap });
            Status(ex.Message, true);
            return;
        }
        // Reiter oder Seite inzwischen gewechselt: FillGameTab hat host aus der Seite genommen
        Func<bool> shown = () => gameTabHost.IsAncestorOf(host);
        if (!shown()) return;
        host.Children.Clear();
        var muted = (Brush)win.Resources["Muted"];
        var panel = host;
        panel.Children.Add(new TextBlock { Text = Lang.T("Spielprogramm", "Game program"), Style = (Style)win.Resources["SettingTitle"], Margin = new Thickness(0, 0, 0, 6) });
        var exeText = new TextBlock { Text = exe ?? Lang.T("Keine exe gefunden. Bitte wählen.", "No exe found. Please choose one."), ToolTip = exe, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var change = new Button { Content = Lang.T("Anderes wählen …", "Choose another …"), Style = (Style)win.Resources["Quiet"], Margin = new Thickness(8, 0, 0, 0) };
        AutomationProperties.SetName(change, Lang.T("Anderes Spielprogramm wählen", "Choose another game program"));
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
            holder.Children.Add(NvPicker(list, choice, SyncSaveBar));
            initial = new Dictionary<string, uint?>(choice);
            SyncSaveBar();
        };
        show(now);
        panel.Children.Add(new TextBlock
        {
            Text = Lang.T("Gilt ab dem nächsten Spielstart, auch ohne OptiScaler. Das DLSS-Preset im Reiter Grafik wirkt dagegen nur mit OptiScaler. "
                + "Eine Einstellung in der NVIDIA App kann diese überschreiben.",
                "Applies from the next game start, even without OptiScaler. The DLSS preset in the Graphics tab, in contrast, only works with OptiScaler. "
                + "A setting in the NVIDIA app can override this."),
            Foreground = muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 0)
        });
        var reset = new Button { Content = Lang.T("Auf Standard zurücksetzen", "Reset to default"), Style = (Style)win.Resources["Quiet"], HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 16, 0, 0), ToolTip = Lang.T("Entfernt die eigene Einstellung dieses Spiels im Treiber.", "Removes this game's custom setting in the driver.") };
        panel.Children.Add(reset);
        // während des Speicherns nicht fragen: der Schreibvorgang läuft auch nach dem Verlassen weiter
        gameDirty = () => !saving && initial != null && Core.NvKinds.Any(k => choice[k] != initial[k]);
        gameCanSave = () => exe != null && !saving;
        reset.IsEnabled = exe != null;
        Func<bool, Task<bool>> apply = async all =>
        {
            state.exes[row.Dir] = exe;
            Core.SaveState(state);
            var changes = all ? Core.NvKinds.ToDictionary(k => k, k => (uint?)null)
                : Core.NvKinds.Where(k => choice[k] != initial[k]).ToDictionary(k => k, k => choice[k]);
            bool done = await NvApply(exe, changes);
            if (done) Status(row.Name + ": " + (all ? Lang.T("DLSS-Preset im Treiber zurückgesetzt.", "DLSS preset in the driver reset.") : Lang.T("DLSS-Preset im Treiber gespeichert. Gilt beim nächsten Spielstart.", "DLSS preset in the driver saved. Applies the next time you start the game.")));
            return done;
        };
        // die Seite bleibt offen: danach den Treiber neu lesen, damit „Im Treiber“ den neuen Stand zeigt
        Func<Task> mySave = null; // dieser Reiter; „Verwerfen“ prüft, ob gerade er schreibt
        Func<bool, Task> run = async all =>
        {
            string target = exe;
            saving = true;
            savingTab = mySave; // sperrt „Verwerfen“ dieses Reiters, auch beim Zurücksetzen
            SyncSaveBar();
            reset.IsEnabled = change.IsEnabled = holder.IsEnabled = false; // kein zweiter Schreibvorgang, solange der erste läuft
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
                if (savingTab == mySave) savingTab = null;
                reset.IsEnabled = change.IsEnabled = holder.IsEnabled = true;
                if (shown()) SyncSaveBar();
            }
        };
        mySave = () => run(false);
        gameSave = mySave;
        reset.Click += async (s, e) => await run(true);
        change.Click += async (s, e) =>
        {
            var pick = new OpenFileDialog { Filter = Lang.T("Spiel-EXE (*.exe)|*.exe", "Game EXE (*.exe)|*.exe"), Title = Lang.T("exe von {0}", "exe of {0}", row.Name), InitialDirectory = exe != null ? System.IO.Path.GetDirectoryName(exe) : row.Dir };
            if (pick.ShowDialog(win) != true) return;
            string picked = pick.FileName;
            reset.IsEnabled = false; // erst speichern, wenn die Werte der neuen exe stehen
            change.IsEnabled = false; // eine zweite Wahl darf die erste nicht überholen
            exe = null; // sperrt auch die Leiste
            SyncSaveBar();
            List<NvPreset> fresh;
            try { fresh = await Task.Run(() => Core.NvRead(picked)); }
            catch (Exception ex) { exeText.Text = Lang.T("Treiber nicht lesbar: {0}", "Cannot read the driver: {0}", ex.Message); SyncSaveBar(); return; }
            finally { change.IsEnabled = true; }
            if (!shown()) return; // Reiter inzwischen verlassen: eine neuere Seite gilt, nicht dieses Ergebnis
            exe = picked;
            // die Wahl gilt sofort, auch wenn kein Preset geändert wird: sonst gäbe es keinen Weg, sie zu speichern
            state.exes[row.Dir] = exe;
            Core.SaveState(state);
            exeText.Text = exe;
            exeText.ToolTip = exe;
            show(fresh);
            reset.IsEnabled = shown();
        };
    }
}
