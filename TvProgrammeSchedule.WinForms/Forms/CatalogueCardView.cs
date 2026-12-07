using TvProgrammeSchedule.WinForms.Artwork;

namespace TvProgrammeSchedule.WinForms.Forms;

internal sealed record CatalogueCardEntry(int id, string title, string metadata, string description,
    string rating, string extra, string? imageSource, string? imagePath, int? customImageId, string? genreName,
    string? status = null, string? licence = null);

// The table and cards share the same filtered records and editor selection.
internal sealed class CatalogueCardView : Panel
{
    private const int pageSize = CatalogueCardLayout.pageSize;
    private readonly ArtworkImageService imageService;
    private readonly bool canEdit;
    private readonly string recordName;
    private readonly Action<int> selectRecord;
    private readonly Action<int> deleteRecord;
    private readonly Panel toolbar = new Panel { Height = 40, Dock = DockStyle.Top };
    private readonly Panel footer = new Panel { Height = 40, Dock = DockStyle.Bottom };
    private readonly Panel body = new Panel { Dock = DockStyle.Fill };
    private readonly FlowLayoutPanel cards = new CatalogueFlowPanel
    {
        Dock = DockStyle.Fill,
        AutoScroll = true,
        WrapContents = true,
        FlowDirection = FlowDirection.LeftToRight,
        Padding = new Padding(0, 2, 0, 2),
        BackColor = Ui.Background
    };
    private readonly Panel tableHost = Ui.Card();
    private readonly Button cardButton = Ui.Button("Cards", false);
    private readonly Button tableButton = Ui.Button("Table", false);
    private readonly Button deleteButton = Ui.Button("Delete selected", false);
    private readonly Button previous = Ui.Button("Previous", false);
    private readonly Button next = Ui.Button("Next", false);
    private readonly Label pageLabel = Ui.Label("Page", 9, false);
    // Type a page number and press Enter to jump straight to it.
    private readonly TextBox pageBox = new TextBox { TextAlign = HorizontalAlignment.Center, MaxLength = 4 };
    private readonly InputShell pageShell;
    private readonly Label pageTotal = Ui.Label("", 9, false);
    private readonly Label countLabel = Ui.Label("", 9, false);
    private readonly Label empty = new Label();
    private readonly ToolTip tips = PreferencesService.createToolTip();
    private IReadOnlyList<CatalogueCardEntry> records = Array.Empty<CatalogueCardEntry>();
    private int pageIndex;
    private int selectedId;
    private bool cardsActive = true;
    private bool loading;
    private bool loadQueued;
    private bool arranging;
    private bool changingView;
    internal bool isTableView => !cardsActive && !changingView;
    internal event Action? tableShown;

    internal CatalogueCardView(DataGridView grid, ArtworkImageService imageService, bool canEdit,
        string recordName, Action<int> selectRecord, Action<int> deleteRecord)
    {
        this.imageService = imageService;
        this.canEdit = canEdit;
        this.recordName = recordName;
        if (recordName == "programmes") cardsActive = PreferencesService.account.programmeCards;
        else if (recordName == "series") cardsActive = PreferencesService.account.seriesCards;
        this.selectRecord = selectRecord;
        this.deleteRecord = deleteRecord;
        BackColor = Ui.Background;
        Dock = DockStyle.Fill;
        cardButton.SetBounds(0, 2, 76, 34);
        tableButton.SetBounds(82, 2, 76, 34);
        deleteButton.SetBounds(0, 2, 125, 34);
        deleteButton.ForeColor = Ui.Red;
        deleteButton.FlatAppearance.MouseOverBackColor = Ui.LightRed;
        deleteButton.FlatAppearance.MouseDownBackColor = Ui.LightRed;
        countLabel.AutoSize = false;
        countLabel.ForeColor = Ui.Muted;
        countLabel.TextAlign = ContentAlignment.MiddleRight;
        countLabel.AutoEllipsis = true;
        toolbar.Controls.AddRange(new Control[] { cardButton, tableButton, countLabel, deleteButton });
        previous.SetBounds(0, 4, 83, 32);
        next.SetBounds(0, 4, 65, 32);
        pageLabel.AutoSize = false;
        pageLabel.ForeColor = Ui.Muted;
        pageLabel.TextAlign = ContentAlignment.MiddleRight;
        pageTotal.AutoSize = false;
        pageTotal.ForeColor = Ui.Muted;
        pageTotal.TextAlign = ContentAlignment.MiddleLeft;
        pageBox.Font = Ui.SharedFont("Segoe UI", 9);
        pageBox.AccessibleName = "Page number";
        pageBox.KeyDown += delegate(object? sender, KeyEventArgs args)
        {
            if (args.KeyCode == Keys.Enter)
            {
                args.SuppressKeyPress = true;
                goToTypedPage();
            }
        };
        pageBox.KeyPress += delegate(object? sender, KeyPressEventArgs args)
        {
            if (!char.IsDigit(args.KeyChar) && !char.IsControl(args.KeyChar))
            {
                args.Handled = true;
            }
        };
        pageBox.Leave += delegate { goToTypedPage(); };
        // The same rounded frame as the form fields, smaller to suit the pager.
        pageShell = new InputShell(pageBox) { Height = 28 };
        footer.Controls.AddRange(new Control[] { previous, next, pageLabel, pageShell, pageTotal });
        tableHost.Dock = DockStyle.Fill;
        tableHost.Padding = new Padding(5);
        tableHost.Controls.Add(grid);
        empty.Font = Ui.SharedFont("Segoe UI", 10, FontStyle.Regular);
        empty.ForeColor = Ui.Muted;
        empty.TextAlign = ContentAlignment.MiddleCenter;
        empty.Dock = DockStyle.Fill;
        empty.BackColor = Ui.Background;
        body.Controls.AddRange(new Control[] { cards, tableHost, empty });
        Controls.Add(body);
        Controls.Add(footer);
        Controls.Add(toolbar);
        cardButton.Click += delegate { changeView(true); };
        tableButton.Click += delegate { changeView(false); };
        previous.Click += delegate { changePage(pageIndex - 1); };
        next.Click += delegate { changePage(pageIndex + 1); };
        deleteButton.Click += delegate
        {
            if (canEdit && records.Any(entry => entry.id == selectedId))
            {
                deleteRecord(selectedId);
            }
        };
        toolbar.Resize += delegate { arrangeToolbar(); };
        footer.Resize += delegate { arrangeFooter(); };
        cards.Resize += delegate { arrangeCards(); queueVisibleLoads(); };
        cards.Scroll += delegate { queueVisibleLoads(); };
        cards.MouseWheel += delegate { queueVisibleLoads(); };
        cards.Layout += delegate { queueVisibleLoads(); };
        VisibleChanged += delegate { queueVisibleLoads(); };
        HandleCreated += delegate { queueVisibleLoads(); };
        tips.SetToolTip(cardButton, "Browse artwork cards");
        tips.SetToolTip(tableButton, "Show the compact table");
        tips.SetToolTip(deleteButton, "Delete the selected record");
        updateView();
        arrangeToolbar();
        arrangeFooter();
    }

