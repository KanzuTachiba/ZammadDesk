using ZammadDesk.Models;

namespace ZammadDesk.Services;

/// <summary>Demo-Datenquelle, damit die Oberfläche ohne API-Zugang gezeigt werden kann.</summary>
public sealed class MockTicketService : ITicketService
{
    private readonly List<Ticket> _tickets = new();
    private readonly Dictionary<int, List<Article>> _articles = new();
    private readonly Dictionary<int, Customer> _customers = new();
    private int _nextArticleId = 1000;

    public MockTicketService()
    {
        var customers = new (string org, string person, string nr)[]
        {
            ("Bäckerei Müller GmbH", "Hans Müller", "10234"),
            ("Autohaus Schneider", "Petra Schneider", "10871"),
            ("Kanzlei Weber & Partner", "Dr. Thomas Weber", ""),       // Kundennummer fehlt → manuell eintragen
            ("Physiotherapie Becker", "Anna Becker", "11402"),
            ("Hotel Seeblick", "Markus Hoffmann", "09987"),
            ("", "Sabine Wagner", ""),                                // Privatkunde ohne Firma
        };
        for (int i = 0; i < customers.Length; i++)
            _customers[i + 1] = new Customer
            {
                Id = i + 1,
                Organization = customers[i].org,
                Name = customers[i].person,
                CustomerNumber = customers[i].nr,
                Email = customers[i].person.Split(' ').Last().ToLowerInvariant() + "@example.de",
                Phone = i % 2 == 0 ? $"0221 / 55{i}3{i}9" : ""
            };

        var now = DateTime.Now;
        Add(1, "Kassensystem startet nicht mehr", StateKind.Neu, 4, null, 1, "Kunde ruft 2x täglich an, dringend!");
        Add(2, "Drucker im Verkaufsraum druckt leere Seiten", StateKind.Offen, 3, null, 2, "Toner getauscht, Problem besteht weiter.");
        Add(3, "Neuer Arbeitsplatz für Azubi einrichten", StateKind.Terminiert, 2, now.Date.AddDays(1).AddHours(9), 3, "Termin vor Ort Mi 9 Uhr, Hardware liegt bereit.");
        Add(4, "E-Mail-Postfach voll", StateKind.WartenAufKunde, 2, null, 4, "Kunde soll alte Mails archivieren, Rückmeldung abwarten.");
        Add(5, "WLAN im Gästebereich langsam", StateKind.WartenAufErinnerung, 3, now.AddMinutes(-5), 5, "Nach Firmware-Update nochmal nachfragen.");
        Add(6, "Passwort zurücksetzen", StateKind.WartenAufSchliessen, 1, now.AddDays(3), 6, "Erledigt, schließt automatisch.");
        Add(7, "Server-Backup schlägt fehl", StateKind.Offen, 4, null, 5, "Festplatte im NAS meldet SMART-Fehler.");
        Add(8, "Lizenzverlängerung Office", StateKind.Offen, 1, null, 3, "");
        Add(9, "Telefonanlage Weiterleitung", StateKind.Terminiert, 3, now.Date.AddDays(2).AddHours(14).AddMinutes(30), 2, "Fernwartung mit Hr. Schneider vereinbart.");
        Add(10, "Monitor flackert", StateKind.Neu, 2, null, 4, "");
        Add(11, "VPN-Zugang für Homeoffice", StateKind.Terminiert, 2, now.AddMinutes(12), 1, "Kurzer Call zur Einrichtung.");
        Add(12, "Alte Rechner entsorgen", StateKind.Geschlossen, 1, null, 5, "Abgeholt, Datenträger vernichtet.");
        Add(13, "Scanner-Treiber installieren", StateKind.Geschlossen, 2, null, 2, "Erledigt.");
    }

    private void Add(int id, string title, StateKind state, int prio, DateTime? pending, int customerId, string note)
    {
        var created = DateTime.Now.AddHours(-id * 7);
        _tickets.Add(new Ticket
        {
            Id = id, Number = (82000 + id).ToString(), Title = title, State = state, Priority = prio,
            PendingTime = pending, CustomerId = customerId, UpdatedAt = created.AddHours(2), OwnerId = 1, PriorityId = prio, GroupId = 2
        });
        var c = _customers[customerId];
        var arts = new List<Article>
        {
            new() { Id = _nextArticleId++, From = $"{c.Name} <{c.Email}>", CreatedAt = created, Type = "email",
                    IsHtml = true, Body = $"<p>Hallo zusammen,</p><p>{title}. Können Sie sich das bitte ansehen?</p><p>Viele Grüße<br>{c.Name}</p>" },
            new() { Id = _nextArticleId++, From = "Support", CreatedAt = created.AddHours(1), Type = "email",
                    Body = "Vielen Dank für Ihre Nachricht, wir kümmern uns darum." },
        };
        if (note.Length > 0)
            arts.Add(new Article { Id = _nextArticleId++, From = "Ich", CreatedAt = created.AddHours(2), Type = "note", Internal = true, Body = note });
        _articles[id] = arts;
    }

    public Task<UserInfo> LoginAsync(string token) =>
        Task.FromResult(new UserInfo(1, "demo", "Demo-Benutzer"));

    public async Task<List<Ticket>> GetMyTicketsAsync()
    {
        await Task.Delay(200);
        foreach (var t in _tickets)
        {
            var c = _customers[t.CustomerId];
            t.CustomerName = string.IsNullOrEmpty(c.Organization) ? c.Name : c.Organization;
            t.LastInternalNote = _articles[t.Id].Where(a => a.Internal).Select(a => a.Body).LastOrDefault() ?? "";
        }
        return _tickets.Select(Clone).ToList();
    }

