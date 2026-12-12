using ZammadDesk.Models;
using ZammadDesk.Services;

namespace ZammadDesk.UI;

/// <summary>Besitzer ändern: neuen Mitarbeiter suchen und einen Grund angeben (wird als interne Notiz gespeichert).</summary>
public sealed class OwnerChangeForm : Form
{
    private readonly ITicketService _svc;
    private readonly TextBox _query = new() { Width = 300, PlaceholderText = "Kürzel oder Name" };
    private readonly ListBox _list = new() { Width = 420, Height = 140, FormattingEnabled = true, IntegralHeight = false, Visible = false };
    private readonly TextBox _reason = new() { Width = 420, Height = 90, Multiline = true, ScrollBars = ScrollBars.Vertical, PlaceholderText = "Grund für den Besitzerwechsel (Pflicht) …" };
    private readonly Button _ok = new() { Text = "Besitzer ändern", AutoSize = true, Enabled = false };
    private readonly Label _info = new() { AutoSize = true, ForeColor = Color.DimGray };
    private readonly System.Windows.Forms.Timer _debounce = new() { Interval = 300 };
    private int _version;
    private UserInfo? _selected;
    private bool _settingText;

    public UserInfo? NewOwner { get; private set; }
    public string Reason => _reason.Text.Trim();

    public OwnerChangeForm(ITicketService svc, string currentOwner)
    {
        _svc = svc;
        Text = "Besitzer ändern";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = new Font("Segoe UI", 9.5f);
        Load += (_, _) => Theme.Apply(this);

        _list.Format += (_, e) => e.Value = e.ListItem is UserInfo u ? u.DisplayName : e.ListItem?.ToString();
        var cancel = new Button { Text = "Abbrechen", AutoSize = true, DialogResult = DialogResult.Cancel };
        CancelButton = cancel;

        var grid = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(14) };
        grid.Controls.Add(new Label { Text = $"Aktueller Besitzer: {currentOwner}", AutoSize = true, Margin = new Padding(3, 0, 3, 8) });
        grid.Controls.Add(new Label { Text = "Neuer Besitzer:", AutoSize = true });
        grid.Controls.Add(_query);
        grid.Controls.Add(_list);
        grid.Controls.Add(new Label { Text = "Grund (wird als interne Notiz gespeichert):", AutoSize = true, Margin = new Padding(3, 10, 3, 3) });
        grid.Controls.Add(_reason);
        grid.Controls.Add(_info);
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, Margin = new Padding(0, 8, 0, 0) };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(_ok);
        grid.Controls.Add(buttons);
        Controls.Add(grid);

        _query.TextChanged += (_, _) =>
        {
            if (_settingText) return;
            _selected = null; UpdateOk();
            _debounce.Stop(); _debounce.Start();
        };
        _query.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Down && _list.Visible && _list.Items.Count > 0) { _list.Focus(); e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Enter && _list.Visible && _list.SelectedItem is UserInfo) { Pick(); e.SuppressKeyPress = true; }
        };
        // nach der Auswahl: reinklicken -> Text markiert, Tippen startet eine neue Suche
        _query.MouseUp += (_, _) => { if (_selected != null && _query.SelectionLength == 0) _query.SelectAll(); };
        _query.Enter += (_, _) => { if (_selected != null) BeginInvoke(_query.SelectAll); };
        _debounce.Tick += async (_, _) => { _debounce.Stop(); await SearchAsync(); };
        _list.DoubleClick += (_, _) => { if (_list.SelectedItem is UserInfo) Pick(); };
        _list.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter && _list.SelectedItem is UserInfo) { Pick(); e.SuppressKeyPress = true; } };
        _reason.TextChanged += (_, _) => UpdateOk();
        _ok.Click += (_, _) =>
        {
            if (_selected is not { } u || Reason.Length == 0) return;
            NewOwner = u;
            DialogResult = DialogResult.OK;
            Close();
        };
        FormClosed += (_, _) => _debounce.Dispose();
    }

    private void Pick()
    {
        if (_list.SelectedItem is not UserInfo u) return;
        _selected = u;
        _settingText = true;
        _query.Text = u.DisplayName;
        _settingText = false;
        _list.Visible = false;
        UpdateOk();
        _reason.Focus();
    }

    private void UpdateOk()
    {
        _ok.Enabled = _selected != null && Reason.Length > 0;
        _info.Text = _selected == null ? "Neuen Besitzer suchen und doppelt anklicken (oder Enter)." : Reason.Length == 0 ? "Bitte einen Grund angeben." : "";
    }

    private async Task SearchAsync()
    {
        var q = _query.Text.Trim();
        if (q.Length == 0) { _list.Items.Clear(); _list.Visible = false; UpdateOk(); return; }
        var v = ++_version;
        try
        {
            var hits = await _svc.SearchAgentsAsync(q);
            if (v != _version) return;
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (var u in hits) _list.Items.Add(u);
            _list.EndUpdate();
            _list.Visible = hits.Count > 0;
            if (hits.Count > 0) _list.SelectedIndex = 0;
            UpdateOk();
            if (hits.Count == 0) _info.Text = "Kein Mitarbeiter gefunden.";
        }
        catch (Exception ex) { UpdateOk(); _info.Text = "Suche fehlgeschlagen: " + ErrorText.Of(ex); }
    }
}
