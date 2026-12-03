using System.Diagnostics;

namespace RadarTray;

/// <summary>
/// Reader for everything the radar has written: every scheduled search brief,
/// the daily syntheses and the weekly ones, newest first.
/// </summary>
public sealed class ReportsForm : Form
{
    private static readonly Color Bg = Color.FromArgb(24, 26, 30);
    private static readonly Color Panel = Color.FromArgb(32, 35, 40);
    private static readonly Color Fg = Color.FromArgb(226, 232, 238);

    private readonly AppConfig _cfg;
    private readonly ListView _list = new();
    private readonly MarkdownView _view = new();
    private readonly TextBox _filter = new();
    private readonly Label _status = new();
    private readonly Label _state = new();
    private readonly ComboBox _model = new();
    private readonly FileSystemWatcher? _watcher;
    private readonly System.Windows.Forms.Timer _debounce = new() { Interval = 900 };
    private readonly TabControl _tabs = new();
    private readonly DownloadsPanel _downloads;
    private readonly BestModelsPanel _best = new();

    private readonly SplitContainer _split;
    private List<ReportEntry> _all = [];
    private string? _current;
    private bool _showedBest;

    public ReportsForm(AppConfig cfg)
    {
        _cfg = cfg;
        _downloads = new DownloadsPanel(cfg);

        Text = "AI Teacher Radar — reports";
        Size = new Size(1120, 760);
        MinimumSize = new Size(760, 480);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Bg;
        ForeColor = Fg;
        Font = new Font("Segoe UI", 9.5f);
        ShowInTaskbar = true;

        // ---- toolbar ----
        var bar = new Panel { Dock = DockStyle.Top, Height = 42, BackColor = Panel };

        _filter.SetBounds(10, 9, 260, 24);
        _filter.BackColor = Bg;
        _filter.ForeColor = Fg;
        _filter.BorderStyle = BorderStyle.FixedSingle;
        _filter.PlaceholderText = "Filter by date, kind or title…";
        _filter.TextChanged += (_, _) => Populate();

        var refresh = Button("Refresh", 280);
        refresh.Click += (_, _) => Reload();

        var folder = Button("Open folder", 366);
        folder.Click += (_, _) => Open(_cfg.OutputFolder);

        var editor = Button("Open in editor", 476);
        editor.Click += (_, _) => { if (_current is not null) Open(_current); };

        var dlFolder = new Button
        {
            Bounds = new Rectangle(606, 8, 28, 26),
            FlatStyle = FlatStyle.Flat,
            Image = FolderGlyph.Small(),
            ImageAlign = ContentAlignment.MiddleCenter,
            BackColor = Color.FromArgb(46, 51, 58),
            ForeColor = Fg,
        };
        dlFolder.FlatAppearance.BorderColor = Color.FromArgb(70, 78, 88);
        new ToolTip().SetToolTip(dlFolder, "Open downloads folder");
        dlFolder.Click += (_, _) =>
        {
            _tabs.SelectedIndex = 1;
            Open(_cfg.DownloadsFolder);
        };

        // Which model a manually-run job should use; the queue keeps whatever
        // was chosen when the job was submitted.
        var modelLabel = new Label
        {
            Text = "Model",
            Bounds = new Rectangle(642, 13, 56, 18),   // "Model" clips at 44px
            ForeColor = Color.FromArgb(150, 160, 172)
        };
        _model.SetBounds(702, 9, 250, 24);
        _model.DropDownStyle = ComboBoxStyle.DropDownList;
        _model.FlatStyle = FlatStyle.Flat;
        _model.BackColor = Bg;
        _model.ForeColor = Fg;
        _model.Items.Add(DefaultChoice);
        _model.SelectedIndex = 0;
        new ToolTip().SetToolTip(_model, "LLM used by jobs you start from the tray");
        _model.SelectedIndexChanged += (_, _) => ModelChanged?.Invoke(SelectedModel);

        bar.Controls.AddRange([_filter, refresh, folder, editor, dlFolder, modelLabel, _model]);

        // ---- split ----
        _split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(48, 53, 60),
            FixedPanel = FixedPanel.Panel1
        };

        _list.Dock = DockStyle.Fill;
        _list.View = View.Details;
        _list.FullRowSelect = true;
        _list.MultiSelect = false;
        _list.HideSelection = false;
        _list.BackColor = Panel;
        _list.ForeColor = Fg;
        _list.BorderStyle = BorderStyle.None;
        _list.Columns.Add("When", 90);
        _list.Columns.Add("Kind", 150);
        _list.Columns.Add("Items", 60, HorizontalAlignment.Right);
        _list.SelectedIndexChanged += (_, _) => ShowSelected();
        _list.DoubleClick += (_, _) => { if (_current is not null) Open(_current); };

