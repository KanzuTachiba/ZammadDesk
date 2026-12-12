using System.Text.Json;
using ZammadDesk.Models;

namespace ZammadDesk.Services;

public sealed class AppSettings
{
    public string ZammadUrl { get; set; } = "https://zammad.example.local";
    /// <summary>Name des benutzerdefinierten Feldes (Objektverwaltung) für die Kundennummer.</summary>
    public string CustomerNumberField { get; set; } = "kundennummer";
    /// <summary>{0} wird durch die Kundennummer ersetzt.</summary>
    /// <summary>
    /// Link zum VMS (FileMaker). Mit {0} (z. B. fmp://server/VMS?script=KundeOeffnen&amp;param={0}) wird die Kundennummer
    /// direkt an ein FileMaker-Skript übergeben. Ohne {0} öffnet der Link nur das Layout, und ZammadDesk sucht danach
    /// per Tastatur (Strg+F, Kundennummer, Enter).
    /// </summary>
    public string VmsUrlTemplate { get; set; } = "fmp://vm-sys3/L_Adr";
    /// <summary>Vor der Eingabe Strg+F (Suchenmodus) drücken? Bei VisionmaxX öffnet der Link die Kundentabelle, daher ja.</summary>
    public bool VmsUseFind { get; set; } = true;
    /// <summary>Tasten nach der Suche (SendKeys-Schreibweise, z. B. "{ENTER}" oder "^o"), um die Kundenkarte zu öffnen. Leer = nichts.</summary>
    public string VmsAfterKeys { get; set; } = "";
    /// <summary>Klickpunkt im FileMaker-Fenster (relativ zur linken oberen Ecke), z. B. Menüpunkt "Suchen nach Kundennummer". 0/0 = kein Klick.</summary>
    public int VmsClickX { get; set; }
    public int VmsClickY { get; set; }
    /// <summary>Titel des FileMaker-Fensters, in dem geklickt wird (wird beim Aufnehmen gemerkt, z. B. "L_Menü (vm-sys3)").</summary>
    public string VmsClickWindow { get; set; } = "";
    public bool HasVmsClick => VmsClickX > 0 || VmsClickY > 0;
    /// <summary>Wie oft vor der Eingabe die Tab-Taste gedrückt wird, bis der Cursor im Kundennummer-Feld steht.</summary>
    public int VmsSearchTabs { get; set; }
    /// <summary>Wartezeit in Millisekunden, bis das Layout in FileMaker geladen ist.</summary>
    public int VmsDelayMs { get; set; } = 1500;
    public int RefreshSeconds { get; set; } = 120;
    /// <summary>Eigenes Ticket-Feld für die Kategorie (leer = ausblenden).</summary>
    public string CategoryField { get; set; } = "vm_hl_kategorie";
    /// <summary>Werte, falls Zammad die erlaubten Werte nicht liefert.</summary>
    public List<string> CategoryValues { get; set; } = new();
    public int AppointmentWarningMinutes { get; set; } = 15;
    /// <summary>Zuordnung interner Status → Statusname in Zammad.</summary>
    public Dictionary<string, string> States { get; set; } = new();

    public string ZammadStateName(StateKind kind) =>
        States.TryGetValue(kind.ToString(), out var n) ? n : kind.ToString().ToLowerInvariant();

    public StateKind? FromZammadStateName(string name)
    {
        foreach (var kv in States)
            if (string.Equals(kv.Value, name, StringComparison.OrdinalIgnoreCase)
                && Enum.TryParse<StateKind>(kv.Key, out var k))
                return k;
        return null;
    }

    /// <summary>Ist noch keine echte Zammad-Adresse eingetragen (nur der Platzhalter)?</summary>
    public bool HasPlaceholderUrl => ZammadUrl.Contains("example", StringComparison.OrdinalIgnoreCase);

