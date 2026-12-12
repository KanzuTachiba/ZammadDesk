using ZammadDesk.Models;
using ZammadDesk.Services;
using ZammadDesk.UI;

namespace ZammadDesk;

internal static class Program
{
    /// <summary>Feste Taskleisten-Kennung: Fenster, Verknüpfungen und angeheftete Symbole gehören zu "ZammadDesk".</summary>
    public const string AppUserModelId = "VisionmaxX.ZammadDesk";

    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

    [STAThread]
    static void Main()
    {
        try { SetCurrentProcessExplicitAppUserModelID(AppUserModelId); } catch { }
        ApplicationConfiguration.Initialize();
        var settings = AppSettings.Load();
        Theme.Init(settings.DarkMode);
        var afterLogout = false;

        while (true)
        {
            ITicketService? service = null;
            UserInfo? user = null;
            string? error = null;

            // 1. Gespeicherte Anmeldung verwenden (Token oder WebLogin)
            if (!afterLogout && CredentialStore.Load() is { } saved)
            {
                // Adresse aus den Einstellungen hat Vorrang; die der gespeicherten Anmeldung nur als Rückfall
                if (saved.Url.Length > 0 && settings.HasPlaceholderUrl) settings.ZammadUrl = saved.Url;
                if (saved.Mode == LoginMode.Token)
                    (service, user, error) = TryTokenLogin(settings, saved.Token);
                else if (saved.Mode == LoginMode.Web)
                {
                    // Ist die Zammad-Sitzung noch gültig, schließt sich das Fenster sofort von selbst
                    using var web = new WebLoginForm(settings, clearSession: false);
                    if (web.ShowDialog() == DialogResult.OK) (service, user) = (web.Service, web.User);
                }
            }

            // 2. Sonst Anmeldefenster (Token, WebLogin oder Demo)
            if (service == null || user == null)
            {
                using var login = new LoginForm(settings, error, clearWebSession: afterLogout);
                if (login.ShowDialog() != DialogResult.OK || login.Service == null || login.User == null)
                    return;
                (service, user) = (login.Service, login.User);
            }

            using var main = new MainForm(settings, service, user);
            Application.Run(main);
            if (!main.LogoutRequested) return;
            afterLogout = true;   // Abmelden → gespeicherte Anmeldung + Browser-Sitzung verwerfen
        }
    }

    private static (ITicketService?, UserInfo?, string?) TryTokenLogin(AppSettings settings, string token)
    {
        try
        {
            var svc = new ZammadTicketService(settings);
            var user = Task.Run(() => svc.LoginAsync(token)).GetAwaiter().GetResult();
            return (svc, user, null);
        }
        catch (UnauthorizedAccessException ex)
        {
            CredentialStore.Clear();
            return (null, null, ErrorText.Of(ex));
        }
        catch (Exception ex)
        {
            return (null, null, "Automatische Anmeldung fehlgeschlagen: " + ErrorText.Of(ex));
        }
    }
}
