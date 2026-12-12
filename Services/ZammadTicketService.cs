using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ZammadDesk.Models;

namespace ZammadDesk.Services;

/// <summary>
/// Anbindung an die Zammad REST-API (https://docs.zammad.org/en/latest/api/intro.html).
/// Anmeldung entweder mit persönlichem Zugriffstoken (LoginAsync) oder – in der
/// Web-Login-Variante – mit dem Sitzungs-Cookie aus dem Browser-Login (HttpClient mit
/// Cookies übergeben, dann InitializeAsync).
/// </summary>
public sealed class ZammadTicketService : ITicketService
{
    private readonly AppSettings _settings;
    private readonly HttpClient _http;
    private int _meId;
    private Dictionary<int, string> _stateNames = new();     // id -> name
    private Dictionary<int, string> _priorityNames = new();  // id -> name
    private readonly Dictionary<int, Customer> _customerCache = new();
    private readonly Dictionary<int, (string name, string number)> _orgCache = new();
    // Cache für "letzte interne Notiz", damit nur geänderte Tickets neu geladen werden
    private readonly Dictionary<int, (DateTime updated, string note)> _noteCache = new();

    public ZammadTicketService(AppSettings settings, HttpClient? http = null)
    {
        _settings = settings;
        _http = http ?? new HttpClient();
        _http.BaseAddress = new Uri(settings.ZammadUrl.TrimEnd('/') + "/api/v1/");
        _http.Timeout = TimeSpan.FromSeconds(30);
    }

    public Task<UserInfo> LoginAsync(string token)
    {
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Token", "token=" + token.Trim());
        return InitializeAsync();
    }

    /// <summary>Prüft die Anmeldung (Token oder Sitzungs-Cookie) und lädt Stammdaten.</summary>
    public async Task<UserInfo> InitializeAsync()
    {

        using var me = await GetJsonAsync("users/me");
        var root = me.RootElement;
        _meId = root.GetProperty("id").GetInt32();

        _stateNames = await LoadIdNameMapAsync("ticket_states");
        await LoadPendingStatesAsync();
        _priorityNames = await LoadIdNameMapAsync("ticket_priorities");

        var name = $"{Str(root, "firstname")} {Str(root, "lastname")}".Trim();
        return new UserInfo(_meId, Str(root, "login"), name.Length > 0 ? name : Str(root, "login"));
    }

    public async Task<List<Ticket>> GetMyTicketsAsync()
    {
        // Suche benötigt Elasticsearch in Zammad (Standard bei den meisten Installationen).
        var query = Uri.EscapeDataString($"owner_id:{_meId}");
        using var doc = await GetJsonAsync($"tickets/search?query={query}&expand=true&limit=500&sort_by=updated_at&order_by=desc");

        var result = new List<Ticket>();
        foreach (var t in doc.RootElement.EnumerateArray())
        {
            var stateName = _stateNames.GetValueOrDefault(Int(t, "state_id"), Str(t, "state"));
            var state = _settings.FromZammadStateName(stateName) ?? StateKind.Offen;

            var ticket = new Ticket
            {
                Id = Int(t, "id"),
                Number = Str(t, "number"),
                Title = Str(t, "title"),
                CustomerId = Int(t, "customer_id"),
                OwnerId = Int(t, "owner_id"),
                PriorityId = Int(t, "priority_id"),
                GroupId = Int(t, "group_id"),
                Category = _settings.CategoryField.Length > 0 && t.TryGetProperty(_settings.CategoryField, out var cat)
                    ? cat.ValueKind == JsonValueKind.String ? cat.GetString() ?? ""
                    : cat.ValueKind == JsonValueKind.Array && cat.GetArrayLength() > 0 ? cat[0].ToString() : ""
                    : "",
                State = state,
                Priority = ParsePriority(_priorityNames.GetValueOrDefault(Int(t, "priority_id"), ""), Int(t, "priority_id")),
                PendingTime = Date(t, "pending_time"),
                UpdatedAt = Date(t, "updated_at") ?? DateTime.MinValue
            };
            if (ticket.GroupId > 0 && Str(t, "group") is { Length: > 0 } gname) _seenGroups[ticket.GroupId] = gname;
            result.Add(ticket);
        }

        // Geschlossene Tickets: nur die letzten 100 behalten
        var closed = result.Where(t => t.State == StateKind.Geschlossen).Skip(100).ToHashSet();
        result.RemoveAll(closed.Contains);

        // Kundennamen + letzte interne Notiz parallel (begrenzt) nachladen
        using var gate = new SemaphoreSlim(6);
        await Task.WhenAll(result.Select(async t =>
        {
            await gate.WaitAsync();
            try
            {
                var c = await GetCustomerAsync(t.CustomerId);
                t.CustomerName = string.IsNullOrEmpty(c.Organization) ? c.Name : c.Organization;

                if (_noteCache.TryGetValue(t.Id, out var cached) && cached.updated == t.UpdatedAt)
                    t.LastInternalNote = cached.note;
                else
                {
                    var arts = await GetArticlesAsync(t.Id);
                    var last = arts.Where(a => a.Internal).OrderBy(a => a.CreatedAt).LastOrDefault();
                    t.LastInternalNote = last == null ? "" : HtmlUtil.ToPlainText(last.Body, last.IsHtml);
                    _noteCache[t.Id] = (t.UpdatedAt, t.LastInternalNote);
                }
            }
            catch { /* einzelnes Ticket nicht ladbar → trotzdem anzeigen */ }
            finally { gate.Release(); }
        }));

        return result;
    }

