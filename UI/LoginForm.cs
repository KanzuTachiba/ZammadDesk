using System.Diagnostics;
using ZammadDesk.Models;
using ZammadDesk.Services;

namespace ZammadDesk.UI;

/// <summary>
/// Anmeldefenster: oben die Zammad-Adresse, darunter "Anmeldung speichern" und die drei
/// Anmeldewege als Buttons (WebLogin, Token, Demo). Ist eine gespeicherte Anmeldung vorhanden,
/// meldet Program.cs automatisch an und dieses Fenster erscheint gar nicht.
/// </summary>
public sealed class LoginForm : Form
{
    /// <summary>Token-Anmeldung und Demo-Modus vorerst ausgegraut. Auf true setzen, um sie freizuschalten.</summary>
    private const bool TokenAndDemoEnabled = false;

    private readonly AppSettings _settings;
    private readonly TextBox _url = new() { Width = 340, PlaceholderText = "https://zammad.firma.de" };
    private readonly TextBox _token = new() { Width = 340, UseSystemPasswordChar = true };
    private readonly CheckBox _remember = new() { Text = "Anmeldung speichern (Adresse und Anmeldung auf diesem PC merken)", AutoSize = true, Checked = true };
    private readonly Button _webLogin = new() { Text = "🌐  WebLogin", AutoSize = true, Height = 34, MinimumSize = new Size(130, 34) };
    private readonly Button _tokenLogin = new() { Text = "🔑  Mit Token", AutoSize = true, Height = 34, MinimumSize = new Size(130, 34) };
    private readonly Button _demoLogin = new() { Text = "🧪  Demo-Modus", AutoSize = true, Height = 34, MinimumSize = new Size(130, 34) };
    private readonly bool _clearWebSession;
    private readonly Label _error = new() { ForeColor = Color.Firebrick, AutoSize = true, MaximumSize = new Size(440, 0) };

    public ITicketService? Service { get; private set; }
    public UserInfo? User { get; private set; }

    public LoginForm(AppSettings settings, string? errorMessage = null, bool clearWebSession = false)
    {
        _settings = settings;
        _clearWebSession = clearWebSession;
        Text = "ZammadDesk – Anmeldung";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = new Font("Segoe UI", 10f);

        _url.Text = settings.HasPlaceholderUrl ? "" : settings.ZammadUrl;
        Load += (_, _) => Theme.Apply(this);
        _error.Text = errorMessage ?? "";

        var help = new LinkLabel { Text = "Wie bekomme ich einen Token?", AutoSize = true, Margin = new Padding(3, 2, 3, 8), Enabled = TokenAndDemoEnabled };
        help.LinkClicked += (_, _) => ShowTokenHelp();

        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(20) };
        var title = new Label { Text = "ZammadDesk", Font = new Font("Segoe UI", 16f, FontStyle.Bold), AutoSize = true, Margin = new Padding(0, 0, 0, 15) };
        grid.Controls.Add(title, 0, 0);
        grid.SetColumnSpan(title, 2);
        AddRow(grid, "Zammad-Adresse:", _url, 1);
        grid.Controls.Add(_remember, 1, 2);

