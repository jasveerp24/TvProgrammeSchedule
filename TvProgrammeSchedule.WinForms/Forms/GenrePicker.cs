namespace TvProgrammeSchedule.WinForms.Forms;

// Looks like the other drop-downs, but opens a tick list so several genres can be chosen.
// Nothing ticked means "All genres". The list shows at most 10 rows and opens downwards.
internal sealed class GenrePicker : ComboBox
{
    private const string allGenres = "All genres";
    private readonly CheckedListBox list = new CheckedListBox
    {
        CheckOnClick = true,
        IntegralHeight = false,
        BorderStyle = BorderStyle.None,
        BackColor = Color.White
    };
    private readonly ToolStripDropDown popup = new ToolStripDropDown { Padding = Padding.Empty, AutoClose = true };
    private readonly List<(int id, string name)> choices = new List<(int id, string name)>();
    private bool updating;

    internal event EventHandler? SelectionChanged;

    internal GenrePicker()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        Font = Ui.SharedFont("Segoe UI", 9);
        Height = 30;
        FlatStyle = FlatStyle.Flat;
        BackColor = Color.White;
        list.Font = Font;
        list.Items.Add(allGenres, true);
        list.ItemCheck += delegate(object? sender, ItemCheckEventArgs args)
        {
            if (!updating)
            {
                // ItemCheck runs before the tick changes, so tidy up afterwards.
                int index = args.Index;
                BeginInvoke(new Action(() => ticked(index)));
            }
        };
        ToolStripControlHost host = new ToolStripControlHost(list) { Margin = Padding.Empty, Padding = Padding.Empty, AutoSize = false };
        popup.Items.Add(host);
        popup.Closed += delegate { Invalidate(); };
        showSummary();
        Disposed += delegate { popup.Dispose(); };
    }

    // The genre IDs ticked; empty means all genres.
    internal List<int> selectedIds
    {
        get
        {
            List<int> ids = new List<int>();
            for (int index = 1; index < list.Items.Count; index++)
            {
                if (list.GetItemChecked(index))
                {
                    ids.Add(choices[index - 1].id);
                }
            }
            return ids;
        }
    }

    internal IReadOnlyList<(int id, string name)> allChoices
    {
        get { return choices; }
    }

    internal void setChoices(IEnumerable<(int id, string name)> genres)
    {
        List<int> keep = selectedIds;
        choices.Clear();
        choices.AddRange(genres);
        updating = true;
        list.Items.Clear();
        list.Items.Add(allGenres);
        foreach ((int id, string name) genre in choices)
        {
            list.Items.Add(genre.name);
        }
        updating = false;
        select(keep);
    }

    // Ticks exactly these genres; IDs that are not in the list are ignored.
    internal void select(IEnumerable<int> ids)
    {
        HashSet<int> wanted = new HashSet<int>(ids);
        updating = true;
        bool any = false;
        for (int index = 1; index < list.Items.Count; index++)
        {
            bool tick = wanted.Contains(choices[index - 1].id);
            list.SetItemChecked(index, tick);
            if (tick)
            {
                any = true;
            }
        }
        list.SetItemChecked(0, !any);
        updating = false;
        showSummary();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ticked(int index)
    {
        if (IsDisposed)
        {
            return;
        }
        updating = true;
        if (index == 0 && list.GetItemChecked(0))
        {
            for (int other = 1; other < list.Items.Count; other++)
            {
                list.SetItemChecked(other, false);
            }
        }
        else if (index > 0 && list.GetItemChecked(index))
        {
            list.SetItemChecked(0, false);
        }
        // Unticking the last genre goes back to All genres.
        list.SetItemChecked(0, selectedIds.Count == 0);
        updating = false;
        showSummary();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void showSummary()
    {
        List<string> names = new List<string>();
        for (int index = 1; index < list.Items.Count; index++)
        {
            if (list.GetItemChecked(index))
            {
                names.Add(choices[index - 1].name);
            }
        }
        string text = allGenres;
        if (names.Count > 0)
        {
            text = string.Join(", ", names);
        }
        Items.Clear();
        Items.Add(text);
        SelectedIndex = 0;
        AccessibleDescription = "Genres: " + text;
    }

    private void openList()
    {
        if (!Enabled || popup.Visible)
        {
            return;
        }
        int rows = Math.Clamp(list.Items.Count, 1, Ui.MaximumDropDownRows);
        int height = list.ItemHeight * rows + 4;
        list.Size = new Size(Width, height);
        popup.Items[0].Size = list.Size;
        popup.Show(this, new Point(0, Height), ToolStripDropDownDirection.BelowRight);
        list.Focus();
    }

    protected override void WndProc(ref Message message)
    {
        const int leftButtonDown = 0x0201;
        const int leftButtonDoubleClick = 0x0203;
        // Open the tick list instead of the normal one-choice list.
        if (message.Msg == leftButtonDown || message.Msg == leftButtonDoubleClick)
        {
            Focus();
            openList();
            return;
        }
        base.WndProc(ref message);
    }

    protected override void OnKeyDown(KeyEventArgs args)
    {
        bool opens = args.KeyCode == Keys.F4 || args.KeyCode == Keys.Space || args.KeyCode == Keys.Enter ||
            (args.Alt && args.KeyCode == Keys.Down);
        // Arrow keys would otherwise change the one summary item.
        if (opens || args.KeyCode == Keys.Up || args.KeyCode == Keys.Down)
        {
            args.Handled = true;
            args.SuppressKeyPress = true;
            if (opens)
            {
                openList();
            }
            return;
        }
        base.OnKeyDown(args);
    }
}