    public async Task<List<Article>> GetArticlesAsync(int ticketId)
    {
        using var doc = await GetJsonAsync($"ticket_articles/by_ticket/{ticketId}");
        var list = new List<Article>();
        foreach (var a in doc.RootElement.EnumerateArray())
        {
            list.Add(new Article
            {
                Id = Int(a, "id"),
                From = Str(a, "from"),
                CreatedAt = Date(a, "created_at") ?? DateTime.MinValue,
                Body = Str(a, "body"),
                IsHtml = Str(a, "content_type").Contains("html", StringComparison.OrdinalIgnoreCase),
                Internal = a.TryGetProperty("internal", out var i) && i.ValueKind == JsonValueKind.True,
                Type = Str(a, "type")
            });
        }
        return list;
    }

    public async Task<List<UserInfo>> SearchAgentsAsync(string query)
    {
        var q = Uri.EscapeDataString(query.Trim());
        // nur Benutzer mit Agentenrechten (wie die @@-Suche in Zammad)
        JsonDocument doc;
        try { doc = await GetJsonAsync($"users/search?query={q}&limit=10&permissions[]=ticket.agent"); }
        catch (HttpRequestException) { doc = await GetJsonAsync($"users/search?query={q}&limit=10"); }   // ältere Zammad-Versionen
        using var _ = doc;
        return doc.RootElement.EnumerateArray()
            .Where(u => !u.TryGetProperty("active", out var a) || a.ValueKind != JsonValueKind.False)
            .Select(u =>
            {
                var name = $"{Str(u, "firstname")} {Str(u, "lastname")}".Trim();
                return new UserInfo(Int(u, "id"), Str(u, "login"), name.Length > 0 ? name : Str(u, "login"));
            })
            .ToList();
    }

    public async Task AddInternalNoteAsync(int ticketId, string text, IReadOnlyList<UserInfo>? mentions = null, bool isInternal = true)
    {
        var isHtml = mentions is { Count: > 0 };
        var body = isHtml ? BuildMentionHtml(text, mentions!) : text;
        var payload = new
        {
            ticket_id = ticketId,
            body,
            content_type = isHtml ? "text/html" : "text/plain",
            type = "note",
            @internal = isInternal
        };
        var resp = await _http.PostAsJsonAsync("ticket_articles", payload);
        UpdateCsrfToken(resp);
        await EnsureOkAsync(resp, "Notiz speichern", payload);
        _noteCache.Remove(ticketId);
    }

    public async Task UpdateStateAsync(int ticketId, StateKind state, DateTime? pendingTime)
    {
        var name = _settings.ZammadStateName(state);
        var stateId = _stateNames.FirstOrDefault(kv => string.Equals(kv.Value, name, StringComparison.OrdinalIgnoreCase)).Key;
        if (stateId == 0)
            throw new InvalidOperationException($"Status \"{name}\" existiert in Zammad nicht. Bitte in appsettings.json prüfen.");

        var payload = new Dictionary<string, object?> { ["state_id"] = stateId };
        // Zammad verlangt bei "pending"-Status (z. B. Warten auf Erinnerung) zwingend ein Datum
        if (state.NeedsTimestamp() || _pendingStateIds.Contains(stateId))
            payload["pending_time"] = (pendingTime ?? DateTime.Now.AddDays(1)).ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'.000Z'");

        var resp = await PutTicketAsync(ticketId, payload);
        UpdateCsrfToken(resp);
        await EnsureOkAsync(resp, $"Status \"{name}\" speichern", _lastSent);
    }

