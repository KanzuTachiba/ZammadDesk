using ZammadDesk.Services;

namespace ZammadDesk.UI;

/// <summary>Kleines Einstellungsfenster (⚙ oben rechts im Hauptfenster): Zammad-Adresse ändern.</summary>
public sealed class SettingsForm : Form
{
    private readonly TextBox _url = new() { Width = 360, PlaceholderText = "https://zammad.firma.de" };
    private readonly Label _error = new() { ForeColor = Color.Firebrick, AutoSize = true };
    private readonly TextBox _dataDir = new() { Width = 360 };
    private readonly TextBox _vmsUrl = new() { Width = 360 };
    private readonly NumericUpDown _vmsTabs = new() { Minimum = 0, Maximum = 30, Width = 60 };
    private readonly NumericUpDown _vmsDelay = new() { Minimum = 0.3m, Maximum = 15, DecimalPlaces = 1, Increment = 0.5m, Width = 60 };
    public string VmsUrl => _vmsUrl.Text.Trim();
    private readonly CheckBox _vmsFind = new() { Text = "vorher Strg+F", AutoSize = true, Margin = new Padding(3, 5, 10, 3) };
    public bool VmsUseFind => _vmsFind.Checked;
    private readonly TextBox _vmsAfter = new() { Width = 120, PlaceholderText = "z. B. {ENTER}" };
    public string VmsAfterKeys => _vmsAfter.Text.Trim();
    private readonly Button _vmsClickBtn = new() { AutoSize = true, Margin = new Padding(3, 2, 3, 3) };
    private readonly Button _vmsClickClear = new() { Text = "kein Klick", AutoSize = true, Margin = new Padding(3, 2, 3, 3) };
    public Point VmsClick { get; private set; }
    public string VmsClickWindow { get; private set; } = "";
    private void UpdateClickText() => _vmsClickBtn.Text = VmsClick.IsEmpty ? "Klickpunkt aufnehmen …" : $"Klickpunkt in „{VmsClickWindow}“: {VmsClick.X}/{VmsClick.Y} – neu aufnehmen …";
    public int VmsTabs => (int)_vmsTabs.Value;
    public int VmsDelayMs => (int)(_vmsDelay.Value * 1000);
    private readonly CheckBox _dark = new() { Text = "Dunkles Design (Darkmode)", AutoSize = true, Margin = new Padding(3, 10, 3, 3) };

    /// <summary>Gewünschtes Design nach "Speichern".</summary>
    public bool DarkMode => _dark.Checked;

    /// <summary>Gewünschter Datenordner (leer = Standard %AppData%\ZammadDesk).</summary>
    public string DataDir => _dataDir.Text.Trim();

    /// <summary>Die neue Adresse, wenn mit "Speichern" bestätigt wurde.</summary>
    public string NewUrl { get; private set; } = "";

