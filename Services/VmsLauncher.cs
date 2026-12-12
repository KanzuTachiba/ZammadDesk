using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ZammadDesk.Services;

/// <summary>
/// Öffnet das VMS (FileMaker) beim Kunden.
/// Variante 1 – Link mit {0}: fmp://server/Datei?script=KundeOeffnen&amp;param={0}. Ein FileMaker-Skript springt zum Kunden.
/// Variante 2 – Link ohne {0} (z. B. fmp://vm-sys3/L_Adr): Der Link öffnet das Layout, danach sucht ZammadDesk per Tastatur:
/// FileMaker nach vorne holen, (optional Strg+F,) ggf. Tab bis zum Kundennummer-Feld, Nummer eintippen, Enter.
/// Bei VisionmaxX öffnet der Link das Layout "Kundensuche" bereits im Suchmodus mit dem Cursor in "Referenz-Nr.".
/// </summary>
public static class VmsLauncher
{
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hWnd, uint flags);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder s, int max);
    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    private delegate bool EnumProc(IntPtr hWnd, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }

    /// <summary>
    /// Merkt sich die aktuelle Mausposition relativ zum FileMaker-Fenster darunter.
    /// Gibt null zurück, wenn die Maus nicht über einem FileMaker-Fenster steht.
    /// </summary>
    public static (Point point, string window)? CaptureClickPoint()
    {
        GetCursorPos(out var p);
        var w = GetAncestor(WindowFromPoint(p), 2 /* GA_ROOT */);
        if (w == IntPtr.Zero || !IsFileMaker(w)) return null;
        GetWindowRect(w, out var r);
        return (new Point(Math.Max(1, p.X - r.Left), Math.Max(1, p.Y - r.Top)), Title(w));
    }

    private static string Title(IntPtr w)
    {
        var sb = new System.Text.StringBuilder(512);
        GetWindowText(w, sb, sb.Capacity);
        return sb.ToString();
    }

    /// <summary>Sichtbares FileMaker-Fenster mit diesem Titel (exakt, sonst Anfang, sonst enthalten).</summary>
    private static IntPtr FindFmWindow(string title)
    {
        var all = new List<(IntPtr h, string t)>();
        EnumWindows((h, _) =>
        {
            if (IsWindowVisible(h) && IsFileMaker(h)) all.Add((h, Title(h)));
            return true;
        }, IntPtr.Zero);
        var m = all.FirstOrDefault(x => string.Equals(x.t, title, StringComparison.OrdinalIgnoreCase));
        if (m.h == IntPtr.Zero) m = all.FirstOrDefault(x => x.t.StartsWith(title, StringComparison.OrdinalIgnoreCase));
        if (m.h == IntPtr.Zero) m = all.FirstOrDefault(x => x.t.Contains(title, StringComparison.OrdinalIgnoreCase));
        return m.h;
    }

    private static async Task<bool> BringToFrontAsync(IntPtr w)
    {
        for (var i = 0; i < 6; i++)
        {
            if (IsIconic(w)) ShowWindow(w, 9);
            keybd_event(0x12, 0, 0, UIntPtr.Zero); keybd_event(0x12, 0, 2, UIntPtr.Zero); // Alt antippen: erlaubt SetForegroundWindow
            SetForegroundWindow(w);
            await Task.Delay(200);
            if (GetForegroundWindow() == w) return true;
        }
        return false;
    }

    /// <summary>
    /// Weg über das VMS-Hauptmenü: Menüfenster suchen (läuft VMS nicht, erst den Link öffnen und auf das Menü warten),
    /// nach vorne holen, auf "Suchen nach Kundennr." klicken. Es wird kein Link geöffnet, wenn das Menü schon offen ist –
    /// sonst holt FileMaker zuerst die Kundentabelle nach vorne.
    /// </summary>
    private static async Task<IntPtr> OpenViaMenuAsync(AppSettings settings, string tpl)
    {
        var title = settings.VmsClickWindow.Length > 0 ? settings.VmsClickWindow : "L_Menü";
        var menu = FindFmWindow(title);
        if (menu == IntPtr.Zero)
        {
            Process.Start(new ProcessStartInfo(tpl) { UseShellExecute = true });
            var sw = Stopwatch.StartNew();
            while (menu == IntPtr.Zero && sw.ElapsedMilliseconds < 30000) { await Task.Delay(300); menu = FindFmWindow(title); }
            if (menu == IntPtr.Zero)
                throw new InvalidOperationException($"Das VMS-Fenster „{title}“ ist nach 30 Sekunden nicht erschienen. Die Kundennummer liegt in der Zwischenablage.");
            await Task.Delay(2000 + settings.VmsDelayMs);
        }
        if (!await BringToFrontAsync(menu))
            throw new InvalidOperationException($"Das VMS-Fenster „{title}“ ließ sich nicht nach vorne holen. Die Kundennummer liegt in der Zwischenablage.");
        await Task.Delay(250);
        Click(menu, settings.VmsClickX, settings.VmsClickY);
        await Task.Delay(Math.Max(500, settings.VmsDelayMs));
        var fg = GetForegroundWindow();
        if (!IsFileMaker(fg))
            throw new InvalidOperationException("Nach dem Klick ist VMS nicht mehr vorne. Die Kundennummer liegt in der Zwischenablage.");
        return fg;
    }

    private static bool IsFileMaker(IntPtr w)
    {
        GetWindowThreadProcessId(w, out var pid);
        try { using var pr = Process.GetProcessById((int)pid); return pr.ProcessName.StartsWith("FileMaker", StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }

    private static void Click(IntPtr wnd, int x, int y)
    {
        GetWindowRect(wnd, out var r);
        GetCursorPos(out var old);
        SetCursorPos(r.Left + x, r.Top + y);
        mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero); // links drücken
        mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero); // loslassen
        Thread.Sleep(50);
        SetCursorPos(old.X, old.Y);
    }

    public static async Task OpenCustomerAsync(AppSettings settings, string customerNumber)
    {
        var nr = customerNumber.Trim();
        var tpl = settings.VmsUrlTemplate.Trim();
        if (tpl.Contains("{0}"))
        {
            Process.Start(new ProcessStartInfo(string.Format(tpl, Uri.EscapeDataString(nr))) { UseShellExecute = true });
            return;
        }

        // Kundennummer zusätzlich in die Zwischenablage – falls die Suche mal nicht greift, reicht Strg+V
        try { Clipboard.SetText(nr); } catch { }
        if (settings.HasVmsClick)
        {
            await OpenViaMenuAsync(settings, tpl);
            await TypeAsync(settings, nr);
            return;
        }
        Process.Start(new ProcessStartInfo(tpl) { UseShellExecute = true });

        // Warten, bis FileMaker im Vordergrund ist (max. 20 s, beim ersten Start dauert es länger)
        var sw = Stopwatch.StartNew();
        var fmWasRunning = FileMakerWindow() != IntPtr.Zero;
        IntPtr wnd = IntPtr.Zero;
        while (sw.ElapsedMilliseconds < 20000)
        {
            await Task.Delay(250);
            wnd = FileMakerWindow();
            if (wnd == IntPtr.Zero) continue;
            if (IsForeground(wnd)) break;
            if (IsIconic(wnd)) ShowWindow(wnd, 9);
            SetForegroundWindow(wnd);
        }
        if (wnd == IntPtr.Zero)
            throw new InvalidOperationException("FileMaker ist nach 20 Sekunden nicht erschienen. Die Kundennummer liegt in der Zwischenablage.");

        // Layout laden lassen (beim Kaltstart deutlich länger)
        await Task.Delay(Math.Max(300, settings.VmsDelayMs) + (fmWasRunning ? 0 : 3000));
        if (!IsForeground(wnd)) { SetForegroundWindow(wnd); await Task.Delay(300); }
        if (!IsForeground(wnd))
            throw new InvalidOperationException("FileMaker ließ sich nicht nach vorne holen, die Suche wurde nicht eingetippt. Die Kundennummer liegt in der Zwischenablage (ins Feld Referenz-Nr. einfügen, Enter).");

        await TypeAsync(settings, nr);
    }

    private static async Task TypeAsync(AppSettings settings, string nr)
    {
        if (settings.VmsUseFind) { SendKeys.SendWait("^f"); await Task.Delay(600); }
        for (var i = 0; i < settings.VmsSearchTabs; i++) { SendKeys.SendWait("{TAB}"); await Task.Delay(80); }
        SendKeys.SendWait(Escape(nr));
        await Task.Delay(150);
        SendKeys.SendWait("{ENTER}");
        if (settings.VmsAfterKeys.Length > 0)
        {
            await Task.Delay(Math.Max(800, settings.VmsDelayMs));
            SendKeys.SendWait(settings.VmsAfterKeys);
        }
    }

    private static bool IsForeground(IntPtr wnd)
    {
        var fg = GetForegroundWindow();
        if (fg == wnd) return true;
        GetWindowThreadProcessId(fg, out var a);
        GetWindowThreadProcessId(wnd, out var b);
        return a != 0 && a == b;
    }

    private static IntPtr FileMakerWindow()
    {
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.ProcessName.StartsWith("FileMaker", StringComparison.OrdinalIgnoreCase) && p.MainWindowHandle != IntPtr.Zero)
                    return p.MainWindowHandle;
            }
            catch { }
            finally { p.Dispose(); }
        }
        return IntPtr.Zero;
    }

    /// <summary>Sonderzeichen für SendKeys maskieren.</summary>
    private static string Escape(string s) =>
        string.Concat(s.Select(c => "+^%~(){}[]".Contains(c) ? "{" + c + "}" : c.ToString()));
}