    internal void setLoading(bool value)
    {
        loading = value;
        updateStatus();
    }

    internal void setRecords(IReadOnlyList<CatalogueCardEntry> entries, int selection, bool resetPage)
    {
        records = entries;
        selectedId = selection;
        if (resetPage)
        {
            pageIndex = 0;
        }
        pageIndex = CatalogueCardLayout.clampPage(pageIndex, records.Count);
        if (cardsActive)
        {
            rebuildCards();
        }
        updateStatus();
    }

    internal void setSelected(int id, bool reveal = false)
    {
        selectedId = id;
        if (cardsActive && reveal)
        {
            int index = findIndex(id);
            if (index >= 0 && index / pageSize != pageIndex)
            {
                pageIndex = index / pageSize;
                rebuildCards();
            }
        }
        foreach (Control child in cards.Controls)
        {
            if (child is CatalogueArtworkCard card)
            {
                card.setSelected(card.entry.id == id);
                if (reveal && card.entry.id == id)
                {
                    cards.ScrollControlIntoView(card);
                }
            }
        }
        updateStatus();
        queueVisibleLoads();
    }

    private int findIndex(int id)
    {
        for (int index = 0; index < records.Count; index++)
        {
            if (records[index].id == id)
            {
                return index;
            }
        }
        return -1;
    }

    private int lastPage()
    {
        return CatalogueCardLayout.lastPage(records.Count);
    }

    private void changeView(bool useCards)
    {
        if (cardsActive == useCards)
        {
            return;
        }
        // Proposal previews have no persistent preference.
        AccountPreferences next = PreferencesService.account;
        bool persist = true;
        if (recordName == "programmes") next = next with { programmeCards = useCards };
        else if (recordName == "series") next = next with { seriesCards = useCards };
        else persist = false;
        if (persist && !PreferencesService.trySave(PreferencesService.device, next, out string message))
        {
            Feedback.Warning(message);
            return;
        }
        changingView = true;
        try
        {
            cardsActive = useCards;
            if (cardsActive)
            {
                int index = findIndex(selectedId);
                if (index >= 0)
                {
                    pageIndex = index / pageSize;
                }
                rebuildCards();
            }
            else
            {
                disposeCards();
            }
            updateView();
        }
        finally
        {
            changingView = false;
        }
        if (cardsActive)
        {
            setSelected(selectedId, true);
        }
        else
        {
            tableShown?.Invoke();
        }
    }

    private void changePage(int index)
    {
        if (index < 0 || index > lastPage() || index == pageIndex)
        {
            return;
        }
        pageIndex = index;
        rebuildCards();
        updateStatus();
    }

    private void goToTypedPage()
    {
        if (int.TryParse(pageBox.Text, out int typed))
        {
            changePage(Math.Clamp(typed, 1, lastPage() + 1) - 1);
        }
        // Shows the real page again after a jump, an out-of-range number or an empty box.
        updateStatus();
        pageBox.SelectAll();
    }

