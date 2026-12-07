using System.IO;
using System.Net.Http;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedule.Core.Api;
using TvProgrammeSchedule.Core.Services;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.WinForms.Forms;

public sealed partial class CatalogueManagerForm : Form
{
    private const string tokenVariable = "TMDB_READ_ACCESS_TOKEN";
    private readonly AuthenticationService session;
    private readonly DbContextOptions<TvScheduleContext> options;
    private readonly HttpClient httpClient;
    private readonly TmdbAdminCatalogueService service;
    private readonly bool tokenConfigured;
    private bool tokenRejected;
    private readonly Label databaseLabel = Ui.Label("Checking database...", 9, false);
    private readonly Label installedLabel = Ui.Label("Imports: checking...", 8, false);
    private readonly Label tokenLabel = Ui.Label("Not checked", 9, false);
    private readonly Label geminiStatus = Ui.Label("Not configured", 9, false);
    private readonly Panel tabHost = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Background };
    private readonly Button agentTabButton = Ui.Button("Import Agent", false);
    private readonly Button artworkTabButton = Ui.Button("Artwork", false);
    private readonly Button historyTabButton = Ui.Button("Import History", false);
    private readonly Label progressLabel = Ui.Label("Ready", 10, true);
    private readonly TextBox resultBox = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, BackColor = Color.White };
    private readonly CatalogueProgressTrack progressBar = new CatalogueProgressTrack { Dock = DockStyle.Fill };
    private readonly Button checkButton = Ui.Button("Check connections", false);
    private readonly Button cancelButton = Ui.Button("Cancel operation", false);
    private CatalogueOperationDialog? operationDialog;
    private bool backgroundCheck;
    private bool operationFailed;
    private Action? arrangeActiveTab;
    private bool lastOperationCancelled;
    private CancellationTokenSource? operationCancellation;

    public bool catalogueChanged { get; private set; }

    public CatalogueManagerForm(AuthenticationService session, DbContextOptions<TvScheduleContext> options)
    {
        Permissions.Require(Permissions.CanManageUsers(session));
        this.session = session;
        this.options = options;
        httpClient = createHttpClient();
        string? token = Environment.GetEnvironmentVariable(tokenVariable);
        service = new TmdbAdminCatalogueService(session, options, new TmdbApiClient(httpClient, token));
        tokenConfigured = !string.IsNullOrWhiteSpace(token);
        if (!tokenConfigured)
        {
            tokenLabel.Text = "Missing token in .env";
            tokenLabel.ForeColor = Ui.Red;
        }
        else
        {
            tokenLabel.Text = "Configured, not verified";
            tokenLabel.ForeColor = Ui.Muted;
        }
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GEMINI_API_KEY")))
        {
            geminiStatus.Text = "Configured, not verified";
            geminiStatus.ForeColor = Ui.Muted;
        }
        else
        {
            geminiStatus.ForeColor = Ui.Red;
        }
        Text = "Catalogue Manager";
        BackColor = Ui.Background;
        Font = Ui.SharedFont("Segoe UI", 10);
        DoubleBuffered = true;
        buildLayout();
        Load += async delegate
        {
            await loadHistoryAsync();
            if (!IsDisposed && !lastOperationCancelled)
            {
                await loadGenresAsync();
            }
        };
        checkButton.Click += async delegate
        {
            if (backgroundCheck && isBusy)
            {
                requestCancellation();
                return;
            }
            await loadHistoryAsync();
            if (!IsDisposed && !lastOperationCancelled && tokenConfigured)
            {
                await validateTokenAsync();
                if (!IsDisposed && !lastOperationCancelled && !operationFailed && !tokenRejected)
                {
                    await loadGenresAsync();
                }
            }
        };
        operationDialog = new CatalogueOperationDialog(progressLabel, resultBox, progressBar, cancelButton, requestCancellation);
        cancelButton.Click += delegate { requestCancellation(); };
        updateButtons();
    }

    internal bool isBusy => operationCancellation != null;

    internal bool tryLeave(IWin32Window owner)
    {
        if (isBusy)
        {
            Feedback.Warning("An operation is still running. Wait for it to finish, or select Cancel operation before leaving Catalogue Manager.");
            return false;
        }
        if (currentProposal != null && !Feedback.Confirm(owner, "Discard import proposal?",
            "Leaving Catalogue Manager discards this unapproved selection. Nothing in the proposal will be imported.", "Discard", true))
        {
            return false;
        }
        closeRun("closed without a decision");
        currentProposal = null;
        return true;
    }

    private void buildLayout()
    {
        TableLayoutPanel layout = new TableLayoutPanel
        {
            Dock = DockStyle.Top, ColumnCount = 1, RowCount = 4,
            Padding = new Padding(0, 0, 0, 0), Margin = Padding.Empty,
            BackColor = Ui.Background
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 490));

        Panel headingArea = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        Panel headingIcon = PopupStyle.createIconTile("layers", "blue", Ui.PaleBlue);
        headingIcon.Location = new Point(0, 4);
        Label heading = Ui.Label("Catalogue Manager", 18, true);
        heading.Font = Ui.DisplayFont(18);
        heading.Location = new Point(60, 1);
        Label subtitle = Ui.Label("Discover, import and maintain your television catalogue.", 9, false);
        subtitle.ForeColor = Ui.Muted;
        subtitle.Location = new Point(60, 35);
        headingArea.Controls.AddRange(new Control[] { headingIcon, heading, subtitle });
        layout.Controls.Add(headingArea, 0, 0);

        TableLayoutPanel services = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty
        };
        for (int index = 0; index < 3; index++)
        {
            services.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
        }
        services.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        services.Controls.Add(wrapStatusCard(createStatusCard("SQL Server", "database", databaseLabel, installedLabel)), 0, 0);
        services.Controls.Add(wrapStatusCard(createStatusCard("TMDB API", "clapperboard", tokenLabel, null)), 1, 0);
        Panel geminiCard = createStatusCard("Gemini AI", "sparkles", geminiStatus, null);
        geminiCard.Margin = new Padding(0, 0, 0, 8);
        services.Controls.Add(wrapStatusCard(geminiCard), 2, 0);
        layout.Controls.Add(services, 0, 1);

        Panel tabRow = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        Button[] buttons = { agentTabButton, artworkTabButton, historyTabButton };
        Control[] pages = { buildAgentTab(), buildArtworkTab(), buildHistoryTab() };
        string[] tabIcons = { "sparkles", "images", "history" };
        for (int index = 0; index < buttons.Length; index++)
        {
            Button button = buttons[index];
            Control page = pages[index];
            page.Dock = DockStyle.Fill;
            page.Visible = false;
            tabHost.Controls.Add(page);
            applyButtonIcon(button, tabIcons[index], "blue");
            button.SetBounds(index * 134, 3, 128, 34);
            tabRow.Controls.Add(button);
            button.Click += delegate
            {
                selectTab(button, page, buttons, pages);
                arrangeActiveTab?.Invoke();
            };
        }
        checkButton.Size = new Size(158, 34);
        checkButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        applyButtonIcon(checkButton, "refresh-cw", "blue");
        tabRow.Controls.Add(checkButton);
        void arrangeTabs()
        {
            int top = 3;
            if (tabRow.Width < 570) top = 41;
            checkButton.Location = new Point(Math.Max(0, tabRow.Width - checkButton.Width), top);
        }
        tabRow.Resize += delegate { arrangeTabs(); };
        arrangeTabs();
        layout.Controls.Add(tabRow, 0, 2);
        layout.Controls.Add(tabHost, 0, 3);
        selectTab(agentTabButton, pages[0], buttons, pages);

        Panel workspaceScroll = new Panel
        {
            Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty,
            Padding = new Padding(24, 4, 24, 12), BackColor = Ui.Background
        };
        workspaceScroll.Controls.Add(layout);
        bool arranging = false;
        void arrangeWorkspace()
        {
            if (arranging) return;
            arranging = true;
            try
            {
                int availableWidth = layout.ClientSize.Width;
                if (availableWidth < 1) availableWidth = Math.Max(1, workspaceScroll.ClientSize.Width - workspaceScroll.Padding.Horizontal);
                int tabHeight = 400;
                if (pages[0].Visible || agentTabButton.BackColor == Ui.PaleBlue)
                {
                    tabHeight = agentWorkspaceHeight(availableWidth);
                }
                else if (pages[1].Visible || artworkTabButton.BackColor == Ui.PaleBlue)
                {
                    tabHeight = artworkWorkspaceHeight;
                }
                else
                {
                    tabHeight = Math.Max(280, Math.Min(460, 100 + historyGrid.Rows.Count * 46));
                }
                int tabsHeight = 42;
                if (availableWidth < 570) tabsHeight = 82;
                layout.RowStyles[2].Height = tabsHeight;
                int fixedHeight = 60 + 96 + tabsHeight;
                if (availableWidth >= 820 && (pages[0].Visible || agentTabButton.BackColor == Ui.PaleBlue))
                {
                    tabHeight = Math.Max(tabHeight, workspaceScroll.ClientSize.Height - workspaceScroll.Padding.Vertical - fixedHeight);
                }
                layout.RowStyles[3].Height = tabHeight;
                int height = fixedHeight + tabHeight;
                if (layout.Height != height) layout.Height = height;
            }
            finally
            {
                arranging = false;
            }
        }
        arrangeActiveTab = arrangeWorkspace;
        workspaceScroll.Resize += delegate { arrangeWorkspace(); };
        layout.SizeChanged += delegate { arrangeWorkspace(); };
        Controls.Add(workspaceScroll);
        arrangeWorkspace();
        resultBox.Text = "API credentials are read from .env or environment variables. Restart ChannelGuru after changing them. Gemini is verified only when used.";
    }

    private static PictureBox createCatalogueTile(string icon, int size = 32, int iconSize = 19)
    {
        PictureBox tile = new RoundedSurfacePictureBox
        {
            Image = Ui.SmallIcon(icon, "blue", iconSize), BackColor = Ui.PaleBlue,
            SizeMode = PictureBoxSizeMode.CenterImage, Size = new Size(size, size)
        };
        Ui.RoundCorners(tile, 8);
        return tile;
    }

    private static Panel wrapStatusCard(Panel card)
    {
        return new HoverCardHost(card, 5, 210, Ui.Background);
    }

    private static Panel createStatusCard(string heading, string icon, Label status, Label? detail)
    {
        Panel card = Ui.Card();
        card.Dock = DockStyle.Fill;
        card.Margin = new Padding(0, 0, 10, 8);
        PictureBox tile = createCatalogueTile(icon, 34, 20);
        tile.Location = new Point(12, 12);
        Label title = Ui.Label(heading, 10, true);
        title.Location = new Point(56, 9);
        status.AutoSize = false;
        status.AutoEllipsis = true;
        status.Location = new Point(69, 31);
        status.Size = new Size(160, 20);
        status.TextAlign = ContentAlignment.MiddleLeft;
        Panel dot = new RoundedSurfacePanel { Size = new Size(7, 7), Location = new Point(56, 38), BackColor = status.ForeColor, cornerRadius = 4 };
        status.ForeColorChanged += delegate { dot.BackColor = status.ForeColor; dot.Invalidate(); };
        card.Controls.AddRange(new Control[] { tile, title, status, dot });
        if (detail != null)
        {
            detail.AutoSize = false;
            detail.AutoEllipsis = true;
            detail.ForeColor = Ui.Muted;
            detail.SetBounds(56, 52, 160, 18);
            card.Controls.Add(detail);
        }
        void arrange()
        {
            status.Width = Math.Max(1, card.ClientSize.Width - 79);
            if (detail != null) detail.Width = Math.Max(1, card.ClientSize.Width - 66);
        }
        card.Resize += delegate { arrange(); };
        arrange();
        Ui.animateCardHover(card, Color.White, Ui.RowHover);
        return card;
    }

    private static void createLightHeading(Panel parent, string titleText, string subtitleText, string icon)
    {
        PictureBox tile = createCatalogueTile(icon, 34, 20);
        tile.Location = new Point(14, 12);
        Label title = Ui.Label(titleText, 12, true);
        title.Location = new Point(58, 10);
        Label subtitle = Ui.Label(subtitleText, 8, false);
        subtitle.ForeColor = Ui.Muted;
        subtitle.AutoSize = false;
        subtitle.AutoEllipsis = true;
        subtitle.SetBounds(58, 32, 150, 20);
        parent.Controls.AddRange(new Control[] { tile, title, subtitle });
        void arrange()
        {
            subtitle.Width = Math.Max(1, parent.Width - 70);
        }
        parent.Resize += delegate { arrange(); };
        arrange();
    }

    private static void selectTab(Button selected, Control visiblePage, Button[] buttons, Control[] pages)
    {
        foreach (Control page in pages)
        {
            page.Visible = page == visiblePage;
        }
        visiblePage.BringToFront();
        foreach (Button button in buttons)
        {
            bool active = button == selected;
            button.BackColor = Ui.Background;
            button.ForeColor = Ui.Muted;
            button.FlatAppearance.BorderColor = Ui.Background;
            if (active)
            {
                button.BackColor = Ui.PaleBlue;
                button.ForeColor = Ui.Blue;
                button.FlatAppearance.BorderColor = Color.FromArgb(191, 219, 254);
            }
            button.Invalidate();
        }
    }

    private static void configureTextScrolling(TextBox box)
    {
        void arrange()
        {
            if (box.ClientSize.Width < 1 || box.ClientSize.Height < 1) return;
            int width = Math.Max(1, box.Width - 6);
            Size measured = TextRenderer.MeasureText(box.Text, box.Font, new Size(width, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl);
            ScrollBars desired = ScrollBars.None;
            if (measured.Height > box.Height - 2) desired = ScrollBars.Vertical;
            if (box.ScrollBars != desired) box.ScrollBars = desired;
        }
        box.TextChanged += delegate { arrange(); };
        box.Resize += delegate { arrange(); };
        arrange();
    }

    private static void applyButtonIcon(Button button, string iconName, string colour)
    {
        button.Image = Ui.SmallIcon(iconName, colour, 16);
        button.TextImageRelation = TextImageRelation.ImageBeforeText;
        button.ImageAlign = ContentAlignment.MiddleLeft;
    }

    private async Task loadHistoryAsync()
    {
        databaseLabel.Text = "Checking database...";
        databaseLabel.ForeColor = Ui.Muted;
        await runOperationAsync("Checking the database...", async (token, progress) =>
        {
            showHistory(await service.getHistoryAsync(token));
            resultBox.Text = "Database connection verified.";
        }, showFeedback: false);
        if (!IsDisposed && databaseLabel.Text != "Connected")
        {
            databaseLabel.Text = "Not verified";
            databaseLabel.ForeColor = Ui.Red;
        }
    }

    private void showHistory(TmdbCatalogueStatus history)
    {
        databaseLabel.Text = "Connected";
        databaseLabel.ForeColor = Ui.Green;
        databaseLabel.AccessibleDescription = $"{history.databaseName} on {history.serverName}";
        databaseDetailsLabel.Text = $"Database: {history.databaseName} · Server: {history.serverName}";
        fillHistoryGrid(history);
        arrangeActiveTab?.Invoke();
        if (history.installedVersions.Count == 0)
        {
            installedLabel.Text = "Imports: none";
        }
        else
        {
            SeedHistory latest = history.installedVersions[0];
            installedLabel.Text = $"{history.installedVersions.Count} imports · {latest.completedAtUtc.ToLocalTime():d MMM yyyy}";
        }
    }

    private static HttpClient createHttpClient()
    {
        return new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = new Uri("https://api.themoviedb.org/3/"),
            Timeout = TimeSpan.FromSeconds(30)
        };
    }

    private async Task validateTokenAsync()
    {
        if (operationCancellation != null || !tokenConfigured)
        {
            return;
        }
        await runOperationAsync("Checking TMDB connection...", async (token, progress) =>
        {
            TmdbTokenValidationResult validation = await service.validateTokenAsync(token);
            tokenRejected = validation.status == TmdbTokenStatus.invalid || validation.status == TmdbTokenStatus.missing;
            if (validation.isValid)
            {
                tokenLabel.Text = "Verified";
                tokenLabel.ForeColor = Ui.Green;
                resultBox.Text = validation.message;
            }
            else
            {
                tokenLabel.Text = "Not verified";
                tokenLabel.ForeColor = Ui.Red;
                if (tokenRejected)
                {
                    tokenLabel.Text = "Token rejected";
                }
                reportOperationFailure("TMDB check unsuccessful", validation.message + " Check .env and restart if the token is invalid.");
            }
        }, showFeedback: false);
    }

    private void reportOperationFailure(string heading, string message)
    {
        operationFailed = true;
        progressLabel.Text = heading;
        progressLabel.ForeColor = Ui.Red;
        resultBox.Text = message;
        if (currentProposal == null && proposalStats.Text == "Preparing selection...")
        {
            proposalStats.Text = "No proposal generated";
            proposalStats.ForeColor = Ui.Red;
        }
        progressBar.Style = ProgressBarStyle.Blocks;
        progressBar.Value = 0;
    }

    private async Task runOperationAsync(string message, Func<CancellationToken, IProgress<string>, Task> operation, bool showFeedback = true)
    {
        if (operationCancellation != null)
        {
            return;
        }
        using CancellationTokenSource cancellation = new CancellationTokenSource();
        operationCancellation = cancellation;
        backgroundCheck = !showFeedback;
        operationFailed = false;
        lastOperationCancelled = false;
        progressLabel.ForeColor = Ui.Blue;
        progressLabel.Text = message;
        resultBox.Text = message;
        progressBar.Style = ProgressBarStyle.Blocks;
        progressBar.Value = 0;
        progressBar.Style = ProgressBarStyle.Marquee;
        updateButtons();
        IProgress<string> progress = new Progress<string>(stage =>
        {
            if (!IsDisposed && operationCancellation == cancellation && !cancellation.IsCancellationRequested && !operationFailed)
            {
                progressLabel.Text = stage;
                resultBox.Text = stage;
            }
        });
        try
        {
            if (showFeedback)
            {
                operationDialog?.begin(operationOwner());
            }
            else
            {
                operationDialog?.Hide();
            }
            await operation(cancellation.Token, progress);
            if (!IsDisposed && !operationFailed)
            {
                if (currentProposal?.manifest != null && resultBox.Text.StartsWith("Proposal ready", StringComparison.Ordinal))
                {
                    progressLabel.Text = "Proposal ready for approval";
                }
                else if (resultBox.Text.StartsWith("Import completed", StringComparison.Ordinal))
                {
                    progressLabel.Text = "Import completed";
                }
                else if (resultBox.Text.StartsWith("This selection was already imported", StringComparison.Ordinal))
                {
                    progressLabel.Text = "Selection already imported";
                }
                else
                {
                    progressLabel.Text = "Operation finished";
                }
                progressLabel.ForeColor = Ui.Green;
                if (progressLabel.Text == "Proposal ready for approval")
                {
                    progressLabel.ForeColor = Ui.Blue;
                }
                progressBar.Style = ProgressBarStyle.Blocks;
                progressBar.Value = progressBar.Maximum;
            }
        }
        catch (OperationCanceledException)
        {
            if (IsDisposed) return;
            progressLabel.ForeColor = Ui.Muted;
            if (cancellation.IsCancellationRequested)
            {
                progressLabel.Text = "Operation cancelled";
                resultBox.Text = "The operation was cancelled. Check the Import History tab before retrying; a database commit that already completed is not undone.";
            }
            else
            {
                progressLabel.Text = "Request timed out";
                resultBox.Text = "The request timed out. Check your internet connection or database, and the Import History tab, before retrying.";
            }
            if (currentProposal == null && proposalStats.Text == "Preparing selection...")
            {
                proposalStats.Text = "No proposal generated";
                proposalStats.ForeColor = Ui.Muted;
            }
            progressBar.Style = ProgressBarStyle.Blocks;
            progressBar.Value = 0;
        }
        catch (Exception error)
        {
            if (IsDisposed) return;
            operationFailed = true;
            progressLabel.ForeColor = Ui.Red;
            progressLabel.Text = "Operation could not complete";
            resultBox.Text = safeMessage(error);
            if (currentProposal == null && proposalStats.Text == "Preparing selection...")
            {
                proposalStats.Text = "No proposal generated";
                proposalStats.ForeColor = Ui.Red;
            }
            if (error is TmdbTokenValidationException validation &&
                (validation.validationResult.status == TmdbTokenStatus.invalid ||
                 validation.validationResult.status == TmdbTokenStatus.missing))
            {
                tokenRejected = true;
                tokenLabel.Text = "Token rejected — check .env";
                tokenLabel.ForeColor = Ui.Red;
            }
            else if (error is HttpRequestException request &&
                (request.StatusCode == System.Net.HttpStatusCode.Unauthorized || request.StatusCode == System.Net.HttpStatusCode.Forbidden))
            {
                tokenRejected = true;
                tokenLabel.Text = "Token rejected — check .env";
                tokenLabel.ForeColor = Ui.Red;
            }
            progressBar.Style = ProgressBarStyle.Blocks;
            progressBar.Value = 0;
        }
        finally
        {
            lastOperationCancelled = cancellation.IsCancellationRequested;
            operationCancellation = null;
            backgroundCheck = false;
            if (!IsDisposed)
            {
                updateButtons();
                if (showFeedback)
                {
                    bool proposalReady = currentProposal?.manifest != null && progressLabel.Text == "Proposal ready for approval";
                    bool success = !operationFailed && !lastOperationCancelled && progressLabel.ForeColor == Ui.Green;
                    operationDialog?.finish(proposalReady, success);
                }
            }
        }
    }

    private static string safeMessage(Exception error)
    {
        if (error is TmdbTokenValidationException validation)
        {
            return validation.validationResult.message;
        }
        else if (error is TmdbCatalogueSchemaException)
        {
            return "Catalogue schema is incomplete. Apply the required upgrade script to your existing database and retry.";
        }
        else if (error is UnauthorizedAccessException)
        {
            return "Administrator access is required, or the packaged file could not be accessed.";
        }
        else if (error is HttpRequestException request && request.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
        {
            return "TMDB is temporarily limiting requests. Retry later.";
        }
        else if (error is HttpRequestException)
        {
            return "TMDB retrieval failed. Check your internet connection and API token, then retry.";
        }
        else if (error is InvalidDataException || error is System.Text.Json.JsonException || error is IOException || error is ArgumentException)
        {
            return "The TMDB data could not be validated. Retry, or check the import criteria.";
        }
        else
        {
            return "Catalogue operation failed. Check the database and the Import History tab before retrying.";
        }
    }

    private void requestCancellation()
    {
        if (operationCancellation != null)
        {
            operationCancellation.Cancel();
            cancelButton.Enabled = false;
            if (backgroundCheck) checkButton.Enabled = false;
            progressLabel.Text = "Cancelling safely...";
        }
    }

    private void updateButtons()
    {
        bool idle = operationCancellation == null;
        updateAgentButtons();
        checkButton.Enabled = idle || (backgroundCheck && operationCancellation?.IsCancellationRequested != true);
        checkButton.Text = "Check connections";
        if (backgroundCheck) checkButton.Text = "Cancel check";
        refreshArtworkButton.Enabled = idle && tokenConfigured && !tokenRejected;
        clearCacheButton.Enabled = idle;
        agentTabButton.Enabled = idle;
        artworkTabButton.Enabled = idle;
        historyTabButton.Enabled = idle;
        cancelButton.Enabled = !idle;
    }

    private Form? operationOwner()
    {
        Control? parent = this;
        while (parent != null)
        {
            if (parent is Form form && form.TopLevel) return form;
            parent = parent.Parent;
        }
        return null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            operationCancellation?.Cancel();
            operationDialog?.Dispose();
            httpClient.Dispose();
        }
        base.Dispose(disposing);
    }
}
