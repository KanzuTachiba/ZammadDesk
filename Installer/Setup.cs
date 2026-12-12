// ZammadDesk-Setup: läuft ohne Adminrechte. Nur wenn der gewählte Zielordner geschützt ist (z. B. C:\Program Files),
// startet es sich einmal mit UAC-Abfrage neu. Benutzerdaten (Ordner, Anmeldung, Einstellungen) werden nicht angefasst.
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;

static class Setup
{
    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        bool elevatedChild = Array.IndexOf(args, "/elevated") >= 0;   // vom Setup selbst mit Adminrechten gestartet
        bool silent = elevatedChild || Array.IndexOf(args, "/silent") >= 0;
        string version = ReadVersion();
        string existing = Common.ExistingInstallDir;
        string dir = existing ?? Common.DefaultInstallDir;
        foreach (string a in args) if (a.StartsWith("/dir=", StringComparison.OrdinalIgnoreCase)) dir = a.Substring(5).Trim('"');

        if (!silent)
        {
            using (SetupForm f = new SetupForm(dir, existing != null, version))
            {
                if (f.ShowDialog() != DialogResult.OK) return 1;
                dir = f.InstallDir;
            }
        }
        bool update = File.Exists(Path.Combine(dir, "ZammadDesk.exe"));

        if (!elevatedChild && !Common.EnsureAppClosed("Installation")) return 1;

        // Geschützter Ordner und keine Adminrechte → nur dafür mit UAC neu starten
        if (!Common.IsAdmin && !Common.CanWrite(dir))
        {
            int code;
            try
            {
                Process p = Process.Start(new ProcessStartInfo(Application.ExecutablePath, "/elevated \"/dir=" + dir + "\"") { Verb = "runas", UseShellExecute = true });
                p.WaitForExit();
                code = p.ExitCode;
            }
            catch (Win32Exception)
            {
                MessageBox.Show("Für den Ordner\n" + dir + "\nwerden Adminrechte benötigt.\n\nBitte das Setup erneut starten und einen anderen Ordner wählen, z. B. in deinem Benutzerordner.",
                    "ZammadDesk Setup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return 1;
            }
            if (code != 0) return code;
            AskStart(dir, update, silent);
            return 0;
        }

        try
        {
            Install(dir, existing, version);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Installation fehlgeschlagen:\n" + ex.Message, "ZammadDesk Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 2;
        }

        // Das Programm nicht aus dem Admin-Prozess starten – das übernimmt das normale Setup
        if (!elevatedChild) AskStart(dir, update, silent);
        return 0;
    }

