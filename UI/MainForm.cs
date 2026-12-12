using ZammadDesk.Models;
using ZammadDesk.Services;

namespace ZammadDesk.UI;

public sealed class MainForm : Form
{
    private const string DragFormat = "ZammadDesk.TicketIds";
    private const string ViewAll = "all";
    private const string ViewClosed = "closed";

    private readonly AppSettings _settings;
    private readonly ITicketService _svc;
    private readonly UserInfo _user;
    private readonly LocalStore _store;

    private List<Ticket> _tickets = new();
    private string _view = ViewAll;   // "all", "closed" oder Ordner-Id
    private readonly HashSet<string> _notified = new();
    private int? _balloonTicketId;
    private bool _loading;

    /// <summary>true, wenn der Benutzer "Abmelden" gewählt hat (Program zeigt dann wieder den Login).</summary>
    public bool LogoutRequested { get; private set; }

    // Steuerelemente
    private readonly TreeView _folders = new()
    {
        Dock = DockStyle.Fill, AllowDrop = true, LabelEdit = true, HideSelection = false, FullRowSelect = true,
        ShowLines = false, ShowRootLines = false, ShowNodeToolTips = true, ItemHeight = 28, BorderStyle = BorderStyle.None, Font = new Font("Segoe UI", 10f)
    };
    private readonly Button _closedButton = new()
    {
        Text = "🗄  Geschlossene Tickets", Dock = DockStyle.Bottom, Height = 34, FlatStyle = FlatStyle.Flat,
        TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.DimGray
    };
    private readonly Panel _left = new() { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(6) };
    private readonly FlowLayoutPanel _mini = new()
    {
        Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true,
        BackColor = Color.White, Padding = new Padding(2, 4, 0, 4), Visible = false
    };
    private readonly Panel _miniBottom = new() { Dock = DockStyle.Bottom, Height = 54, BackColor = Color.White, Padding = new Padding(2, 0, 0, 8), Visible = false };
    private readonly ToolTip _tips = new();
    private bool _settingSplitter;
    private const int MiniWidth = 60;
    private readonly SplitContainer _split = new() { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1, SplitterWidth = 3 };
    private readonly ThemedTabControl _tabs = new() { Dock = DockStyle.Fill, DrawMode = TabDrawMode.OwnerDrawFixed, Padding = new Point(20, 5) };
    private readonly ListView _list = new()
    {
        Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, ShowGroups = true, AllowDrop = false,
        HideSelection = false, ShowItemToolTips = true, Font = new Font("Segoe UI", 9.75f), BorderStyle = BorderStyle.None
    };
    private readonly Label _viewTitle = new() { Dock = DockStyle.Top, Height = 36, Font = new Font("Segoe UI", 13f, FontStyle.Bold), Padding = new Padding(8, 6, 0, 0) };
    private readonly ToolStripTextBox _search = new() { Width = 260, ToolTipText = "Suche nach Kunde, Betreff, Nummer oder Notiz" };
    private readonly ToolStripButton _hideSorted = new("In Ordnern einsortierte ausblenden") { CheckOnClick = true };
    private readonly ToolStripStatusLabel _status = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly NotifyIcon _notify = new() { Icon = Theme.AppIcon ?? SystemIcons.Information, Text = "ZammadDesk", Visible = true };
    private readonly System.Windows.Forms.Timer _refreshTimer = new();
    private readonly System.Windows.Forms.Timer _reminderTimer = new() { Interval = 30_000 };

    public MainForm(AppSettings settings, ITicketService svc, UserInfo user)
    {
        _settings = settings; _svc = svc; _user = user;
        _store = LocalStore.Load(user.Login);

        Text = $"ZammadDesk – {user.DisplayName}";
        Size = new Size(1400, 850);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5f);

        BuildLayout();
        WireEvents();
        RestoreWindow();
        Load += (_, _) => Theme.Apply(this);
        Theme.Changed += OnThemeChanged;
        FormClosed += (_, _) => Theme.Changed -= OnThemeChanged;

