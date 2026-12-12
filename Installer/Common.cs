// Gemeinsamer Code für Setup und Deinstallation (C# 5, wird mit dem csc.exe aus .NET Framework 4 gebaut).
using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

static class Common
{
    public const string AppName = "ZammadDesk";
    public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ZammadDesk";

    public static string DefaultInstallDir
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), AppName); }
    }

    /// <summary>Bisheriger Installationsort (für Updates), sonst null.</summary>
    public static string ExistingInstallDir
    {
        get { return ReadLocation(Registry.LocalMachine) ?? ReadLocation(Registry.CurrentUser); }
    }

    static string ReadLocation(RegistryKey root)
    {
        try
        {
            using (RegistryKey k = root.OpenSubKey(UninstallKey))
            {
                string v = k == null ? null : k.GetValue("InstallLocation") as string;
                return string.IsNullOrEmpty(v) ? null : v;
            }
        }
        catch { return null; }
    }

    public static void DeleteUninstallKeys()
    {
        try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); } catch { }
        if (IsAdmin) { try { Registry.LocalMachine.DeleteSubKeyTree(UninstallKey, false); } catch { } }
    }

    public static bool IsAdmin
    {
        get
        {
            System.Security.Principal.WindowsPrincipal p = new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent());
            return p.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
    }

    /// <summary>Darf ich in diesen Ordner schreiben (bzw. ihn anlegen)? Probiert es einfach aus.</summary>
    public static bool CanWrite(string dir)
    {
        string probeDir = dir;
        while (!Directory.Exists(probeDir))
        {
            string parent = Path.GetDirectoryName(probeDir);
            if (string.IsNullOrEmpty(parent)) return false;
            probeDir = parent;
        }
        try
        {
            string f = Path.Combine(probeDir, "zd-test-" + Guid.NewGuid().ToString("N") + ".tmp");
            using (File.Create(f, 1, FileOptions.DeleteOnClose)) { }
            string exe = Path.Combine(dir, "ZammadDesk.exe");
            if (File.Exists(exe)) using (File.Open(exe, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite)) { }
            return true;
        }
        catch { return false; }
    }

    // Verknüpfungen: mit Adminrechten für alle Benutzer, sonst nur für den eigenen Benutzer
    public static string DesktopLink(bool machine)
    {
        return Path.Combine(Environment.GetFolderPath(machine ? Environment.SpecialFolder.CommonDesktopDirectory : Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk");
    }
    public static string StartMenuLink(bool machine)
    {
        return Path.Combine(Environment.GetFolderPath(machine ? Environment.SpecialFolder.CommonPrograms : Environment.SpecialFolder.Programs), AppName + ".lnk");
    }

    /// <summary>Alle ZammadDesk-Verknüpfungen entfernen, die ich löschen darf.</summary>
    public static void DeleteShortcuts()
    {
        foreach (bool m in new[] { false, true })
            foreach (string p in new[] { DesktopLink(m), StartMenuLink(m) })
                try { if (File.Exists(p)) File.Delete(p); } catch { }
    }

    /// <summary>Wartet, bis ZammadDesk nicht mehr läuft (fragt den Benutzer).</summary>
    public static bool EnsureAppClosed(string action)
    {
        while (true)
        {
            Process[] running = Process.GetProcessesByName(AppName);
            if (running.Length == 0) return true;
            DialogResult r = MessageBox.Show(
                "ZammadDesk läuft noch.\n\nBitte das Programm schließen und dann auf \"Wiederholen\" klicken.\n" +
                "Mit \"Ignorieren\" wird ZammadDesk für die " + action + " beendet.",
                AppName, MessageBoxButtons.AbortRetryIgnore, MessageBoxIcon.Warning);
            if (r == DialogResult.Abort) return false;
            if (r == DialogResult.Ignore)
            {
                foreach (Process p in running)
                {
                    try { p.CloseMainWindow(); if (!p.WaitForExit(8000)) p.Kill(); } catch { }
                }
                System.Threading.Thread.Sleep(500);
            }
        }
    }

    public static void CreateShortcut(string linkPath, string target, string workDir)
    {
        Type t = Type.GetTypeFromProgID("WScript.Shell");
        object shell = Activator.CreateInstance(t);
        object lnk = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { linkPath });
        Type lt = lnk.GetType();
        lt.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, lnk, new object[] { target });
        lt.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, lnk, new object[] { workDir });
        lt.InvokeMember("IconLocation", System.Reflection.BindingFlags.SetProperty, null, lnk, new object[] { target + ",0" });
        lt.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, lnk, null);
        try { ShellLinkId.SetAppId(linkPath, AppUserModelId); } catch { }
    }

    /// <summary>Gleiche Kennung wie in ZammadDesk (Program.AppUserModelId) → Taskleiste ordnet alles ZammadDesk zu.</summary>
    public const string AppUserModelId = "VisionmaxX.ZammadDesk";

    /// <summary>ZammadDesk wie per Doppelklick auf die Verknüpfung starten (nie aus dem Setup-Prozess heraus).</summary>
    public static void StartViaShortcut(string exe, string dir)
    {
        foreach (bool m in new[] { false, true })
        {
            string lnk = StartMenuLink(m);
            if (File.Exists(lnk)) { Process.Start("explorer.exe", "\"" + lnk + "\""); return; }
        }
        Process.Start("explorer.exe", "\"" + exe + "\"");
    }
}

/// <summary>Setzt System.AppUserModel.ID an einer .lnk-Datei.</summary>
static class ShellLinkId
{
    [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("00021401-0000-0000-C000-000000000046")]
    class CShellLink { }

    [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("0000010b-0000-0000-C000-000000000046"),
     System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
    interface IPersistFile
    {
        void GetClassID(out Guid pClassID);
        [System.Runtime.InteropServices.PreserveSig] int IsDirty();
        void Load([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
        void Save([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string pszFileName, bool fRemember);
        void SaveCompleted([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string pszFileName);
        void GetCurFile(out IntPtr ppszFileName);
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 4)]
    struct PROPERTYKEY { public Guid fmtid; public uint pid; }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
    struct PROPVARIANT
    {
        [System.Runtime.InteropServices.FieldOffset(0)] public ushort vt;
        [System.Runtime.InteropServices.FieldOffset(8)] public IntPtr p;
        [System.Runtime.InteropServices.FieldOffset(16)] public IntPtr p2;
    }

    [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),
     System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        void GetCount(out uint cProps);
        void GetAt(uint iProp, out PROPERTYKEY pkey);
        void GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
        void SetValue(ref PROPERTYKEY key, ref PROPVARIANT pv);
        void Commit();
    }

    public static void SetAppId(string lnkPath, string appId)
    {
        object link = new CShellLink();
        try
        {
            ((IPersistFile)link).Load(lnkPath, 2 /* STGM_READWRITE */);
            PROPERTYKEY key = new PROPERTYKEY { fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), pid = 5 };
            PROPVARIANT pv = new PROPVARIANT { vt = 31 /* VT_LPWSTR */, p = System.Runtime.InteropServices.Marshal.StringToCoTaskMemUni(appId) };
            try
            {
                IPropertyStore store = (IPropertyStore)link;
                store.SetValue(ref key, ref pv);
                store.Commit();
            }
            finally { System.Runtime.InteropServices.Marshal.FreeCoTaskMem(pv.p); }
            ((IPersistFile)link).Save(lnkPath, true);
        }
        finally { System.Runtime.InteropServices.Marshal.ReleaseComObject(link); }
    }
}
