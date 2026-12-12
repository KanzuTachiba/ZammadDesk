// Deinstallation: entfernt Programm, Verknüpfungen und den Eintrag unter "Apps".
// %AppData%\ZammadDesk (Ordner, Anmeldung, Einstellungen) bleibt erhalten.
using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

static class Uninstall
{
    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        bool elevatedChild = Array.IndexOf(args, "/elevated") >= 0;
        string dir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');

        if (!elevatedChild)
        {
            if (MessageBox.Show("ZammadDesk wirklich deinstallieren?\n\nDeine Ordner und Einstellungen (Benutzerdaten) bleiben erhalten.",
                    "ZammadDesk deinstallieren", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return 1;
            if (!Common.EnsureAppClosed("Deinstallation")) return 1;

            // In einem geschützten Ordner (z. B. Programme) installiert → nur dann Adminrechte anfordern
            bool machineKey = Registry.LocalMachine.OpenSubKey(Common.UninstallKey) != null;
            if (!Common.IsAdmin && (machineKey || !Common.CanWrite(dir)))
            {
                try
                {
                    string copy = Path.Combine(Path.GetTempPath(), "ZammadDesk-Uninstall.exe");
                    File.Copy(Application.ExecutablePath, copy, true);
                    Process p = Process.Start(new ProcessStartInfo(copy, "/elevated \"/dir=" + dir + "\"") { Verb = "runas", UseShellExecute = true });
                    p.WaitForExit();
                    return p.ExitCode;
                }
                catch (System.ComponentModel.Win32Exception) { return 1; }
            }
        }
        foreach (string a in args) if (a.StartsWith("/dir=", StringComparison.OrdinalIgnoreCase)) dir = a.Substring(5).Trim('"');

        try
        {
            Common.DeleteShortcuts();
            Common.DeleteUninstallKeys();
            foreach (string f in new[] { "ZammadDesk.exe", "appsettings.json" })
            {
                string p = Path.Combine(dir, f);
                if (File.Exists(p)) File.Delete(p);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show("Deinstallation fehlgeschlagen:\n" + ex.Message, "ZammadDesk", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 2;
        }

        // Uninstall.exe kann sich nicht selbst löschen → kurz danach per cmd entfernen
        Process.Start(new ProcessStartInfo("cmd.exe",
            "/c ping 127.0.0.1 -n 3 > nul & del /f /q \"" + Path.Combine(dir, "Uninstall.exe") + "\" & rmdir \"" + dir + "\"")
            { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });

        MessageBox.Show("ZammadDesk wurde deinstalliert.", "ZammadDesk", MessageBoxButtons.OK, MessageBoxIcon.Information);
        return 0;
    }
}