    public async Task<Customer> GetCustomerAsync(int customerId)
    {
        if (_customerCache.TryGetValue(customerId, out var c)) return c;

        using var doc = await GetJsonAsync($"users/{customerId}");
        var u = doc.RootElement;
        var orgId = Int(u, "organization_id");
        var number = Str(u, _settings.CustomerNumberField);
        var orgName = "";
        if (orgId > 0)
        {
            if (!_orgCache.TryGetValue(orgId, out var org))
            {
                using var o = await GetJsonAsync($"organizations/{orgId}");
                org = (Str(o.RootElement, "name"), Str(o.RootElement, _settings.CustomerNumberField));
                _orgCache[orgId] = org;
            }
            orgName = org.name;
            // Kundennummer evtl. an der Organisation gepflegt
            if (string.IsNullOrEmpty(number)) number = org.number;
        }

        c = new Customer
        {
            Id = customerId,
            Name = $"{Str(u, "firstname")} {Str(u, "lastname")}".Trim(),
            Email = Str(u, "email"),
            Phone = Str(u, "phone").Length > 0 ? Str(u, "phone") : Str(u, "mobile"),
            Organization = orgName,
            OrganizationId = orgId,
            CustomerNumber = number
        };
        _customerCache[customerId] = c;
        return c;
    }

    public Task<List<PriorityInfo>> GetPrioritiesAsync() =>
        Task.FromResult(_priorityNames.Select(kv => new PriorityInfo(kv.Key, kv.Value, ParsePriority(kv.Value, kv.Key)))
            .OrderByDescending(p => p.Level).ThenBy(p => p.Id).ToList());

    public async Task UpdatePriorityAsync(int ticketId, int priorityId)
    {
        var payload = new { priority_id = priorityId };
        var resp = await PutTicketAsync(ticketId, payload);
        UpdateCsrfToken(resp);
        await EnsureOkAsync(resp, "Priorität speichern", _lastSent);
    }

    private readonly Dictionary<int, string> _seenGroups = new();   // Fallback, falls "groups" nicht lesbar ist
    private List<GroupInfo>? _groups;

