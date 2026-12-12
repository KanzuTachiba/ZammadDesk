using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ZammadDesk.UI;

/// <summary>
/// Hell/Dunkel-Design. Apply() färbt ein Fenster samt aller Steuerelemente um und merkt sich die
/// ursprünglichen Farben, damit man jederzeit wieder auf hell zurückschalten kann.
/// </summary>
public static class Theme
{
    public static bool Dark { get; private set; }

    // ---- Grundfarben ----
    public static Color Back => Dark ? Color.FromArgb(32, 32, 32) : SystemColors.Control;
    public static Color Surface => Dark ? Color.FromArgb(43, 43, 43) : Color.White;
    public static Color Window => Dark ? Color.FromArgb(43, 43, 43) : SystemColors.Window;
    public static Color Text => Dark ? Color.FromArgb(232, 232, 232) : SystemColors.ControlText;
    public static Color SubText => Dark ? Color.FromArgb(160, 160, 160) : Color.DimGray;
    public static Color Border => Dark ? Color.FromArgb(70, 70, 70) : Color.Gainsboro;
    public static Color Hover => Dark ? Color.FromArgb(55, 55, 58) : Color.FromArgb(240, 244, 250);
    public static Color Selected => Dark ? Color.FromArgb(38, 79, 120) : Color.FromArgb(205, 225, 255);
    public static Color SelectedSoft => Dark ? Color.FromArgb(45, 60, 80) : Color.FromArgb(225, 235, 250);

    // ---- Markierungen ----
    public static Color DueRow => Dark ? Color.FromArgb(95, 35, 35) : Color.FromArgb(255, 230, 230);
    public static Color TodayRow => Dark ? Color.FromArgb(90, 60, 25) : Color.FromArgb(255, 243, 224);
    public static Color NewText => Dark ? Color.FromArgb(110, 170, 255) : Color.FromArgb(0, 90, 170);
    public static Color DueBack => Dark ? Color.FromArgb(95, 35, 35) : Color.FromArgb(255, 215, 215);
    public static Color DueFore => Dark ? Color.FromArgb(255, 140, 140) : Color.FromArgb(170, 0, 0);
    public static Color MissingField => Dark ? Color.FromArgb(70, 62, 25) : Color.FromArgb(255, 248, 220);
    public static Color TabSelected => Dark ? Color.FromArgb(43, 43, 43) : Color.White;
    public static Color TabNormal => Dark ? Color.FromArgb(32, 32, 32) : Color.FromArgb(235, 237, 240);

    public static event Action? Changed;

    public static void Set(bool dark)
    {
        if (Dark == dark) return;
        Dark = dark;
        ToolStripManager.Renderer = dark ? new DarkRenderer() : new ToolStripProfessionalRenderer();
        foreach (Form f in Application.OpenForms) Apply(f);
        Changed?.Invoke();
    }

    /// <summary>Beim Start aufrufen (vor dem ersten Fenster).</summary>
    public static void Init(bool dark)
    {
        Dark = dark;
        if (dark) ToolStripManager.Renderer = new DarkRenderer();
    }

    // ---- Umfärben ----
    private sealed class Orig { public Color Back, Fore; public FlatStyle? Flat; public Color? FlatBorder; public bool WasDark, DisabledHook, BackSet, ForeSet, UseVisBack; public BorderStyle? Border; }

