using System.Text;
using ZammadDesk.Models;
using ZammadDesk.Services;

namespace ZammadDesk.UI;

/// <summary>Ein geöffnetes Ticket (Inhalt in einem Tab): Verlauf, Notizen, Status und Kundeninfos.</summary>
public sealed class TicketView : UserControl
{
    private readonly ITicketService _svc;
    private readonly LocalStore _store;
    private readonly AppSettings _settings;
    private readonly Action _changed;
    private Ticket _ticket;
    private Customer? _originalCustomer;
    private MentionPopup? _mention;
    private List<Article> _articles = new();

    /// <summary>Nach Umschalten hell/dunkel: Verlauf und markierte Felder neu einfärben.</summary>
    public void ApplyTheme()
    {
        if (_articles.Count > 0) _browser.DocumentText = BuildHtml(_articles);
        foreach (var tb in new[] { _cOrg, _cName, _cNumber, _cEmail, _cPhone })
            tb.BackColor = tb.Text.Length == 0 ? Theme.MissingField : Theme.Window;
    }

    public int TicketId => _ticket.Id;

    // Kopf
    private readonly Label _title = new() { Font = new Font("Segoe UI", 14f, FontStyle.Bold), AutoSize = true, MaximumSize = new Size(1200, 0) };
    private readonly Label _meta = new() { ForeColor = Color.DimGray, AutoSize = true };
    private readonly Label _appointment = new()
    {
        AutoSize = true, Font = new Font("Segoe UI", 11f, FontStyle.Bold), ForeColor = Color.White,
        BackColor = Color.FromArgb(230, 126, 34), Padding = new Padding(8, 4, 8, 4), Margin = new Padding(0, 6, 0, 0), Visible = false
    };