        _view.Dock = DockStyle.Fill;
        _view.Font = new Font("Segoe UI", 9.5f);
        _view.ApplyTheme(Bg, Fg);

        _split.Panel1.Controls.Add(_list);
        _split.Panel2.Controls.Add(_view);

        _tabs.Dock = DockStyle.Fill;
        var reportsPage = new TabPage("Reports") { BackColor = Bg, ForeColor = Fg };
        reportsPage.Controls.Add(_split);
        var downloadsPage = new TabPage("Downloads") { BackColor = Bg, ForeColor = Fg };
        downloadsPage.Controls.Add(_downloads);
        _tabs.TabPages.Add(reportsPage);
        _tabs.TabPages.Add(downloadsPage);
        var bestPage = new TabPage("All-time best") { BackColor = Bg, ForeColor = Fg };
        bestPage.Controls.Add(_best);
        _tabs.TabPages.Add(bestPage);
        _tabs.SelectedIndex = 2;

        // One strip at the bottom: what you are reading on the left, what the
        // radar is doing on the right, so this window alone tells you both.
        var strip = new Panel { Dock = DockStyle.Bottom, Height = 22, BackColor = Bg };

        _state.Dock = DockStyle.Right;
        _state.Width = 430;
        _state.TextAlign = ContentAlignment.MiddleRight;
        _state.ForeColor = Color.FromArgb(150, 160, 172);
        _state.Padding = new Padding(0, 0, 12, 0);
        _state.Text = "connecting…";

        _status.Dock = DockStyle.Fill;
        _status.TextAlign = ContentAlignment.MiddleLeft;
        _status.ForeColor = Color.FromArgb(150, 160, 172);
        _status.Padding = new Padding(10, 0, 0, 0);

        strip.Controls.Add(_status);
        strip.Controls.Add(_state);

        var banner = new Label
        {
            Dock = DockStyle.Top,
            Height = 28,
            Text = "A fitness score is a review. It is not a license and not a download.",
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(12, 0, 8, 0),
            ForeColor = Color.FromArgb(224, 177, 90),
            BackColor = Color.FromArgb(36, 32, 24),
        };

        Controls.AddRange([_tabs, strip, banner, bar]);

