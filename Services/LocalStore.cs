using System.Text.Json;
using ZammadDesk.Models;

namespace ZammadDesk.Services;

public sealed class UserFolder
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Neuer Ordner";
    public List<int> TicketIds { get; set; } = new();
}

/// <summary>Manuell ergänzte Kundendaten (falls in Zammad nichts gepflegt ist).</summary>
public sealed class CustomerOverride
{
    public string? Name { get; set; }
    public string? CustomerNumber { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Organization { get; set; }
}

/// <summary>Fenstergröße, Spaltenbreiten usw. – wird beim Schließen gemerkt.</summary>
public sealed class UiLayout
{
    public int[]? WindowBounds { get; set; }          // X, Y, Breite, Höhe (im nicht maximierten Zustand)
    public bool Maximized { get; set; }
    public int? FolderWidth { get; set; }            // vom Benutzer gezogene Breite (null = automatisch)
    public bool FolderShrunk { get; set; }           // absichtlich schmaler gezogen als die Namen brauchen
    public bool FolderCompact { get; set; }          // Ordnerleiste eingeklappt (nur Symbole)
    public List<int> ColumnWidths { get; set; } = new();
    public int? CustomerPanelWidth { get; set; }
}

/// <summary>
/// Persönliche Einstellungen des Benutzers – lokal unter %AppData%\ZammadDesk\&lt;login&gt;.json.
/// Eigene Ordner gibt es in Zammad nicht, deshalb werden sie hier gespeichert.
/// </summary>
public sealed class LocalStore
{
    public List<UserFolder> Folders { get; set; } = new();
    public Dictionary<int, CustomerOverride> Customers { get; set; } = new();
    /// <summary>Gruppen-Key → eingeklappt?</summary>
    public Dictionary<string, bool> CollapsedGroups { get; set; } = new() { ["terminiert"] = true };
    public bool HideSortedTickets { get; set; }
    /// <summary>
    /// Lokale Terminierungen: Ticket-ID → Termin. In Zammad steht das Ticket auf "Warten auf Kunde";
    /// "Terminiert" samt Datum/Uhrzeit gibt es nur hier (Erinnerung und Anzeige).
    /// </summary>
    public Dictionary<int, DateTime> Appointments { get; set; } = new();

    /// <summary>Lokale Terminierungen auf frisch geladene Tickets anwenden.</summary>
    public void ApplyAppointments(IEnumerable<Ticket> tickets)
    {
        var changed = false;
        foreach (var t in tickets)
        {
            if (!Appointments.TryGetValue(t.Id, out var when)) continue;
            if (t.State == StateKind.WartenAufKunde) { t.State = StateKind.Terminiert; t.PendingTime = when; }
            else { Appointments.Remove(t.Id); changed = true; }   // in Zammad anders weiterbearbeitet → Termin verfällt
        }
        if (changed) Save();
    }
    public UiLayout Layout { get; set; } = new();

    private string _path = "";

    public static LocalStore Load(string login)
    {
        var dir = AppPaths.DataDir;
        var safe = string.Concat(login.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));
        var path = Path.Combine(dir, safe + ".json");

        LocalStore store;
        try { store = File.Exists(path) ? JsonSerializer.Deserialize<LocalStore>(File.ReadAllText(path)) ?? new() : new(); }
        catch { store = new(); }
        store._path = path;
        return store;
    }

    public void Save() =>
        File.WriteAllText(_path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));

    public UserFolder? FolderOf(int ticketId) => Folders.FirstOrDefault(f => f.TicketIds.Contains(ticketId));

    /// <summary>Verschiebt Tickets in einen Ordner (null = aus allen Ordnern entfernen).</summary>
    public void MoveToFolder(IEnumerable<int> ticketIds, string? folderId)
    {
        var ids = ticketIds.ToList();
        foreach (var f in Folders) f.TicketIds.RemoveAll(ids.Contains);
        var target = Folders.FirstOrDefault(f => f.Id == folderId);
        target?.TicketIds.AddRange(ids);
        Save();
    }

    public Customer Apply(Customer c)
    {
        if (!Customers.TryGetValue(c.Id, out var o)) return c;
        return new Customer
        {
            Id = c.Id,
            Name = o.Name ?? c.Name,
            CustomerNumber = o.CustomerNumber ?? c.CustomerNumber,
            Email = o.Email ?? c.Email,
            Phone = o.Phone ?? c.Phone,
            Organization = o.Organization ?? c.Organization
        };
    }

    /// <summary>Speichert nur Felder, die vom Zammad-Wert abweichen.</summary>
    public void SaveCustomer(Customer original, Customer edited)
    {
        static string? Diff(string a, string b) => a == b ? null : b;
        var o = new CustomerOverride
        {
            Name = Diff(original.Name, edited.Name),
            CustomerNumber = Diff(original.CustomerNumber, edited.CustomerNumber),
            Email = Diff(original.Email, edited.Email),
            Phone = Diff(original.Phone, edited.Phone),
            Organization = Diff(original.Organization, edited.Organization)
        };
        if (o is { Name: null, CustomerNumber: null, Email: null, Phone: null, Organization: null })
            Customers.Remove(original.Id);
        else
            Customers[original.Id] = o;
        Save();
    }
}
