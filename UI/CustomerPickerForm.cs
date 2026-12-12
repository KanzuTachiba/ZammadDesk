using ZammadDesk.Models;
using ZammadDesk.Services;

namespace ZammadDesk.UI;

/// <summary>"Kunde wechseln": Kunden in Zammad suchen (z. B. nach Kundennummer) und auswählen.</summary>
public sealed class CustomerPickerForm : Form
{
    private readonly ITicketService _svc;
    private readonly TextBox _query = new() { Width = 360, PlaceholderText = "Kundennummer, Name, Firma oder E-Mail" };
    private readonly Button _search = new() { Text = "Suchen", AutoSize = true };
    private readonly Button _ok = new() { Text = "Diesen Kunden übernehmen", AutoSize = true, Enabled = false };
    private readonly Label _info = new() { AutoSize = true, ForeColor = Color.DimGray, Dock = DockStyle.Bottom, Padding = new Padding(10, 4, 10, 4) };
    private readonly ListView _list = new()
    {
        Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false
    };

    public Customer? Selected { get; private set; }

    public CustomerPickerForm(ITicketService svc)
    {
        _svc = svc;
        Text = "Kunde wechseln";
        Size = new Size(820, 480);
        MinimumSize = new Size(600, 300);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        Font = new Font("Segoe UI", 9.5f);

        Load += (_, _) => Theme.Apply(this);
        _list.Columns.Add("Kundennr.", 90);
        _list.Columns.Add("Kundenname", 230);
        _list.Columns.Add("Ansprechpartner", 180);
        _list.Columns.Add("E-Mail", 260);

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(10, 8, 10, 6) };
        top.Controls.Add(new Label { Text = "Suche:", AutoSize = true, Margin = new Padding(0, 7, 4, 0) });
        top.Controls.AddRange(new Control[] { _query, _search });

        var cancel = new Button { Text = "Abbrechen", AutoSize = true, DialogResult = DialogResult.Cancel };
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(10, 6, 10, 8) };
        bottom.Controls.Add(cancel);
        bottom.Controls.Add(_ok);

        var listPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 0, 10, 0) };
        listPanel.Controls.Add(_list);

        Controls.Add(listPanel);
        Controls.Add(_info);
        Controls.Add(bottom);
        Controls.Add(top);

        CancelButton = cancel;
        AcceptButton = _search;
        _info.Text = "Suchbegriff eingeben und Enter drücken. Doppelklick auf einen Kunden übernimmt ihn.";

        _search.Click += async (_, _) => await SearchAsync();
        _list.SelectedIndexChanged += (_, _) => _ok.Enabled = _list.SelectedItems.Count == 1;
        _list.DoubleClick += (_, _) => Accept();
        _ok.Click += (_, _) => Accept();
        _query.Enter += (_, _) => AcceptButton = _search;
        _list.Enter += (_, _) => AcceptButton = _ok;
    }

    private async Task SearchAsync()
    {
        var q = _query.Text.Trim();
        if (q.Length == 0) { _query.Focus(); return; }
        _search.Enabled = false;
        UseWaitCursor = true;
        _info.ForeColor = Color.DimGray;
        _info.Text = "Suche läuft …";
        try
        {
            var hits = await _svc.SearchCustomersAsync(q);
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (var c in hits.OrderBy(c => c.CustomerNumber.Length == 0).ThenBy(c => c.Organization).ThenBy(c => c.Name))
                _list.Items.Add(new ListViewItem(new[] { c.CustomerNumber, c.Organization, c.Name, c.Email }) { Tag = c });
            _list.EndUpdate();
            _info.Text = hits.Count == 0 ? "Keine Kunden gefunden." : $"{hits.Count} Treffer – Kunden auswählen und übernehmen.";
            if (_list.Items.Count > 0) { _list.Items[0].Selected = true; _list.Focus(); }
        }
        catch (Exception ex)
        {
            _info.ForeColor = Color.Firebrick;
            _info.Text = "Suche fehlgeschlagen: " + ErrorText.Of(ex);
        }
        finally
        {
            UseWaitCursor = false;
            _search.Enabled = true;
        }
    }

    private void Accept()
    {
        if (_list.SelectedItems.Count != 1 || _list.SelectedItems[0].Tag is not Customer c) return;
        Selected = c;
        DialogResult = DialogResult.OK;
        Close();
    }
}