        _hideSorted.Checked = _store.HideSortedTickets;
        _refreshTimer.Interval = Math.Max(30, settings.RefreshSeconds) * 1000;
        _refreshTimer.Start();
        _reminderTimer.Start();
        // Nach der automatischen Anmeldung (unsichtbares Login-Fenster) landet das Hauptfenster sonst
        // gern hinter anderen Fenstern → kurz "immer im Vordergrund" setzen und aktivieren
        Shown += (_, _) => { TopMost = true; Activate(); BringToFront(); TopMost = false; };
        Shown += async (_, _) => await LoadTicketsAsync();
    }

    // =====================================================================
    // Layout
    // =====================================================================
    private void BuildLayout()
    {
        var tool = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(6, 2, 6, 2) };
        var refresh = new ToolStripButton("⟳  Aktualisieren (F5)");
        refresh.Click += async (_, _) => await LoadTicketsAsync();
        tool.Items.Add(refresh);
        tool.Items.Add(new ToolStripSeparator());
        tool.Items.Add(new ToolStripLabel("Suche:"));
        tool.Items.Add(_search);
        tool.Items.Add(new ToolStripSeparator());
        tool.Items.Add(_hideSorted);
        // ⚙ ganz rechts in der Ecke: Einstellungen (Zammad-Adresse ändern)
        var gear = new ToolStripButton("⚙") { Alignment = ToolStripItemAlignment.Right, ToolTipText = "Einstellungen", ForeColor = Color.DimGray };
        gear.Click += (_, _) => OpenSettings();
        tool.Items.Add(gear);
        var logout = new ToolStripButton("Abmelden") { Alignment = ToolStripItemAlignment.Right };
        logout.Click += (_, _) =>
        {
            if (MessageBox.Show("Abmelden? Die gespeicherte Anmeldung wird von diesem PC entfernt.", "Abmelden",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            CredentialStore.Clear();
            LogoutRequested = true;
            Close();
        };
        tool.Items.Add(logout);
        tool.Items.Add(new ToolStripLabel($"Angemeldet: {_user.DisplayName}") { Alignment = ToolStripItemAlignment.Right, ForeColor = Color.DimGray });

        var statusStrip = new StatusStrip { RenderMode = ToolStripRenderMode.ManagerRenderMode, SizingGrip = false };
        statusStrip.Items.Add(_status);

        // ---- linke Spalte: Ordner ----
        var left = _left;
        var newFolder = new Button { Text = "＋  Neuer Ordner", Dock = DockStyle.Top, Height = 32, FlatStyle = FlatStyle.Flat, TextAlign = ContentAlignment.MiddleLeft };
        newFolder.FlatAppearance.BorderSize = 0;
        newFolder.Click += (_, _) => CreateFolder();
        var header = new Panel { Dock = DockStyle.Top, Height = 26 };
        header.Controls.Add(new Label { Text = "ORDNER", Dock = DockStyle.Fill, ForeColor = Color.Gray, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), Padding = new Padding(4, 6, 0, 0) });
        var collapse = new Button { Text = "«", Dock = DockStyle.Right, Width = 28, FlatStyle = FlatStyle.Flat, ForeColor = Color.Gray, Font = new Font("Segoe UI", 10f, FontStyle.Bold) };
        collapse.FlatAppearance.BorderSize = 0;
        collapse.Click += (_, _) => SetCompact(true);
        _tips.SetToolTip(collapse, "Ordnerleiste einklappen");
        header.Controls.Add(collapse);
        var spacer = new Panel { Dock = DockStyle.Bottom, Height = 40 };   // Abstand zu "Geschlossene Tickets"
        _closedButton.FlatAppearance.BorderColor = Color.Gainsboro;
        _folders.BackColor = Color.White;

        left.Controls.Add(_folders);      // Fill
        left.Controls.Add(spacer);        // Bottom (oberhalb des Buttons)
        left.Controls.Add(_closedButton); // Bottom (ganz unten)
        left.Controls.Add(newFolder);     // Top
        left.Controls.Add(header);        // Top (ganz oben)

        // ---- Übersicht ----
        _list.Columns.Add("Nr.", 70);
        _list.Columns.Add("Kunde", 200);
        _list.Columns.Add("Betreff", 320);
        _list.Columns.Add("Status", 210);
        _list.Columns.Add("Letzte Notiz", 420);

        var overview = new TabPage("Übersicht") { Tag = "overview" };
        overview.Controls.Add(_list);
        overview.Controls.Add(_viewTitle);
        _tabs.TabPages.Add(overview);

        var lay = _store.Layout;
        if (lay.ColumnWidths.Count == _list.Columns.Count)
            for (int i = 0; i < lay.ColumnWidths.Count; i++) _list.Columns[i].Width = Math.Max(30, lay.ColumnWidths[i]);

        _split.Panel1.Controls.Add(left);
        _split.Panel1.Controls.Add(_mini);
        _split.Panel1.Controls.Add(_miniBottom);   // "Geschlossene Tickets" ganz unten in der eingeklappten Leiste
        _split.Panel2.Controls.Add(_tabs);
        Load += (_, _) => { ApplyFolderPanelMode(); AdjustFolderWidth(); };
        _split.SplitterMoved += (_, _) =>
        {
            if (_settingSplitter || _store.Layout.FolderCompact) return;
            // vom Benutzer gezogen: merken, ob absichtlich schmaler als nötig
            _store.Layout.FolderWidth = _split.SplitterDistance;
            _store.Layout.FolderShrunk = _split.SplitterDistance < NeededFolderWidth() - 4;
        };

        Controls.Add(_split);
        Controls.Add(statusStrip);
        Controls.Add(tool);

        // Kontextmenüs
        var folderMenu = new ContextMenuStrip();
        folderMenu.Items.Add("Neuer Ordner", null, (_, _) => CreateFolder());
        folderMenu.Items.Add("Umbenennen", null, (_, _) =>
        {
            if (_folders.SelectedNode is not { Tag: string id } node || id == ViewAll) return;
            node.Text = _store.Folders.First(f => f.Id == id).Name;   // ohne Symbol/Zähler bearbeiten
            node.BeginEdit();
        });
        folderMenu.Items.Add("Löschen", null, (_, _) => DeleteSelectedFolder());
        _folders.ContextMenuStrip = folderMenu;

        var listMenu = new ContextMenuStrip();
        var moveTo = new ToolStripMenuItem("In Ordner verschieben");
        listMenu.Items.Add("Öffnen", null, (_, _) => OpenSelected());
        listMenu.Items.Add(moveTo);
        listMenu.Items.Add("Aus Ordner entfernen", null, (_, _) => { _store.MoveToFolder(SelectedIds(), null); RenderAll(); });
        listMenu.Opening += (_, _) =>
        {
            moveTo.DropDownItems.Clear();
            foreach (var f in _store.Folders)
            {
                var id = f.Id;
                moveTo.DropDownItems.Add(f.Name, null, (_, _) => { _store.MoveToFolder(SelectedIds(), id); RenderAll(); });
            }
            moveTo.Enabled = moveTo.DropDownItems.Count > 0;
        };
        _list.ContextMenuStrip = listMenu;
    }

    private void WireEvents()
    {
        KeyPreview = true;
        KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.F5) { e.Handled = true; await LoadTicketsAsync(); }
            if (e.Control && e.KeyCode == Keys.W && _tabs.SelectedIndex > 0) { e.Handled = true; CloseTab(_tabs.SelectedIndex); }
        };

        _refreshTimer.Tick += async (_, _) => await LoadTicketsAsync();
        _reminderTimer.Tick += (_, _) => CheckReminders();
        _notify.BalloonTipClicked += (_, _) =>
        {
            if (_balloonTicketId is int id && _tickets.FirstOrDefault(t => t.Id == id) is { } t) { Activate(); OpenTicket(t); }
        };

        _search.TextChanged += (_, _) => RenderList();
        _hideSorted.CheckedChanged += (_, _) => { _store.HideSortedTickets = _hideSorted.Checked; _store.Save(); RenderList(); };

        // letzte Spalte ("Letzte Notiz") füllt die Restbreite → keine leere Zusatzspalte
        _list.Resize += (_, _) => FitLastColumn();
        _list.ColumnWidthChanged += (_, e) => { if (e.ColumnIndex < _list.Columns.Count - 1) FitLastColumn(); };

        // Liste: Spaltenköpfe selbst zeichnen (für den Darkmode), Zeilen wie gewohnt
        _list.OwnerDraw = true;
        _list.DrawItem += (_, e) => e.DrawDefault = true;
        _list.DrawSubItem += (_, e) => e.DrawDefault = true;
        _list.DrawColumnHeader += (_, e) =>
        {
            if (!Theme.Dark) { e.DrawDefault = true; return; }
            using (var bg = new SolidBrush(Color.FromArgb(45, 45, 48))) e.Graphics.FillRectangle(bg, e.Bounds);
            using (var pen = new Pen(Color.FromArgb(70, 70, 70))) e.Graphics.DrawLine(pen, e.Bounds.Right - 1, e.Bounds.Top + 4, e.Bounds.Right - 1, e.Bounds.Bottom - 4);
            var r = new Rectangle(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, e.Header?.Text, _list.Font, r, Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        };

        // Liste
        _list.DoubleClick += (_, _) => OpenSelected();
        _list.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) OpenSelected(); };
        _list.ItemDrag += (_, _) =>
        {
            var ids = SelectedIds().ToArray();
            if (ids.Length > 0) _list.DoDragDrop(new DataObject(DragFormat, ids), DragDropEffects.Move);
        };
        _list.GroupCollapsedStateChanged += (_, e) =>
        {
            var g = _list.Groups[e.GroupIndex];
            if (g.Tag is string key) { _store.CollapsedGroups[key] = g.CollapsedState == ListViewGroupCollapsedState.Collapsed; _store.Save(); }
        };

        // Ordner: Auswahl, Umbenennen, Drag & Drop
        _folders.AfterSelect += (_, e) =>
        {
            if (e.Node?.Tag is not string id) return;
            _view = id; _closedButton.BackColor = Theme.Back; RenderList();
            // nur bei einem Klick des Benutzers zur Übersicht wechseln – nicht beim automatischen Aktualisieren
            if (e.Action != TreeViewAction.Unknown) _tabs.SelectedIndex = 0;
        };
        _folders.NodeMouseClick += (_, e) => { if (e.Button == MouseButtons.Right) _folders.SelectedNode = e.Node; };
        _folders.BeforeLabelEdit += (_, e) => { if (e.Node?.Tag as string == ViewAll) e.CancelEdit = true; };
        _folders.AfterLabelEdit += (_, e) =>
        {
            e.CancelEdit = true; // Text setzen wir selbst (mit Zähler)
            BeginInvoke(RenderFolders);
            if (string.IsNullOrWhiteSpace(e.Label) || e.Node?.Tag is not string id) return;
            var f = _store.Folders.FirstOrDefault(x => x.Id == id);
            if (f == null) return;
            f.Name = e.Label.Trim();
            _store.Save();
        };
        _folders.DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DragFormat) == true ? DragDropEffects.Move : DragDropEffects.None;
        _folders.DragOver += (_, e) =>
        {
            var node = _folders.GetNodeAt(_folders.PointToClient(new Point(e.X, e.Y)));
            HighlightDropTarget(node);
            e.Effect = node != null && e.Data?.GetDataPresent(DragFormat) == true ? DragDropEffects.Move : DragDropEffects.None;
        };
        _folders.DragLeave += (_, _) => HighlightDropTarget(null);
        _folders.DragDrop += (_, e) =>
        {
            HighlightDropTarget(null);
            var node = _folders.GetNodeAt(_folders.PointToClient(new Point(e.X, e.Y)));
            if (node?.Tag is not string id || e.Data?.GetData(DragFormat) is not int[] ids) return;
            _store.MoveToFolder(ids, id == ViewAll ? null : id);   // auf "Alle" ziehen = aus Ordner nehmen
            RenderAll();
        };

        _closedButton.Click += (_, _) => ShowClosed();

        // Tabs mit Schließen-Kreuz
        _tabs.DrawItem += DrawTab;
        _tabs.MouseDown += (_, e) =>
        {
            for (int i = 1; i < _tabs.TabCount; i++)
            {
                var r = _tabs.GetTabRect(i);
                if ((e.Button == MouseButtons.Middle && r.Contains(e.Location)) ||
                    (e.Button == MouseButtons.Left && CloseRect(r).Contains(e.Location)))
                {
                    CloseTab(i);
                    return;
                }
            }
        };

        FormClosing += (_, _) => { SaveLayout(); _store.Save(); _notify.Visible = false; };
    }

    // =====================================================================
    // Daten laden
    // =====================================================================
    private async Task LoadTicketsAsync()
    {
        if (_loading) return;
        _loading = true;
        _status.Text = "Lade Tickets …";
        try
        {
            _tickets = await _svc.GetMyTicketsAsync();
            _store.ApplyAppointments(_tickets);

            // Geschlossene Tickets wandern automatisch aus den eigenen Ordnern
            var closedIds = _tickets.Where(t => t.State == StateKind.Geschlossen).Select(t => t.Id).ToHashSet();
            if (_store.Folders.Any(f => f.TicketIds.Any(closedIds.Contains)))
                _store.MoveToFolder(closedIds, null);

            RenderAll();
            foreach (TabPage p in _tabs.TabPages)
                if (p.Tag is int id && p.Controls.Count > 0 && p.Controls[0] is TicketView v && _tickets.FirstOrDefault(t => t.Id == id) is { } t)
                    v.UpdateTicket(t);

            var open = _tickets.Count(t => t.State != StateKind.Geschlossen);
            _status.Text = $"{open} offene Tickets  ·  zuletzt aktualisiert {DateTime.Now:HH:mm:ss}";
            CheckReminders();
        }
        catch (Exception ex)
        {
            _status.Text = "Fehler beim Laden: " + ErrorText.Of(ex);
        }
        finally { _loading = false; }
    }

    private void RenderAll()
    {
        RenderFolders();
        RenderList();
    }

    // Fällig = Erinnerung oder Termin erreicht → Ticket und sein Ordner werden rot markiert
    private static Color DueBack => Theme.DueBack;
    private static Color DueFore => Theme.DueFore;
    private static bool IsDue(Ticket t) =>
        t.State is StateKind.WartenAufErinnerung or StateKind.Terminiert && t.PendingTime <= DateTime.Now;

    private void RenderFolders()
    {
        bool Active(Ticket t) => t.State != StateKind.Geschlossen;
        _folders.BeginUpdate();
        _folders.Nodes.Clear();
        _dropHighlight = null;
        var all = new TreeNode($"📥  Alle meine Tickets ({_tickets.Count(Active)})") { Tag = ViewAll, NodeFont = new Font("Segoe UI", 10f, FontStyle.Bold) };
        _folders.Nodes.Add(all);
        foreach (var f in _store.Folders)
        {
            var count = _tickets.Count(t => Active(t) && f.TicketIds.Contains(t.Id));
            var due = _tickets.Count(t => IsDue(t) && f.TicketIds.Contains(t.Id));
            var node = new TreeNode($"📁  {f.Name} ({count})" + (due > 0 ? $"  ⏰ {due}" : "")) { Tag = f.Id, ToolTipText = due > 0 ? $"{due} fällig" : "" };
            if (due > 0) { node.BackColor = DueBack; node.ForeColor = DueFore; }
            _folders.Nodes.Add(node);
        }
        _folders.EndUpdate();

        var closedCount = _tickets.Count(t => t.State == StateKind.Geschlossen);
        _closedButton.Text = $"🗄  Geschlossene Tickets ({closedCount})";

        if (_view != ViewClosed)
        {
            var sel = _folders.Nodes.Cast<TreeNode>().FirstOrDefault(n => (string)n.Tag == _view) ?? all;
            _view = (string)sel.Tag;
            _folders.SelectedNode = sel;
        }
        RenderMini();
        AdjustFolderWidth();
    }

    private void ShowClosed()
    {
        _view = ViewClosed;
        _folders.SelectedNode = null;
        _closedButton.BackColor = Theme.SelectedSoft;
        RenderMini();
        RenderList();
        _tabs.SelectedIndex = 0;
    }

    // ---- Breite der Ordnerspalte automatisch an die Namen anpassen ----
    private int NeededFolderWidth()
    {
        int max = 0;
        foreach (TreeNode n in _folders.Nodes)
            max = Math.Max(max, TextRenderer.MeasureText(n.Text, n.NodeFont ?? _folders.Font).Width);
        max = Math.Max(max, TextRenderer.MeasureText(_closedButton.Text, _closedButton.Font).Width);
        var scroll = _folders.Nodes.Count * _folders.ItemHeight > _folders.ClientSize.Height ? SystemInformation.VerticalScrollBarWidth : 0;
        return max + _left.Padding.Horizontal + 34 + scroll;   // 34 = Einzug, Auswahlrand, etwas Luft
    }

    private void AdjustFolderWidth()
    {
        if (_store.Layout.FolderCompact || !IsHandleCreated) return;
        var lay = _store.Layout;
        var needed = Math.Max(200, NeededFolderWidth());
        var width = lay.FolderShrunk && lay.FolderWidth is { } w ? w : Math.Max(needed, lay.FolderWidth ?? 0);
        SetSplitter(Math.Clamp(width, 120, Math.Max(120, _split.Width / 2)));
    }

    private void SetSplitter(int distance)
    {
        if (_split.SplitterDistance == distance) return;
        _settingSplitter = true;
        try { _split.SplitterDistance = distance; }
        finally { _settingSplitter = false; }
    }

    // ---- eingeklappte Ordnerleiste (nur Symbole mit Anfangsbuchstaben) ----
    private void SetCompact(bool compact)
    {
        _store.Layout.FolderCompact = compact;
        _store.Save();
        ApplyFolderPanelMode();
        if (!compact) AdjustFolderWidth();
    }

    private void ApplyFolderPanelMode()
    {
        var compact = _store.Layout.FolderCompact;
        _left.Visible = !compact;
        _mini.Visible = compact;
        _miniBottom.Visible = compact;
        _split.IsSplitterFixed = compact;
        if (compact) SetSplitter(MiniWidth);
        RenderMini();
    }

    private void RenderMini()
    {
        if (!_store.Layout.FolderCompact) return;
        bool Active(Ticket t) => t.State != StateKind.Geschlossen;
        _mini.SuspendLayout();
        foreach (Control c in _mini.Controls.Cast<Control>().Concat(_miniBottom.Controls.Cast<Control>()).ToList()) c.Dispose();
        _mini.Controls.Clear();
        _miniBottom.Controls.Clear();

        FolderTile Tile(FolderTile.TileKind kind, string letter, string tip, string? viewId, int due = 0)
        {
            var t = new FolderTile { Kind = kind, Letter = letter, DueCount = due, Selected = viewId != null && viewId == _view };
            _tips.SetToolTip(t, tip);
            // BeginInvoke: die Symbole werden beim Neuzeichnen ersetzt, also nicht im eigenen Klick-Ereignis
            if (viewId == ViewClosed) t.Click += (_, _) => BeginInvoke(ShowClosed);
            else if (viewId != null) t.Click += (_, _) => BeginInvoke(() => { _view = viewId; _closedButton.BackColor = Theme.Back; RenderFolders(); RenderList(); _tabs.SelectedIndex = 0; });
            if (viewId != null && viewId != ViewClosed)
            {
                // Tickets auch auf die Symbole ziehen können
                t.AllowDrop = true;
                t.DragEnter += (_, e) => { e.Effect = e.Data?.GetDataPresent(DragFormat) == true ? DragDropEffects.Move : DragDropEffects.None; t.DropHover = true; t.Invalidate(); };
                t.DragLeave += (_, _) => { t.DropHover = false; t.Invalidate(); };
                t.DragDrop += (_, e) =>
                {
                    if (e.Data?.GetData(DragFormat) is not int[] ids) return;
                    _store.MoveToFolder(ids, viewId == ViewAll ? null : viewId);
                    BeginInvoke(RenderAll);
                };
            }
            _mini.Controls.Add(t);
            return t;
        }

        var expand = new Button { Text = "»", Size = new Size(46, 26), Margin = new Padding(3, 0, 3, 4), FlatStyle = FlatStyle.Flat, ForeColor = Color.Gray, Font = new Font("Segoe UI", 10f, FontStyle.Bold) };
        expand.FlatAppearance.BorderSize = 0;
        expand.Click += (_, _) => BeginInvoke(() => SetCompact(false));
        _tips.SetToolTip(expand, "Ordnerleiste ausklappen");
        _mini.Controls.Add(expand);

        Tile(FolderTile.TileKind.All, "", $"Alle meine Tickets ({_tickets.Count(Active)})", ViewAll);
        foreach (var f in _store.Folders)
        {
            var count = _tickets.Count(t => Active(t) && f.TicketIds.Contains(t.Id));
            var due = _tickets.Count(t => IsDue(t) && f.TicketIds.Contains(t.Id));
            var letter = f.Name.Trim().Length > 0 ? f.Name.Trim()[..1].ToUpperInvariant() : "?";
            Tile(FolderTile.TileKind.Folder, letter, $"{f.Name} ({count})" + (due > 0 ? $" – {due} fällig" : ""), f.Id, due);
        }
        var add = Tile(FolderTile.TileKind.Add, "", "Neuer Ordner", null);
        add.Click += (_, _) => BeginInvoke(() => { SetCompact(false); CreateFolder(); });
        var closed = Tile(FolderTile.TileKind.Closed, "", $"Geschlossene Tickets ({_tickets.Count(t => t.State == StateKind.Geschlossen)})", ViewClosed);
        _mini.Controls.Remove(closed);
        closed.Location = new Point(5, 4);
        _miniBottom.Controls.Add(closed);
        _mini.ResumeLayout();
    }

    private void RenderList()
    {
        IEnumerable<Ticket> items;
        string title;
        if (_view == ViewClosed)
        {
            items = _tickets.Where(t => t.State == StateKind.Geschlossen);
            title = "Geschlossene Tickets";
        }
        else if (_view == ViewAll)
        {
            items = _tickets.Where(t => t.State != StateKind.Geschlossen && (!_hideSorted.Checked || _store.FolderOf(t.Id) == null));
            title = "Alle meine Tickets";
        }
        else
        {
            var f = _store.Folders.FirstOrDefault(x => x.Id == _view);
            items = _tickets.Where(t => t.State != StateKind.Geschlossen && f != null && f.TicketIds.Contains(t.Id));
            title = f?.Name ?? "";
        }

        var q = _search.Text.Trim();
        if (q.Length > 0)
            items = items.Where(t => $"{t.Number} {t.CustomerName} {t.Title} {t.LastInternalNote}".Contains(q, StringComparison.OrdinalIgnoreCase));
        var list = items.ToList();
        _viewTitle.Text = $"{title}  ({list.Count})";

        var selected = SelectedIds().ToHashSet();
        _list.BeginUpdate();
        _list.Items.Clear();
        _list.Groups.Clear();

        ListViewGroup Group(string key, string header)
        {
            // Fußzeile (leer) = etwas Abstand zur nächsten Prioritätsgruppe
            var g = new ListViewGroup(header) { Tag = key, Footer = "\u00A0", CollapsedState = _store.CollapsedGroups.GetValueOrDefault(key) ? ListViewGroupCollapsedState.Collapsed : ListViewGroupCollapsedState.Expanded };
            _list.Groups.Add(g);
            return g;
        }

        if (_view == ViewClosed)
        {
            var g = Group("geschlossen", "Geschlossen");
            foreach (var t in list.OrderByDescending(t => t.UpdatedAt)) AddItem(t, g);
        }
        else
        {
            // Priorität 4 (hoch) oben … 1 (niedrig) unten, darin nach Status und dann neueste Änderung zuerst;
            // terminierte Tickets in eigenem einklappbaren Block
            static int StateRank(StateKind k) => k switch
            {
                StateKind.Neu => 0, StateKind.Offen => 1, StateKind.WartenAufErinnerung => 2,
                StateKind.WartenAufKunde => 3, StateKind.WartenAufSchliessen => 4, StateKind.Terminiert => 5, _ => 6
            };
            string[] names = { "", "niedrig", "normal", "erhöht", "hoch" };
            for (int p = 4; p >= 1; p--)
            {
                var inPrio = list.Where(t => t.Priority == p && t.State != StateKind.Terminiert)
                    .OrderBy(t => StateRank(t.State)).ThenByDescending(t => t.UpdatedAt).ToList();
                if (inPrio.Count == 0) continue;
                var g = Group($"prio{p}", $"Priorität {p} – {names[p]}   ({inPrio.Count})");
                foreach (var t in inPrio) AddItem(t, g);
            }
            var appts = list.Where(t => t.State == StateKind.Terminiert).OrderBy(t => t.PendingTime ?? DateTime.MaxValue).ToList();
            if (appts.Count > 0)
            {
                var next = appts[0].PendingTime;
                var g = Group("terminiert", $"📅 Terminiert   ({appts.Count})" + (next.HasValue ? $"   –   nächster Termin: {next:ddd dd.MM. HH:mm}" : ""));
                foreach (var t in appts) AddItem(t, g);
            }
        }

        foreach (ListViewItem it in _list.Items) it.Selected = selected.Contains((int)it.Tag!);
        _list.EndUpdate();
    }

    private void AddItem(Ticket t, ListViewGroup g)
    {
        var note = t.LastInternalNote.ReplaceLineEndings(" · ");
        if (note.Length > 200) note = note[..200] + " …";
        var item = new ListViewItem(new[] { t.Number, t.CustomerName, t.Title, StatusText(t), note }, g) { Tag = t.Id };

        var folder = _store.FolderOf(t.Id);
        if (folder != null && _view == ViewAll) item.ToolTipText = "Ordner: " + folder.Name;
        if (t.Priority == 4) item.Font = new Font(_list.Font, FontStyle.Bold);
        if (t.State == StateKind.WartenAufErinnerung && t.PendingTime <= DateTime.Now)
            item.BackColor = Theme.DueRow;  // Erinnerung fällig
        if (t.State == StateKind.Terminiert && t.PendingTime <= DateTime.Now)
            item.BackColor = Theme.DueRow;  // Termin erreicht → wie fällige Erinnerung
        else if (t.State == StateKind.Terminiert && t.PendingTime?.Date == DateTime.Today)
            item.BackColor = Theme.TodayRow;  // Termin heute
        if (t.State == StateKind.Neu)
            item.ForeColor = Theme.NewText;
        _list.Items.Add(item);
    }

    private static string StatusText(Ticket t) =>
        t.State.NeedsTimestamp() && t.PendingTime is { } p
            ? $"{t.State.Display()} ({p:dd.MM. HH:mm})"
            : t.State.Display();

    // =====================================================================
    // Ordner
    // =====================================================================
    private void CreateFolder()
    {
        var f = new UserFolder { Name = "Neuer Ordner" };
        _store.Folders.Add(f);
        _store.Save();
        RenderFolders();
        var node = _folders.Nodes.Cast<TreeNode>().First(n => (string)n.Tag == f.Id);
        node.Text = f.Name;
        node.BeginEdit();
    }

    private void DeleteSelectedFolder()
    {
        if (_folders.SelectedNode?.Tag is not string id || id == ViewAll) return;
        var f = _store.Folders.First(x => x.Id == id);
        if (MessageBox.Show($"Ordner \"{f.Name}\" löschen?\nDie Tickets bleiben unter \"Alle meine Tickets\" erhalten.", "Ordner löschen",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        _store.Folders.Remove(f);
        _store.Save();
        _view = ViewAll;
        RenderAll();
    }

    private TreeNode? _dropHighlight;
    private void HighlightDropTarget(TreeNode? node)
    {
        if (_dropHighlight == node) return;
        if (_dropHighlight != null) _dropHighlight.BackColor = _dropHighlight.ForeColor == DueFore ? DueBack : Color.Empty;
        _dropHighlight = node;
        if (node != null) node.BackColor = Theme.Selected;
    }

    // =====================================================================
    // Tabs
    // =====================================================================
    private IEnumerable<int> SelectedIds() => _list.SelectedItems.Cast<ListViewItem>().Select(i => (int)i.Tag!);

    private void OpenSelected()
    {
        foreach (var id in SelectedIds().ToList())
            if (_tickets.FirstOrDefault(t => t.Id == id) is { } t) OpenTicket(t);
    }

    private void OpenTicket(Ticket t)
    {
        foreach (TabPage p in _tabs.TabPages)
            if (p.Tag is int id && id == t.Id) { _tabs.SelectedTab = p; return; }

        var title = t.Title.Length > 22 ? t.Title[..22] + "…" : t.Title;
        var page = new TabPage($"#{t.Number} {title}") { Tag = t.Id, ToolTipText = t.Title };
        var view = new TicketView(_svc, _store, _settings, t, () => _ = LoadTicketsAsync(),
            ownerChanged: () => BeginInvoke(() => { var i = _tabs.TabPages.IndexOf(page); if (i > 0) CloseTab(i); }));
        page.Controls.Add(view);
        _tabs.TabPages.Add(page);
        _tabs.SelectedTab = page;
        _ = view.LoadAsync();
    }

    private void CloseTab(int index)
    {
        if (index <= 0) return;
        var page = _tabs.TabPages[index];
        _tabs.SelectedIndex = Math.Max(0, index - 1);
        _tabs.TabPages.Remove(page);
        page.Dispose();
    }

    private static Rectangle CloseRect(Rectangle tab) => new(tab.Right - 20, tab.Top + (tab.Height - 16) / 2, 16, 16);

    private void DrawTab(object? sender, DrawItemEventArgs e)
    {
        var page = _tabs.TabPages[e.Index];
        var r = e.Bounds;
        bool sel = e.Index == _tabs.SelectedIndex;
        using (var bg = new SolidBrush(sel ? Theme.TabSelected : Theme.TabNormal))
            e.Graphics.FillRectangle(bg, r);

        var textRect = new Rectangle(r.X + 6, r.Y, r.Width - (e.Index > 0 ? 26 : 12), r.Height);
        TextRenderer.DrawText(e.Graphics, page.Text, sel ? new Font(Font, FontStyle.Bold) : Font, textRect, Theme.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        if (e.Index > 0)
            TextRenderer.DrawText(e.Graphics, "✕", Font, CloseRect(r), Theme.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    // =====================================================================
    // Fenster / Spaltenbreiten merken
    // =====================================================================
    private void RestoreWindow()
    {
        var lay = _store.Layout;
        if (lay.WindowBounds is { Length: 4 } b)
        {
            var rect = new Rectangle(b[0], b[1], Math.Max(800, b[2]), Math.Max(500, b[3]));
            // nur übernehmen, wenn das Fenster noch auf einem vorhandenen Bildschirm liegt
            if (Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(rect)))
            {
                StartPosition = FormStartPosition.Manual;
                Bounds = rect;
            }
        }
        if (lay.Maximized) WindowState = FormWindowState.Maximized;
    }

    private bool _fitting;
    private void FitLastColumn()
    {
        if (_fitting || _list.Columns.Count == 0) return;
        _fitting = true;
        try
        {
            var others = _list.Columns.Cast<ColumnHeader>().Take(_list.Columns.Count - 1).Sum(c => c.Width);
            _list.Columns[^1].Width = Math.Max(150, _list.ClientSize.Width - others - 2);
        }
        finally { _fitting = false; }
    }

    private void SaveLayout()
    {
        var lay = _store.Layout;
        var r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        lay.WindowBounds = new[] { r.X, r.Y, r.Width, r.Height };
        lay.Maximized = WindowState == FormWindowState.Maximized;
        lay.ColumnWidths = _list.Columns.Cast<ColumnHeader>().Select(c => c.Width).ToList();
    }

    // =====================================================================
    // Einstellungen
    // =====================================================================
    private void OnThemeChanged()
    {
        RenderAll();
        _tabs.Invalidate();
        foreach (TabPage p in _tabs.TabPages)
            if (p.Controls.Count > 0 && p.Controls[0] is TicketView v) v.ApplyTheme();
    }

    /// <summary>Datenordner wechseln: aktuelle Daten mitnehmen, merken, neu starten. true = Neustart läuft.</summary>
    private bool MoveDataDir(string target)
    {
        var current = AppPaths.DataDir;
        bool useExisting = false;
        if (AppPaths.HasData(target))
        {
            var r = MessageBox.Show($"Im Ordner\n{target}\nliegen bereits ZammadDesk-Daten.\n\n" +
                    "Ja: diese vorhandenen Daten verwenden\nNein: mit deinen aktuellen Daten überschreiben",
                    "Datenordner", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.Cancel) return false;
            useExisting = r == DialogResult.Yes;
        }
        else if (MessageBox.Show($"Benutzerdaten nach\n{target}\nkopieren und ZammadDesk neu starten?\n\nDie bisherigen Dateien in\n{current}\nbleiben als Sicherung liegen.",
                     "Datenordner", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return false;

        try
        {
            SaveLayout();
            _store.Save();
            if (!useExisting) AppPaths.CopyData(current, target);
            AppPaths.SetConfiguredDataDir(target);
        }
        catch (Exception ex)
        {
            ErrorDialog.Show(this, "Der Datenordner konnte nicht geändert werden", ex);
            return false;
        }
        Application.Restart();
        return true;
    }

    private void OpenSettings()
    {
        using var dlg = new SettingsForm(_settings);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        if (dlg.DarkMode != _settings.DarkMode)
        {
            _settings.SaveDarkMode(dlg.DarkMode);
            Theme.Set(dlg.DarkMode);
        }
        if (dlg.VmsUrl != _settings.VmsUrlTemplate || dlg.VmsUseFind != _settings.VmsUseFind || dlg.VmsTabs != _settings.VmsSearchTabs || dlg.VmsDelayMs != _settings.VmsDelayMs || dlg.VmsAfterKeys != _settings.VmsAfterKeys
            || dlg.VmsClick != new Point(_settings.VmsClickX, _settings.VmsClickY) || dlg.VmsClickWindow != _settings.VmsClickWindow)
            _settings.SaveVms(dlg.VmsUrl, dlg.VmsUseFind, dlg.VmsTabs, dlg.VmsDelayMs, dlg.VmsAfterKeys, dlg.VmsClick, dlg.VmsClickWindow);
        var wantDir = dlg.DataDir.Length == 0 ? AppPaths.DefaultDataDir : Environment.ExpandEnvironmentVariables(dlg.DataDir);
        if (!AppPaths.SamePath(wantDir, AppPaths.DataDir) && MoveDataDir(wantDir)) return;
        if (string.Equals(dlg.NewUrl, _settings.ZammadUrl.TrimEnd('/'), StringComparison.OrdinalIgnoreCase)) return;

        _settings.SaveUserUrl(dlg.NewUrl);
        if (MessageBox.Show("Die neue Adresse ist gespeichert und gilt ab der nächsten Anmeldung.\n\nJetzt abmelden und neu anmelden?",
                "Einstellungen", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        CredentialStore.Clear();
        LogoutRequested = true;
        Close();
    }

    // =====================================================================
    // Erinnerungen
    // =====================================================================
    private void CheckReminders()
    {
        var now = DateTime.Now;
        bool dueChanged = false;
        foreach (var t in _tickets)
        {
            if (t.PendingTime is not { } p) continue;

            if (t.State == StateKind.WartenAufErinnerung && p <= now && _notified.Add($"r{t.Id}:{p:o}"))
            {
                Balloon(t, "Erinnerung fällig", $"{t.CustomerName}\n{t.Title}");
                dueChanged = true;
            }

            if (t.State == StateKind.Terminiert && p > now.AddMinutes(-1)
                && p <= now.AddMinutes(_settings.AppointmentWarningMinutes) && _notified.Add($"t{t.Id}:{p:o}"))
                Balloon(t, $"Termin um {p:HH:mm} Uhr", $"{t.CustomerName}\n{t.Title}");

            // Zum Termin selbst: zweite Erinnerung (nur für heutige Termine, damit alte nicht beim Start nachkommen)
            if (t.State == StateKind.Terminiert && p <= now && p.Date == now.Date && _notified.Add($"T{t.Id}:{p:o}"))
            {
                Balloon(t, $"Termin jetzt ({p:HH:mm} Uhr)", $"{t.CustomerName}\n{t.Title}");
                dueChanged = true;
            }
        }
        if (dueChanged) RenderAll();   // Zeile und Ordner sofort rot markieren, nicht erst beim nächsten Aktualisieren
    }

    private void Balloon(Ticket t, string title, string text)
    {
        System.Media.SystemSounds.Exclamation.Play();   // Ton bei jeder Erinnerung / jedem Termin
        _balloonTicketId = t.Id;
        _notify.ShowBalloonTip(10_000, title, text, ToolTipIcon.Info);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _notify.Dispose(); _refreshTimer.Dispose(); _reminderTimer.Dispose(); }
        base.Dispose(disposing);
    }
}
