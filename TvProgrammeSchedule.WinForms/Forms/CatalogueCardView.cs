using TvProgrammeSchedule.WinForms.Artwork;

namespace TvProgrammeSchedule.WinForms.Forms;

// The data for one card: an ID, the text lines, the rating, the status and the artwork reference.
internal sealed record CatalogueCardEntry(int id, string title, string metadata, string description,
    string rating, string extra, string? imageSource, string? imagePath, int? customImageId, string? genreName,
    string? status = null, string? licence = null);

// The table and cards share the same filtered records and editor selection.
internal sealed class CatalogueCardView : Panel
{
    // The number of cards on one page.
    private const int pageSize = CatalogueCardLayout.pageSize;

    // Loads the cards' pictures.
    private readonly ArtworkImageService imageService;

    // True when the user may delete records.
    private readonly bool canEdit;

    // The plural name of the records, for example "programmes".
    private readonly string recordName;

    // Called with the ID of a card when it is clicked.
    private readonly Action<int> selectRecord;

    // Called with the ID of a card when it is deleted.
    private readonly Action<int> deleteRecord;

    // The bar at the top with the Cards and Table buttons.
    private readonly Panel toolbar = new Panel { Height = 40, Dock = DockStyle.Top };

    // The bar at the bottom with the page buttons.
    private readonly Panel footer = new Panel { Height = 40, Dock = DockStyle.Bottom };

    // The area between the two bars.
    private readonly Panel body = new Panel { Dock = DockStyle.Fill };

    // The scrolling panel that holds the cards.
    private readonly FlowLayoutPanel cards = new CatalogueFlowPanel
    {
        Dock = DockStyle.Fill,
        AutoScroll = true,
        WrapContents = true,
        FlowDirection = FlowDirection.LeftToRight,
        Padding = new Padding(0, 2, 0, 2),
        BackColor = Ui.Background
    };
    // The area that holds the table when the table view is chosen.
    private readonly Panel tableHost = Ui.Card();

    // The button that switches to the card view.
    private readonly Button cardButton = Ui.Button("Cards", false);

    // The button that switches to the table view.
    private readonly Button tableButton = Ui.Button("Table", false);

    // The button that deletes the selected record.
    private readonly Button deleteButton = Ui.Button("Delete selected", false);

    // The button that goes to the previous page.
    private readonly Button previous = Ui.Button("Previous", false);

    // The button that goes to the next page.
    private readonly Button next = Ui.Button("Next", false);

    // The "Page" label before the page box.
    private readonly Label pageLabel = Ui.Label("Page", 9, false);

    // Type a page number and press Enter to jump straight to it.
    private readonly TextBox pageBox = new TextBox { TextAlign = HorizontalAlignment.Center, MaxLength = 4 };

    // The styled box around the page number.
    private readonly InputShell pageShell;

    // The "of 27" label after the page box.
    private readonly Label pageTotal = Ui.Label("", 9, false);

    // The label that shows how many records there are.
    private readonly Label countLabel = Ui.Label("", 9, false);

    // The message shown when there are no records.
    private readonly Label empty = new Label();

    // The tooltips used in the view.
    private readonly ToolTip tips = PreferencesService.createToolTip();

    // The records that are shown.
    private IReadOnlyList<CatalogueCardEntry> records = Array.Empty<CatalogueCardEntry>();

    // The page now shown, counting from 0.
    private int pageIndex;

    // The ID of the selected record.
    private int selectedId;

    // True when the card view is shown, false for the table.
    private bool cardsActive = true;

    // True while the records are loading.
    private bool loading;

    // True when a picture load has been asked for and is waiting to run.
    private bool loadQueued;

    // True while the cards are being arranged, to stop a repeat.
    private bool arranging;

    // True while the view is switching between cards and table.
    private bool changingView;
    
    // True when the table is shown.
    internal bool isTableView => !cardsActive && !changingView;
    internal event Action? tableShown;

    // Creates the view around a table, adding the card view and the buttons to switch between them.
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

    // Shows or hides the loading state.
    internal void setLoading(bool value)
    {
        loading = value;
        updateStatus();
    }

    // Gives the view the records to show, with the one to select. Optionally goes back to the first page.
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

    // Selects a record, and optionally scrolls to its card.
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

    // Returns the position of the record with this ID in the list, or -1.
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

    // Returns the number of the last page, counting from 0.
    private int lastPage()
    {
        return CatalogueCardLayout.lastPage(records.Count);
    }

    // Switches between the card view and the table view.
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

    // Goes to a page, when it exists and is not the page already shown.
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

    // Goes to the page number typed in the page box.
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

    // Shows the cards or the table, depending on the chosen view.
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

    // Styles a view button as selected or not selected.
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

    // Updates the record count, the page box and the state of the buttons.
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

    // Places the buttons in the top bar.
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

    // Places the page controls in the bottom bar.
    private void arrangeFooter()
    {
        next.Left = Math.Max(previous.Right + 8, footer.ClientSize.Width - next.Width);
        // "Page [ 15 ] of 27", centred between Previous and Next.
        int middle = (previous.Right + next.Left) / 2;
        pageShell.SetBounds(middle - 23, 6, 46, 28);
        pageLabel.SetBounds(previous.Right + 4, 4, Math.Max(0, pageShell.Left - previous.Right - 10), 32);
        pageTotal.SetBounds(pageShell.Right + 6, 4, Math.Max(0, next.Left - pageShell.Right - 10), 32);
    }

    // Replaces the cards on screen with the cards of the current page.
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

    // Sets the size of every card and places them in rows of three.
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

    // Asks for the pictures of the cards that are on screen to be loaded.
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

    // Removes and frees every card.
    private void disposeCards()
    {
        foreach (Control child in cards.Controls.Cast<Control>().ToArray())
        {
            cards.Controls.Remove(child);
            child.Dispose();
        }
    }

    // Frees the cards when the view is closed.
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

// A panel for the cards that paints without flicker.
internal sealed class CatalogueFlowPanel : FlowLayoutPanel
{
    // Creates the panel with double buffering switched on.
    internal CatalogueFlowPanel()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
    }
}