    public async Task<List<GroupInfo>> GetGroupsAsync()
    {
        if (_groups != null) return _groups;
        try
        {
            using var doc = await GetJsonAsync("groups");
            _groups = doc.RootElement.EnumerateArray()
                .Where(g => !g.TryGetProperty("active", out var a) || a.ValueKind != JsonValueKind.False)
                .Select(g => new GroupInfo(Int(g, "id"), Str(g, "name")))
                .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        catch
        {
            // ohne Admin-Recht evtl. nicht lesbar → die Gruppen nehmen, die in den eigenen Tickets vorkommen
            return _seenGroups.Select(kv => new GroupInfo(kv.Key, kv.Value))
                .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        return _groups;
    }

    public async Task ChangeGroupAsync(int ticketId, int groupId)
    {
        var payload = new { group_id = groupId };
        var resp = await PutTicketAsync(ticketId, payload);
        UpdateCsrfToken(resp);
        await EnsureOkAsync(resp, "Skillgruppe ändern (evtl. fehlen dir Rechte in der Zielgruppe)", _lastSent);
    }

    private readonly Dictionary<int, string> _userNames = new();
    public async Task<string> GetUserNameAsync(int userId)
    {
        if (userId <= 1) return "– niemand –";   // Zammad: 1 = System/nicht zugewiesen
        if (_userNames.TryGetValue(userId, out var n)) return n;
        using var doc = await GetJsonAsync($"users/{userId}");
        var u = doc.RootElement;
        n = $"{Str(u, "firstname")} {Str(u, "lastname")}".Trim();
        if (n.Length == 0) n = Str(u, "login");
        _userNames[userId] = n;
        return n;
    }

    public async Task ChangeOwnerAsync(int ticketId, int ownerId)
    {
        var payload = new { owner_id = ownerId };
        var resp = await PutTicketAsync(ticketId, payload);
        UpdateCsrfToken(resp);
        await EnsureOkAsync(resp, "Besitzer ändern (meist hat der neue Besitzer keinen Zugriff auf die Gruppe des Tickets)", _lastSent);
    }

    public async Task<List<Customer>> SearchCustomersAsync(string query)
    {
        var q = Uri.EscapeDataString(query.Trim());
        var ids = new List<int>();

        // 1. Personen direkt (Name, E-Mail, Kundennummer am Benutzer …)
        using (var users = await GetJsonAsync($"users/search?query={q}&limit=30"))
            ids.AddRange(users.RootElement.EnumerateArray().Select(u => Int(u, "id")));

        // 2. Firmen (Kundennummer an der Organisation) → deren Personen
        try
        {
            using var orgs = await GetJsonAsync($"organizations/search?query={q}&limit=10");
            foreach (var o in orgs.RootElement.EnumerateArray().Take(10))
            {
                var orgId = Int(o, "id");
                _orgCache[orgId] = (Str(o, "name"), Str(o, _settings.CustomerNumberField));
                var members = o.TryGetProperty("member_ids", out var m) && m.ValueKind == JsonValueKind.Array
                    ? m.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Number).Select(x => x.GetInt32()).Take(20).ToList()
                    : new List<int>();
                if (members.Count == 0)
                {
                    using var byOrg = await GetJsonAsync($"users/search?query={Uri.EscapeDataString($"organization_id:{orgId}")}&limit=20");
                    members = byOrg.RootElement.EnumerateArray().Select(u => Int(u, "id")).ToList();
                }
                ids.AddRange(members);
            }
        }
        catch (HttpRequestException) { /* Firmensuche nicht erlaubt → nur Personen */ }

        var result = new List<Customer>();
        foreach (var id in ids.Where(i => i > 0).Distinct().Take(50))
        {
            try { result.Add(await GetCustomerAsync(id)); }
            catch (HttpRequestException) { }
        }
        return result;
    }

    public async Task ChangeCustomerAsync(int ticketId, Customer customer)
    {
        // Nur den Kunden setzen – die Organisation übernimmt Zammad selbst vom Kunden
        // (ein mitgeschicktes organization_id: null wird sonst je nach Einstellung abgelehnt).
        var payload = new Dictionary<string, object?> { ["customer_id"] = customer.Id };
        if (customer.OrganizationId > 0) payload["organization_id"] = customer.OrganizationId;
        var resp = await PutTicketAsync(ticketId, payload);
        UpdateCsrfToken(resp);
        await EnsureOkAsync(resp, "Kunde ändern", _lastSent);
    }

    /// <summary>
    /// Baut den Notiztext als HTML mit Erwähnungs-Links, genau wie die Zammad-Oberfläche bei "@@":
    /// &lt;a data-mention-user-id="…"&gt;. Zammad verlinkt, benachrichtigt und abonniert den Mitarbeiter dann selbst.
    /// </summary>
    private string BuildMentionHtml(string text, IReadOnlyList<UserInfo> mentions)
    {
        var html = System.Net.WebUtility.HtmlEncode(text);
        var baseUrl = _settings.ZammadUrl.TrimEnd('/');
        foreach (var m in mentions.DistinctBy(m => m.Id))
        {
            var token = System.Net.WebUtility.HtmlEncode("@" + m.DisplayName);
            var link = $"<a data-mention-user-id=\"{m.Id}\" rel=\"nofollow noreferrer noopener\" href=\"{baseUrl}/#user/profile/{m.Id}\" target=\"_blank\">{System.Net.WebUtility.HtmlEncode(m.DisplayName)}</a>";
            html = html.Replace(token, link);
        }
        return "<div>" + html.Replace("\r\n", "\n").Replace("\n", "<br>") + "</div>";
    }

    // ---------- Hilfsfunktionen ----------

    /// <summary>
    /// Wirft bei einem HTTP-Fehler eine Ausnahme mit der vollständigen Antwort von Zammad
    /// (error_human/error + Rohtext), damit man in der Fehlermeldung sieht, was nicht gepasst hat.
    /// </summary>
    private static async Task EnsureOkAsync(HttpResponseMessage resp, string action, object? payload = null)
    {
        if (resp.IsSuccessStatusCode) return;
        var body = "";
        try { body = await resp.Content.ReadAsStringAsync(); } catch { }
        var human = "";
        try
        {
            using var doc = JsonDocument.Parse(body);
            var r = doc.RootElement;
            human = r.ValueKind == JsonValueKind.Object ? (Str(r, "error_human") is { Length: > 0 } h ? h : Str(r, "error")) : "";
        }
        catch { }
        var plain = System.Net.WebUtility.HtmlDecode(body);
        var miss = System.Text.RegularExpressions.Regex.Match(plain, @"Missing required value for field '([^']+)'");
        if ((int)resp.StatusCode == 422 && miss.Success)
        {
            var f = miss.Groups[1].Value;
            string? sent = null;
            try
            {
                var node = System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Serialize(payload));
                sent = node?[f]?.ToJsonString();
            }
            catch { }
            throw new RequiredFieldMissingException(f, sent is { Length: > 0 } && sent != "null"
                ? $"{action}: Zammad akzeptiert den Wert {sent} für das Pflichtfeld \"{f}\" nicht (kein gültiger Auswahlwert, auch nicht als Liste)."
                : $"{action}: In Zammad ist das Pflichtfeld \"{f}\" bei diesem Ticket nicht ausgefüllt.") { SentValue = sent };
        }

        var req = resp.RequestMessage;
        var sb = new System.Text.StringBuilder();
        sb.Append(action).Append(": Zammad antwortet ").Append((int)resp.StatusCode).Append(' ').Append(resp.ReasonPhrase).Append('.');
        if (human.Length > 0) sb.Append("\n\nMeldung von Zammad:\n").Append(human);
        if (body.Length > 0 && body != human) sb.Append("\n\nAntwort:\n").Append(body.Length > 1500 ? body[..1500] + " …" : body);
        if (req != null) sb.Append("\n\nAnfrage: ").Append(req.Method).Append(' ').Append(req.RequestUri?.PathAndQuery);
        if (payload != null) sb.Append("\nGesendet: ").Append(JsonSerializer.Serialize(payload));
        throw new ZammadApiException(sb.ToString(), (int)resp.StatusCode);
    }

