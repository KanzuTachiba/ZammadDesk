using ZammadDesk.Models;

namespace ZammadDesk.UI;

/// <summary>
/// "@@" in der Notiz: kleine Suche nach Mitarbeitern (Kürzel, Name). Ausgewählte Mitarbeiter werden
/// als "@Name" eingefügt und beim Speichern in Zammad verlinkt (Benachrichtigung + Abonnent).
/// </summary>
public sealed class MentionPopup
{
    private readonly TextBox _box;
    private readonly Control _host;
    private readonly Func<string, Task<List<UserInfo>>> _search;
    private readonly ListBox _list = new()
    {
        Visible = false, Width = 280, FormattingEnabled = true, Height = 130, IntegralHeight = false, BorderStyle = BorderStyle.FixedSingle,
        Font = new Font("Segoe UI", 9.5f)
    };
    private readonly System.Windows.Forms.Timer _debounce = new() { Interval = 250 };
    private readonly List<UserInfo> _mentions = new();
    private int _start = -1;          // Position von "@@"
    private int _searchVersion;

    public MentionPopup(TextBox box, Control host, Func<string, Task<List<UserInfo>>> search)
    {
        _box = box; _host = host; _search = search;
        _list.Format += (_, e) => e.Value = e.ListItem is UserInfo u ? u.DisplayName : e.ListItem?.ToString();
        host.Controls.Add(_list);

        _box.TextChanged += (_, _) => OnTextChanged();
        _box.KeyDown += OnKeyDown;
        _box.LostFocus += (_, _) => { if (!_list.Focused) Hide(); };
        _list.MouseClick += (_, _) => Insert();
        _debounce.Tick += async (_, _) => { _debounce.Stop(); await RunSearchAsync(); };
        _box.Disposed += (_, _) => _debounce.Dispose();
    }

    /// <summary>Erwähnte Mitarbeiter, deren "@Name" noch im Text steht.</summary>
    public List<UserInfo> CurrentMentions() =>
        _mentions.Where(m => _box.Text.Contains("@" + m.DisplayName)).DistinctBy(m => m.Id).ToList();

    public void Reset() { _mentions.Clear(); Hide(); }

    private string? CurrentQuery()
    {
        var caret = _box.SelectionStart;
        var text = _box.Text;
        if (caret < 2) return null;
        var idx = text.LastIndexOf("@@", caret - 1, StringComparison.Ordinal);
        if (idx < 0 || idx + 2 > caret) return null;
        var q = text.Substring(idx + 2, caret - idx - 2);
        if (q.Length > 30 || q.Any(char.IsWhiteSpace)) return null;
        _start = idx;
        return q;
    }

    private void OnTextChanged()
    {
        if (CurrentQuery() is null) { Hide(); return; }
        _debounce.Stop();
        _debounce.Start();
        if (!_list.Visible) ShowList(new List<UserInfo>(), "Kürzel oder Name eingeben …");
    }

    private async Task RunSearchAsync()
    {
        var q = CurrentQuery();
        if (q is null) { Hide(); return; }
        if (q.Length == 0) { ShowList(new List<UserInfo>(), "Kürzel oder Name eingeben …"); return; }
        var version = ++_searchVersion;
        try
        {
            var hits = await _search(q);
            if (version != _searchVersion || CurrentQuery() is null) return;   // inzwischen weitergetippt
            ShowList(hits, hits.Count == 0 ? "Kein Mitarbeiter gefunden" : null);
        }
        catch (Exception ex)
        {
            if (version == _searchVersion) ShowList(new List<UserInfo>(), "Suche fehlgeschlagen: " + ErrorText.Of(ex));
        }
    }

    private void ShowList(List<UserInfo> items, string? hint)
    {
        _list.BeginUpdate();
        _list.Items.Clear();
        if (hint != null) _list.Items.Add(hint);
        foreach (var u in items) _list.Items.Add(u);
        _list.EndUpdate();
        if (items.Count > 0) _list.SelectedIndex = hint != null ? 1 : 0;

        // unter/über der Schreibmarke anzeigen, innerhalb des Ticket-Bereichs
        var caretPt = _box.GetPositionFromCharIndex(Math.Max(0, _box.SelectionStart - 1));
        var pt = _host.PointToClient(_box.PointToScreen(caretPt));
        var y = pt.Y - _list.Height - 4;                       // Notizfeld ist unten → Liste darüber
        if (y < 0) y = pt.Y + _box.Font.Height + 4;
        var x = Math.Clamp(pt.X, 0, Math.Max(0, _host.ClientSize.Width - _list.Width));
        _list.Location = new Point(x, y);
        _list.Visible = true;
        _list.BringToFront();
    }

    private void Hide()
    {
        _debounce.Stop();
        _list.Visible = false;
        _start = -1;
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (!_list.Visible) return;
        switch (e.KeyCode)
        {
            case Keys.Down:
                if (_list.SelectedIndex < _list.Items.Count - 1) _list.SelectedIndex++;
                e.SuppressKeyPress = true; break;
            case Keys.Up:
                if (_list.SelectedIndex > 0 && _list.Items[_list.SelectedIndex - 1] is UserInfo) _list.SelectedIndex--;
                e.SuppressKeyPress = true; break;
            case Keys.Enter:
            case Keys.Tab:
                if (_list.SelectedItem is UserInfo) { Insert(); e.SuppressKeyPress = true; }
                break;
            case Keys.Escape:
                Hide(); e.SuppressKeyPress = true; break;
        }
    }

    private void Insert()
    {
        if (_list.SelectedItem is not UserInfo u || CurrentQuery() is null || _start < 0) return;
        var caret = _box.SelectionStart;
        var insert = "@" + u.DisplayName + " ";
        var start = _start;
        Hide();
        _box.Text = _box.Text[..start] + insert + _box.Text[caret..];
        _box.SelectionStart = start + insert.Length;
        _box.Focus();
        _mentions.Add(u);
    }
}
