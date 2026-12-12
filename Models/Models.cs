namespace ZammadDesk.Models;

/// <summary>Die Status, die es bei uns gibt (+ der neue Status "Terminiert").</summary>
public enum StateKind
{
    Neu,
    Offen,
    WartenAufKunde,
    WartenAufErinnerung,
    WartenAufSchliessen,
    Terminiert,
    Geschlossen
}

public static class StateKindExtensions
{
    public static string Display(this StateKind s) => s switch
    {
        StateKind.Neu => "Neu",
        StateKind.Offen => "Offen",
        StateKind.WartenAufKunde => "Warten auf Kunde",
        StateKind.WartenAufErinnerung => "Warten auf Erinnerung",
        StateKind.WartenAufSchliessen => "Warten auf Schließen",
        StateKind.Terminiert => "Terminiert",
        StateKind.Geschlossen => "Geschlossen",
        _ => s.ToString()
    };

    /// <summary>Status, bei denen ein Zeitpunkt (pending_time) eingetragen wird.</summary>
    public static bool NeedsTimestamp(this StateKind s) =>
        s is StateKind.WartenAufErinnerung or StateKind.WartenAufSchliessen or StateKind.Terminiert;
}

public sealed class Ticket
{
    public int Id { get; set; }
    public string Number { get; set; } = "";
    public string Title { get; set; } = "";
    public int CustomerId { get; set; }
    public int OwnerId { get; set; }
    public int PriorityId { get; set; }
    public int GroupId { get; set; }
    /// <summary>Inhalt des Kategorie-Felds (AppSettings.CategoryField).</summary>
    public string Category { get; set; } = "";
    public string CustomerName { get; set; } = "";
    public StateKind State { get; set; }
    /// <summary>1 = niedrig … 4 = hoch</summary>
    public int Priority { get; set; } = 2;
    /// <summary>Erinnerung / Auto-Schließen / Termin</summary>
    public DateTime? PendingTime { get; set; }
    public string LastInternalNote { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
}

public sealed class Article
{
    public int Id { get; set; }
    public string From { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string Body { get; set; } = "";
    public bool IsHtml { get; set; }
    public bool Internal { get; set; }
    public string Type { get; set; } = "";
}

public sealed class Customer
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string CustomerNumber { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Organization { get; set; } = "";
    public int OrganizationId { get; set; }
}

public sealed record UserInfo(int Id, string Login, string DisplayName);

/// <summary>Priorität in Zammad, z. B. Id 3 / "3 hoch".</summary>
public sealed record PriorityInfo(int Id, string Name, int Level);
public sealed record GroupInfo(int Id, string Name);

/// <summary>Eigenes Ticket-Feld aus Zammad (Objektverwaltung), z. B. ein Pflichtfeld wie eine Kategorie.</summary>
public sealed class TicketField
{
    public string Name { get; init; } = "";
    public string Display { get; init; } = "";
    /// <summary>select, tree_select, multiselect, multi_tree_select, boolean, input, textarea, integer, date, datetime …</summary>
    public string DataType { get; init; } = "input";
    /// <summary>Auswahlwerte (Wert, Anzeige). Leer = freie Eingabe.</summary>
    public List<FieldOption> Options { get; init; } = new();
    /// <summary>true, wenn Zammad die gültigen Werte nicht herausgegeben hat (dann nur freie Eingabe).</summary>
    public bool OptionsGuessed { get; init; }
    /// <summary>Was welche Zammad-Abfrage geliefert hat (zum Kopieren bei Problemen).</summary>
    public string Diagnostics { get; init; } = "";
}

public sealed record FieldOption(string Value, string Label)
{
    public override string ToString() => Label;
}