    private async Task<JsonDocument> GetJsonAsync(string url)
    {
        using var resp = await _http.GetAsync(url);
        UpdateCsrfToken(resp);
        if (resp.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            throw new UnauthorizedAccessException("Nicht (mehr) angemeldet – Token ungültig oder Sitzung abgelaufen. Bitte neu anmelden.");
        await EnsureOkAsync(resp, "Laden fehlgeschlagen");
        return JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
    }

    /// <summary>
    /// Bei Anmeldung per Sitzungs-Cookie verlangt Zammad für Änderungen (POST/PUT) den CSRF-Token,
    /// den es in jeder Antwort im Header "CSRF-Token" mitschickt. Bei Token-Anmeldung schadet er nicht.
    /// </summary>
    private void UpdateCsrfToken(HttpResponseMessage resp)
    {
        if (!resp.Headers.TryGetValues("CSRF-Token", out var values)) return;
        var token = values.FirstOrDefault();
        if (string.IsNullOrEmpty(token)) return;
        _http.DefaultRequestHeaders.Remove("X-CSRF-Token");
        _http.DefaultRequestHeaders.Add("X-CSRF-Token", token);
    }

    // ---- Pflichtfelder / eigene Ticket-Felder ----
    private readonly Dictionary<int, Dictionary<string, object?>> _pendingFields = new();
    private System.Text.Json.Nodes.JsonObject? _lastSent;
    private readonly Dictionary<string, TicketField> _fieldCache = new(StringComparer.OrdinalIgnoreCase);

    public void SetPendingField(int ticketId, string name, object? value)
    {
        if (!_pendingFields.TryGetValue(ticketId, out var d)) _pendingFields[ticketId] = d = new();
        d[name] = value;
    }

    /// <summary>PUT tickets/{id} – nachgetragene Pflichtfelder werden automatisch mitgeschickt.</summary>
    private async Task<HttpResponseMessage> PutTicketAsync(int ticketId, object payload)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Serialize(payload))!.AsObject();
        if (_pendingFields.TryGetValue(ticketId, out var extra))
            foreach (var kv in extra) node[kv.Key] = System.Text.Json.Nodes.JsonValue.Create(JsonSerializer.SerializeToElement(kv.Value));
        _lastSent = node;
        var resp = await _http.PutAsJsonAsync($"tickets/{ticketId}", node);

