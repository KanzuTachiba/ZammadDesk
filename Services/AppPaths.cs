using Microsoft.Win32;

namespace ZammadDesk.Services;

/// <summary>
/// Wo die Benutzerdaten liegen (Ordner, Anmeldung, Einstellungen, WebLogin-Sitzung).
/// Standard: %AppData%\ZammadDesk. Ein eigener Ordner wird pro Windows-Benutzer in HKCU\Software\ZammadDesk gemerkt.
/// </summary>
public static class AppPaths
{
    private const string RegKey = @"Software\ZammadDesk";
    private const string RegValue = "DataDir";

    public static string DefaultDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ZammadDesk");

    private static string? _dataDir;

    /// <summary>Wird einmal pro Programmstart ermittelt, damit sich der Ort nicht mitten im Betrieb ändert.</summary>
    public static string DataDir
    {
        get
        {
            if (_dataDir != null) return _dataDir;
            var dir = ConfiguredDataDir;
            if (dir != null)
            {
                try { Directory.CreateDirectory(dir); }
                catch { dir = null; }   // z. B. Netzlaufwerk nicht erreichbar → Standard
            }
            _dataDir = dir ?? DefaultDataDir;
            Directory.CreateDirectory(_dataDir);
            return _dataDir;
        }
    }

    /// <summary>Der eingestellte eigene Ordner, oder null für den Standard.</summary>
    public static string? ConfiguredDataDir
    {
        get
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(RegKey);
                var v = (k?.GetValue(RegValue) as string)?.Trim();
                return string.IsNullOrEmpty(v) ? null : Environment.ExpandEnvironmentVariables(v);
            }
            catch { return null; }
        }
    }

    /// <summary>Neuen Ordner merken (gilt ab dem nächsten Start); null = Standard.</summary>
    public static void SetConfiguredDataDir(string? dir)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RegKey);
        if (string.IsNullOrWhiteSpace(dir) || SamePath(dir, DefaultDataDir)) k.DeleteValue(RegValue, false);
        else k.SetValue(RegValue, dir);
    }

    public static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    /// <summary>Kopiert alle Benutzerdaten in einen anderen Ordner (vorhandene Dateien werden überschrieben).</summary>
    public static int CopyData(string from, string to)
    {
        int n = 0;
        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(from, file);
            var target = Path.Combine(to, rel);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target, true);
                n++;
            }
            catch { /* gesperrte Cache-Dateien (WebView2) überspringen */ }
        }
        return n;
    }

    /// <summary>Liegen in dem Ordner schon ZammadDesk-Daten?</summary>
    public static bool HasData(string dir) =>
        Directory.Exists(dir) && Directory.EnumerateFiles(dir, "*.json").Any();
}