    static void AskStart(string dir, bool update, bool silent)
    {
        if (silent) return;
        if (MessageBox.Show((update ? "ZammadDesk wurde aktualisiert." : "ZammadDesk wurde installiert.") + "\n\nJetzt starten?",
                "ZammadDesk Setup", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
            Common.StartViaShortcut(Path.Combine(dir, "ZammadDesk.exe"), dir);
    }

    static void Install(string dir, string existing, string version)
    {
        bool machine = Common.IsAdmin;   // mit Adminrechten: für alle Benutzer, sonst nur für mich
        Directory.CreateDirectory(dir);
        if (existing != null && !string.Equals(Path.GetFullPath(existing).TrimEnd('\\'), Path.GetFullPath(dir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            RemoveOldInstall(existing);
        Extract("ZammadDesk.exe", Path.Combine(dir, "ZammadDesk.exe"));
        Extract("appsettings.json", Path.Combine(dir, "appsettings.json"));
        Extract("Uninstall.exe", Path.Combine(dir, "Uninstall.exe"));

        string exe = Path.Combine(dir, "ZammadDesk.exe");
        // alte Verknüpfungen (andere Variante / Entwicklerversion) entfernen, sonst gibt es zwei Symbole
        Common.DeleteShortcuts();
        Common.CreateShortcut(Common.DesktopLink(machine), exe, dir);
        Common.CreateShortcut(Common.StartMenuLink(machine), exe, dir);

        Common.DeleteUninstallKeys();
        using (RegistryKey k = (machine ? Registry.LocalMachine : Registry.CurrentUser).CreateSubKey(Common.UninstallKey))
        {
            k.SetValue("DisplayName", "ZammadDesk");
            k.SetValue("DisplayIcon", exe + ",0");
            k.SetValue("DisplayVersion", version);
            k.SetValue("Publisher", "VisionmaxX");
            k.SetValue("InstallLocation", dir);
            k.SetValue("UninstallString", "\"" + Path.Combine(dir, "Uninstall.exe") + "\"");
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            k.SetValue("EstimatedSize", (int)(new FileInfo(exe).Length / 1024), RegistryValueKind.DWord);
            k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
        }
    }

    static void RemoveOldInstall(string old)
    {
        foreach (string f in new[] { "ZammadDesk.exe", "appsettings.json", "Uninstall.exe" })
        {
            try { string p = Path.Combine(old, f); if (File.Exists(p)) File.Delete(p); } catch { }
        }
        try { Directory.Delete(old, false); } catch { }
    }

    static string ReadVersion()
    {
        Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("version.txt");
        if (s == null) return "";
        using (StreamReader r = new StreamReader(s)) return r.ReadToEnd().Trim();
    }

    static void Extract(string resource, string target)
    {
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
        {
            if (s == null) throw new InvalidOperationException("Datei fehlt im Setup: " + resource);
            string tmp = target + ".neu";
            using (FileStream f = File.Create(tmp)) s.CopyTo(f);
            if (File.Exists(target)) File.Delete(target);
            File.Move(tmp, target);
        }
    }
}

/// <summary>Startfenster: Zielordner wählen (Standard: Programme).</summary>
sealed class SetupForm : Form
{
    readonly TextBox _dir = new TextBox();
    public string InstallDir { get { return _dir.Text.Trim(); } }

    public SetupForm(string dir, bool update, string version)
    {
        Text = "ZammadDesk Setup";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5f);
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        TableLayoutPanel g = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Padding = new Padding(16) };
        Label title = new Label { Text = (update ? "ZammadDesk aktualisieren" : "ZammadDesk installieren"), AutoSize = true, Font = new Font("Segoe UI", 13f, FontStyle.Bold), Margin = new Padding(3, 0, 3, 2) };
        g.Controls.Add(title, 0, 0); g.SetColumnSpan(title, 2);
        Label ver = new Label { Text = version.Length > 0 ? "Version " + version : "", AutoSize = true, ForeColor = Color.Gray, Margin = new Padding(3, 0, 3, 14) };
        g.Controls.Add(ver, 0, 1); g.SetColumnSpan(ver, 2);
        Label l = new Label { Text = "Installieren nach:", AutoSize = true };
        g.Controls.Add(l, 0, 2); g.SetColumnSpan(l, 2);
        _dir.Text = dir; _dir.Width = 420;
        g.Controls.Add(_dir, 0, 3);
        Button browse = new Button { Text = "Durchsuchen …", AutoSize = true, Margin = new Padding(3, 1, 3, 3) };
        browse.Click += delegate
        {
            using (FolderBrowserDialog fb = new FolderBrowserDialog { Description = "Zielordner für ZammadDesk", SelectedPath = Directory.Exists(_dir.Text) ? _dir.Text : "" })
            {
                if (fb.ShowDialog(this) != DialogResult.OK) return;
                string p = fb.SelectedPath;
                _dir.Text = p.TrimEnd('\\').EndsWith("ZammadDesk", StringComparison.OrdinalIgnoreCase) ? p : Path.Combine(p, "ZammadDesk");
            }
        };
        g.Controls.Add(browse, 1, 3);
        Label hint = new Label { Text = "Es werden Verknüpfungen auf dem Desktop und im Startmenü angelegt.\nFür geschützte Ordner wie „Programme“ fragt Windows nach Adminrechten.", AutoSize = true, ForeColor = Color.Gray, Margin = new Padding(3, 8, 3, 3) };
        g.Controls.Add(hint, 0, 4); g.SetColumnSpan(hint, 2);

        FlowLayoutPanel buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 14, 0, 0) };
        Button cancel = new Button { Text = "Abbrechen", AutoSize = true, DialogResult = DialogResult.Cancel };
        Button ok = new Button { Text = update ? "Aktualisieren" : "Installieren", AutoSize = true };
        ok.Click += delegate
        {
            string p = InstallDir;
            bool valid = false;
            try { valid = p.Length > 3 && Path.IsPathRooted(p) && Path.GetFullPath(p) == p.TrimEnd('\\'); } catch { }
            if (!valid) { MessageBox.Show(this, "Bitte einen gültigen Zielordner angeben, z. B. C:\\Programme\\ZammadDesk.", Text); return; }
            DialogResult = DialogResult.OK; Close();
        };
        buttons.Controls.Add(cancel); buttons.Controls.Add(ok);
        g.Controls.Add(buttons, 0, 5); g.SetColumnSpan(buttons, 2);
        Controls.Add(g);
        AcceptButton = ok; CancelButton = cancel;
    }
}
