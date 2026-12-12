using System.Drawing.Drawing2D;

namespace ZammadDesk.UI;

/// <summary>Ordnersymbol mit Anfangsbuchstabe für die eingeklappte Ordnerleiste.</summary>
public sealed class FolderTile : Control
{
    public enum TileKind { All, Folder, Closed, Add }

    public TileKind Kind { get; init; } = TileKind.Folder;
    public string Letter { get; set; } = "";
    public int DueCount { get; set; }
    public bool Selected { get; set; }
    public bool DropHover { get; set; }

    private bool _hover;

    public FolderTile()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Size = new Size(46, 42);
        Margin = new Padding(3, 2, 3, 2);
        Cursor = Cursors.Hand;
        BackColor = Color.White;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Selected ? Theme.Selected : DropHover ? Theme.SelectedSoft : _hover ? Theme.Hover : Theme.Surface);

        var due = DueCount > 0;
        // schlichter Umriss-Ordner ohne Füllfarbe; nur "fällig" wird rot
        var line = due ? Theme.DueFore : Kind == TileKind.Add ? Color.Gray : Theme.Dark ? Color.FromArgb(150, 150, 150) : Color.FromArgb(120, 120, 120);
        var text = due ? Theme.DueFore : Theme.Dark ? Color.FromArgb(220, 220, 220) : Color.FromArgb(70, 70, 70);
        if (due && !Selected) g.Clear(Theme.DueBack);

        using (var pen = new Pen(line, 1.4f))
        using (var path = FolderOutline(new Rectangle(6, 8, Width - 13, Height - 14)))
            g.DrawPath(pen, path);

        var label = Kind switch { TileKind.All => "Alle", TileKind.Closed => "✓", TileKind.Add => "+", _ => Letter };
        var size = Kind == TileKind.All ? 7.5f : 11f;
        using var font = new Font("Segoe UI", size, Kind == TileKind.Folder ? FontStyle.Bold : FontStyle.Regular);
        var body = new Rectangle(6, 12, Width - 13, Height - 18);
        TextRenderer.DrawText(g, label, font, body, Kind == TileKind.Add ? Color.Gray : text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        if (due)
        {
            // kleines Zähler-Abzeichen oben rechts
            var badge = new Rectangle(Width - 18, 1, 16, 16);
            using (var b = new SolidBrush(Color.FromArgb(170, 0, 0))) g.FillEllipse(b, badge);
            using var f = new Font("Segoe UI", 7.5f, FontStyle.Bold);
            TextRenderer.DrawText(g, DueCount > 9 ? "9+" : DueCount.ToString(), f, badge, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    /// <summary>Klassische Ordnerform: kleiner Reiter oben links, darunter der Körper.</summary>
    private static GraphicsPath FolderOutline(Rectangle r)
    {
        var p = new GraphicsPath();
        int tabW = r.Width * 2 / 5, tabH = 4;
        p.AddLine(r.X, r.Y + tabH, r.X, r.Bottom);
        p.AddLine(r.X, r.Bottom, r.Right, r.Bottom);
        p.AddLine(r.Right, r.Bottom, r.Right, r.Y + tabH);
        p.AddLine(r.Right, r.Y + tabH, r.X + tabW + tabH, r.Y + tabH);
        p.AddLine(r.X + tabW + tabH, r.Y + tabH, r.X + tabW, r.Y);
        p.AddLine(r.X + tabW, r.Y, r.X, r.Y);
        p.CloseFigure();
        return p;
    }

    private static GraphicsPath RoundRect(Rectangle r, int radius)
    {
        var p = new GraphicsPath();
        int d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
