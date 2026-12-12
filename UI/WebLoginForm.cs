using System.Net;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using ZammadDesk.Models;
using ZammadDesk.Services;

namespace ZammadDesk.UI;

/// <summary>
/// Zeigt die echte Zammad-Loginseite in einem eingebetteten Browser (WebView2).
/// Sobald der Benutzer dort angemeldet ist, werden die Sitzungs-Cookies übernommen und
/// die App fragt mit dieser Sitzung dieselben Daten ab wie die Zammad-Weboberfläche.
/// Das Passwort sieht die App dabei nie – es wird nur auf der Zammad-Seite eingegeben.
/// </summary>
public sealed class WebLoginForm : Form
{
    private readonly AppSettings _settings;
    private readonly bool _clearSession;
    private readonly WebView2 _web = new() { Dock = DockStyle.Fill };
    private readonly TextBox _url = new() { Width = 360 };
    private readonly Label _hint = new() { AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(12, 7, 0, 0) };
    private readonly System.Windows.Forms.Timer _poll = new() { Interval = 1500 };
    private bool _checking;

    public ITicketService? Service { get; private set; }
    public UserInfo? User { get; private set; }

    private string BaseUrl => _url.Text.Trim().TrimEnd('/');

    public WebLoginForm(AppSettings settings, bool clearSession)
    {
        _settings = settings;
        _clearSession = clearSession;
        Text = "ZammadDesk – Anmeldung bei Zammad";
        Size = new Size(1000, 760);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5f);

        Load += (_, _) => Theme.Apply(this);
        _url.Text = settings.ZammadUrl;
        _hint.Text = "Melde dich wie gewohnt bei Zammad an (\"Angemeldet bleiben\" anhaken). Das Fenster schließt sich danach automatisch.";

        var open = new Button { Text = "Öffnen", AutoSize = true };
        open.Click += (_, _) => Navigate();
        var back = new Button { Text = "Abbrechen", AutoSize = true, DialogResult = DialogResult.Cancel };
        CancelButton = back;

        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8, 6, 8, 6) };
        bar.Controls.Add(new Label { Text = "Zammad-Adresse:", AutoSize = true, Margin = new Padding(0, 7, 4, 0) });
        bar.Controls.AddRange(new Control[] { _url, open, back, _hint });

        Controls.Add(_web);
        Controls.Add(bar);

        Load += async (_, _) => await InitAsync();
        _poll.Tick += async (_, _) => await TryTakeOverSessionAsync();
        FormClosed += (_, _) => _poll.Dispose();
    }

    private async Task InitAsync()
    {
        try
        {
            // Eigener Profilordner → Zammad-Anmeldung ("Angemeldet bleiben") übersteht einen Neustart der App
            var dataDir = Path.Combine(AppPaths.DataDir, "WebView2");
            var env = await CoreWebView2Environment.CreateAsync(null, dataDir);
            await _web.EnsureCoreWebView2Async(env);
            if (_clearSession) _web.CoreWebView2.CookieManager.DeleteAllCookies();

            _web.CoreWebView2.NavigationCompleted += async (_, _) => await TryTakeOverSessionAsync();
            Navigate();
            _poll.Start();   // Zammad ist eine Single-Page-App: nach dem Login gibt es nicht immer eine neue Navigation
        }
        catch (WebView2RuntimeNotFoundException)
        {
            _hint.ForeColor = Color.Firebrick;
            _hint.Text = "Microsoft Edge WebView2 Runtime fehlt – bitte installieren (bei Windows 10/11 meist schon vorhanden).";
        }
        catch (Exception ex)
        {
            _hint.ForeColor = Color.Firebrick;
            _hint.Text = "Browser konnte nicht gestartet werden: " + ErrorText.Of(ex);
        }
    }

    private void Navigate()
    {
        if (_web.CoreWebView2 == null) return;
        try { _web.CoreWebView2.Navigate(BaseUrl + "/"); }
        catch (Exception ex) { _hint.ForeColor = Color.Firebrick; _hint.Text = "Ungültige Adresse: " + ErrorText.Of(ex); }
    }

    /// <summary>Prüft, ob die Browser-Sitzung angemeldet ist, und übernimmt sie in die App.</summary>
    private async Task TryTakeOverSessionAsync()
    {
        if (_checking || Service != null || _web.CoreWebView2 == null) return;
        _checking = true;
        try
        {
            var cookies = await _web.CoreWebView2.CookieManager.GetCookiesAsync(BaseUrl);
            if (cookies.Count == 0) return;

            var jar = new CookieContainer();
            foreach (var c in cookies) jar.Add(c.ToSystemNetCookie());

            _settings.ZammadUrl = BaseUrl;
            var http = new HttpClient(new HttpClientHandler { CookieContainer = jar, UseCookies = true });
            var svc = new ZammadTicketService(_settings, http);
            var user = await svc.InitializeAsync();   // wirft UnauthorizedAccessException, solange nicht angemeldet

            _poll.Stop();
            Service = svc;
            User = user;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (UnauthorizedAccessException)
        {
            // noch nicht angemeldet → weiter warten
        }
        catch (HttpRequestException)
        {
            // z. B. 403 während der Anmeldung → beim nächsten Versuch erneut prüfen
        }
        catch (Exception ex)
        {
            _hint.ForeColor = Color.Firebrick;
            _hint.Text = "Sitzung konnte nicht übernommen werden: " + ErrorText.Of(ex);
        }
        finally { _checking = false; }
    }
}
