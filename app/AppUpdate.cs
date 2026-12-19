// App-Update in der Oberfläche: Hinweis neben dem App-Namen, Karte „App-Version“ in den Einstellungen, Rückfrage mit Neuerungen.
using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shell;

partial class MainView
{
    Release appUpdate; // neuere Version der App, sonst null
    bool appUpdating; // Download und Tausch laufen: kein zweiter Start, Fenster bleibt offen
    bool modelFetching; // „Neueste laden“ der Modell-Datei läuft: der Neustart würde den Download abbrechen

    // Ergebnis der Suche zeigen; error: GitHub nicht erreichbar, der Hinweis bleibt dann, wie er war
    void ShowAppUpdate(Release r, Exception error)
    {
        var pill = Find<Button>("AppUpdatePill");
        var text = Find<TextBlock>("AppUpdateText");
        string mine = Core.Short(Core.CurrentAppVersion);
        if (error != null)
        {
            Core.Log("App-Update: " + error.Message);
            text.Text = Lang.T("Version {0}. Neue Version nicht prüfbar: {1}", "Version {0}. Could not check for a new version: {1}", mine, error.Message);
            return;
        }
        appUpdate = r;
        bool was = pill.Visibility == Visibility.Visible;
        pill.Visibility = Find<Button>("AppUpdateButton").Visibility = r == null ? Visibility.Collapsed : Visibility.Visible;
        if (r == null)
        {
            if (was) FitHead(); // Release zurückgezogen: Kopfzeile wieder einzeilig, wenn sie passt
            text.Text = Core.CurrentAppVersion.Major == 0 ? Lang.T("Lokal gebaute Version: sucht nicht nach Updates.", "Locally built version: does not look for updates.")
                : Lang.T("Version {0} ist aktuell.", "Version {0} is up to date.", mine);
            return;
        }
        string info = Core.ReleaseInfo(r, DateTime.UtcNow);
        text.Text = Lang.T("Version {0} ist da", "Version {0} is available", Core.Short(r.Version)) + (info == "" ? "" : " (" + info + ")") + Lang.T(", du hast {0}.", ", you have {0}.", mine);
        Find<TextBlock>("AppUpdatePillText").Text = Lang.T("Update {0}", "Update {0}", Core.Short(r.Version));
        AutomationNameOf(pill, Lang.T("{0} {1} installieren", "Install {0} {1}", Core.AppName, Core.Short(r.Version)));
        if (!was) { FitHead(); Appear(pill, 0.95, 0, 0); } // erscheint selten, einmal je neuer Version: kurz einblenden statt aufspringen
    }

    // eine neue Abfrage liefert ein neues Objekt: gleich ist, was gleichen Tag und gleiche Prüfsumme hat
    static bool SameRelease(Release a, Release b)
    {
        return a != null && b != null && a.Tag == b.Tag && string.Equals(a.Sha256, b.Sha256, StringComparison.OrdinalIgnoreCase);
    }

    static void AutomationNameOf(UIElement e, string name) { System.Windows.Automation.AutomationProperties.SetName(e, name); }

    async Task InstallAppUpdate()
    {
        Release r = appUpdate;
        if (r == null || appUpdating) return;
        Func<bool> occupied = () => busy || modelFetching || rows.Any(x => x.Working);
        if (occupied()) { Status(Lang.T("Erst die laufende Arbeit abwarten, dann aktualisieren.", "Wait for the running work to finish, then update."), true); return; }
        appUpdating = true; // vor dem ersten await: ein zweiter Klick startet keinen zweiten Ablauf
        try { await RunAppUpdate(r, occupied); }
        finally { appUpdating = false; }
    }

