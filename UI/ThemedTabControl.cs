namespace ZammadDesk.UI;

/// <summary>
/// TabControl, dessen helle Umrandung und leere Reiterleiste im Darkmode dunkel übermalt werden
/// (das normale TabControl zeichnet beides immer in Systemfarben).
/// </summary>
public sealed class ThemedTabControl : TabControl
{
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg == 0x000F /* WM_PAINT */ && Theme.Dark) PaintDarkFrame();
    }

    private void PaintDarkFrame()
    {
        using var g = CreateGraphics();
        using var region = new Region(ClientRectangle);
        var inner = DisplayRectangle;

        region.Exclude(inner);
        for (int i = 0; i < TabCount; i++) region.Exclude(GetTabRect(i));
        using var b = new SolidBrush(Theme.Back);
        g.FillRegion(b, region);
        // helle Kanten der Reiter übermalen
        using var pen = new Pen(Theme.Back, 2);
        for (int i = 0; i < TabCount; i++) { var r = GetTabRect(i); g.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height); }
    }
}