    // Nur explizit gesetzte Farben merken – geerbte (vom Elternelement) beim Zurückschalten wieder erben lassen,
    // sonst bleibt nach Dunkel→Hell alles dunkel, was beim ersten Umfärben schon dunkel geerbt hatte.
    private static readonly System.Reflection.MethodInfo? ShouldSerBack =
        typeof(Control).GetMethod("ShouldSerializeBackColor", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
    private static readonly System.Reflection.MethodInfo? ShouldSerFore =
        typeof(Control).GetMethod("ShouldSerializeForeColor", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
    private static bool IsSet(System.Reflection.MethodInfo? m, Control c)
    {
        try { return m == null || (bool)m.Invoke(c, null)!; } catch { return true; }
    }
    private static readonly ConditionalWeakTable<Control, Orig> Originals = new();

    private static Icon? _appIcon;
    /// <summary>App-Logo (Taskleiste, Fenster, Infobereich).</summary>
    public static Icon? AppIcon
    {
        get
        {
            if (_appIcon != null) return _appIcon;
            try
            {
                using var s = typeof(Theme).Assembly.GetManifestResourceStream("ZammadDesk.app.ico");
                if (s != null) _appIcon = new Icon(s);
            }
            catch { }
            return _appIcon;
        }
    }

    public static void Apply(Control root)
    {
        if (root is Form f) { DarkTitleBar(f); if (AppIcon is { } ic && f.Icon != ic) f.Icon = ic; }
        ApplyOne(root);
        foreach (Control c in root.Controls) Apply(c);
        // Steuerelemente, die später dazukommen (z. B. neue Tabs), ebenfalls umfärben
        root.ControlAdded -= OnControlAdded;
        root.ControlAdded += OnControlAdded;
    }

    private static void OnControlAdded(object? sender, ControlEventArgs e) { if (e.Control != null) Apply(e.Control); }

    private static void ApplyOne(Control c)
    {
        if (!Originals.TryGetValue(c, out var o))
        {
            o = new Orig { Back = c.BackColor, Fore = c.ForeColor, BackSet = IsSet(ShouldSerBack, c), ForeSet = IsSet(ShouldSerFore, c) };
            if (c is ButtonBase b) { o.Flat = b.FlatStyle; o.FlatBorder = b.FlatAppearance.BorderColor; o.UseVisBack = b.UseVisualStyleBackColor; }
            if (c is TextBox tb0) o.Border = tb0.BorderStyle;
            Originals.Add(c, o);
        }

        if (c is ThemedDateTimePicker dp) dp.SetDark(Dark);
        if (!Dark)
        {
            if (o.BackSet) c.BackColor = o.Back; else c.ResetBackColor();
            if (o.ForeSet) c.ForeColor = o.Fore; else c.ResetForeColor();
            if (c is ButtonBase b && o.Flat is { } fs)
            {
                b.FlatStyle = fs;
                if (o.FlatBorder is { } fb) b.FlatAppearance.BorderColor = fb;
                if (o.UseVisBack) b.UseVisualStyleBackColor = true;
            }
            if (c is TextBox tbl && o.Border is { } bs) tbl.BorderStyle = bs;
            if (c is ComboBox cbl && o.WasDark) cbl.FlatStyle = FlatStyle.Standard;
            if (o.WasDark) { SetNativeTheme(c, false); o.WasDark = false; }
            return;
        }

        if (IsNeutralLight(o.Back))
            c.BackColor = c is TextBoxBase or ListBox or ListView or TreeView or ComboBox || o.Back.GetBrightness() > 0.97f ? Surface : Back;
        if (IsDarkText(o.Fore)) c.ForeColor = Text;
        else if (IsGrayText(o.Fore)) c.ForeColor = SubText;

        if (c is Button btn)
        {
            btn.FlatStyle = FlatStyle.Flat;
            if (o.Flat != FlatStyle.Flat || btn.FlatAppearance.BorderSize > 0) btn.FlatAppearance.BorderColor = Border;
            if (IsNeutralLight(o.Back) || o.Back == SystemColors.Control) btn.BackColor = Color.FromArgb(50, 50, 52);
            if (!o.DisabledHook) { btn.Paint += PaintDisabledButton; btn.EnabledChanged += (s, _) => ((Control)s!).Invalidate(); o.DisabledHook = true; }
        }
        if (c is ComboBox cb) cb.FlatStyle = FlatStyle.Flat;   // sonst ignoriert die Auswahlliste die Farben
        if (c is TextBox tbd && tbd.BorderStyle == BorderStyle.Fixed3D) tbd.BorderStyle = BorderStyle.FixedSingle;   // keine helle 3D-Kante
        SetNativeTheme(c, true);
        o.WasDark = true;
    }

    /// <summary>Deaktivierte Knöpfe zeichnet Windows im Darkmode fast schwarz auf grau → selbst lesbar nachzeichnen.</summary>
    private static void PaintDisabledButton(object? sender, PaintEventArgs e)
    {
        if (!Dark || sender is not Button b || b.Enabled) return;
        var r = b.ClientRectangle;
        using (var bg = new SolidBrush(Color.FromArgb(40, 40, 42))) e.Graphics.FillRectangle(bg, r);
        using (var pen = new Pen(Color.FromArgb(62, 62, 64))) e.Graphics.DrawRectangle(pen, 0, 0, r.Width - 1, r.Height - 1);
        TextRenderer.DrawText(e.Graphics, b.Text, b.Font, r, Color.FromArgb(150, 150, 150),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
    }

    private static bool IsNeutralLight(Color c) =>
        c.IsEmpty || c == Color.Transparent || (c.GetBrightness() > 0.85f && c.GetSaturation() < 0.35f) || c == SystemColors.Control;
    private static bool IsDarkText(Color c) => c.GetBrightness() < 0.3f;
    private static bool IsGrayText(Color c) => c.GetSaturation() < 0.15f && c.GetBrightness() is >= 0.3f and <= 0.8f;

    // ---- Windows-eigene Teile: Titelleiste, Bildlaufleisten, Spaltenköpfe ----
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(IntPtr hwnd, string? app, string? idList);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);

    public static void DarkTitleBar(Form f)
    {
        void Do()
        {
            int v = Dark ? 1 : 0;
            DwmSetWindowAttribute(f.Handle, 20, ref v, sizeof(int));   // DWMWA_USE_IMMERSIVE_DARK_MODE
        }
        if (f.IsHandleCreated) Do(); else f.HandleCreated += (_, _) => Do();
    }

    private static void SetNativeTheme(Control c, bool dark)
    {
        if (c is not (TreeView or ListView or TextBoxBase or ListBox or ComboBox or ScrollableControl { AutoScroll: true })) return;
        void Do()
        {
            if (c is ListView)
            {
                SetWindowTheme(c.Handle, dark ? "DarkMode_ItemsView" : "Explorer", null);   // gut lesbare Gruppenüberschriften
                var header = SendMessage(c.Handle, 0x101F /* LVM_GETHEADER */, IntPtr.Zero, IntPtr.Zero);
                if (header != IntPtr.Zero) SetWindowTheme(header, dark ? "DarkMode_ItemsView" : "Explorer", null);
            }
            else if (c is ComboBox) SetWindowTheme(c.Handle, dark ? "DarkMode_CFD" : "Explorer", null);
            else SetWindowTheme(c.Handle, dark ? "DarkMode_Explorer" : "Explorer", null);
        }
        if (c.IsHandleCreated) Do(); else c.HandleCreated += (_, _) => Do();
    }

    // ---- Werkzeugleisten / Kontextmenüs ----
    private sealed class DarkRenderer : ToolStripProfessionalRenderer
    {
        public DarkRenderer() : base(new DarkColors()) { RoundedEdges = false; }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? (IsGrayText(e.Item.ForeColor) ? SubText : Text) : Color.Gray;
            base.OnRenderItemText(e);
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Text; base.OnRenderArrow(e); }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (e.ToolStrip is ToolStripDropDown) base.OnRenderToolStripBorder(e);   // nur Menüs bekommen einen Rand
        }
        protected override void OnRenderStatusStripSizingGrip(ToolStripRenderEventArgs e) { }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            if (e.ToolStrip is ToolStripDropDown) { base.OnRenderToolStripBackground(e); return; }
            using var b = new SolidBrush(Color.FromArgb(32, 32, 32));
            e.Graphics.FillRectangle(b, e.AffectedBounds);   // flächig dunkel, ohne helle Kante
        }
    }

    private sealed class DarkColors : ProfessionalColorTable
    {
        private static readonly Color B = Color.FromArgb(32, 32, 32), M = Color.FromArgb(45, 45, 48), H = Color.FromArgb(62, 62, 66), L = Color.FromArgb(70, 70, 70);
        public override Color ToolStripGradientBegin => B;
        public override Color ToolStripGradientMiddle => B;
        public override Color ToolStripGradientEnd => B;
        public override Color ToolStripBorder => B;
        public override Color StatusStripGradientBegin => B;
        public override Color StatusStripGradientEnd => B;
        public override Color StatusStripBorder => B;
        public override Color ToolStripDropDownBackground => M;
        public override Color ImageMarginGradientBegin => M;
        public override Color ImageMarginGradientMiddle => M;
        public override Color ImageMarginGradientEnd => M;
        public override Color MenuBorder => L;
        public override Color MenuItemBorder => H;
        public override Color MenuItemSelected => H;
        public override Color MenuItemSelectedGradientBegin => H;
        public override Color MenuItemSelectedGradientEnd => H;
        public override Color ButtonSelectedHighlight => H;
        public override Color ButtonSelectedGradientBegin => H;
        public override Color ButtonSelectedGradientMiddle => H;
        public override Color ButtonSelectedGradientEnd => H;
        public override Color ButtonSelectedBorder => L;
        public override Color ButtonPressedGradientBegin => L;
        public override Color ButtonPressedGradientMiddle => L;
        public override Color ButtonPressedGradientEnd => L;
        public override Color ButtonCheckedGradientBegin => Color.FromArgb(38, 79, 120);
        public override Color ButtonCheckedGradientMiddle => Color.FromArgb(38, 79, 120);
        public override Color ButtonCheckedGradientEnd => Color.FromArgb(38, 79, 120);
        public override Color SeparatorDark => L;
        public override Color SeparatorLight => L;
    }
}
