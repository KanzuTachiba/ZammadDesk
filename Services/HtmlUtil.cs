using System.Net;
using System.Text.RegularExpressions;

namespace ZammadDesk.Services;

public static partial class HtmlUtil
{
    public static string ToPlainText(string body, bool isHtml)
    {
        if (!isHtml) return body.Trim();
        var s = BreakTags().Replace(body, "\n");
        s = Tags().Replace(s, "");
        return WebUtility.HtmlDecode(s).Trim();
    }

    /// <summary>Entfernt Skripte/Event-Handler aus Mail-HTML, bevor es angezeigt wird.</summary>
    public static string Sanitize(string html)
    {
        html = ScriptTags().Replace(html, "");
        html = EventAttrs().Replace(html, "");
        return html;
    }

    public static string Encode(string s) => WebUtility.HtmlEncode(s).Replace("\n", "<br>");

    [GeneratedRegex(@"<(br|/p|/div|/li)\s*/?>", RegexOptions.IgnoreCase)] private static partial Regex BreakTags();
    [GeneratedRegex(@"<[^>]+>")] private static partial Regex Tags();
    [GeneratedRegex(@"<(script|iframe|object|embed)[\s\S]*?(</\1>|/>)", RegexOptions.IgnoreCase)] private static partial Regex ScriptTags();
    [GeneratedRegex(@"\son\w+\s*=\s*(""[^""]*""|'[^']*'|[^\s>]+)", RegexOptions.IgnoreCase)] private static partial Regex EventAttrs();
}