    // Status
    private readonly ComboBox _state = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200, FormattingEnabled = true };
    private readonly ThemedDateTimePicker _pending = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "ddd dd.MM.yyyy  HH:mm", Width = 190 };
    private readonly Button _saveState = new() { Text = "Speichern", AutoSize = true };
    private readonly ComboBox _priority = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130, FormattingEnabled = true };
    private readonly Label _owner = new() { AutoSize = true, Margin = new Padding(18, 7, 4, 0) };
    private readonly Button _changeOwner = new() { Text = "Besitzer ändern …", AutoSize = true };
    private readonly Action? _ownerChanged;
    private readonly ComboBox _group = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, FormattingEnabled = true };
    private readonly Button _saveGroup = new() { Text = "Ändern", AutoSize = true, Enabled = false };
    private bool _loadingGroups;
    private readonly ComboBox _category = new() { DropDownStyle = ComboBoxStyle.DropDownList, FormattingEnabled = true };
    private readonly Button _saveCategory = new() { Text = "Ändern", AutoSize = true, Enabled = false };
    private bool _loadingCategory;
    private readonly LinkLabel _categoryInfo = new() { Text = "Werte nicht lesbar – Diagnose kopieren", AutoSize = true, Visible = false, Margin = new Padding(3, 2, 3, 0) };
    private string _categoryDiag = "";
    private string _ownerName = "";

    // Verlauf + Notiz
    private readonly WebBrowser _browser = new() { Dock = DockStyle.Fill, ScriptErrorsSuppressed = true, IsWebBrowserContextMenuEnabled = true, AllowWebBrowserDrop = false };
    private readonly Label _copied = new() { AutoSize = true, Visible = false, Padding = new Padding(8, 4, 8, 4), BackColor = Color.FromArgb(40, 120, 60), ForeColor = Color.White, Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
    private System.Windows.Forms.Timer? _copiedTimer;

    /// <summary>Wird aus dem Verlauf (JavaScript) aufgerufen: Nummer in die Zwischenablage.</summary>
    [System.Runtime.InteropServices.ComVisible(true)]
    public sealed class ScriptBridge
    {
        private readonly TicketView _v;
        internal ScriptBridge(TicketView v) => _v = v;
        public void CopyNumber(string nr) => _v.BeginInvoke(() => _v.ShowCopied(nr));
    }

    private void ShowCopied(string nr)
    {
        try { Clipboard.SetText(nr); } catch { return; }
        _copied.Text = $"{nr} kopiert";
        var host = _browser.Parent!;
        if (_copied.Parent != host) { host.Controls.Add(_copied); }
        _copied.Visible = true;
        _copied.BringToFront();
        _copied.Location = new Point(host.ClientSize.Width - _copied.PreferredSize.Width - 30, 12);
        _copiedTimer?.Dispose();
        _copiedTimer = new System.Windows.Forms.Timer { Interval = 1500 };
        _copiedTimer.Tick += (_, _) => { _copied.Visible = false; _copiedTimer?.Dispose(); _copiedTimer = null; };
        _copiedTimer.Start();
    }
    private readonly TextBox _note = new() { Multiline = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical, PlaceholderText = "Neue interne Notiz …   (@@ + Kürzel erwähnt einen Kollegen)" };
    private readonly Button _saveNote = new() { Text = "Interne Notiz\nspeichern", Dock = DockStyle.Fill };
    private readonly CheckBox _public = new() { Text = "Öffentlich", Dock = DockStyle.Bottom, Height = 22, Padding = new Padding(4, 0, 0, 0) };
    private readonly ToolTip _tip = new();

    // Kunde
    private readonly TextBox _cOrg = new() { Dock = DockStyle.Fill };
    private readonly TextBox _cName = new() { Dock = DockStyle.Fill };
    private readonly TextBox _cNumber = new() { Dock = DockStyle.Fill };
    private readonly TextBox _cEmail = new() { Dock = DockStyle.Fill };
    private readonly TextBox _cPhone = new() { Dock = DockStyle.Fill };
    private readonly Button _vms = new() { Text = "VMS öffnen", AutoSize = true, Enabled = false };
    private readonly Button _saveCustomer = new() { Text = "Kundendaten speichern", AutoSize = true };
    private readonly Button _changeCustomer = new() { Text = "👤  Kunde wechseln …", AutoSize = true };
    private readonly Label _error = new() { ForeColor = Color.Firebrick, AutoSize = true, Dock = DockStyle.Top };

    public TicketView(ITicketService svc, LocalStore store, AppSettings settings, Ticket ticket, Action changed, Action? ownerChanged = null)
    {
        _svc = svc; _store = store; _settings = settings; _ticket = ticket; _changed = changed; _ownerChanged = ownerChanged;
        Dock = DockStyle.Fill;
        Font = new Font("Segoe UI", 9.5f);

        // ---- Kopfbereich ----
        var header = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, Padding = new Padding(10, 8, 10, 4), WrapContents = false };
        header.Controls.AddRange(new Control[] { _title, _meta, _appointment });

        var stateBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(10, 4, 10, 6) };
        foreach (StateKind k in Enum.GetValues<StateKind>()) _state.Items.Add(k);
        _state.Format += (_, e) => e.Value = ((StateKind)e.ListItem!).Display();
        _state.SelectedIndexChanged += (_, _) => UpdatePendingVisibility();
        stateBar.Controls.Add(new Label { Text = "Status:", AutoSize = true, Margin = new Padding(0, 7, 4, 0) });
        _priority.Format += (_, e) => e.Value = e.ListItem is PriorityInfo p ? p.Name : e.ListItem?.ToString();
        stateBar.Controls.AddRange(new Control[] { _state, _pending });
        stateBar.Controls.Add(new Label { Text = "Priorität:", AutoSize = true, Margin = new Padding(14, 7, 4, 0) });
        stateBar.Controls.AddRange(new Control[] { _priority, _saveState, _owner, _changeOwner });
        _saveState.Click += async (_, _) => await SaveStateAsync();
        _changeOwner.Click += async (_, _) => await ChangeOwnerAsync();

        // ---- Verlauf links ----
        var notePanel = new Panel { Dock = DockStyle.Bottom, Height = 90, Padding = new Padding(0, 6, 0, 0) };
        var noteSide = new Panel { Dock = DockStyle.Right, Width = 130, Padding = new Padding(6, 0, 0, 0) };
        noteSide.Controls.Add(_saveNote);
        noteSide.Controls.Add(_public);
        notePanel.Controls.Add(_note);
        notePanel.Controls.Add(noteSide);
        _tip.SetToolTip(_public, "Angehakt: Der Kunde kann diese Notiz sehen.\nStandard: nur intern sichtbar.");
        _public.CheckedChanged += (_, _) => UpdateNoteMode();
        _saveNote.Click += async (_, _) => await SaveNoteAsync();
        _mention = new MentionPopup(_note, this, q => _svc.SearchAgentsAsync(q));

        var split = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel2 };
        split.Panel1.Padding = new Padding(10, 0, 4, 10);
        split.Panel1.Controls.Add(_browser);
        split.Panel1.Controls.Add(notePanel);

        // ---- Kundeninfo rechts ----
        split.Panel2.Padding = new Padding(4, 0, 10, 10);
        split.Panel2.Controls.Add(BuildCustomerPanel());
        split.Panel2.Controls.Add(BuildTicketPanel());

        Controls.Add(split);
        Controls.Add(_error);
        Controls.Add(stateBar);
        Controls.Add(header);

        // Kundenbereich erst setzen, wenn der Tab seine echte Breite hat (sonst wird er winzig)
        var splitApplied = false;
        split.SizeChanged += (_, _) =>
        {
            if (splitApplied || split.Width < 700) return;
            splitApplied = true;
            var want = Math.Clamp(_store.Layout.CustomerPanelWidth ?? 360, 250, 800);
            split.SplitterDistance = Math.Max(300, split.Width - want);
            // Breite des Kundenbereichs merken, wenn der Benutzer den Trenner zieht
            split.SplitterMoved += (_, _) =>
            {
                var w = split.Width - split.SplitterDistance;
                if (split.Width >= 700 && w is >= 250 and <= 800) _store.Layout.CustomerPanelWidth = w;
            };
        };
        _browser.ObjectForScripting = new ScriptBridge(this);
        _browser.DocumentCompleted += (_, _) =>
        {
            var body = _browser.Document?.Body;
            if (body != null) _browser.Document!.Window!.ScrollTo(0, body.ScrollRectangle.Height);
        };

        RenderHeader();
        _state.SelectedItem = ticket.State;
        _pending.Value = ticket.PendingTime ?? DateTime.Today.AddDays(1).AddHours(9);
        UpdatePendingVisibility();
    }

    private Control BuildTicketPanel()
    {
        var box = new GroupBox { Text = "Ticket", Dock = DockStyle.Bottom, Padding = new Padding(10, 6, 10, 6), Height = _settings.CategoryField.Length > 0 ? 184 : 92 };
        var grid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        // Beschriftung oben, Auswahl darunter in voller Breite → auch bei schmalem Bereich lesbar
        grid.Controls.Add(new Label { Text = "Skillgruppe:", AutoSize = true, Margin = new Padding(3, 4, 3, 2) }, 0, 0);
        grid.SetColumnSpan(grid.GetControlFromPosition(0, 0)!, 2);
        _group.Dock = DockStyle.None; _group.Anchor = AnchorStyles.Left | AnchorStyles.Right; _group.MinimumSize = new Size(60, 0);
        grid.Controls.Add(_group, 0, 1);
        grid.Controls.Add(_saveGroup, 1, 1);
        _group.DropDown += (_, _) =>
        {
            // Aufklappliste so breit wie der längste Name
            var w = _group.Items.Cast<object>().Select(o => TextRenderer.MeasureText(o is GroupInfo g ? g.Name : o.ToString(), _group.Font).Width).DefaultIfEmpty(0).Max() + 24;
            _group.DropDownWidth = Math.Max(_group.Width, w);
        };
        _group.SelectedIndexChanged += (_, _) => _tip.SetToolTip(_group, (_group.SelectedItem as GroupInfo)?.Name ?? "");
        if (_settings.CategoryField.Length > 0)
        {
            var cl = new Label { Text = "Kategorie:", AutoSize = true, Margin = new Padding(3, 8, 3, 2) };
            grid.Controls.Add(cl, 0, 2);
            grid.SetColumnSpan(cl, 2);
            _category.Anchor = AnchorStyles.Left | AnchorStyles.Right; _category.MinimumSize = new Size(60, 0);
            grid.Controls.Add(_category, 0, 3);
            grid.Controls.Add(_saveCategory, 1, 3);
            grid.Controls.Add(_categoryInfo, 0, 4);
            grid.SetColumnSpan(_categoryInfo, 2);
            _categoryInfo.LinkClicked += (_, _) =>
            {
                if (_categoryDiag.Length == 0) return;
                Clipboard.SetText(_categoryDiag);
                ErrorDialog.Show(this, "Diagnose Kategorie (in die Zwischenablage kopiert)", new Exception(_categoryDiag));
            };
            _category.Format += (_, e) => e.Value = e.ListItem is FieldOption o ? o.Label : e.ListItem?.ToString();
            _category.SelectedIndexChanged += (_, _) =>
            {
                if (_loadingCategory) return;
                _saveCategory.Enabled = _category.SelectedItem is FieldOption o && o.Value != _ticket.Category;
            };
            _saveCategory.Click += async (_, _) => await ChangeCategoryAsync();
        }
        box.Controls.Add(grid);

        _group.Format += (_, e) => e.Value = e.ListItem is GroupInfo g ? g.Name : e.ListItem?.ToString();
        _group.SelectedIndexChanged += (_, _) =>
        {
            if (_loadingGroups) return;
            _saveGroup.Enabled = _group.SelectedItem is GroupInfo g && g.Id != _ticket.GroupId;
        };
        _saveGroup.Click += async (_, _) => await ChangeGroupAsync();
        return box;
    }

    private async Task LoadGroupsAsync()
    {
        _loadingGroups = true;
        try
        {
            var groups = await _svc.GetGroupsAsync();
            _group.Items.Clear();
            foreach (var g in groups) _group.Items.Add(g);
            var cur = groups.FirstOrDefault(g => g.Id == _ticket.GroupId);
            if (cur == null && _ticket.GroupId > 0) { cur = new GroupInfo(_ticket.GroupId, $"Gruppe {_ticket.GroupId}"); _group.Items.Insert(0, cur); }
            _group.SelectedItem = cur;
            _saveGroup.Enabled = false;
        }
        finally { _loadingGroups = false; }
    }

    private async Task LoadCategoriesAsync()
    {
        if (_settings.CategoryField.Length == 0) return;
        _loadingCategory = true;
        try
        {
            var field = await _svc.GetTicketFieldAsync(_settings.CategoryField, _ticket.Id);
            _category.Items.Clear();
            _category.Items.Add(new FieldOption("", "– keine –"));
            foreach (var o in field.Options) _category.Items.Add(o);
            _categoryDiag = field.Diagnostics;
            _categoryInfo.Visible = field.Options.Count == 0;
            var cur = _category.Items.Cast<FieldOption>().FirstOrDefault(o => o.Value == _ticket.Category);
            if (cur == null && _ticket.Category.Length > 0) { cur = new FieldOption(_ticket.Category, _ticket.Category.Replace("::", " › ")); _category.Items.Add(cur); }
            _category.SelectedItem = cur ?? _category.Items[0];
            _saveCategory.Enabled = false;
        }
        catch { /* Kategorie ist optional */ }
        finally { _loadingCategory = false; }
    }

    private async Task ChangeCategoryAsync()
    {
        if (_category.SelectedItem is not FieldOption o || o.Value == _ticket.Category) return;
        if (o.Value.Length == 0 && MessageBox.Show("Kategorie wirklich leeren?", "Kategorie", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        _saveCategory.Enabled = false;
        try
        {
            await WithRequiredFields(() => _svc.SetTicketFieldAsync(_ticket.Id, _settings.CategoryField, o.Value.Length == 0 ? null : o.Value));
            _ticket.Category = o.Value;
            _changed();
        }
        catch (Exception ex)
        {
            ErrorDialog.Show(this, "Kategorie konnte nicht geändert werden", ex);
            _saveCategory.Enabled = true;
        }
    }

    private async Task ChangeGroupAsync()
    {
        if (_group.SelectedItem is not GroupInfo g || g.Id == _ticket.GroupId) return;
        if (MessageBox.Show($"Skillgruppe dieses Tickets in Zammad ändern auf:\n\n{g.Name}", "Skillgruppe ändern",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        _saveGroup.Enabled = false;
        try
        {
            await WithRequiredFields(() => _svc.ChangeGroupAsync(_ticket.Id, g.Id));
            _ticket.GroupId = g.Id;
            _changed();
        }
        catch (Exception ex)
        {
            ErrorDialog.Show(this, "Skillgruppe konnte nicht geändert werden", ex);
            _saveGroup.Enabled = true;
        }
    }

    private Control BuildCustomerPanel()
    {
        var box = new GroupBox { Text = "Kunde", Dock = DockStyle.Fill, Padding = new Padding(10) };
        var grid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        void Row(string label, TextBox tb, Control? extra = null)
        {
            int r = grid.RowCount++;
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 6, 6) }, 0, r);
            grid.Controls.Add(tb, 1, r);
            if (extra != null) grid.Controls.Add(extra, 2, r);
            else grid.SetColumnSpan(tb, 2);
            tb.PlaceholderText = "fehlt – bitte eintragen";
            tb.TextChanged += (_, _) => tb.BackColor = tb.Text.Length == 0 ? Theme.MissingField : Theme.Window;
        }

        Row("Kundenname:", _cOrg);
        Row("Ansprechpartner:", _cName);
        Row("Kundennummer:", _cNumber, _vms);
        Row("E-Mail:", _cEmail);
        Row("Telefon:", _cPhone);

        _cNumber.TextChanged += (_, _) => _vms.Enabled = _cNumber.Text.Trim().Length > 0;
        _vms.Click += async (_, _) =>
        {
            _vms.Enabled = false;
            try { await VmsLauncher.OpenCustomerAsync(_settings, _cNumber.Text); }
            catch (Exception ex) { ErrorDialog.Show(this, "VMS konnte nicht geöffnet werden", ex); }
            finally { _vms.Enabled = _cNumber.Text.Trim().Length > 0; }
        };
        _saveCustomer.Click += (_, _) => SaveCustomer();
        _changeCustomer.Click += async (_, _) => await ChangeCustomerAsync();

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(0, 8, 0, 0) };
        bottom.Controls.Add(_saveCustomer);
        bottom.Controls.Add(new Label
        {
            Text = "Fehlende Angaben können ergänzt werden.\nÄnderungen werden lokal gespeichert.",
            ForeColor = Color.Gray, AutoSize = true, Font = new Font("Segoe UI", 8f)
        });
        _changeCustomer.Margin = new Padding(3, 14, 3, 3);
        bottom.Controls.Add(_changeCustomer);
        bottom.Controls.Add(new Label
        {
            Text = "Anderen Kunden aus Zammad zuweisen.",
            ForeColor = Color.Gray, AutoSize = true, Font = new Font("Segoe UI", 8f)
        });

        box.Controls.Add(bottom);
        box.Controls.Add(grid);
        return box;
    }

    public async Task LoadAsync()
    {
        _error.Text = "";
        try
        {
            if (_priority.Items.Count == 0)
            {
                foreach (var p in await _svc.GetPrioritiesAsync()) _priority.Items.Add(p);
                _priority.SelectedItem = _priority.Items.Cast<PriorityInfo>().FirstOrDefault(p => p.Id == _ticket.PriorityId)
                                         ?? _priority.Items.Cast<PriorityInfo>().FirstOrDefault(p => p.Level == _ticket.Priority);
            }
            if (_group.Items.Count == 0) await LoadGroupsAsync();
            if (_category.Items.Count == 0) await LoadCategoriesAsync();
            _ownerName = await _svc.GetUserNameAsync(_ticket.OwnerId);
            _owner.Text = "Besitzer: " + _ownerName;

            var articles = await _svc.GetArticlesAsync(_ticket.Id);
            _articles = articles;
            _browser.DocumentText = BuildHtml(articles);

            _originalCustomer = await _svc.GetCustomerAsync(_ticket.CustomerId);
            var c = _store.Apply(_originalCustomer);
            _cOrg.Text = c.Organization; _cName.Text = c.Name; _cNumber.Text = c.CustomerNumber;
            _cEmail.Text = c.Email; _cPhone.Text = c.Phone;
            foreach (var tb in new[] { _cOrg, _cName, _cNumber, _cEmail, _cPhone })
                tb.BackColor = tb.Text.Length == 0 ? Theme.MissingField : Theme.Window;
        }
        catch (Exception ex)
        {
            _error.Text = "Fehler beim Laden: " + ErrorText.Of(ex);
        }
    }

    /// <summary>Wird nach einer Aktualisierung der Übersicht aufgerufen.</summary>
    public void UpdateTicket(Ticket t)
    {
        _ticket = t;
        RenderHeader();
    }

    private void RenderHeader()
    {
        _title.Text = _ticket.Title;
        _meta.Text = $"Ticket #{_ticket.Number}   ·   Priorität {_ticket.Priority}   ·   {_ticket.CustomerName}   ·   {_ticket.State.Display()}"
                     + (_ticket.State is StateKind.WartenAufErinnerung or StateKind.WartenAufSchliessen && _ticket.PendingTime is { } p
                         ? $" bis {p:dd.MM.yyyy HH:mm}" : "");
        _appointment.Visible = _ticket.State == StateKind.Terminiert && _ticket.PendingTime.HasValue;
        if (_appointment.Visible)
            _appointment.Text = $"📅  Termin: {_ticket.PendingTime:dddd, dd.MM.yyyy 'um' HH:mm} Uhr";
    }

    private void UpdatePendingVisibility()
    {
        var k = _state.SelectedItem is StateKind s ? s : StateKind.Offen;
        _pending.Visible = k.NeedsTimestamp();
    }

    private async Task SaveStateAsync()
    {
        if (_state.SelectedItem is not StateKind k) return;
        DateTime? time = k.NeedsTimestamp() ? _pending.Value : null;
        var newPrio = _priority.SelectedItem as PriorityInfo;
        var prioChanged = newPrio != null && newPrio.Id != _ticket.PriorityId;
        var stateChanged = k != _ticket.State || (k.NeedsTimestamp() && time != _ticket.PendingTime);
        if (!prioChanged && !stateChanged) return;

        if (prioChanged)
        {
            try
            {
                await WithRequiredFields(() => _svc.UpdatePriorityAsync(_ticket.Id, newPrio!.Id));
                _ticket.PriorityId = newPrio.Id;
                _ticket.Priority = newPrio.Level;
                RenderHeader();
                if (!stateChanged) { _changed(); return; }
            }
            catch (Exception ex)
            {
                ErrorDialog.Show(this, "Priorität konnte nicht gespeichert werden", ex);
                return;
            }
        }

        if (time < DateTime.Now &&
            MessageBox.Show("Der gewählte Zeitpunkt liegt in der Vergangenheit. Trotzdem speichern?", "Status",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        _saveState.Enabled = false;
        try
        {
            if (k == StateKind.Terminiert)
            {
                // "Terminiert" kennt Zammad nicht: dort "Warten auf Kunde", Termin nur lokal
                if (_ticket.State is not (StateKind.Terminiert or StateKind.WartenAufKunde))
                    await WithRequiredFields(() => _svc.UpdateStateAsync(_ticket.Id, StateKind.WartenAufKunde, time));
                _store.Appointments[_ticket.Id] = time!.Value;
            }
            else
            {
                await WithRequiredFields(() => _svc.UpdateStateAsync(_ticket.Id, k, time));
                _store.Appointments.Remove(_ticket.Id);
            }
            _store.Save();
            _ticket.State = k;
            _ticket.PendingTime = time;
            RenderHeader();
            _changed();
        }
        catch (Exception ex)
        {
            ErrorDialog.Show(this, "Status konnte nicht gespeichert werden", ex);
        }
        finally { _saveState.Enabled = true; }
    }

    /// <summary>
    /// Führt eine Ticket-Änderung aus. Lehnt Zammad sie wegen eines leeren Pflichtfelds ab (z. B. Kategorie),
    /// wird das Feld abgefragt und die Änderung mit dem Wert erneut gesendet.
    /// </summary>
    private async Task WithRequiredFields(Func<Task> op)
    {
        var asked = new HashSet<string>();
        string? newCategory = null;
        while (true)
        {
            try
            {
                await op();
                if (newCategory != null)
                {
                    _ticket.Category = newCategory;
                    _category.Items.Clear();
                    await LoadCategoriesAsync();
                }
                return;
            }
            catch (RequiredFieldMissingException mf) when (asked.Add(mf.Field))
            {
                var field = await _svc.GetTicketFieldAsync(mf.Field, _ticket.Id);
                using var dlg = new RequiredFieldForm(field);
                if (dlg.ShowDialog(this) != DialogResult.OK)
                    throw new OperationCanceledException("Abgebrochen – das Pflichtfeld wurde nicht ausgefüllt.");
                _svc.SetPendingField(_ticket.Id, field.Name, dlg.Value);
                if (string.Equals(field.Name, _settings.CategoryField, StringComparison.OrdinalIgnoreCase)) newCategory = dlg.Value?.ToString();
            }
        }
    }

    private async Task ChangeOwnerAsync()
    {
        using var dlg = new OwnerChangeForm(_svc, _ownerName);
        if (dlg.ShowDialog(this) != DialogResult.OK || dlg.NewOwner is not { } owner) return;
        if (owner.Id == _ticket.OwnerId) return;

        _changeOwner.Enabled = false;
        try
        {
            // erst die Notiz (danach hat man evtl. keinen Schreibzugriff mehr), dann den Besitzer
            await _svc.AddInternalNoteAsync(_ticket.Id,
                $"Besitzer geändert: {_ownerName} → @{owner.DisplayName}\nGrund: {dlg.Reason}", new[] { owner });
            await WithRequiredFields(() => _svc.ChangeOwnerAsync(_ticket.Id, owner.Id));
            _ticket.OwnerId = owner.Id;
            _ownerName = owner.DisplayName;
            _owner.Text = "Besitzer: " + _ownerName;
            MessageBox.Show($"Das Ticket gehört jetzt {owner.DisplayName}.", "Besitzer geändert", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _changed();
            _ownerChanged?.Invoke();
        }
        catch (Exception ex)
        {
            ErrorDialog.Show(this, "Besitzer konnte nicht geändert werden", ex);
        }
        finally { if (!IsDisposed) _changeOwner.Enabled = true; }
    }

    private void UpdateNoteMode()
    {
        var pub = _public.Checked;
        _saveNote.Text = pub ? "Öffentliche Notiz\nspeichern" : "Interne Notiz\nspeichern";
        _note.PlaceholderText = pub
            ? "Neue ÖFFENTLICHE Notiz – der Kunde kann sie sehen …"
            : "Neue interne Notiz …   (@@ + Kürzel erwähnt einen Kollegen)";
        _public.ForeColor = pub ? Color.OrangeRed : Theme.Text;
    }

    private async Task SaveNoteAsync()
    {
        var text = _note.Text.Trim();
        if (text.Length == 0) return;
        _saveNote.Enabled = false;
        try
        {
            if (_public.Checked && MessageBox.Show("Diese Notiz ist ÖFFENTLICH und für den Kunden sichtbar.\nWirklich speichern?",
                    "Öffentliche Notiz", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            await _svc.AddInternalNoteAsync(_ticket.Id, text, _mention?.CurrentMentions(), isInternal: !_public.Checked);
            _note.Clear();
            _public.Checked = false;
            _mention?.Reset();
            await LoadAsync();
            _changed();
        }
        catch (Exception ex)
        {
            ErrorDialog.Show(this, "Notiz konnte nicht gespeichert werden", ex);
        }
        finally { _saveNote.Enabled = true; }
    }

    private async Task ChangeCustomerAsync()
    {
        using var picker = new CustomerPickerForm(_svc);
        if (picker.ShowDialog(this) != DialogResult.OK || picker.Selected is not { } c) return;
        if (c.Id == _ticket.CustomerId) return;

        var name = string.IsNullOrEmpty(c.Organization) ? c.Name : $"{c.Organization} ({c.Name})";
        if (MessageBox.Show($"Kunde dieses Tickets in Zammad ändern auf:\n\n{name}" +
                            (c.CustomerNumber.Length > 0 ? $"\nKundennummer {c.CustomerNumber}" : ""),
                "Kunde wechseln", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

        _changeCustomer.Enabled = false;
        try
        {
            await WithRequiredFields(() => _svc.ChangeCustomerAsync(_ticket.Id, c));
            _ticket.CustomerId = c.Id;
            _ticket.CustomerName = string.IsNullOrEmpty(c.Organization) ? c.Name : c.Organization;
            RenderHeader();
            await LoadAsync();
            _changed();
        }
        catch (Exception ex)
        {
            ErrorDialog.Show(this, "Kunde konnte nicht geändert werden", ex);
        }
        finally { _changeCustomer.Enabled = true; }
    }

    private void SaveCustomer()
    {
        if (_originalCustomer == null) return;
        _store.SaveCustomer(_originalCustomer, new Customer
        {
            Id = _originalCustomer.Id,
            Organization = _cOrg.Text.Trim(), Name = _cName.Text.Trim(), CustomerNumber = _cNumber.Text.Trim(),
            Email = _cEmail.Text.Trim(), Phone = _cPhone.Text.Trim()
        });
        _saveCustomer.Text = "Gespeichert ✓";
        var t = new System.Windows.Forms.Timer { Interval = 1500 };
        t.Tick += (_, _) => { _saveCustomer.Text = "Kundendaten speichern"; t.Dispose(); };
        t.Start();
    }

    private static string BuildHtml(IEnumerable<Article> articles)
    {
        var sb = new StringBuilder();
        sb.Append("""
            <!DOCTYPE html><html><head><meta http-equiv="X-UA-Compatible" content="IE=edge"><meta charset="utf-8">
            <style>
              body{font-family:'Segoe UI',sans-serif;font-size:10pt;background:#f4f5f7;margin:8px;color:#222}
              .a{background:#fff;border:1px solid #dde1e6;border-radius:6px;padding:8px 12px;margin-bottom:10px}
              .a.note{background:#fff8d6;border-color:#f0d36b}
              .h{color:#666;font-size:9pt;margin-bottom:6px}
              .badge{background:#e0a800;color:#fff;border-radius:3px;padding:1px 6px;font-size:8pt;margin-right:6px}
              img{max-width:100%}
              ::selection{background:#3390ff;color:#fff}
              ::-ms-selection{background:#3390ff;color:#fff}
            </style>
            """);
        if (Theme.Dark)
            sb.Append("""
                <style>
                  body{background:#202020;color:#e6e6e6}
                  .a{background:#2b2b2b;border-color:#444}
                  .a.note{background:#3d3520;border-color:#8a6d1c}
                  .h{color:#a0a0a0}
                  a{color:#6eaaff}
                  .a *{background-color:transparent !important;color:inherit !important}
                  html{scrollbar-base-color:#2b2b2b;scrollbar-face-color:#3a3a3a;scrollbar-track-color:#202020;scrollbar-arrow-color:#aaaaaa;scrollbar-shadow-color:#202020;scrollbar-highlight-color:#3a3a3a;scrollbar-darkshadow-color:#202020;scrollbar-3dlight-color:#202020}
                </style>
                """);
        sb.Append("</head><body>");
        foreach (var a in articles.OrderBy(a => a.CreatedAt))
        {
            sb.Append(a.Internal ? "<div class='a note'>" : "<div class='a'>");
            sb.Append("<div class='h'>");
            if (a.Internal) sb.Append("<span class='badge'>Interne Notiz</span>");
            sb.Append(HtmlUtil.Encode(a.From)).Append(" · ").Append(a.CreatedAt.ToString("dd.MM.yyyy HH:mm"));
            sb.Append("</div>");
            sb.Append(a.IsHtml ? HtmlUtil.Sanitize(a.Body) : HtmlUtil.Encode(a.Body));
            sb.Append("</div>");
        }
        // Doppelklick auf eine Nummer (z. B. "#14951") markiert nur die Ziffern und kopiert sie
        sb.Append("""
            <script>
            document.ondblclick = function () {
              var sel = window.getSelection ? window.getSelection() : null;
              if (!sel || sel.rangeCount === 0) return;
              var r = sel.getRangeAt(0), n = r.startContainer;
              if (!n || n.nodeType !== 3) return;
              var t = n.data, i = r.startOffset;
              if (t.charAt(i) === '#') i++;
              var isD = function (c) { return c >= '0' && c <= '9'; };
              if (!isD(t.charAt(i)) && i > 0 && isD(t.charAt(i - 1))) i--;
              var s = i, e = i, nr;
              if (isD(t.charAt(i))) {
                while (s > 0 && isD(t.charAt(s - 1))) s--;
                while (e < t.length && isD(t.charAt(e))) e++;
                if (e - s >= 3) {
                  nr = document.createRange(); nr.setStart(n, s); nr.setEnd(n, e);
                  sel.removeAllRanges(); sel.addRange(nr);
                  try { window.external.CopyNumber(t.substring(s, e)); } catch (x) { }
                  return;
                }
              }
              // sonst: normales Wort markieren (Buchstaben, Ziffern, Umlaute, - _ . @), zum Kopieren mit Strg+C
              var isW = function (c) { return c !== '' && /[0-9A-Za-zÀ-ɏ_\-.@]/.test(c); };
              i = r.startOffset; if (!isW(t.charAt(i)) && i > 0 && isW(t.charAt(i - 1))) i--;
              if (!isW(t.charAt(i))) return;
              s = i; e = i;
              while (s > 0 && isW(t.charAt(s - 1))) s--;
              while (e < t.length && isW(t.charAt(e))) e++;
              while (e > s && /[.\-]/.test(t.charAt(e - 1))) e--;   // Satzpunkt am Ende nicht mitnehmen
              nr = document.createRange(); nr.setStart(n, s); nr.setEnd(n, e);
              sel.removeAllRanges(); sel.addRange(nr);
            };
            </script>
            """);
        sb.Append("</body></html>");
        return sb.ToString();
    }
}
