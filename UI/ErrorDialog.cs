namespace ZammadDesk.UI;

/// <summary>Vollständige Fehlertexte (inkl. innerer Fehler) und ein Fenster, aus dem man sie kopieren kann.</summary>
public static class ErrorText
{
    public static string Of(Exception ex)
    {
        var parts = new List<string>();
        for (var e = ex; e != null; e = e.InnerException)
        {
            if (e is AggregateException { InnerExceptions.Count: > 1 } agg)
            {
                parts.AddRange(agg.InnerExceptions.Select(i => i.Message));
                break;
            }
            if (!parts.Contains(e.Message)) parts.Add(e.Message);
        }
        return string.Join("\n→ ", parts);
    }
}

public sealed class ErrorDialog : Form
{
    public static void Show(IWin32Window? owner, string intro, Exception ex)
    {
        if (ex is OperationCanceledException) return;   // vom Benutzer abgebrochen
        using var d = new ErrorDialog(intro, ErrorText.Of(ex) + "\n\n(" + ex.GetType().Name + ", " + DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss") + ")");
        d.ShowDialog(owner);
    }

    private ErrorDialog(string intro, string detail)
    {
        Text = "ZammadDesk – Fehler";
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = MaximizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(620, 400);
        MinimumSize = new Size(420, 260);
        Font = new Font("Segoe UI", 9.5f);
        Load += (_, _) => Theme.Apply(this);

        var head = new Label { Text = "⚠  " + intro, Dock = DockStyle.Top, Height = 34, Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), Padding = new Padding(10, 8, 10, 0) };
        var box = new TextBox
        {
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = true, Dock = DockStyle.Fill,
            Text = detail.Replace("\r\n", "\n").Replace("\n", Environment.NewLine), Font = new Font("Consolas", 9.5f)
        };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 44, Padding = new Padding(6) };
        var ok = new Button { Text = "OK", AutoSize = true, DialogResult = DialogResult.OK };
        var copy = new Button { Text = "Text kopieren", AutoSize = true };
        copy.Click += (_, _) => { try { Clipboard.SetText(intro + Environment.NewLine + box.Text); copy.Text = "Kopiert ✓"; } catch { } };
        bar.Controls.Add(ok);
        bar.Controls.Add(copy);
        var pad = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 4, 10, 0) };
        pad.Controls.Add(box);
        Controls.Add(pad);
        Controls.Add(bar);
        Controls.Add(head);
        AcceptButton = ok; CancelButton = ok;
        Shown += (_, _) => { ok.Focus(); box.SelectionLength = 0; };
    }
}
