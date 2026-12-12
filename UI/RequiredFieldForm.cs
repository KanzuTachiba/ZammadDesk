using ZammadDesk.Models;

namespace ZammadDesk.UI;

/// <summary>Fragt ein in Zammad verlangtes Pflichtfeld ab (z. B. Kategorie), bevor die Änderung erneut gespeichert wird.</summary>
public sealed class RequiredFieldForm : Form
{
    private readonly TicketField _field;
    private readonly ComboBox _combo = new() { Width = 360, DropDownHeight = 320, IntegralHeight = false };
    private readonly Button _ok = new() { Text = "Übernehmen und speichern", AutoSize = true, Enabled = false };

    /// <summary>Wert passend zum Feldtyp (string, string[], bool, int).</summary>
    public object? Value { get; private set; }

    public RequiredFieldForm(TicketField field)
    {
        _field = field;
        Text = "Pflichtfeld ausfüllen";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = new Font("Segoe UI", 9.5f);
        Load += (_, _) => Theme.Apply(this);

        var name = field.Display.Length > 0 ? field.Display : field.Name;
        var free = field.Options.Count == 0 || field.OptionsGuessed;
        _combo.DropDownStyle = free ? ComboBoxStyle.DropDown : ComboBoxStyle.DropDownList;
        if (free) { _combo.AutoCompleteMode = AutoCompleteMode.SuggestAppend; _combo.AutoCompleteSource = AutoCompleteSource.ListItems; }
        foreach (var o in field.Options) _combo.Items.Add(o);
        _combo.SelectedIndexChanged += (_, _) => _ok.Enabled = HasValue;
        _combo.TextChanged += (_, _) => _ok.Enabled = HasValue;

        var grid = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Padding = new Padding(14) };
        grid.Controls.Add(new Label
        {
            Text = $"Zammad verlangt für diese Änderung das Feld „{name}“,\nes ist bei diesem Ticket aber noch leer.",
            AutoSize = true, Margin = new Padding(3, 0, 3, 10)
        });
        grid.Controls.Add(new Label { Text = name + ":", AutoSize = true, Font = new Font(Font, FontStyle.Bold) });
        grid.Controls.Add(_combo);
        if (field.OptionsGuessed)
            grid.Controls.Add(new Label
            {
                Text = "Zammad gibt die erlaubten Werte für dieses Feld nicht heraus (fehlende Rechte).\nBitte den Wert genau so eintragen, wie er in Zammad hinterlegt ist,\noder das Feld einmal in der Zammad-Weboberfläche setzen.",
                AutoSize = true, ForeColor = Color.Gray, Font = new Font("Segoe UI", 8.5f), Margin = new Padding(3, 4, 3, 3)
            });
        if (field.Options.Count == 0 && field.Diagnostics.Length > 0)
        {
            var diag = new LinkLabel { Text = "Diagnose kopieren (für Claude)", AutoSize = true, Margin = new Padding(3, 6, 3, 0) };
            diag.LinkClicked += (_, _) => { Clipboard.SetText(field.Diagnostics); diag.Text = "Diagnose kopiert ✓"; };
            grid.Controls.Add(diag);
        }
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 12, 0, 0) };
        var cancel = new Button { Text = "Abbrechen", AutoSize = true, DialogResult = DialogResult.Cancel };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(_ok);
        grid.Controls.Add(buttons);
        Controls.Add(grid);
        AcceptButton = _ok; CancelButton = cancel;

        _ok.Click += (_, _) =>
        {
            var raw = _combo.SelectedItem is FieldOption o && _combo.Text == o.Label ? o.Value : _combo.Text.Trim();
            if (raw.Length == 0) return;
            Value = field.DataType switch
            {
                "multiselect" or "multi_tree_select" => new[] { raw },
                "boolean" => raw == "true",
                "integer" => int.TryParse(raw, out var i) ? i : raw,
                _ => raw
            };
            DialogResult = DialogResult.OK;
            Close();
        };
    }

    private bool HasValue => _combo.SelectedItem != null || _combo.Text.Trim().Length > 0;
}