    public SettingsForm(AppSettings settings)
    {
        Text = $"ZammadDesk {System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(2)} – Einstellungen";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = new Font("Segoe UI", 10f);

        _url.Text = settings.ZammadUrl;
        _dark.Checked = settings.DarkMode;
        _dataDir.Text = AppPaths.DataDir;
        _vmsUrl.Text = settings.VmsUrlTemplate;
        _vmsFind.Checked = settings.VmsUseFind;
        _vmsAfter.Text = settings.VmsAfterKeys;
        VmsClick = new Point(settings.VmsClickX, settings.VmsClickY);
        VmsClickWindow = settings.VmsClickWindow;
        UpdateClickText();
        _vmsClickClear.Click += (_, _) => { VmsClick = Point.Empty; VmsClickWindow = ""; UpdateClickText(); };
        _vmsClickBtn.Click += async (_, _) =>
        {
            if (MessageBox.Show(this,
                    "Nach „OK“ hast du 6 Sekunden Zeit:\n\nHalte die Maus in VMS über den Menüpunkt „Suchen nach Kundennummer“ (nicht klicken).\n\nZammadDesk merkt sich die Stelle und klickt künftig dort, bevor die Kundennummer eingetippt wird.",
                    "Klickpunkt aufnehmen", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;
            _vmsClickBtn.Enabled = false;
            for (var i = 6; i > 0; i--) { _vmsClickBtn.Text = $"Maus über den Menüpunkt … {i}"; await Task.Delay(1000); }
            var p = VmsLauncher.CaptureClickPoint();
            _vmsClickBtn.Enabled = true;
            Activate();
            if (p is { } pt) { VmsClick = pt.point; VmsClickWindow = pt.window; UpdateClickText(); }
            else { UpdateClickText(); MessageBox.Show(this, "Die Maus stand nicht über einem FileMaker-Fenster. Bitte noch einmal versuchen.", "Klickpunkt aufnehmen", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        };
        _vmsTabs.Value = Math.Clamp(settings.VmsSearchTabs, 0, 30);
        _vmsDelay.Value = Math.Clamp(settings.VmsDelayMs / 1000m, 0.3m, 15m);
        Load += (_, _) => Theme.Apply(this);

        var save = new Button { Text = "Speichern", AutoSize = true };
        var cancel = new Button { Text = "Abbrechen", AutoSize = true, DialogResult = DialogResult.Cancel };
        AcceptButton = save;
        CancelButton = cancel;
        save.Click += (_, _) =>
        {
            var url = _url.Text.Trim().TrimEnd('/');
            if (url.Length > 0 && !url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) url = "https://" + url;
            if (!Uri.TryCreate(url, UriKind.Absolute, out _)) { _error.Text = "Bitte eine gültige Adresse eintragen."; return; }
            if (VmsUrl.Length == 0) { _error.Text = "Bitte einen VMS-Link eintragen."; return; }
            if (DataDir.Length > 0 && !Path.IsPathFullyQualified(Environment.ExpandEnvironmentVariables(DataDir)))
            { _error.Text = "Bitte einen vollständigen Pfad für den Datenordner angeben."; return; }
            NewUrl = url;
            DialogResult = DialogResult.OK;
            Close();
        };

        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(16) };
        grid.Controls.Add(new Label { Text = "Zammad-Adresse:", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 10, 6) }, 0, 0);
        grid.Controls.Add(_url, 1, 0);
        grid.Controls.Add(new Label
        {
            Text = "Nach einer Änderung meldest du dich einmal neu an.",
            AutoSize = true, ForeColor = Color.Gray, Font = new Font("Segoe UI", 8.5f)
        }, 1, 1);
        grid.Controls.Add(new Label { Text = "Design:", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 10, 10, 6) }, 0, 2);
        grid.Controls.Add(_dark, 1, 2);
        grid.Controls.Add(new Label { Text = "Datenordner:", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 14, 10, 6) }, 0, 3);
        var dirRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 8, 0, 0) };
        _dataDir.Margin = new Padding(3, 3, 3, 3);
        var browse = new Button { Text = "…", Width = 32, Height = 27, Margin = new Padding(3, 2, 3, 3) };
        var reset = new Button { Text = "Standard", AutoSize = true, Margin = new Padding(3, 2, 3, 3) };
        browse.Click += (_, _) =>
        {
            using var fb = new FolderBrowserDialog { Description = "Ordner für die ZammadDesk-Benutzerdaten", UseDescriptionForTitle = true, SelectedPath = _dataDir.Text };
            if (fb.ShowDialog(this) == DialogResult.OK) _dataDir.Text = Path.Combine(fb.SelectedPath, AppPaths.SamePath(fb.SelectedPath, AppPaths.DefaultDataDir) || fb.SelectedPath.EndsWith("ZammadDesk", StringComparison.OrdinalIgnoreCase) ? "" : "ZammadDesk").TrimEnd('\\');
        };
        reset.Click += (_, _) => _dataDir.Text = AppPaths.DefaultDataDir;
        dirRow.Controls.AddRange(new Control[] { _dataDir, browse, reset });
        grid.Controls.Add(dirRow, 1, 3);
        grid.Controls.Add(new Label
        {
            Text = "Ordner, Anmeldung und Einstellungen. Standard: %AppData%\\ZammadDesk.\nBei einer Änderung werden die Daten mitkopiert, danach startet ZammadDesk neu.",
            AutoSize = true, ForeColor = Color.Gray, Font = new Font("Segoe UI", 8.5f)
        }, 1, 4);
        grid.Controls.Add(new Label { Text = "VMS-Link:", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 14, 10, 6) }, 0, 5);
        _vmsUrl.Margin = new Padding(3, 11, 3, 3);
        grid.Controls.Add(_vmsUrl, 1, 5);
        var vmsRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        vmsRow.Controls.Add(_vmsFind);
        vmsRow.Controls.Add(new Label { Text = "Tab-Tasten:", AutoSize = true, Margin = new Padding(3, 6, 3, 3) });
        vmsRow.Controls.Add(_vmsTabs);
        vmsRow.Controls.Add(new Label { Text = "   Wartezeit (Sek.):", AutoSize = true, Margin = new Padding(3, 6, 3, 3) });
        vmsRow.Controls.Add(_vmsDelay);
        vmsRow.Controls.Add(new Label { Text = "   danach:", AutoSize = true, Margin = new Padding(3, 6, 3, 3) });
        vmsRow.Controls.Add(_vmsAfter);
        var clickRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        clickRow.Controls.Add(_vmsClickBtn);
        clickRow.Controls.Add(_vmsClickClear);
        var vmsBox = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0) };
        vmsBox.Controls.Add(vmsRow);
        vmsBox.Controls.Add(clickRow);
        grid.Controls.Add(vmsBox, 1, 6);
        grid.Controls.Add(new Label
        {
            Text = "Ohne {0}: Link öffnen, ggf. auf den Klickpunkt klicken (z. B. Menüpunkt „Suchen nach\nKundennummer“), ggf. Strg+F, Kundennummer eintippen, Enter, dann die Tasten bei „danach“. Mit {0} (z. B. …?script=KundeOeffnen&param={0})\nwird die Nummer direkt an ein FileMaker-Skript übergeben.", UseMnemonic = false,
            AutoSize = true, ForeColor = Color.Gray, Font = new Font("Segoe UI", 8.5f)
        }, 1, 7);
        grid.Controls.Add(_error, 1, 8);
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, Margin = new Padding(0, 10, 0, 0) };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(save);
        grid.Controls.Add(buttons, 1, 9);
        Controls.Add(grid);
    }
}