        // A run finishing mid-read should show up without a manual refresh.
        try
        {
            if (Directory.Exists(_cfg.OutputFolder))
            {
                // Raising starts in OnHandleCreated, not here: the tray builds
                // this form at startup and only shows it on demand, so until
                // then there is no handle to marshal onto.
                _watcher = new FileSystemWatcher(_cfg.OutputFolder, "*.md")
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size
                };
                FileSystemEventHandler bump = (_, _) => Bump();
                _watcher.Created += bump;
                _watcher.Changed += bump;
                _watcher.Deleted += bump;
            }
        }
        catch
        {
            // Watching is a convenience; the Refresh button is the guarantee.
        }
        // Normally OnHandleCreated arms it, but that can already have run.
        if (IsHandleCreated) SetWatching(true);
        _debounce.Tick += (_, _) => { _debounce.Stop(); Reload(); };

        FormClosing += (_, e) =>
        {
            if (e.CloseReason != CloseReason.UserClosing) return;
            e.Cancel = true;
            Hide();
        };

        Reload();
    }

    /// <summary>
    /// Watcher events arrive on thread-pool threads, where anything that
    /// escapes takes the whole tray down with it. The handle can also go away
    /// between the check and the call, so the marshal stays guarded too.
    /// </summary>
    private void Bump()
    {
        if (IsDisposed || !IsHandleCreated) return;
        try
        {
            BeginInvoke(() => { _debounce.Stop(); _debounce.Start(); });
        }
        catch (InvalidOperationException)
        {
            // Handle went away mid-marshal (ObjectDisposedException derives
            // from this one); the Refresh button still works.
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Only now can Bump marshal, so only now is it safe to listen.
        SetWatching(true);
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        SetWatching(false);
        base.OnHandleDestroyed(e);
    }

    private void SetWatching(bool on)
    {
        if (_watcher is null) return;
        try
        {
            _watcher.EnableRaisingEvents = on;
        }
        catch (ObjectDisposedException)
        {
            // Disposed ahead of the handle teardown; nothing left to arm.
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!_showedBest && _tabs.TabCount > 2)
        {
            _tabs.SelectedIndex = 2;
            _showedBest = true;
        }
        // Set once the form has its real width, or the value is discarded.
        var wanted = 330;
        var max = Math.Max(_split.Panel1MinSize + 1, _split.Width - _split.Panel2MinSize - 6);
        _split.SplitterDistance = Math.Clamp(wanted, _split.Panel1MinSize + 1, max);
        // Otherwise the combo opens highlighted and swallows arrow keys.
        ActiveControl = _list;
    }

    private static Button Button(string text, int x)
    {
        var b = new Button
        {
            Text = text,
            Bounds = new Rectangle(x, 8, text.Length * 8 + 26, 26),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(46, 51, 58),
            ForeColor = Fg
        };
        b.FlatAppearance.BorderColor = Color.FromArgb(70, 78, 88);
        return b;
    }

    public void ShowDownloadsTab()
    {
        _tabs.SelectedIndex = 1;
        Show();
        WindowState = FormWindowState.Normal;
        BringToFront();
        Activate();
    }

    public void BindDownloads(IReadOnlyList<DownloadRow> rows, string folder, bool hfAuth = false) =>
        _downloads.Bind(rows, folder, hfAuth);

    public void BindBest(bool ok, IReadOnlyList<BestModelRow> rows) => _best.Bind(ok, rows);

    private const string DefaultChoice = "(configured default)";

    /// <summary>Raised when the user picks a different model; null = default.</summary>
    public event Action<string?>? ModelChanged;

    /// <summary>The model manual runs should use, or null for the default.</summary>
    public string? SelectedModel =>
        _model.SelectedItem is string s && !s.StartsWith(DefaultChoice, StringComparison.Ordinal)
            ? s : null;

    /// <summary>
    /// Fill the picker once Ollama has answered. Keeps the current choice if it
    /// still exists, so a refresh never silently changes what you selected.
    /// </summary>
    public void SetModels(IReadOnlyList<string> names, string? fallback, string? prefer)
    {
        var wanted = SelectedModel ?? prefer;
        _model.BeginUpdate();
        _model.Items.Clear();
        _model.Items.Add(fallback is null ? DefaultChoice : $"{DefaultChoice} — {fallback}");
        foreach (var n in names) _model.Items.Add(n);
        var index = wanted is null ? 0 : _model.Items.IndexOf(wanted);
        _model.SelectedIndex = index >= 0 ? index : 0;
        _model.EndUpdate();
    }

    /// <summary>Live radar state, pushed in by the tray on each poll.</summary>
    public void SetState(string headline, Color colour)
    {
        _state.Text = headline;
        _state.ForeColor = colour;
    }

    public void Reload()
    {
        var keep = _current;
        _all = Reports.Scan(_cfg.OutputFolder);
        Populate();

        if (keep is not null)
        {
            foreach (ListViewItem row in _list.Items)
                if (((ReportEntry)row.Tag!).Path == keep) { row.Selected = true; return; }
        }
        if (_list.Items.Count > 0 && _list.SelectedItems.Count == 0)
            _list.Items[0].Selected = true;
    }

    private void Populate()
    {
        var needle = _filter.Text.Trim();
        var shown = _all.Where(r =>
            needle.Length == 0 ||
            r.Title.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
            r.KindLabel.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
            r.DateLabel.Contains(needle, StringComparison.OrdinalIgnoreCase)).ToList();

        _list.BeginUpdate();
        _list.Items.Clear();
        _list.Groups.Clear();

        var groups = new Dictionary<string, ListViewGroup>();
        foreach (var r in shown)
        {
            if (!groups.TryGetValue(r.DateLabel, out var group))
            {
                group = new ListViewGroup(r.DateLabel) { HeaderAlignment = HorizontalAlignment.Left };
                groups[r.DateLabel] = group;
                _list.Groups.Add(group);
            }

            var row = new ListViewItem([r.Slot, r.KindLabel, r.Items > 0 ? r.Items.ToString() : "—"])
            {
                Tag = r,
                Group = group,
                ForeColor = r.Kind switch
                {
                    ReportKind.Daily => Color.FromArgb(120, 200, 255),
                    ReportKind.Weekly => Color.FromArgb(170, 160, 255),
                    ReportKind.Deferred => Color.FromArgb(243, 180, 90),
                    _ => Fg
                }
            };
            _list.Items.Add(row);
        }
        _list.EndUpdate();

        _status.Text = shown.Count == _all.Count
            ? $"{_all.Count} report(s)"
            : $"{shown.Count} of {_all.Count} report(s)";
    }

    private void ShowSelected()
    {
        if (_list.SelectedItems.Count == 0) return;
        var entry = (ReportEntry)_list.SelectedItems[0].Tag!;
        _current = entry.Path;
        _view.RenderFile(entry.Path);
        _status.Text = $"{entry.Path}   ·   written {entry.Modified:ddd dd MMM HH:mm}";
    }

    private static void Open(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not open {target}:\n{ex.Message}", "AI Teacher Radar",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _watcher?.Dispose();
            _debounce.Dispose();
        }
        base.Dispose(disposing);
    }
}
