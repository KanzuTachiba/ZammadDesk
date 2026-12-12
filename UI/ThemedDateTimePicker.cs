namespace ZammadDesk.UI;

/// <summary>
/// Feld für Datum + Uhrzeit. Ein Klick öffnet ein kleines Auswahlfenster (Kalender, Stunde, Minute, Schnellwahl),
/// das sich in hell und dunkel gleich bedienen lässt.
/// </summary>
public sealed class ThemedDateTimePicker : Control
{
    private DateTime _value = DateTime.Today.AddDays(1).AddHours(9);

    public ThemedDateTimePicker()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Cursor = Cursors.Hand;
        Height = 27;
        Margin = new Padding(3, 2, 3, 3);
        TabStop = true;
    }

    // Kompatibilität zum DateTimePicker (wird nur zum Anzeigen benutzt)
    public DateTimePickerFormat Format { get; set; } = DateTimePickerFormat.Custom;
    public string CustomFormat { get; set; } = "ddd dd.MM.yyyy  HH:mm";

    public event EventHandler? ValueChanged;

    public DateTime Value
    {
        get => _value;
        set
        {
            var v = new DateTime(value.Year, value.Month, value.Day, value.Hour, value.Minute, 0);
            if (v == _value) return;
            _value = v;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void SetDark(bool dark) => Invalidate();

    protected override void OnClick(EventArgs e) { base.OnClick(e); Open(); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Enter or Keys.Space or Keys.F4) { Open(); e.Handled = true; }
    }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    private void Open()
    {
        if (!Enabled) return;
        using var dlg = new DateTimeDialog(Value);
        dlg.StartPosition = FormStartPosition.Manual;
        dlg.Shown += (_, _) =>
        {
            // direkt unter dem Feld, notfalls darüber
            var p = PointToScreen(new Point(0, Height));
            var area = Screen.FromControl(this).WorkingArea;
            var y = p.Y + dlg.Height > area.Bottom ? PointToScreen(Point.Empty).Y - dlg.Height : p.Y;
            dlg.Location = new Point(Math.Max(area.Left, Math.Min(p.X, area.Right - dlg.Width)), Math.Max(area.Top, y));
        };
        if (dlg.ShowDialog(FindForm()) == DialogResult.OK) Value = dlg.Value;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var r = ClientRectangle;
        using (var bg = new SolidBrush(Theme.Dark ? Theme.Surface : SystemColors.Window)) g.FillRectangle(bg, r);
        var border = Focused ? SystemColors.Highlight : Theme.Dark ? Theme.Border : Color.FromArgb(122, 122, 122);
        using (var pen = new Pen(border)) g.DrawRectangle(pen, 0, 0, r.Width - 1, r.Height - 1);

        var textRect = new Rectangle(6, 0, r.Width - 30, r.Height);
        var fore = !Enabled ? (Theme.Dark ? Theme.SubText : SystemColors.GrayText) : Theme.Dark ? Theme.Text : SystemColors.WindowText;
        TextRenderer.DrawText(g, Value.ToString(CustomFormat), Font, textRect, fore, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, "▾", Font, new Rectangle(r.Width - 24, 0, 20, r.Height), Theme.Dark ? Theme.SubText : Color.DimGray,
            TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
    }
}

/// <summary>Auswahlfenster: Kalender links, Uhrzeit und Schnellwahl rechts.</summary>
internal sealed class DateTimeDialog : Form
{
    private readonly CalendarGrid _cal = new();
    private readonly NumericUpDown _hour = new() { Minimum = 0, Maximum = 23, Width = 56, TextAlign = HorizontalAlignment.Center };
    private readonly NumericUpDown _minute = new() { Minimum = 0, Maximum = 59, Increment = 5, Width = 56, TextAlign = HorizontalAlignment.Center };

    public DateTime Value => _cal.Selected.Date.AddHours((int)_hour.Value).AddMinutes((int)_minute.Value);

    public DateTimeDialog(DateTime value)
    {
        Text = "Datum und Uhrzeit";
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        ShowInTaskbar = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = new Font("Segoe UI", 9.5f);
        Load += (_, _) => Theme.Apply(this);

        _cal.Selected = value.Date;
        _hour.Value = value.Hour;
        _minute.Value = value.Minute;
        _hour.Enter += (_, _) => _hour.Select(0, _hour.Text.Length);
        _minute.Enter += (_, _) => _minute.Select(0, _minute.Text.Length);
        _cal.DoubleClick += (_, _) => Accept();

        var right = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(14, 0, 0, 0) };
        right.Controls.Add(new Label { Text = "Uhrzeit:", AutoSize = true, Margin = new Padding(3, 4, 3, 2) });
        var time = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        time.Controls.Add(_hour);
        time.Controls.Add(new Label { Text = ":", AutoSize = true, Margin = new Padding(0, 4, 0, 0), Font = new Font(Font, FontStyle.Bold) });
        time.Controls.Add(_minute);
        right.Controls.Add(time);

        right.Controls.Add(new Label { Text = "Schnellwahl:", AutoSize = true, Margin = new Padding(3, 14, 3, 2) });
        void Quick(string text, Func<DateTime> pick)
        {
            var b = new Button { Text = text, Width = 150, Height = 28, Margin = new Padding(3, 2, 3, 2), TextAlign = ContentAlignment.MiddleLeft };
            b.Click += (_, _) => { var v = pick(); _cal.Selected = v.Date; _hour.Value = v.Hour; _minute.Value = v.Minute; };
            right.Controls.Add(b);
        }
        Quick("In 1 Stunde", () => RoundUp(DateTime.Now.AddHours(1)));
        Quick("Heute 16:00", () => DateTime.Today.AddHours(16));
        Quick("Morgen 09:00", () => DateTime.Today.AddDays(1).AddHours(9));
        Quick("In 1 Woche 09:00", () => DateTime.Today.AddDays(7).AddHours(9));

        var ok = new Button { Text = "Übernehmen", AutoSize = true };
        var cancel = new Button { Text = "Abbrechen", AutoSize = true, DialogResult = DialogResult.Cancel };
        ok.Click += (_, _) => Accept();
        AcceptButton = ok; CancelButton = cancel;
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 10, 0, 0) };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);

        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Padding = new Padding(12) };
        grid.Controls.Add(_cal, 0, 0);
        grid.Controls.Add(right, 1, 0);
        grid.Controls.Add(buttons, 0, 1);
        grid.SetColumnSpan(buttons, 2);
        Controls.Add(grid);
    }

    private static DateTime RoundUp(DateTime t)
    {
        var m = (t.Minute + 4) / 5 * 5;
        return new DateTime(t.Year, t.Month, t.Day, t.Hour, 0, 0).AddMinutes(m);
    }

    private void Accept() { DialogResult = DialogResult.OK; Close(); }
}

