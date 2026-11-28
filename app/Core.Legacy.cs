// Altbestand DLSS Unlocked: nur Erkennung von Altbestand, nichts davon wird geladen oder ausgeführt.
static class Legacy
{
    public const string Name = "DLSS Unlocked"; // steht in seinem unins*.dat
    public const string Asi = @"plugins\dlss-unlocked.asi";
    public const string SetupPattern = "dlss-unlocked-setup-*.exe";
    public const string BackupDir = ".dlss-unlocked-backups"; // früherer Sicherungsordner in Spielordnern
    public const string Shown = Name + " (Altbestand, nicht von dieser App)";
}
