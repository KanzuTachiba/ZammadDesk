using ZammadDesk.Models;

namespace ZammadDesk.Services;

/// <summary>
/// Abstraktion über die Datenquelle. Aktuell: MockTicketService (Demo) und
/// ZammadTicketService (echte REST-API, sobald der Zugang freigegeben ist).
/// </summary>
public interface ITicketService
{
    /// <summary>Anmeldung mit dem persönlichen Zugriffstoken des Benutzers.</summary>
    Task<UserInfo> LoginAsync(string token);
    /// <summary>Alle mir zugewiesenen Tickets (inkl. der zuletzt geschlossenen).</summary>
    Task<List<Ticket>> GetMyTicketsAsync();
    Task<List<Article>> GetArticlesAsync(int ticketId);
    /// <summary>Interne Notiz; erwähnte Mitarbeiter (@@) werden in Zammad verlinkt, benachrichtigt und als Abonnent eingetragen.</summary>
    Task AddInternalNoteAsync(int ticketId, string text, IReadOnlyList<UserInfo>? mentions = null, bool isInternal = true);
    /// <summary>Mitarbeiter suchen (Kürzel/Login, Name, E-Mail) – für @@-Erwähnungen.</summary>
    Task<List<UserInfo>> SearchAgentsAsync(string query);
    Task UpdateStateAsync(int ticketId, StateKind state, DateTime? pendingTime);
    Task<Customer> GetCustomerAsync(int customerId);
    Task<List<PriorityInfo>> GetPrioritiesAsync();
    /// <summary>Gruppen (Skillgruppen) aus Zammad.</summary>
    Task<List<GroupInfo>> GetGroupsAsync();
    Task ChangeGroupAsync(int ticketId, int groupId);
    /// <summary>Beschreibung eines Ticket-Felds (für fehlende Pflichtfelder).</summary>
    Task<TicketField> GetTicketFieldAsync(string name, int ticketId = 0);
    /// <summary>Wert für ein Feld, der bei der nächsten Änderung dieses Tickets mitgeschickt wird.</summary>
    void SetPendingField(int ticketId, string name, object? value);
    /// <summary>Ein eigenes Ticket-Feld setzen (z. B. Kategorie).</summary>
    Task SetTicketFieldAsync(int ticketId, string name, object? value);
    Task UpdatePriorityAsync(int ticketId, int priorityId);
    /// <summary>Anzeigename eines Benutzers (z. B. des Besitzers).</summary>
    Task<string> GetUserNameAsync(int userId);
    /// <summary>Besitzer ändern. Zammad prüft, ob der neue Besitzer Zugriff auf die Gruppe hat.</summary>
    Task ChangeOwnerAsync(int ticketId, int ownerId);
    /// <summary>Kunden in Zammad suchen (Kundennummer, Name, Firma, E-Mail …).</summary>
    Task<List<Customer>> SearchCustomersAsync(string query);
    /// <summary>Dem Ticket einen anderen Kunden zuweisen (wie "Kunde ändern" in Zammad).</summary>
    Task ChangeCustomerAsync(int ticketId, Customer customer);
}