/// <summary>Einfacher Monatskalender, der sich selbst zeichnet (hell und dunkel).</summary>
internal sealed class CalendarGrid : Control
{
    private DateTime _month;
    private DateTime _selected = DateTime.Today;
    private const int Cell = 34, Head = 34, DayHead = 22;

    public CalendarGrid()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        Size = new Size(Cell * 7, Head + DayHead + Cell * 6);
        _month = new DateTime(_selected.Year, _selected.Month, 1);
        TabStop = true;
    }

    public DateTime Selected
    {
        get => _selected;
        set { _selected = value.Date; _month = new DateTime(_selected.Year, _selected.Month, 1); Invalidate(); }
    }

    private DateTime FirstCell => _month.AddDays(-(((int)_month.DayOfWeek + 6) % 7));   // Montag zuerst

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Y < Head)
        {
            if (e.X < 34) { _month = _month.AddMonths(-1); Invalidate(); }
            else if (e.X > Width - 34) { _month = _month.AddMonths(1); Invalidate(); }
            return;
        }
        if (e.Y < Head + DayHead) return;
        var col = e.X / Cell; var row = (e.Y - Head - DayHead) / Cell;
        if (col is < 0 or > 6 || row is < 0 or > 5) return;
        _selected = FirstCell.AddDays(row * 7 + col);
        if (_selected.Month != _month.Month) _month = new DateTime(_selected.Year, _selected.Month, 1);
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var d = e.KeyCode switch { Keys.Left => -1, Keys.Right => 1, Keys.Up => -7, Keys.Down => 7, _ => 0 };
        if (d != 0) { Selected = _selected.AddDays(d); e.Handled = true; }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var dark = Theme.Dark;
        var back = dark ? Theme.Surface : SystemColors.Window;
        var fore = dark ? Theme.Text : SystemColors.WindowText;
        var dim = dark ? Color.FromArgb(110, 110, 110) : Color.Silver;
        g.Clear(back);

        using var bold = new Font(Font, FontStyle.Bold);
        var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter;
        TextRenderer.DrawText(g, "◀", Font, new Rectangle(0, 0, 34, Head), fore, flags);
        TextRenderer.DrawText(g, "▶", Font, new Rectangle(Width - 34, 0, 34, Head), fore, flags);
        TextRenderer.DrawText(g, _month.ToString("MMMM yyyy"), bold, new Rectangle(34, 0, Width - 68, Head), fore, flags);

        string[] days = { "Mo", "Di", "Mi", "Do", "Fr", "Sa", "So" };
        for (int i = 0; i < 7; i++)
            TextRenderer.DrawText(g, days[i], Font, new Rectangle(i * Cell, Head, Cell, DayHead), dark ? Theme.SubText : Color.DimGray, flags);

        var first = FirstCell;
        for (int i = 0; i < 42; i++)
        {
            var day = first.AddDays(i);
            var rc = new Rectangle(i % 7 * Cell, Head + DayHead + i / 7 * Cell, Cell, Cell);
            var inner = Rectangle.Inflate(rc, -2, -2);
            if (day == _selected)
                using (var b = new SolidBrush(dark ? Color.FromArgb(38, 79, 120) : Color.FromArgb(0, 120, 215))) g.FillRectangle(b, inner);
            else if (day == DateTime.Today)
                using (var p = new Pen(dark ? Color.FromArgb(110, 170, 255) : Color.FromArgb(0, 120, 215))) g.DrawRectangle(p, inner.X, inner.Y, inner.Width - 1, inner.Height - 1);
            var c = day == _selected ? Color.White : day.Month != _month.Month ? dim : fore;
            TextRenderer.DrawText(g, day.Day.ToString(), day == DateTime.Today ? bold : Font, rc, c, flags);
        }
    }
}