    public static AppSettings Load()
    {
        var settings = LoadFile();
        // Adresse, die der Benutzer im Login-Fenster / in den Einstellungen gespeichert hat, hat Vorrang
        var prefs = LoadUserPrefs();
        if (!string.IsNullOrWhiteSpace(prefs?.ZammadUrl)) settings.ZammadUrl = prefs!.ZammadUrl;
        settings.DarkMode = prefs?.DarkMode ?? false;
        if (!string.IsNullOrWhiteSpace(prefs?.VmsUrl)) settings.VmsUrlTemplate = prefs!.VmsUrl;
        if (prefs?.VmsSearchTabs is { } vt) settings.VmsSearchTabs = vt;
        if (prefs?.VmsDelayMs is { } vd) settings.VmsDelayMs = vd;
        if (prefs?.VmsUseFindV2 is { } vf) settings.VmsUseFind = vf;
        if (prefs?.VmsAfterKeys is { } vk) settings.VmsAfterKeys = vk;
        if (prefs?.VmsClickX is { } cx) settings.VmsClickX = cx;
        if (prefs?.VmsClickY is { } cy) settings.VmsClickY = cy;
        if (prefs?.VmsClickWindow is { } cw) settings.VmsClickWindow = cw;
        return settings;
    }

    private static AppSettings LoadFile()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        if (!File.Exists(path)) return new AppSettings();
        try
        {
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path),
                       new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                   ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    // ---- benutzereigene Einstellungen: %AppData%\ZammadDesk\einstellungen.json (übersteht Updates) ----
    private sealed class UserPrefs
    {
        public string ZammadUrl { get; set; } = "";
        public bool DarkMode { get; set; }
        public string? VmsUrl { get; set; }
        public int? VmsSearchTabs { get; set; }
        public int? VmsDelayMs { get; set; }
        public bool? VmsUseFindV2 { get; set; }
        public string? VmsAfterKeys { get; set; }
        public int? VmsClickX { get; set; }
        public int? VmsClickY { get; set; }
        public string? VmsClickWindow { get; set; }
    }

    /// <summary>Dunkles Design (pro Windows-Benutzer, in einstellungen.json).</summary>
    public bool DarkMode { get; set; }

    private static string UserPrefsPath
    {
        get
        {
            var dir = AppPaths.DataDir;
            return Path.Combine(dir, "einstellungen.json");
        }
    }

    private static UserPrefs? LoadUserPrefs()
    {
        try
        {
            return File.Exists(UserPrefsPath) ? JsonSerializer.Deserialize<UserPrefs>(File.ReadAllText(UserPrefsPath)) : null;
        }
        catch { return null; }
    }

    private void SaveUserPrefs() =>
        File.WriteAllText(UserPrefsPath, JsonSerializer.Serialize(new UserPrefs
        {
            ZammadUrl = HasPlaceholderUrl ? "" : ZammadUrl, DarkMode = DarkMode,
            VmsUrl = VmsUrlTemplate, VmsSearchTabs = VmsSearchTabs, VmsDelayMs = VmsDelayMs, VmsUseFindV2 = VmsUseFind, VmsAfterKeys = VmsAfterKeys, VmsClickX = VmsClickX, VmsClickY = VmsClickY, VmsClickWindow = VmsClickWindow
        }));

    public void SaveVms(string url, bool useFind, int tabs, int delayMs, string afterKeys, Point click, string clickWindow)
    {
        VmsClickX = click.X; VmsClickY = click.Y; VmsClickWindow = clickWindow;
        VmsUrlTemplate = url.Trim(); VmsUseFind = useFind; VmsAfterKeys = afterKeys.Trim(); VmsSearchTabs = tabs; VmsDelayMs = delayMs;
        SaveUserPrefs();
    }

    public void SaveDarkMode(bool dark) { DarkMode = dark; SaveUserPrefs(); }

    /// <summary>Merkt sich die Zammad-Adresse für diesen Windows-Benutzer.</summary>
    public void SaveUserUrl(string url)
    {
        ZammadUrl = url.Trim().TrimEnd('/');
        SaveUserPrefs();
    }
}