        // Mehrfachauswahl-Felder erwarten eine Liste: Wird ein mitgeschickter Einzelwert als "fehlend" abgelehnt,
        // einmal mit ["Wert"] wiederholen.
        if ((int)resp.StatusCode == 422)
        {
            var body = System.Net.WebUtility.HtmlDecode(await resp.Content.ReadAsStringAsync());
            var m = System.Text.RegularExpressions.Regex.Match(body, @"Missing required value for field '([^']+)'");
            if (m.Success && node[m.Groups[1].Value] is System.Text.Json.Nodes.JsonValue jv && jv.TryGetValue<string>(out var single))
            {
                var retry = System.Text.Json.Nodes.JsonNode.Parse(node.ToJsonString())!.AsObject();
                retry[m.Groups[1].Value] = new System.Text.Json.Nodes.JsonArray(single);
                var resp2 = await _http.PutAsJsonAsync($"tickets/{ticketId}", retry);
                if (resp2.IsSuccessStatusCode)
                {
                    resp = resp2;
                }
            }
        }
        if (resp.IsSuccessStatusCode) _pendingFields.Remove(ticketId);
        return resp;
    }

    public async Task SetTicketFieldAsync(int ticketId, string name, object? value)
    {
        var payload = new Dictionary<string, object?> { [name] = value };
        var resp = await PutTicketAsync(ticketId, payload);
        UpdateCsrfToken(resp);
        await EnsureOkAsync(resp, $"Feld \"{name}\" ändern", _lastSent);
    }

    /// <summary>
    /// Feldbeschreibung mit ausschließlich gültigen Werten. Quellen, in dieser Reihenfolge:
    /// 1) Zammads Objektverwaltung (Namen, Typ, Werte – braucht je nach System Admin-Rechte),
    /// 2) Zammads Core-Workflow für genau dieses Ticket ("restrict_values" – das, was auch die Zammad-Oberfläche anbietet).
    /// Liefert keine der beiden Quellen Werte, wird nichts geraten: Options bleibt leer.
    /// </summary>
    public async Task<TicketField> GetTicketFieldAsync(string name, int ticketId = 0)
    {
        var key = name + "#" + ticketId;
        if (_fieldCache.TryGetValue(key, out var cached)) return cached;
        var diag = new System.Text.StringBuilder();
        diag.AppendLine($"Feld: {name}   Ticket: {ticketId}   Zammad: {_settings.ZammadUrl}");

        // Feldbeschreibung (Werte + Anzeigenamen) aus den Quellen, die auch die Zammad-Weboberfläche nutzt.
        // Admin-Rechte braucht nur die letzte.
        TicketField? attr = null;
        var sources = new List<string> { "signshow" };
        if (ticketId > 0) sources.Add($"tickets/{ticketId}?all=true");
        sources.Add("ticket_create");
        sources.Add("object_manager_attributes");
        foreach (var url in sources)
        {
            var (ok, info, el) = await TryFindFieldAsync(url, name);
            diag.AppendLine($"GET {url}: {info}");
            if (ok && el is { } e)
            {
                var f = ParseAttribute(e);
                if (attr == null || attr.Options.Count == 0 && f.Options.Count > 0) attr = f;
                if (attr.Options.Count > 0) break;
            }
        }

        var allowed = ticketId > 0 ? await LoadWorkflowValuesAsync(name, ticketId, diag) : null;

        var opts = new List<FieldOption>();
        if (attr != null && attr.Options.Count > 0)
        {
            opts = allowed is { Count: > 0 } ? attr.Options.Where(o => allowed.Contains(o.Value)).ToList() : attr.Options;
            if (opts.Count == 0) opts = attr.Options;
        }
        if (opts.Count == 0 && allowed is { Count: > 0 })
            opts = PrettyOptions(allowed);
        diag.AppendLine($"Ergebnis: {opts.Count} Werte" + (opts.Count > 0 ? ": " + string.Join(", ", opts.Take(30).Select(o => o.Value == o.Label ? o.Value : $"{o.Label}={o.Value}")) : ""));

        var type = attr?.DataType is { Length: > 0 } t && t != "input" ? t : (await FieldLooksLikeListAsync(name) ? "multiselect" : "select");
        var field = new TicketField
        {
            Name = name,
            Display = attr?.Display is { Length: > 0 } d ? d : string.Equals(name, _settings.CategoryField, StringComparison.OrdinalIgnoreCase) ? "Kategorie" : name,
            DataType = type,
            Options = opts,
            OptionsGuessed = opts.Count == 0,
            Diagnostics = diag.ToString()
        };
        if (opts.Count > 0) _fieldCache[key] = field;
        return field;
    }

    /// <summary>Lädt eine URL und sucht darin (beliebig tief) die Beschreibung des Felds.</summary>
    private async Task<(bool ok, string info, JsonElement? el)> TryFindFieldAsync(string url, string name)
    {
        try
        {
            using var resp = await _http.GetAsync(url);
            UpdateCsrfToken(resp);
            var body = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode) return (false, $"{(int)resp.StatusCode} {resp.ReasonPhrase}", null);
            using var doc = JsonDocument.Parse(body);
            JsonElement? best = null;
            foreach (var e in FindFieldDefs(doc.RootElement, name))
            {
                var hasOpts = ParseAttribute(e).Options.Count > 0;
                if (best == null || hasOpts) best = e.Clone();
                if (hasOpts) break;
            }
            if (best == null) return (false, $"OK ({body.Length / 1024} KB), Feld nicht enthalten", null);
            var n = ParseAttribute(best.Value).Options.Count;
            return (true, $"OK, Feld gefunden, {n} Werte", best);
        }
        catch (Exception ex) { return (false, "Fehler: " + ex.Message, null); }
    }

    private static IEnumerable<JsonElement> FindFieldDefs(JsonElement el, string name, int depth = 0)
    {
        if (depth > 12) yield break;
        if (el.ValueKind == JsonValueKind.Object)
        {
            if (string.Equals(Str(el, "name"), name, StringComparison.OrdinalIgnoreCase)
                && (el.TryGetProperty("options", out _) || el.TryGetProperty("data_option", out _) || el.TryGetProperty("tag", out _) || el.TryGetProperty("data_type", out _)))
                yield return el;
            foreach (var p in el.EnumerateObject())
            {
                // Schlüssel = Feldname (z. B. "vm_hl_kategorie": { … })
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.Object
                    && (p.Value.TryGetProperty("options", out _) || p.Value.TryGetProperty("data_option", out _)))
                    yield return p.Value;
                if (p.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                    foreach (var x in FindFieldDefs(p.Value, name, depth + 1)) yield return x;
            }
        }
        else if (el.ValueKind == JsonValueKind.Array)
            foreach (var x in el.EnumerateArray())
                if (x.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                    foreach (var y in FindFieldDefs(x, name, depth + 1)) yield return y;
    }

    /// <summary>Erlaubte Werte laut Core-Workflow (wie die Zammad-Oberfläche beim Bearbeiten eines Tickets).</summary>
    private async Task<List<string>?> LoadWorkflowValuesAsync(string name, int ticketId, System.Text.StringBuilder diag)
    {
        try
        {
            var payload = new Dictionary<string, object?>
            {
                ["event"] = "core_workflow", ["request_id"] = "ZammadDesk", ["class_name"] = "Ticket", ["screen"] = "edit",
                ["params"] = new Dictionary<string, object?> { ["id"] = ticketId }
            };
            var resp = await _http.PostAsJsonAsync("core_workflows/perform", payload);
            UpdateCsrfToken(resp);
            if (!resp.IsSuccessStatusCode) { diag.AppendLine($"POST core_workflows/perform: {(int)resp.StatusCode} {resp.ReasonPhrase}"); return null; }
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            if (doc.RootElement.TryGetProperty("restrict_values", out var rv) && rv.ValueKind == JsonValueKind.Object)
                foreach (var p in rv.EnumerateObject())
                    if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.Array)
                    {
                        var list = p.Value.EnumerateArray().Select(x => x.ToString()).Where(x => x.Length > 0).ToList();
                        diag.AppendLine($"POST core_workflows/perform: OK, {list.Count} erlaubte Werte");
                        return list;
                    }
            diag.AppendLine("POST core_workflows/perform: OK, Feld nicht enthalten");
        }
        catch (Exception ex) { diag.AppendLine("POST core_workflows/perform: Fehler: " + ex.Message); }
        return null;
    }

    /// <summary>Speichert Zammad das Feld als Liste (Mehrfachauswahl)? Nur zur Typ-Erkennung, nicht für Werte.</summary>
    private async Task<bool> FieldLooksLikeListAsync(string name)
    {
        try
        {
            var q = Uri.EscapeDataString($"_exists_:{name}");
            using var doc = await GetJsonAsync($"tickets/search?query={q}&limit=5&expand=true");
            return doc.RootElement.EnumerateArray().Any(t => t.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array);
        }
        catch { return false; }
    }

    /// <summary>"Röntgen" = "roentgen" = "rontgen" = "RÖNTGEN" …</summary>
    private static bool SameKey(string a, string b)
    {
        static IEnumerable<string> Variants(string x)
        {
            var l = x.Trim().ToLowerInvariant();
            string Clean(string y) => new string(y.Where(char.IsLetterOrDigit).ToArray());
            yield return Clean(l.Replace("ä", "ae").Replace("ö", "oe").Replace("ü", "ue").Replace("ß", "ss"));
            yield return Clean(l.Replace("ä", "a").Replace("ö", "o").Replace("ü", "u").Replace("ß", "ss"));
        }
        return Variants(a).Intersect(Variants(b)).Any();
    }

    /// <summary>Anzeige ohne gemeinsamen Präfix (z. B. "vm-hl_Security" → "Security"), gesendet wird weiter der echte Wert.</summary>
    private static List<FieldOption> PrettyOptions(List<string> values)
    {
        var prefix = "";
        if (values.Count > 1)
        {
            prefix = values[0];
            foreach (var v in values) while (!v.StartsWith(prefix, StringComparison.Ordinal)) prefix = prefix[..^1];
            var cut = prefix.LastIndexOfAny(new[] { '_', '-', ':', ' ' });
            prefix = cut >= 0 ? prefix[..(cut + 1)] : "";
        }
        return values.Select(v => new FieldOption(v, (v.Length > prefix.Length ? v[prefix.Length..] : v).Replace("::", " › "))).ToList();
    }

    private static TicketField ParseAttribute(JsonElement e)
    {
        var type = Str(e, "data_type");
        if (type.Length == 0) type = Str(e, "tag");
        if (type.Length == 0 && e.TryGetProperty("data_option", out var dt)) type = Str(dt, "tag");
        var opts = new List<FieldOption>();
        JsonElement o = default;
        if ((e.TryGetProperty("data_option", out var dopt) && dopt.ValueKind == JsonValueKind.Object && dopt.TryGetProperty("options", out o))
            || e.TryGetProperty("options", out o))
        {
            if (o.ValueKind == JsonValueKind.Object)
                foreach (var p in o.EnumerateObject()) opts.Add(new FieldOption(p.Name, p.Value.ToString()));
            else if (o.ValueKind == JsonValueKind.Array)
                AddTree(o, "", "", opts);
        }
        if (type == "boolean" && opts.Count == 0) { opts.Add(new FieldOption("true", "Ja")); opts.Add(new FieldOption("false", "Nein")); }
        return new TicketField { Name = Str(e, "name"), Display = Str(e, "display"), DataType = type.Length > 0 ? type : "input", Options = opts };
    }

    /// <summary>tree_select: verschachtelte Werte "Eltern::Kind".</summary>
    private static void AddTree(JsonElement arr, string valuePrefix, string labelPrefix, List<FieldOption> into)
    {
        foreach (var n in arr.EnumerateArray())
        {
            if (n.ValueKind == JsonValueKind.String) { var sv = n.GetString() ?? ""; if (sv.Length > 0) into.Add(new FieldOption(valuePrefix + sv, labelPrefix + sv)); continue; }
            if (n.ValueKind != JsonValueKind.Object) continue;
            var val = Str(n, "value"); var lbl = Str(n, "name");
            if (lbl.Length == 0) lbl = Str(n, "label");
            if (val.Length == 0) val = valuePrefix + lbl;
            var label = labelPrefix + (lbl.Length > 0 ? lbl : val);
            into.Add(new FieldOption(val, label));
            if (n.TryGetProperty("children", out var ch) && ch.ValueKind == JsonValueKind.Array)
                AddTree(ch, val + "::", label + " › ", into);
        }
    }

    private HashSet<int> _pendingStateIds = new();

    /// <summary>Welche Zammad-Status ein Datum brauchen (Status-Typ "pending reminder"/"pending action").</summary>
    private async Task LoadPendingStatesAsync()
    {
        try
        {
            var types = await LoadIdNameMapAsync("ticket_state_types");
            var pendingTypes = types.Where(kv => kv.Value.StartsWith("pending", StringComparison.OrdinalIgnoreCase)).Select(kv => kv.Key).ToHashSet();
            using var doc = await GetJsonAsync("ticket_states");
            _pendingStateIds = doc.RootElement.EnumerateArray()
                .Where(e => pendingTypes.Contains(Int(e, "state_type_id"))).Select(e => Int(e, "id")).ToHashSet();
        }
        catch { /* ohne Typ-Infos: wie bisher nach eigener Einteilung */ }
    }

    private async Task<Dictionary<int, string>> LoadIdNameMapAsync(string endpoint)
    {
        using var doc = await GetJsonAsync(endpoint);
        return doc.RootElement.EnumerateArray().ToDictionary(e => Int(e, "id"), e => Str(e, "name"));
    }

    /// <summary>Zammad-Prioritäten heißen z.B. "1 niedrig", "4 hoch" → führende Ziffer.</summary>
    private static int ParsePriority(string name, int fallbackId)
    {
        if (name.Length > 0 && char.IsDigit(name[0])) return Math.Clamp(name[0] - '0', 1, 4);
        return Math.Clamp(fallbackId, 1, 4);
    }

    private static string Str(JsonElement e, string prop) =>
        e.TryGetProperty(prop, out var v) && v.ValueKind != JsonValueKind.Null ? v.ToString() : "";

    private static int Int(JsonElement e, string prop) =>
        e.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;

    private static DateTime? Date(JsonElement e, string prop) =>
        e.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String && DateTime.TryParse(v.GetString(), out var d)
            ? d.ToLocalTime() : null;
}

/// <summary>Fehler von der Zammad-API, mit vollständiger Antwort im Text.</summary>
public sealed class ZammadApiException : Exception
{
    public int StatusCode { get; }
    public ZammadApiException(string message, int statusCode) : base(message) => StatusCode = statusCode;
}

/// <summary>Zammad lehnt eine Änderung ab, weil ein Pflichtfeld am Ticket leer ist.</summary>
public sealed class RequiredFieldMissingException : Exception
{
    public string Field { get; }
    /// <summary>Gesendeter (ungültiger) Wert, falls das Feld mitgeschickt wurde.</summary>
    public string? SentValue { get; init; }
    public RequiredFieldMissingException(string field, string message) : base(message) => Field = field;
}
