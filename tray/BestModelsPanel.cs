using System.Diagnostics;

namespace RadarTray;

/// <summary>
/// The ten highest fitness scores stored so far. Read-only: opening a row
/// opens the model page and does not queue a download.
/// </summary>
internal sealed class BestModelsPanel : UserControl
{
    private static readonly Color Panel = Color.FromArgb(32, 35, 40);
    private static readonly Color Fg = Color.FromArgb(226, 232, 238);

    private readonly ListView _list = new();
    private readonly Label _status = new();

    public BestModelsPanel()
    {
        Dock = DockStyle.Fill;
        BackColor = Panel;

        var note = new Label
        {
            Dock = DockStyle.Top,
            Height = 36,
            Text = "The ten models with the highest fitness stored so far. A fitness score is a review. It is not a license and not a download.",
            ForeColor = Color.FromArgb(224, 177, 90),
            BackColor = Color.FromArgb(36, 32, 24),
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(10, 0, 8, 0),
        };

        _list.Dock = DockStyle.Fill;
        _list.View = View.Details;
        _list.FullRowSelect = true;
        _list.MultiSelect = false;
        _list.HideSelection = false;
        _list.BackColor = Panel;
        _list.ForeColor = Fg;
        _list.BorderStyle = BorderStyle.None;
        _list.Columns.Add("#", 36, HorizontalAlignment.Right);
        _list.Columns.Add("Model", 360);
        _list.Columns.Add("Params", 70);
        _list.Columns.Add("Fitness", 70);
        _list.Columns.Add("Score", 70, HorizontalAlignment.Right);
        _list.Columns.Add("License", 110);
        _list.Columns.Add("Fits this rig", 250);
        _list.Columns.Add("First seen", 100);
        _list.DoubleClick += (_, _) => OpenSelected();

        _status.Dock = DockStyle.Bottom;
        _status.Height = 22;
        _status.ForeColor = Color.FromArgb(150, 160, 172);
        _status.TextAlign = ContentAlignment.MiddleLeft;
        _status.Padding = new Padding(8, 0, 0, 0);
        _status.Text = "Reading the stored scores…";

        Controls.Add(_list);
        Controls.Add(_status);
        Controls.Add(note);
    }

    public void Bind(bool ok, IReadOnlyList<BestModelRow> rows)
    {
        _list.BeginUpdate();
        _list.Items.Clear();
        if (ok)
        {
            foreach (var row in rows.Take(10))
            {
                _list.Items.Add(new ListViewItem([
                    row.Rank.ToString(),
                    row.ModelId,
                    row.Params,
                    row.Fitness,
                    row.Score,
                    row.License,
                    row.Fits,
                    row.FirstSeen,
                ])
                {
                    Tag = row,
                    ForeColor = Fg,
                });
            }
        }
        _list.EndUpdate();
        _status.Text = !ok
            ? "The all-time best list did not load."
            : rows.Count == 0
                ? "No scored models are stored yet."
                : $"{Math.Min(rows.Count, 10)} model(s). Double-click opens the model page.";
    }

    private void OpenSelected()
    {
        if (_list.SelectedItems.Count == 0) return;
        if (_list.SelectedItems[0].Tag is not BestModelRow row) return;
        if (!row.Url.StartsWith("https://huggingface.co/", StringComparison.Ordinal)) return;
        try
        {
            Process.Start(new ProcessStartInfo(row.Url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not open {row.Url}:\n{ex.Message}", "AI Teacher Radar",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
