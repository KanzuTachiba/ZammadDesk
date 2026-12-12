using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ZammadDesk.Services;

public enum LoginMode { None, Token, Web }

/// <summary>
/// Merkt sich pro Windows-Benutzer, wie zuletzt angemeldet wurde:
/// - Token: Adresse + Token (Token mit Windows DPAPI verschlüsselt, nur derselbe Windows-Benutzer
///   auf demselben PC kann ihn entschlüsseln)
/// - Web: nur Adresse; die Sitzung selbst liegt im Browser-Profil (%AppData%\ZammadDesk\WebView2)
/// </summary>
public static class CredentialStore
{
    private sealed class Data
    {
        public LoginMode Mode { get; set; }
        public string Url { get; set; } = "";
        public string ProtectedToken { get; set; } = "";
    }

    public sealed record Saved(LoginMode Mode, string Url, string Token);

    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("ZammadDesk.Token.v1");

    private static string FilePath
    {
        get
        {
            var dir = AppPaths.DataDir;
            return Path.Combine(dir, "zugang.json");
        }
    }

    public static Saved? Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            var d = JsonSerializer.Deserialize<Data>(File.ReadAllText(FilePath));
            if (d == null) return null;
            // ältere Dateien ohne Mode, aber mit Token → Token-Anmeldung
            if (d.Mode == LoginMode.None && d.ProtectedToken.Length > 0) d.Mode = LoginMode.Token;

            var token = "";
            if (d.Mode == LoginMode.Token)
            {
                if (d.ProtectedToken.Length == 0) return null;
                var plain = ProtectedData.Unprotect(Convert.FromBase64String(d.ProtectedToken), Entropy, DataProtectionScope.CurrentUser);
                token = Encoding.UTF8.GetString(plain);
            }
            return d.Mode == LoginMode.None ? null : new Saved(d.Mode, d.Url, token);
        }
        catch
        {
            return null;   // beschädigt oder von anderem Benutzer → neu anmelden
        }
    }

    public static void SaveToken(string url, string token)
    {
        var enc = ProtectedData.Protect(Encoding.UTF8.GetBytes(token), Entropy, DataProtectionScope.CurrentUser);
        Write(new Data { Mode = LoginMode.Token, Url = url, ProtectedToken = Convert.ToBase64String(enc) });
    }

    public static void SaveWeb(string url) => Write(new Data { Mode = LoginMode.Web, Url = url });

    public static void Clear()
    {
        if (File.Exists(FilePath)) File.Delete(FilePath);
    }

    private static void Write(Data d) => File.WriteAllText(FilePath, JsonSerializer.Serialize(d));
}
