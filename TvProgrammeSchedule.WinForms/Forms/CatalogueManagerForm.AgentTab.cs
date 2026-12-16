using System.Net.Http;
using TvProgrammeSchedule.Core.Api;
using TvProgrammeSchedule.Core.Services;
using TvProgrammeSchedule.WinForms.Artwork;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.WinForms.Forms;

// The criteria and proposal share one workspace. The import and approval workflow is unchanged.
public sealed partial class CatalogueManagerForm
{
    // The content type choice that imports movies only.
    private const string movieChoice = "Movies";

    // The content type choice that imports series only.
    private const string seriesChoice = "TV Series";

    // The content type choice that imports both.
    private const string bothChoice = "Both";

    // The drop-down that chooses movies, series or both.
    private readonly ComboBox contentType = Ui.Combo(bothChoice, movieChoice, seriesChoice);

    // The genre picker for movies.
    private readonly GenrePicker movieGenre = new GenrePicker();

    // The genre picker for series.
    private readonly GenrePicker seriesGenre = new GenrePicker();

    // The drop-down for the first release year.
    private readonly ComboBox yearFrom = Ui.Combo();

    // The drop-down for the last release year.
    private readonly ComboBox yearTo = Ui.Combo();

    // The box for how many movies to import.
    private readonly NumericUpDown movieCount = new NumericUpDown { Minimum = 0, Maximum = AgentImportRequestValidator.maximumMovies, Value = 20 };
    
    // The box for how many series to import.
    private readonly NumericUpDown seriesCount = new NumericUpDown { Minimum = 0, Maximum = AgentImportRequestValidator.maximumSeries, Value = 5 };

    // The box for how many episodes to import from each series.
    private readonly NumericUpDown episodesPerSeries = new NumericUpDown { Minimum = 1, Maximum = AgentImportRequestValidator.maximumEpisodesPerSeries, Value = 6 };

    // The optional text box where the administrator describes what they want.
    private readonly TextBox description = Ui.TextBox("e.g. Spider-Man, Japanese anime, rating 7+");

    // The text box where the administrator types a whole request in one sentence for "Fill form".
    private readonly TextBox wishBox = Ui.TextBox("e.g. 10 anime films rated 7+");

    // The button that asks the AI to fill the form from the sentence.
    private readonly Button fillFormButton = Ui.Button("Fill form", false);

    // The button that applies the genre the AI suggested.
    private readonly Button suggestGenreButton = Ui.Button("Apply suggested genre", false);

    // The label that shows whether Gemini is configured.
    private readonly Label geminiLabel = Ui.Label("", 8, false);

    // The line that summarises the proposal.
    private readonly Label proposalStats = Ui.Label("No proposal yet", 9, true);

    // The button that shows the proposal's details.
    private readonly Button detailsButton = Ui.Button("Details", false);

    // The button that shows the proposal's titles and artwork.
    private readonly Button titlesButton = Ui.Button("Titles & artwork", false);

    // The table behind the titles view.
    private readonly DataGridView previewGrid = Ui.Grid();

    // The cards that show the proposed titles.
    private CatalogueCardView? previewView;

    // The message shown before there is a proposal.
    private Panel? proposalPlaceholder;

    // The layout that holds the proposal.
    private TableLayoutPanel? proposalLayout;

    // The three numbers (movies, series and episodes) in the proposal.
    private readonly Label[] proposalCounts = { Ui.Label("0", 14, true), Ui.Label("0", 14, true), Ui.Label("0", 14, true) };

    // The heading of the empty proposal message.
    private Label? emptyProposalTitle;

    // The text of the empty proposal message.
    private Label? emptyProposalDetail;

    // The text shown before there is a proposal. It says nothing is imported until the administrator approves.
    private const string emptyProposalMessage = "Choose your criteria and run the agent. Nothing is imported until you approve.";

    // The height of the criteria card, in pixels.
    private int criteriaHeight = 450;

    // The height of the proposal card, in pixels.
    private const int proposalHeight = 440;

    // The buttons that choose the content type.
    private readonly List<Button> contentButtons = new List<Button>();

    // Returns the height of the workspace for the current width.
    private int agentWorkspaceHeight(int width)
    {
        int resultHeight = proposalHeight;
        if (proposalVisible) resultHeight += 150;
        if (width < 820) return criteriaHeight + resultHeight + 26;
        return Math.Max(criteriaHeight, resultHeight) + 8;
    }
    // True once the genres have been loaded from TMDB.
    private bool genresLoaded;

    // True when the titles view of the proposal is showing.
    private bool proposalVisible;

    // The button that runs the AI agent.
    private readonly Button runAgentButton = Ui.IconButton("Run AI Agent", "sparkles", true, "white");

    // The button that builds a proposal from the form only, without the AI.
    private readonly Button runWithoutAiButton = Ui.Button("Run without AI", false);