    private void updateView()
    {
        cards.Visible = cardsActive;
        tableHost.Visible = !cardsActive;
        footer.Visible = cardsActive;
        if (cardsActive)
        {
            cards.BringToFront();
        }
        else
        {
            tableHost.BringToFront();
        }
        setToggleStyle(cardButton, cardsActive);
        setToggleStyle(tableButton, !cardsActive);
        updateStatus();
        arrangeToolbar();
        queueVisibleLoads();
    }

    private static void setToggleStyle(Button button, bool selected)
    {
        button.BackColor = Color.White;
        button.ForeColor = Ui.Ink;
        button.FlatAppearance.BorderColor = Ui.InputBorder;
        if (selected)
        {
            button.BackColor = Ui.PaleBlue;
            button.ForeColor = Ui.Blue;
            button.FlatAppearance.BorderColor = Ui.Blue;
        }
        button.Invalidate();
    }

    private void updateStatus()
    {
        countLabel.Text = records.Count + " " + recordName;
        pageBox.Text = (pageIndex + 1).ToString();
        pageBox.Enabled = !loading && lastPage() > 0;
        pageTotal.Text = "of " + (lastPage() + 1);
        previous.Enabled = pageIndex > 0 && !loading;
        next.Enabled = pageIndex < lastPage() && !loading;
        deleteButton.Visible = canEdit && cardsActive;
        int selectionIndex = findIndex(selectedId);
        deleteButton.Enabled = !loading && selectionIndex >= 0 && selectionIndex / pageSize == pageIndex;
        bool showEmpty = cardsActive && records.Count == 0;
        empty.Visible = showEmpty;
        if (showEmpty)
        {
            empty.Text = "No " + recordName + " found.\nTry changing your search or filters.";
            if (loading)
            {
                empty.Text = "Loading " + recordName + "…";
            }
            empty.BringToFront();
        }
    }

    private void arrangeToolbar()
    {
        int right = toolbar.ClientSize.Width;
        if (canEdit && cardsActive)
        {
            deleteButton.Left = Math.Max(164, right - deleteButton.Width);
            right = deleteButton.Left - 5;
        }
        countLabel.SetBounds(163, 2, Math.Max(0, right - 163), 34);
    }

    private void arrangeFooter()
    {
        next.Left = Math.Max(previous.Right + 8, footer.ClientSize.Width - next.Width);
        // "Page [ 15 ] of 27", centred between Previous and Next.
        int middle = (previous.Right + next.Left) / 2;
        pageShell.SetBounds(middle - 23, 6, 46, 28);
        pageLabel.SetBounds(previous.Right + 4, 4, Math.Max(0, pageShell.Left - previous.Right - 10), 32);
        pageTotal.SetBounds(pageShell.Right + 6, 4, Math.Max(0, next.Left - pageShell.Right - 10), 32);
    }

    private void rebuildCards()
    {
        cards.SuspendLayout();
        try
        {
            disposeCards();
            cards.AutoScrollPosition = Point.Empty;
            foreach (CatalogueCardEntry entry in records.Skip(pageIndex * pageSize).Take(pageSize))
            {
                CatalogueArtworkCard card = new CatalogueArtworkCard(entry, imageService, canEdit);
                card.Click += delegate { selectRecord(entry.id); };
                if (canEdit)
                {
                    card.setActions(() => selectRecord(entry.id), () => deleteRecord(entry.id));
                }
                card.setSelected(entry.id == selectedId);
                cards.Controls.Add(card);
            }
            arrangeCards();
        }
        finally
        {
            cards.ResumeLayout(true);
        }
        queueVisibleLoads();
    }

    private void arrangeCards()
    {
        if (arranging)
        {
            return;
        }
        arranging = true;
        cards.SuspendLayout();
        try
        {
            int width = Math.Max(120, cards.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 4);
            int cellWidth = CatalogueCardLayout.cardWidth(width);
            foreach (Control child in cards.Controls)
            {
                if (child is CatalogueArtworkCard card)
                {
                    card.setWidth(cellWidth);
                }
            }
        }
        finally
        {
            cards.ResumeLayout(true);
            arranging = false;
        }
    }

    private void queueVisibleLoads()
    {
        if (loadQueued || IsDisposed || Disposing || !IsHandleCreated || !cardsActive || !Visible)
        {
            return;
        }
        loadQueued = true;
        BeginInvoke(new Action(() =>
        {
            loadQueued = false;
            if (IsDisposed || Disposing || !cardsActive || !Visible)
            {
                return;
            }
            Rectangle viewport = cards.ClientRectangle;
            viewport.Inflate(0, 150);
            foreach (Control child in cards.Controls)
            {
                if (child is CatalogueArtworkCard card && card.Bounds.IntersectsWith(viewport))
                {
                    card.loadArtwork();
                }
            }
        }));
    }

    private void disposeCards()
    {
        foreach (Control child in cards.Controls.Cast<Control>().ToArray())
        {
            cards.Controls.Remove(child);
            child.Dispose();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            disposeCards();
            tips.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal sealed class CatalogueFlowPanel : FlowLayoutPanel
{
    internal CatalogueFlowPanel()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
    }
}