    async Task RunAppUpdate(Release r, Func<bool> occupied)
    {
        string blocked = await Task.Run(() => Core.SelfNotReplaceable());
        string title = Lang.T("{0} {1} installieren?", "Install {0} {1}?", Core.AppName, Core.Short(r.Version));
        var body = new StackPanel();
        body.Children.Add(new TextBlock { Text = Core.Short(Core.CurrentAppVersion) + " → " + Core.Short(r.Version), FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        body.Children.Add(new TextBlock
        {
            Text = blocked != null
                ? blocked + Lang.T(" Lade die neue exe von der Release-Seite und ersetze die alte selbst.", " Download the new exe from the release page and replace the old one yourself.")
                : Lang.T("Die App lädt die neue exe von GitHub, prüft ihre Prüfsumme, Name und Version und startet neu. Spiele, Einstellungen und Daten bleiben.",
                    "The app downloads the new exe from GitHub, checks its checksum, name and version, and restarts. Games, settings and data stay as they are."),
            Foreground = GameRow.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 16)
        });
        body.Children.Add(new TextBlock { Text = Lang.T("Neu in dieser Version", "New in this version"), FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        NotesBlock(body, r.Notes, r.Page, Lang.En);
        if (!Confirm(title, body, blocked != null ? Lang.T("Release-Seite öffnen", "Open release page") : Lang.T("Installieren und neu starten", "Install and restart"), 640)) return;
        if (blocked != null)
        {
            try { Process.Start(r.Page); } catch (Exception e) { Status(e.Message, true); }
            return;
        }
        // während der Rückfrage kann eine Abfrage fertig geworden sein, die das Release zurückzieht oder ersetzt
        if (!SameRelease(appUpdate, r)) { Status(Lang.T("Das Update hat sich inzwischen geändert. Bitte erneut auf „Update“ klicken.", "The update has changed in the meantime. Please click “Update” again."), true); return; }
        // während der Prüfung im Hintergrund kann eine Installation begonnen haben
        if (occupied()) { Status(Lang.T("Erst die laufende Arbeit abwarten, dann aktualisieren.", "Wait for the running work to finish, then update."), true); return; }

        SetBusy(true, Lang.T("App-Update", "App update"));
        progress.IsIndeterminate = false;
        progress.Value = 0;
        taskbar.ProgressState = TaskbarItemProgressState.Normal;
        Status(Lang.T("Lade {0} {1} …", "Downloading {0} {1} …", Core.AppName, Core.Short(r.Version)));
        try
        {
            int last = -1;
            string file = await Task.Run(() => Core.GetPackage(r, f =>
            {
                int pct = (int)(f * 100);
                if (pct == last) return;
                last = pct;
                win.Dispatcher.BeginInvoke(new Action(() => { progress.Value = pct; taskbar.ProgressValue = pct / 100.0; }));
            }));
            // während des Downloads kann eine Abfrage fertig geworden sein, die das Release zurückzieht oder ersetzt
            if (!SameRelease(appUpdate, r)) throw new Exception(Lang.T("Das Update hat sich während des Downloads geändert. Nichts geändert; bitte erneut auf „Update“ klicken.", "The update changed during the download. Nothing changed; please click “Update” again."));
            Status(Lang.T("Prüfe und ersetze die exe …", "Checking and replacing the exe …"));
            await Task.Run(() => Core.ApplyAppUpdate(r, file));
            Status(Lang.T("Starte die neue Version …", "Starting the new version …"));
            await Task.Run(() => Core.StartUpdatedApp()); // scheitert der Start, ist die alte exe wieder an ihrem Platz
        }
        catch (Exception e)
        {
            taskbar.ProgressState = TaskbarItemProgressState.Error;
            SetBusy(false);
            bool kept = !(e is RestoreFailedException);
            Status((kept ? Lang.T("App-Update fehlgeschlagen, die bisherige Version bleibt: ", "App update failed, the current version stays: ") : Lang.T("App-Update fehlgeschlagen: ", "App update failed: ")) + e.Message, true);
            Inform(Lang.T("App-Update fehlgeschlagen", "App update failed"), (kept ? Lang.T("Die bisherige Version bleibt.\n\n", "The current version stays.\n\n") : "") + e.Message
                + Lang.T("\n\nBlockiert ein Virenscanner die neue exe, hilft eine Ausnahme oder der Download von der Release-Seite.", "\n\nIf an antivirus blocks the new exe, an exception or the download from the release page helps."));
            return;
        }
        taskbar.ProgressState = TaskbarItemProgressState.None;
        SetBusy(false);
        appUpdating = false; // Closing hält die App sonst fest
        Application.Current.Shutdown(); // die neue wartet, bis dieser Prozess beendet ist
    }
}