    // The read-only box that shows the proposal's details.
    private readonly TextBox proposalBox = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, BackColor = Color.White };
   
    // The button that approves the proposal and starts the import.
    private readonly Button approveButton = Ui.IconButton("Approve import", "check", true, "white");

    // The button that goes back to the form to change the criteria.
    private readonly Button adjustButton = Ui.Button("Adjust", false);

    // The button that throws the proposal away.
    private readonly Button discardButton = Ui.Button("Cancel", false);

    // The proposal waiting for the administrator's decision, or null.
    private AgentImportProposal? currentProposal;
    
    // The log that records every run.
    private readonly AgentRunLog runLog = new AgentRunLog(AgentRunLog.defaultFilePath());
    private AgentRunRecord? currentRun;   // the run waiting for Approve, Adjust or Cancel

    // Builds the agent tab: the criteria card on one side and the proposal card on the other.
    private Control buildAgentTab()
    {
        Panel workspace = Ui.Card();
        workspace.Dock = DockStyle.Fill;
        workspace.Margin = Padding.Empty;
        workspace.Padding = Padding.Empty;
        Panel criteria = buildCriteriaCard();
        Panel results = buildProposalCard();
        Panel divider = new Panel { BackColor = Ui.Border };
        workspace.Controls.AddRange(new Control[] { criteria, divider, results });
        void arrange()
        {
            int width = Math.Max(1, workspace.ClientSize.Width - 12);
            if (width >= 808)
            {
                int leftWidth = (int)Math.Round((width - 16) * 0.46);
                criteria.SetBounds(6, 4, leftWidth, Math.Max(1, workspace.ClientSize.Height - 8));
                divider.SetBounds(criteria.Right + 7, 14, 1, Math.Max(1, workspace.ClientSize.Height - 28));
                results.SetBounds(divider.Right + 8, 4, Math.Max(1, width - leftWidth - 16), Math.Max(1, workspace.ClientSize.Height - 8));
            }
            else
            {
                criteria.SetBounds(6, 4, width, criteriaHeight);
                divider.SetBounds(18, criteria.Bottom + 8, Math.Max(1, width - 24), 1);
                int resultHeight = proposalHeight;
                if (proposalVisible) resultHeight += 150;
                results.SetBounds(6, divider.Bottom + 8, width, resultHeight);
            }
        }
        workspace.Resize += delegate { arrange(); };
        arrange();

        for (int year = AgentImportRequestValidator.firstYear; year <= DateTime.Today.Year; year++)
        {
            yearFrom.Items.Add(year);
            yearTo.Items.Add(year);
        }
        resetCriteria();
        description.MaxLength = AgentImportRequestValidator.maximumDescriptionLength;

        contentType.SelectedIndexChanged += delegate { updateAgentButtons(); };
        runAgentButton.Click += async delegate { await runImportAsync(true); };
        runWithoutAiButton.Click += async delegate { await runImportAsync(false); };
        approveButton.Click += async delegate { await approveAsync(); };
        adjustButton.Click += delegate { adjustCriteria(); };
        discardButton.Click += delegate
        {
            operationDialog?.Hide();
            closeRun("cancelled");
            clearProposal("Proposal cancelled. Nothing was imported.");
        };
        clearProposal(emptyProposalMessage);
        return workspace;
    }

    // Builds the criteria card with all the form fields.
    private Panel buildCriteriaCard()
    {
        Panel card = new Panel { BackColor = Color.White, Margin = Padding.Empty };
        createLightHeading(card, "Import criteria", "Choose the content to discover.", "sliders-horizontal");
        description.Multiline = true;
        description.ScrollBars = ScrollBars.None;
        description.Height = 48;
        applyButtonIcon(runWithoutAiButton, "play", "blue");

        // The AI turns this message into the form below; leftover details go in the description.
        wishBox.MaxLength = AgentImportRequestValidator.maximumDescriptionLength;
        int top = Ui.FieldRow(card, 58, ("What do you wish to import?", wishBox));
        Control wishShell = card.Controls[card.Controls.Count - 1];
        applyButtonIcon(fillFormButton, "sparkles", "blue");
        card.Controls.Add(fillFormButton);
        void arrangeWish()
        {
            const int buttonWidth = 112;
            wishShell.Width = Math.Max(60, card.ClientSize.Width - 28 - buttonWidth - 8);
            fillFormButton.SetBounds(wishShell.Right + 8, wishShell.Top, buttonWidth, wishShell.Height);
        }
        card.Resize += delegate { arrangeWish(); };
        arrangeWish();
        fillFormButton.Click += async delegate { await fillFormFromWishAsync(); };
        wishBox.KeyDown += async (sender, args) =>
        {
            if (args.KeyCode == Keys.Enter)
            {
                args.SuppressKeyPress = true;
                await fillFormFromWishAsync();
            }
        };
        int shift = top - 58;

        Label typeLabel = Ui.Label("Content type", 8, true);
        typeLabel.ForeColor = Ui.LabelInk;
        typeLabel.Location = new Point(16, 58 + shift);
        card.Controls.Add(typeLabel);
        contentType.Visible = false;
        card.Controls.Add(contentType);
        string[] types = { movieChoice, seriesChoice, bothChoice };
        foreach (string choice in types)
        {
            Button button = Ui.Button(choice, false);
            button.Tag = choice;
            button.Click += delegate { contentType.SelectedItem = choice; };
            contentButtons.Add(button);
            card.Controls.Add(button);
        }
        void arrangeTypes()
        {
            int width = Math.Max(1, (card.ClientSize.Width - 40) / 3);
            for (int index = 0; index < contentButtons.Count; index++)
            {
                contentButtons[index].SetBounds(14 + index * (width + 6), 77 + shift, width, 30);
            }
        }
        card.Resize += delegate { arrangeTypes(); };
        arrangeTypes();

        int y = 113 + shift;
        y = Ui.FieldRow(card, y, ("From year", yearFrom), ("To year", yearTo));
        y = Ui.FieldRow(card, y, ("Movie genres", movieGenre), ("Series genres", seriesGenre));
        y = Ui.FieldRow(card, y, ("Movies (0–200)", movieCount), ("Series (0–30)", seriesCount), ("Episodes/series", episodesPerSeries));
        episodesPerSeries.AccessibleDescription = "Episodes per series, 1 to 12";
        Panel instructionsDivider = new Panel { BackColor = Ui.Border, Height = 1, Location = new Point(14, y + 1) };
        card.Controls.Add(instructionsDivider);
        card.Resize += delegate { instructionsDivider.Width = Math.Max(1, card.Width - 28); };
        instructionsDivider.Width = Math.Max(1, card.Width - 28);
        y += 10;
        PictureBox aiIcon = new PictureBox { Image = Ui.SmallIcon("sparkles", "blue", 14), Size = new Size(16, 16), SizeMode = PictureBoxSizeMode.CenterImage, Location = new Point(14, y + 1) };
        card.Controls.Add(aiIcon);
        y = Ui.FieldRow(card, y, ("     Additional details (optional, max 300)", description));
        aiIcon.BringToFront();
        y = Ui.ButtonRow(card, y + 3, runAgentButton, runWithoutAiButton);
        geminiLabel.ForeColor = Ui.Muted;
        geminiLabel.AutoSize = false;
        geminiLabel.AutoEllipsis = true;
        geminiLabel.SetBounds(14, y - 3, Math.Max(1, card.ClientSize.Width - 28), 20);
        geminiLabel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        card.Controls.Add(geminiLabel);
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GEMINI_API_KEY")))
        {
            geminiLabel.Text = "Gemini: no key configured. Use Run without AI.";
        }
        else
        {
            geminiLabel.Text = "The AI reads the details above. Run without AI ignores them.";
        }
        // The genre suggestion takes the hint line's place while it is shown.
        suggestGenreButton.SetBounds(14, y - 3, Math.Max(1, card.ClientSize.Width - 28), 30);
        suggestGenreButton.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        suggestGenreButton.Visible = false;
        applyButtonIcon(suggestGenreButton, "sparkles", "blue");
        card.Controls.Add(suggestGenreButton);
        suggestGenreButton.Click += delegate
        {
            foreach ((GenrePicker list, (int id, string name) genre) suggestion in getGenreSuggestions())
            {
                suggestion.list.select(new[] { suggestion.genre.id });
            }
            updateGenreSuggestion();
        };
        description.TextChanged += delegate { updateGenreSuggestion(); };
        movieGenre.SelectionChanged += delegate { updateGenreSuggestion(); };
        seriesGenre.SelectionChanged += delegate { updateGenreSuggestion(); };
        criteriaHeight = y + 28;
        return card;
    }

    // Genre choices remain explicit. Never silently override the administrator's selection.
    private List<(GenrePicker list, (int id, string name) genre)> getGenreSuggestions()
    {
        List<(GenrePicker list, (int id, string name) genre)> suggestions = new();
        string instructions = description.Text.Trim();
        string suggestedName = instructions;
        if (System.Text.RegularExpressions.Regex.IsMatch(instructions, @"\banime\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
        {
            suggestedName = "Animation";
        }
        else if (instructions.StartsWith("genre:", StringComparison.OrdinalIgnoreCase))
        {
            suggestedName = instructions.Substring(6).Split(',', ';')[0].Trim();
        }
        string choice = contentType.SelectedItem as string ?? bothChoice;
        void addSuggestion(GenrePicker list)
        {
            if (list.selectedIds.Count != 0) return;
            foreach ((int id, string name) genre in list.allChoices)
            {
                if (string.Equals(genre.name, suggestedName, StringComparison.OrdinalIgnoreCase))
                {
                    suggestions.Add((list, genre));
                    break;
                }
            }
        }
        if (choice != seriesChoice) addSuggestion(movieGenre);
        if (choice != movieChoice) addSuggestion(seriesGenre);
        return suggestions;
    }

    // Shows the "Apply suggested genre" button when the AI suggested a genre that is not ticked yet.
    private void updateGenreSuggestion()
    {
        if (IsDisposed || suggestGenreButton.IsDisposed) return;
        List<(GenrePicker list, (int id, string name) genre)> suggestions = getGenreSuggestions();
        bool available = description.Enabled && currentProposal == null && operationCancellation == null && suggestions.Count > 0;
        suggestGenreButton.Visible = available;
        geminiLabel.Visible = !available;
        suggestGenreButton.Enabled = available;
        if (available)
        {
            string target = "movies and series";
            if (suggestions.Count == 1)
            {
                target = "movies";
                if (suggestions[0].list == seriesGenre) target = "series";
            }
            suggestGenreButton.Text = $"Use {suggestions[0].genre.name} for {target}";
        }
    }

    // Highlights the content type button that is chosen.
    private void updateContentButtons()
    {
        foreach (Button button in contentButtons)
        {
            bool active = string.Equals(button.Tag as string, contentType.SelectedItem as string, StringComparison.Ordinal);
            button.Enabled = contentType.Enabled;
            button.BackColor = Color.White;
            button.ForeColor = Ui.Muted;
            button.FlatAppearance.BorderColor = Ui.Border;
            if (active)
            {
                button.BackColor = Ui.PaleBlue;
                button.ForeColor = Ui.Blue;
                button.FlatAppearance.BorderColor = Color.FromArgb(191, 219, 254);
            }
            button.Invalidate();
        }
    }

    // Builds the proposal card with the counts, the details box and the titles view.
    private Panel buildProposalCard()
    {
        Panel card = new Panel { BackColor = Color.White, Margin = Padding.Empty };
        createLightHeading(card, "Import proposal", "Review the selection before importing.", "clipboard-check");

        TableLayoutPanel body = new TableLayoutPanel { ColumnCount = 1, RowCount = 5, BackColor = card.BackColor, Margin = Padding.Empty };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        proposalStats.AutoSize = false;
        proposalStats.Dock = DockStyle.Fill;
        proposalStats.TextAlign = ContentAlignment.MiddleLeft;
        proposalStats.ForeColor = Ui.Muted;
        proposalStats.AutoEllipsis = true;
        body.Controls.Add(proposalStats, 0, 0);
        proposalLayout = body;
        TableLayoutPanel totals = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
        string[] names = { "Movies", "Series", "Episodes" };
        string[] metricIcons = { "clapperboard", "tv", "layers" };
        for (int index = 0; index < names.Length; index++)
        {
            totals.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
            Panel metric = new RoundedSurfacePanel { BackColor = Ui.RowHover, Dock = DockStyle.Fill, Margin = new Padding(2, 2, 5, 5), cornerRadius = 8 };
            Label count = proposalCounts[index];
            count.ForeColor = Ui.Blue;
            PictureBox metricIcon = new PictureBox { Image = Ui.SmallIcon(metricIcons[index], "blue", 18), Size = new Size(22, 22), Location = new Point(9, 11), SizeMode = PictureBoxSizeMode.CenterImage };
            count.Location = new Point(37, 4);
            Label name = Ui.Label(names[index], 8, false);
            name.ForeColor = Ui.Muted;
            name.Location = new Point(37, 28);
            metric.Controls.AddRange(new Control[] { metricIcon, count, name });
            totals.Controls.Add(metric, index, 0);
        }
        totals.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        body.Controls.Add(totals, 0, 1);
        FlowLayoutPanel switches = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, WrapContents = false };
        detailsButton.Size = new Size(94, 30);
        applyButtonIcon(detailsButton, "info", "blue");
        titlesButton.Size = new Size(146, 30);
        applyButtonIcon(titlesButton, "images", "blue");
        switches.Controls.AddRange(new Control[] { detailsButton, titlesButton });
        body.Controls.Add(switches, 0, 2);

        Panel results = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Margin = Padding.Empty };
        proposalBox.Dock = DockStyle.Fill;
        proposalBox.Font = Ui.SharedFont("Segoe UI", 10);
        proposalBox.ForeColor = Ui.Ink;
        Ui.AddTextColumn(previewGrid, "Title", "Title", 50);
        Ui.AddTextColumn(previewGrid, "Type", "Type", 30);
        Ui.AddTextColumn(previewGrid, "Rating", "Rating", 20);
        ArtworkImageService images = new ArtworkImageService(new CustomArtworkService(options, session));
        previewView = new CatalogueCardView(previewGrid, images, false, "titles", selectPreviewTitle, delegate { });
        results.Controls.Add(proposalBox);
        results.Controls.Add(previewView);
        proposalPlaceholder = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
        PictureBox placeholderIcon = createCatalogueTile("file-check", 44, 24);
        emptyProposalTitle = Ui.Label("No import proposal yet", 11, true);
        emptyProposalTitle.AutoSize = false;
        emptyProposalTitle.TextAlign = ContentAlignment.MiddleCenter;
        emptyProposalDetail = Ui.Label(emptyProposalMessage, 9, false);
        emptyProposalDetail.AutoSize = false;
        emptyProposalDetail.TextAlign = ContentAlignment.TopCenter;
        emptyProposalDetail.ForeColor = Ui.Muted;
        proposalPlaceholder.Controls.AddRange(new Control[] { placeholderIcon, emptyProposalTitle, emptyProposalDetail });
        void arrangeEmpty()
        {
            if (proposalPlaceholder == null || emptyProposalTitle == null || emptyProposalDetail == null) return;
            int top = Math.Max(8, (proposalPlaceholder.Height - 120) / 2);
            placeholderIcon.Location = new Point(Math.Max(0, (proposalPlaceholder.Width - 44) / 2), top);
            emptyProposalTitle.SetBounds(8, top + 52, Math.Max(1, proposalPlaceholder.Width - 16), 24);
            emptyProposalDetail.SetBounds(16, top + 80, Math.Max(1, proposalPlaceholder.Width - 32), 52);
        }
        proposalPlaceholder.Resize += delegate { arrangeEmpty(); };
        results.Controls.Add(proposalPlaceholder);
        proposalBox.TextChanged += delegate { updateProposalPresentation(); };
        configureTextScrolling(proposalBox);
        previewView.Visible = false;
        proposalBox.BringToFront();
        detailsButton.Click += delegate { showProposalView(false); };
        titlesButton.Click += delegate { showProposalView(true); };
        body.Controls.Add(results, 0, 3);
        TableLayoutPanel actions = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
        actions.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Button[] actionButtons = { discardButton, adjustButton, approveButton };
        applyButtonIcon(adjustButton, "edit", "blue");
        applyButtonIcon(discardButton, "x", "muted");
        for (int index = 0; index < actionButtons.Length; index++)
        {
            actionButtons[index].Dock = DockStyle.Fill;
            actionButtons[index].Margin = new Padding(3, 4, 3, 2);
            actions.Controls.Add(actionButtons[index], index, 0);
        }
        body.Controls.Add(actions, 0, 4);
        card.Controls.Add(body);
        void place()
        {
            body.SetBounds(14, 58, Math.Max(1, card.ClientSize.Width - 28), Math.Max(1, card.ClientSize.Height - 70));
        }
        card.Resize += delegate { place(); };
        place();
        return card;
    }

    // Selects a title in the titles view.
    private void selectPreviewTitle(int id)
    {
        previewView?.setSelected(id);
    }

    // Switches the proposal card between the details view and the titles view.
    private void showProposalView(bool showTitles)
    {
        if (previewView == null) return;
        proposalVisible = showTitles && currentProposal?.manifest != null && currentProposal.preview != null;
        previewView.Visible = proposalVisible;
        proposalBox.Visible = !proposalVisible;
        if (proposalVisible)
        {
            previewView.BringToFront();
        }
        else
        {
            proposalBox.BringToFront();
        }
        updateProposalPresentation();
        arrangeActiveTab?.Invoke();
        detailsButton.BackColor = Color.White;
        detailsButton.ForeColor = Ui.Ink;
        titlesButton.BackColor = Color.White;
        titlesButton.ForeColor = Ui.Ink;
        if (proposalVisible)
        {
            titlesButton.BackColor = Ui.PaleBlue;
            titlesButton.ForeColor = Ui.Blue;
        }
        else
        {
            detailsButton.BackColor = Ui.PaleBlue;
            detailsButton.ForeColor = Ui.Blue;
        }
    }

    // Shows the empty message or the proposal, depending on whether there is a proposal.
    private void updateProposalPresentation()
    {
        if (proposalPlaceholder == null || emptyProposalTitle == null || emptyProposalDetail == null || previewView == null) return;
        bool empty = currentProposal == null && proposalBox.Text == emptyProposalMessage;
        proposalPlaceholder.Visible = empty && !proposalVisible;
        proposalBox.Visible = !proposalVisible && !empty;
        if (empty)
        {
            proposalPlaceholder.BringToFront();
        }
        else if (!proposalVisible)
        {
            proposalBox.BringToFront();
        }
        if (currentProposal?.manifest != null)
        {
            proposalStats.Text = "Ready for approval";
            proposalStats.ForeColor = Ui.Green;
            if (!string.IsNullOrWhiteSpace(currentProposal.notApplied))
            {
                proposalStats.Text = "Ready — some instructions not applied";
                proposalStats.ForeColor = ColorTranslator.FromHtml("#92400E");
            }
            proposalCounts[0].Text = currentProposal.manifest.movieIds.Count.ToString();
            proposalCounts[1].Text = currentProposal.manifest.series.Count.ToString();
            proposalCounts[2].Text = currentProposal.manifest.series.Sum(item => item.episodes.Count).ToString();
            if (proposalLayout != null) proposalLayout.RowStyles[1].Height = 54;
        }
        else
        {
            if (currentProposal != null)
            {
                proposalStats.ForeColor = Ui.Red;
            }
            else
            {
                proposalStats.ForeColor = Ui.Muted;
                if (proposalBox.Text == "Working...") proposalStats.Text = "Preparing selection...";
            }
            if (proposalLayout != null) proposalLayout.RowStyles[1].Height = 0;
        }
    }

    // Formats a rating as "7.80/10", or a dash when there is none.
    private static string formatPreviewRating(decimal? rating)
    {
        if (rating.HasValue && rating.Value > 0)
        {
            return $"{rating.Value:0.00}/10";
        }
        return "Not rated";
    }

    // Returns the first path that is a valid TMDB image path, or null.
    private static string? choosePath(params string?[] paths)
    {
        foreach (string? path in paths)
        {
            if (ArtworkImageService.isProviderPath(path))
            {
                return path;
            }
        }
        return null;
    }

    // Fills the titles view with the movies and series of the proposal.
    private void fillPreview(TmdbDatasetPreview? preview)
    {
        if (previewView == null) return;
        List<CatalogueCardEntry> records = new List<CatalogueCardEntry>();
        if (preview != null)
        {
            foreach (TmdbMovieDetails movie in preview.movies)
            {
                records.Add(new CatalogueCardEntry(records.Count + 1, movie.title ?? "Untitled movie", "Movie",
                    movie.overview ?? "", formatPreviewRating(movie.voteAverage), "Movie",
                    "tmdb", choosePath(movie.backdropPath, movie.posterPath), null, movie.genres.FirstOrDefault()?.name));
            }
            foreach (TmdbSeriesPreview item in preview.series)
            {
                string? genre = item.series.genres.FirstOrDefault()?.name;
                string? path = choosePath(item.series.backdropPath, item.series.posterPath);
                records.Add(new CatalogueCardEntry(records.Count + 1, item.series.name ?? "Untitled series", "Series",
                    item.series.overview ?? "", formatPreviewRating(item.series.voteAverage), $"{item.episodes.Count} episodes",
                    "tmdb", path, null, genre));
                foreach (TmdbEpisode episode in item.episodes)
                {
                    records.Add(new CatalogueCardEntry(records.Count + 1, episode.name ?? "Untitled episode",
                        $"{item.series.name} · S{episode.seasonNumber} E{episode.episodeNumber}", episode.overview ?? "",
                        formatPreviewRating(episode.voteAverage), "Episode", "tmdb", choosePath(episode.stillPath, path), null, genre));
                }
            }
        }
        previewGrid.Rows.Clear();
        foreach (CatalogueCardEntry entry in records)
        {
            previewGrid.Rows.Add(entry.title, entry.metadata, entry.rating);
        }
        previewView.setRecords(records, 0, true);
    }

    // Fills the genre lists from TMDB (2 requests). Without a token they stay at "All genres".
    private async Task loadGenresAsync()
    {
        if (!tokenConfigured || tokenRejected || genresLoaded || IsDisposed)
        {
            return;
        }
        await runOperationAsync("Loading TMDB genres...", async (token, progress) =>
        {
            TmdbApiClient api = new TmdbApiClient(httpClient, Environment.GetEnvironmentVariable(tokenVariable));
            List<TmdbGenre> movies = await api.getMovieGenresAsync(token);
            List<TmdbGenre> series = await api.getSeriesGenresAsync(token);
            token.ThrowIfCancellationRequested();
            fillGenres(movieGenre, movies);
            fillGenres(seriesGenre, series);
            genresLoaded = true;
            tokenLabel.Text = "Verified";
            tokenLabel.ForeColor = Ui.Green;
            resultBox.Text = "TMDB genres loaded. Nothing is imported until you approve a proposal.";
        }, showFeedback: false);
        if (!IsDisposed && operationFailed)
        {
            tokenLabel.Text = "Genre retrieval failed";
            tokenLabel.ForeColor = Ui.Red;
        }
    }

    // Fills a genre picker with the genres from TMDB.
    private static void fillGenres(GenrePicker list, List<TmdbGenre> genres)
    {
        List<(int id, string name)> choices = new List<(int id, string name)>();
        foreach (TmdbGenre genre in genres.OrderBy(item => item.name))
        {
            if (genre.id > 0 && !string.IsNullOrWhiteSpace(genre.name))
            {
                choices.Add((genre.id, genre.name));
            }
        }
        list.setChoices(choices);
    }

    // Reads the form into a request. Throws an exception when a value is missing.
    private AgentImportRequest readCriteria()
    {
        AgentImportRequest request = new AgentImportRequest
        {
            yearFrom = (int)yearFrom.SelectedItem!,
            yearTo = (int)yearTo.SelectedItem!,
            description = description.Text.Trim()
        };
        string choice = (string)contentType.SelectedItem!;
        if (choice == movieChoice)
        {
            request.contentType = "movie";
        }
        else if (choice == seriesChoice)
        {
            request.contentType = "tv";
        }
        else
        {
            request.contentType = "both";
        }
        // The validator expects 0 for the type that is not selected.
        if (request.contentType != "tv")
        {
            request.movieCount = (int)movieCount.Value;
            request.movieGenreIds = movieGenre.selectedIds;
        }
        if (request.contentType != "movie")
        {
            request.seriesCount = (int)seriesCount.Value;
            request.seriesGenreIds = seriesGenre.selectedIds;
            request.episodesPerSeries = (int)episodesPerSeries.Value;
        }
        return request;
    }

    // Asks the AI to fill the form from "What do you wish to import?". Nothing is imported.
    private async Task fillFormFromWishAsync()
    {
        if (operationCancellation != null || !fillFormButton.Enabled)
        {
            return;
        }
        string wish = wishBox.Text.Trim();
        if (wish.Length == 0)
        {
            Feedback.Warning("Type what you wish to import first.");
            return;
        }
        // The current values, including the counts of a type that is not selected.
        AgentImportRequest current = readCriteria();
        current.movieGenreIds = movieGenre.selectedIds;
        current.seriesGenreIds = seriesGenre.selectedIds;
        current.movieCount = (int)movieCount.Value;
        current.seriesCount = (int)seriesCount.Value;
        current.episodesPerSeries = (int)episodesPerSeries.Value;
        await runOperationAsync("Filling the form from your message...", async (token, progress) =>
        {
            AgentImportRequest? filled;
            CatalogueAgentService filler = createAgent();
            try
            {
                filled = await filler.fillFormAsync(wish, current, genresIn(movieGenre), genresIn(seriesGenre), token);
            }
            catch (InvalidOperationException error)
            {
                reportOperationFailure("AI request failed", error.Message);
                return;
            }
            catch (TimeoutException error)
            {
                reportOperationFailure("AI request timed out", error.Message);
                return;
            }
            if (filled == null)
            {
                reportOperationFailure("Form not filled", filler.missingReason);
                return;
            }
            applyFilledForm(filled);
            resultBox.Text = "Form filled from your message. Check it, then run the agent.";
        });
    }

    // Returns the genres of a picker as a list.
    private static List<TmdbGenre> genresIn(GenrePicker list)
    {
        List<TmdbGenre> genres = new List<TmdbGenre>();
        foreach ((int id, string name) genre in list.allChoices)
        {
            genres.Add(new TmdbGenre { id = genre.id, name = genre.name });
        }
        return genres;
    }

    // The form's starting values; also used to clear it after an import.
    private void resetCriteria()
    {
        int lastYear = DateTime.Today.Year;
        contentType.SelectedItem = bothChoice;
        yearFrom.SelectedItem = Math.Max(AgentImportRequestValidator.firstYear, lastYear - 5);
        yearTo.SelectedItem = lastYear;
        movieCount.Value = 20;
        seriesCount.Value = 5;
        episodesPerSeries.Value = 6;
        movieGenre.select(Array.Empty<int>());
        seriesGenre.select(Array.Empty<int>());
        wishBox.Text = "";
        description.Text = "";
    }

    // Copies the values the AI chose into the form fields.
    private void applyFilledForm(AgentImportRequest form)
    {
        string choice = bothChoice;
        if (form.contentType == "movie")
        {
            choice = movieChoice;
        }
        else if (form.contentType == "tv")
        {
            choice = seriesChoice;
        }
        contentType.SelectedItem = choice;
        yearFrom.SelectedItem = form.yearFrom;
        yearTo.SelectedItem = form.yearTo;
        if (form.contentType != "tv")
        {
            movieCount.Value = form.movieCount;
            movieGenre.select(form.movieGenreIds);
        }
        if (form.contentType != "movie")
        {
            seriesCount.Value = form.seriesCount;
            episodesPerSeries.Value = form.episodesPerSeries;
            seriesGenre.select(form.seriesGenreIds);
        }
        description.Text = form.description;
    }

    // Creates the agent service with the TMDB client.
    private CatalogueAgentService createAgent()
    {
        return new CatalogueAgentService(session, options,
            new TmdbApiClient(httpClient, Environment.GetEnvironmentVariable(tokenVariable)));
    }

    // Checks the form and runs the agent, with or without AI, in the background. Shows the proposal when it is ready.
    private async Task runImportAsync(bool useAi)
    {
        if (operationCancellation != null)
        {
            return;
        }
        AgentImportRequest request = readCriteria();
        string? problem = AgentImportRequestValidator.validate(request);
        if (problem != null)
        {
            Feedback.Warning(problem);
            return;
        }
        if (!tokenConfigured || tokenRejected)
        {
            Feedback.Warning("Configure TMDB_READ_ACCESS_TOKEN in .env and restart ChannelGuru.");
            return;
        }

        closeRun("replaced by a new run");
        clearProposal("Working...");
        AgentRunRecord run = newRun(request, useAi);
        string outcome = string.Empty;   // set when the run ends early in a known way
        string message = "Building the selection from the form...";
        if (useAi)
        {
            message = "Asking the AI agent (up to 2 minutes)...";
        }
        await runOperationAsync(message, async (token, progress) =>
        {
            CatalogueAgentService agent = createAgent();
            AgentImportProposal? proposal;
            if (useAi)
            {
                try
                {
                    proposal = await agent.runAsync(request, token);
                }
                catch (InvalidOperationException error)
                {
                    proposalBox.Text = error.Message;
                    geminiStatus.Text = "Request unsuccessful";
                    geminiStatus.ForeColor = Ui.Red;
                    reportOperationFailure("AI request failed", error.Message);
                    outcome = "failed: " + error.Message;
                    return;
                }
                catch (TimeoutException error)
                {
                    proposalBox.Text = error.Message;
                    geminiStatus.Text = "Request unsuccessful";
                    geminiStatus.ForeColor = Ui.Red;
                    reportOperationFailure("AI request timed out", error.Message);
                    outcome = "failed: " + error.Message;
                    return;
                }
                finally
                {
                    run.toolCalls = agent.toolCalls;
                }
                if (proposal == null)
                {
                    proposalBox.Text = agent.missingReason;
                    outcome = "no proposal: " + agent.missingReason;
                    reportOperationFailure("No proposal generated", proposalBox.Text);
                    return;
                }
                geminiStatus.Text = "Verified during run";
                geminiStatus.ForeColor = Ui.Green;
            }
            else
            {
                // Run without AI: the form's numbers, no description filters.
                proposal = new AgentImportProposal
                {
                    movieCount = request.movieCount,
                    seriesCount = request.seriesCount,
                    explanation = "Built from the form's numbers without the AI agent. The description was not used.",
                    notApplied = request.description
                };
            }
            run.proposal = proposal;
            progress.Report("Selecting titles from TMDB...");
            await agent.buildManifestAsync(request, proposal, stage => progress.Report(stage), token);
            token.ThrowIfCancellationRequested();
            if (IsDisposed) return;
            currentProposal = proposal;
            currentRun = run;
            proposalBox.Text = describeProposal(request, proposal);
            if (proposal.manifest != null)
            {
                proposalStats.Text = "Ready for approval";
                updateProposalPresentation();
                fillPreview(proposal.preview);
                resultBox.Text = "Proposal ready for approval. No database changes have been made.";
                if (!string.IsNullOrWhiteSpace(proposal.notApplied))
                {
                    resultBox.Text += "\r\nNot applied: " + proposal.notApplied + " — review the selection before approving.";
                }
            }
            else
            {
                proposalStats.Text = "Selection incomplete — adjust criteria";
                proposalStats.ForeColor = Ui.Red;
                reportOperationFailure("Selection incomplete", proposal.selectionProblem);
            }
        });
        if (IsDisposed) return;
        if (currentRun != run)
        {
            if (outcome.Length == 0)
            {
                // Cancelled, timed out or an error: runOperationAsync put the reason in resultBox.
                outcome = "stopped or failed: " + resultBox.Text;
            }
            writeRun(run, outcome);
        }
        if (!IsDisposed) updateAgentButtons();
    }

    // Describes the proposal in plain English for the details box, including what could not be applied.
    private string describeProposal(AgentImportRequest request, AgentImportProposal proposal)
    {
        List<string> lines = new List<string>();
        if (proposal.seriesPicks.Count > 0)
        {
            int episodes = proposal.seriesPicks.Sum(pick => pick.episodeCount);
            lines.Add($"Selection: {proposal.movieCount} movies, {proposal.seriesCount} series ({episodes} episodes), " +
                $"{request.yearFrom}-{request.yearTo}.");
            foreach (SeriesPick pick in proposal.seriesPicks)
            {
                lines.Add("  " + pick.title + ": " + TmdbFullCatalogueSelectionService.describePick(pick) + ".");
            }
        }
        else
        {
            lines.Add($"Selection: {proposal.movieCount} movies, {proposal.seriesCount} series x " +
                $"{request.episodesPerSeries} episodes ({proposal.seriesCount * request.episodesPerSeries} episodes), " +
                $"{request.yearFrom}-{request.yearTo}.");
        }
        lines.Add("Form criteria: selected content type, years, genre choices and quantity limits.");
        if (request.movieCount > 0)
        {
            lines.Add("Movie genres: " + movieGenre.Text + ".");
        }
        if (request.seriesCount > 0)
        {
            lines.Add("Series genres: " + seriesGenre.Text + ".");
        }
        lines.Add("");
        List<string> filters = new List<string>();
        if (proposal.minimumRating > 0)
        {
            filters.Add($"minimum rating {proposal.minimumRating:0.0}");
        }
        if (proposal.minimumVotes > 0)
        {
            filters.Add($"at least {proposal.minimumVotes} votes");
        }
        if (proposal.language.Length > 0)
        {
            filters.Add($"language '{proposal.language}'");
        }
        foreach (MoviePick pick in proposal.moviePicks)
        {
            filters.Add("movies: " + pick.movieCount + " by " + describeMatch(pick.matchKind, pick.matchText));
        }
        if (proposal.seriesMatchKind.Length == 0)
        {
            if (proposal.matchKind.Length > 0) filters.Add(describeMatch(proposal.matchKind, proposal.matchText));
        }
        else
        {
            // Movies and series each have their own match.
            if (proposal.matchKind.Length > 0) filters.Add("movies: " + describeMatch(proposal.matchKind, proposal.matchText));
            if (proposal.seriesMatchKind != "none") filters.Add("series: " + describeMatch(proposal.seriesMatchKind, proposal.seriesMatchText));
        }
        if (proposal.seasonNumbers.Count == 1)
        {
            filters.Add($"season {proposal.seasonNumbers[0]} only");
        }
        else if (proposal.seasonNumbers.Count > 1)
        {
            filters.Add("seasons " + string.Join(", ", proposal.seasonNumbers) + " only");
        }
        if (filters.Count == 0)
        {
            lines.Add("Applied AI filters: none.");
        }
        else
        {
            lines.Add("Applied AI filters: " + string.Join(", ", filters) + ".");
        }
        if (proposal.notApplied.Length > 0)
        {
            lines.Add("");
            lines.Add("NOT APPLIED: " + proposal.notApplied);
            lines.Add("These phrases were not applied as additional AI filters. The form criteria still apply. Review the titles or Adjust before importing.");
        }
        if (proposal.suggestedYearFrom > 0 && proposal.suggestedYearTo > 0)
        {
            lines.Add($"Suggested adjustment (not applied): widen the years to {proposal.suggestedYearFrom}-{proposal.suggestedYearTo} (select Adjust).");
        }
        if (proposal.explanation.Length > 0)
        {
            lines.Add("");
            lines.Add(proposal.explanation);
        }
        lines.Add("");
        if (proposal.manifest != null)
        {
            lines.Add($"Ready: {proposal.manifest.movieIds.Count} movies, {proposal.manifest.series.Count} series and " +
                $"{proposal.manifest.series.Sum(item => item.episodes.Count)} episodes selected. Nothing is saved until you approve.");
            lines.Add("");
            lines.Add("Titles to import:");
            lines.AddRange(AgentTitleList.describe(proposal.preview));
        }
        else
        {
            lines.Add("The selection could not be completed: " + proposal.selectionProblem);
            lines.Add("Select Adjust to change the criteria, or lower the numbers.");
        }
        return string.Join("\r\n", lines);
    }

    // Returns a short plain-English name for a match type and its text.
    private static string describeMatch(string kind, string text)
    {
        if (kind == "anime") return "Animation (approximate anime)";
        if (kind == "family") return "US G/PG certification (movies only)";
        if (kind == "network") return "Netflix TV network (not proof of original production)";
        if (kind == "cast" && text.Contains('|')) return "with any of: " + text.Replace("|", ",");
        if (kind == "cast") return "with all of: " + text;
        if (kind == "title") return "title: " + text.Replace(" | ", ", ");
        return kind + ": " + text;
    }

    // Imports the approved proposal in the background and writes the result to the run log.
    private async Task approveAsync()
    {
        if (currentProposal == null || currentProposal.manifest == null || operationCancellation != null)
        {
            return;
        }
        AgentImportProposal proposal = currentProposal;
        TmdbDatasetManifest manifest = proposal.manifest;
        string confirmation = $"Import {manifest.movieIds.Count} movies, {manifest.series.Count} series and " +
            $"{manifest.series.Sum(item => item.episodes.Count)} episodes?\n\nExisting programmes and schedules will not be overwritten.";
        if (!string.IsNullOrWhiteSpace(proposal.notApplied))
        {
            confirmation += "\n\nNot applied: " + proposal.notApplied + "\nThese phrases were not applied as additional AI filters. The form criteria still apply. Continue only if the selection is acceptable.";
        }
        operationDialog?.Hide();
        if (!Feedback.Confirm(operationOwner() ?? this, "Approve import", confirmation, "Import", false, "clipboard-check"))
        {
            return;
        }
        // Reload on exit even after an interrupted write, because a commit may already have completed.
        catalogueChanged = true;
        AgentRunRecord? run = currentRun;
        currentRun = null;
        string decision = "approved, but the import failed or was stopped";
        await runOperationAsync("Importing the approved selection...", async (token, progress) =>
        {
            TmdbSeedResult result = await createAgent().installAsync(proposal, progress, token);
            string done = $"Import completed ({manifest.datasetVersion}).\r\nAdded {result.imported.importedMovies} movies, " +
                $"{result.imported.importedSeries} series, {result.imported.importedEpisodes} episodes and " +
                $"{result.imported.createdGenres} genres.";
            if (result.alreadyInstalled)
            {
                done = "This selection was already imported. No new records were added.";
            }
            decision = "approved: " + done.Replace("\r\n", " ");
            if (run != null)
            {
                run.approvedTitles = AgentTitleList.describe(proposal.preview);
            }
            clearProposal(done);
            resetCriteria();
            resultBox.Text = done;
            try
            {
                showHistory(await service.getHistoryAsync(token));
            }
            catch (Exception)
            {
                if (!IsDisposed)
                {
                    reportOperationFailure("Import saved — history not refreshed", done + "\r\nCheck Import History before retrying.");
                }
            }
        });
        if (run != null)
        {
            writeRun(run, decision);
        }
    }

    // Puts the agent's suggested years into the form, then lets the admin run again.
    private void adjustCriteria()
    {
        operationDialog?.Hide();
        closeRun("adjusted");
        if (currentProposal != null && currentProposal.suggestedYearFrom > 0 && currentProposal.suggestedYearTo > 0)
        {
            yearFrom.SelectedItem = currentProposal.suggestedYearFrom;
            yearTo.SelectedItem = currentProposal.suggestedYearTo;
        }
        clearProposal("Change the criteria on the left, then run the import again.");
        contentType.Focus();
    }

    // Step 17: the run log. One line per run, written once the run has an outcome.
    private AgentRunRecord newRun(AgentImportRequest request, bool useAi)
    {
        AgentRunRecord run = new AgentRunRecord
        {
            startedAtUtc = DateTime.UtcNow,
            usedAi = useAi,
            request = request
        };
        if (session.CurrentUser != null)
        {
            run.username = session.CurrentUser.Username;
        }
        return run;
    }

    // Writes the decision to the run log and ends the current run.
    private void closeRun(string decision)
    {
        if (currentRun != null)
        {
            AgentRunRecord run = currentRun;
            currentRun = null;
            writeRun(run, decision);
        }
    }

    // Records the run in the log file with the decision. A problem writing the file is ignored.
    private void writeRun(AgentRunRecord run, string decision)
    {
        run.decision = decision;
        try
        {
            runLog.write(run);
        }
        catch (IOException error)
        {
            Feedback.Warning("The agent run log could not be saved: " + error.Message);
        }
        catch (UnauthorizedAccessException error)
        {
            Feedback.Warning("The agent run log could not be saved: " + error.Message);
        }
    }

    // Clears the proposal and shows a message in the details box.
    private void clearProposal(string message)
    {
        currentProposal = null;
        proposalBox.Text = message;
        proposalStats.Text = "No proposal yet";
        if (message == "Working...") proposalStats.Text = "Preparing selection...";
        showProposalView(false);
        fillPreview(null);
        updateAgentButtons();
    }

    // Enables or disables the agent buttons depending on whether an operation is running.
    private void updateAgentButtons()
    {
        bool idle = operationCancellation == null;
        string choice = contentType.SelectedItem as string ?? bothChoice;
        bool movies = choice != seriesChoice;
        bool series = choice != movieChoice;
        movieGenre.Enabled = idle && movies;
        movieCount.Enabled = idle && movies;
        seriesGenre.Enabled = idle && series;
        seriesCount.Enabled = idle && series;
        episodesPerSeries.Enabled = idle && series;
        contentType.Enabled = idle;
        yearFrom.Enabled = idle;
        yearTo.Enabled = idle;
        description.Enabled = idle;
        string geminiKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY") ?? "";
        wishBox.Enabled = idle;
        fillFormButton.Enabled = idle && geminiKey.Trim().Length > 0;
        bool canImport = idle && tokenConfigured && !tokenRejected;
        runAgentButton.Enabled = canImport && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GEMINI_API_KEY"));
        runWithoutAiButton.Enabled = canImport;
        detailsButton.Enabled = idle;
        titlesButton.Enabled = idle && currentProposal?.manifest != null && currentProposal.preview != null;
        if (currentProposal != null)
        {
            contentType.Enabled = false;
            yearFrom.Enabled = false;
            yearTo.Enabled = false;
            movieGenre.Enabled = false;
            seriesGenre.Enabled = false;
            movieCount.Enabled = false;
            seriesCount.Enabled = false;
            episodesPerSeries.Enabled = false;
            description.Enabled = false;
            wishBox.Enabled = false;
            fillFormButton.Enabled = false;
            runAgentButton.Enabled = false;
            runWithoutAiButton.Enabled = false;
        }
        approveButton.Enabled = idle && currentProposal != null && currentProposal.manifest != null;
        adjustButton.Enabled = idle && currentProposal != null;
        discardButton.Enabled = idle && currentProposal != null;
        updateContentButtons();
        updateGenreSuggestion();
        updateProposalPresentation();
    }
}