    public Task<List<Article>> GetArticlesAsync(int ticketId) => Task.FromResult(_articles[ticketId].ToList());

    private static readonly UserInfo[] Agents =
    {
        new(101, "aan", "Anna Andres"), new(102, "mmu", "Max Mustermann"), new(103, "jsc", "Julia Schmidt"), new(104, "tbe", "Tobias Becker"),
    };

    private static readonly PriorityInfo[] Prios = { new(4, "4 hoch", 4), new(3, "3 erhöht", 3), new(2, "2 normal", 2), new(1, "1 niedrig", 1) };
    public Task<List<PriorityInfo>> GetPrioritiesAsync() => Task.FromResult(Prios.ToList());
    private static readonly GroupInfo[] Groups = { new(1, "Users"), new(2, "1st Level"), new(3, "2nd Level"), new(4, "Netzwerk") };
    public Task<List<GroupInfo>> GetGroupsAsync() => Task.FromResult(Groups.ToList());
    public Task<TicketField> GetTicketFieldAsync(string name, int ticketId = 0) => Task.FromResult(new TicketField
    {
        Name = name, Display = "Kategorie", DataType = "select",
        Options = new() { new("hardware", "Hardware"), new("software", "Software"), new("netzwerk", "Netzwerk") }
    });
    public void SetPendingField(int ticketId, string name, object? value) { }
    public Task SetTicketFieldAsync(int ticketId, string name, object? value)
    {
        var t = _tickets.First(x => x.Id == ticketId);
        t.Category = value?.ToString() ?? ""; t.UpdatedAt = DateTime.Now;
        return Task.CompletedTask;
    }
    public Task ChangeGroupAsync(int ticketId, int groupId)
    {
        var t = _tickets.First(x => x.Id == ticketId);
        t.GroupId = groupId; t.UpdatedAt = DateTime.Now;
        return Task.CompletedTask;
    }
    public Task UpdatePriorityAsync(int ticketId, int priorityId)
    {
        var t = _tickets.First(x => x.Id == ticketId);
        t.Priority = Prios.First(p => p.Id == priorityId).Level; t.PriorityId = priorityId; t.UpdatedAt = DateTime.Now;
        return Task.CompletedTask;
    }
    public Task<string> GetUserNameAsync(int userId) =>
        Task.FromResult(userId == 1 ? "Demo-Benutzer" : Agents.FirstOrDefault(a => a.Id == userId)?.DisplayName ?? "– niemand –");
    public Task ChangeOwnerAsync(int ticketId, int ownerId)
    {
        var t = _tickets.First(x => x.Id == ticketId);
        t.OwnerId = ownerId; t.UpdatedAt = DateTime.Now;
        if (ownerId != 1) _tickets.Remove(t);   // gehört nicht mehr mir → verschwindet aus "meine Tickets"
        return Task.CompletedTask;
    }

    public Task<List<UserInfo>> SearchAgentsAsync(string query) =>
        Task.FromResult(Agents.Where(a => $"{a.Login} {a.DisplayName}".Contains(query.Trim(), StringComparison.OrdinalIgnoreCase)).ToList());

    public Task AddInternalNoteAsync(int ticketId, string text, IReadOnlyList<UserInfo>? mentions = null, bool isInternal = true)
    {
        _articles[ticketId].Add(new Article { Id = _nextArticleId++, From = "Ich", CreatedAt = DateTime.Now, Type = "note", Internal = isInternal, Body = text });
        _tickets.First(t => t.Id == ticketId).UpdatedAt = DateTime.Now;
        return Task.CompletedTask;
    }

    public Task UpdateStateAsync(int ticketId, StateKind state, DateTime? pendingTime)
    {
        var t = _tickets.First(x => x.Id == ticketId);
        t.State = state;
        t.PendingTime = state.NeedsTimestamp() ? pendingTime : null;
        t.UpdatedAt = DateTime.Now;
        return Task.CompletedTask;
    }

    public Task<Customer> GetCustomerAsync(int customerId)
    {
        var c = _customers[customerId];
        return Task.FromResult(new Customer
        {
            Id = c.Id, Name = c.Name, CustomerNumber = c.CustomerNumber, Email = c.Email, Phone = c.Phone, Organization = c.Organization
        });
    }

    public Task<List<Customer>> SearchCustomersAsync(string query)
    {
        var q = query.Trim();
        var hits = _customers.Values.Where(c =>
                $"{c.CustomerNumber} {c.Organization} {c.Name} {c.Email}".Contains(q, StringComparison.OrdinalIgnoreCase))
            .Select(c => GetCustomerAsync(c.Id).Result).ToList();
        return Task.FromResult(hits);
    }

    public Task ChangeCustomerAsync(int ticketId, Customer customer)
    {
        var t = _tickets.First(x => x.Id == ticketId);
        t.CustomerId = customer.Id;
        t.UpdatedAt = DateTime.Now;
        return Task.CompletedTask;
    }

    private static Ticket Clone(Ticket t) => new()
    {
        Id = t.Id, Number = t.Number, Title = t.Title, CustomerId = t.CustomerId, CustomerName = t.CustomerName,
        State = t.State, Priority = t.Priority, PriorityId = t.PriorityId, OwnerId = t.OwnerId, GroupId = t.GroupId, Category = t.Category, PendingTime = t.PendingTime, LastInternalNote = t.LastInternalNote, UpdatedAt = t.UpdatedAt
    };
}