        var buttons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 12, 0, 4) };
        buttons.Controls.AddRange(new Control[] { _webLogin, _tokenLogin, _demoLogin });
        grid.Controls.Add(buttons, 1, 3);
        grid.Controls.Add(new Label
        {
            Text = "WebLogin: ganz normal auf der Zammad-Seite anmelden, kein Token nötig.",
            AutoSize = true, ForeColor = Color.Gray, Font = new Font("Segoe UI", 8.5f), Margin = new Padding(3, 0, 3, 10)
        }, 1, 4);

        AddRow(grid, "Persönlicher Token:", _token, 5);
        grid.Controls.Add(help, 1, 6);
        grid.Controls.Add(_error, 1, 7);
        Controls.Add(grid);

        _token.Enabled = _tokenLogin.Enabled = _demoLogin.Enabled = TokenAndDemoEnabled;

        AcceptButton = _webLogin;
        _webLogin.Click += (_, _) => DoWebLogin();
        _tokenLogin.Click += async (_, _) => await DoLoginAsync(demo: false);
        _demoLogin.Click += async (_, _) => await DoLoginAsync(demo: true);
        Shown += (_, _) => (_url.Text.Length == 0 ? _url : (Control)_webLogin).Focus();
    }

    private static void AddRow(TableLayoutPanel grid, string label, Control c, int row)
    {
        grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 10, 6) }, 0, row);
        grid.Controls.Add(c, 1, row);
    }

    /// <summary>Prüft die eingegebene Adresse und ergänzt ggf. "https://".</summary>
    private string? ReadUrl()
    {
        var url = _url.Text.Trim().TrimEnd('/');
        if (url.Length == 0) { _error.Text = "Bitte die Zammad-Adresse eintragen."; _url.Focus(); return null; }
        if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            url = "https://" + url;
        if (!Uri.TryCreate(url, UriKind.Absolute, out _)) { _error.Text = "Die Adresse ist ungültig."; _url.Focus(); return null; }
        _url.Text = url;
        return url;
    }

    /// <summary>Nach erfolgreicher Anmeldung: Adresse (und Anmeldung) merken, wenn angehakt.</summary>
    private void Remember(Action saveCredential)
    {
        if (_remember.Checked)
        {
            _settings.SaveUserUrl(_settings.ZammadUrl);
            saveCredential();
        }
        else CredentialStore.Clear();
    }

    private void ShowTokenHelp()
    {
        var res = MessageBox.Show(
            "So erstellst du deinen persönlichen Token (einmalig, ca. 1 Minute):\n\n" +
            "1. In Zammad (Browser) oben links auf dein Profilbild → Profil\n" +
            "2. Links \"Token-Zugriff\" wählen → \"Neuen persönlichen Zugriffstoken erstellen\"\n" +
            "3. Name z. B. \"ZammadDesk\", Berechtigung \"ticket.agent\" anhaken\n" +
            "4. Den angezeigten Token kopieren und hier einfügen\n\n" +
            "Der Token wird nur einmal angezeigt. Widerrufen kannst du ihn jederzeit an derselben Stelle.\n\n" +
            "Soll die Token-Seite in Zammad jetzt geöffnet werden?",
            "Persönlicher Token", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
        if (res != DialogResult.Yes || ReadUrl() is not { } url) return;
        try
        {
            Process.Start(new ProcessStartInfo(url + "/#profile/token_access") { UseShellExecute = true });
        }
        catch (Exception ex) { _error.Text = ErrorText.Of(ex); }
    }

    private void DoWebLogin()
    {
        _error.Text = "";
        if (ReadUrl() is not { } url) return;
        _settings.ZammadUrl = url;
        using var web = new WebLoginForm(_settings, _clearWebSession);
        if (web.ShowDialog(this) != DialogResult.OK || web.Service == null || web.User == null) return;

        Service = web.Service;
        User = web.User;
        Remember(() => CredentialStore.SaveWeb(_settings.ZammadUrl));
        DialogResult = DialogResult.OK;
        Close();
    }

    private async Task DoLoginAsync(bool demo)
    {
        _error.Text = "";
        string? url = null;
        if (!demo)
        {
            if ((url = ReadUrl()) == null) return;
            if (_token.Text.Trim().Length == 0) { _error.Text = "Bitte Token eintragen."; return; }
        }

        _tokenLogin.Enabled = _demoLogin.Enabled = _webLogin.Enabled = false;
        UseWaitCursor = true;
        try
        {
            ITicketService svc;
            if (demo) svc = new MockTicketService();
            else
            {
                _settings.ZammadUrl = url!;
                svc = new ZammadTicketService(_settings);
            }
            User = await svc.LoginAsync(_token.Text);
            Service = svc;

            if (!demo) Remember(() => CredentialStore.SaveToken(_settings.ZammadUrl, _token.Text.Trim()));

            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            _error.Text = ErrorText.Of(ex);
        }
        finally
        {
            UseWaitCursor = false;
            _webLogin.Enabled = true;
            _tokenLogin.Enabled = _demoLogin.Enabled = TokenAndDemoEnabled;
        }
    }
}
