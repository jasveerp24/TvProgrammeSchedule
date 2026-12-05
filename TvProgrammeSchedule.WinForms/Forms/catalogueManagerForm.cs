using System.IO;
using System.Net.Http;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedule.Core.Api;
using TvProgrammeSchedule.Core.Services;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.WinForms.Forms;

public sealed class catalogueManagerForm : Form
{
    private const string tokenVariable = "TMDB_READ_ACCESS_TOKEN";
    private readonly AuthenticationService session;
    private readonly DbContextOptions<TvScheduleContext> options;
    private HttpClient httpClient;
    private tmdbAdminCatalogueService service;
    private bool tokenConfigured;
    private bool tokenRejected;
    private readonly Label databaseLabel = Ui.Label("Database: checking...", 9, false);
    private readonly Label installedLabel = Ui.Label("Imports so far: checking...", 9, false);
    private readonly Label tokenLabel = Ui.Label("TMDB token: not checked", 9, false);
    // Step 14: two tabs. Step 15 fills AI Agent; step 16 fills Import History.
    private readonly TabControl tabs = new TabControl { Dock = DockStyle.Fill };
    private readonly TabPage agentTab = new TabPage("AI Agent") { BackColor = Color.White, Padding = new Padding(12) };
    private readonly TabPage historyTab = new TabPage("Import History") { BackColor = Color.White, Padding = new Padding(12) };
    private readonly Label progressLabel = Ui.Label("Ready", 10, true);
    private readonly TextBox resultBox = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, BackColor = Color.White };
    private readonly ProgressBar progressBar = new ProgressBar { Dock = DockStyle.Fill, Style = ProgressBarStyle.Blocks, MarqueeAnimationSpeed = 25 };
    private readonly Button checkButton = Ui.Button("Validate token", false);
    private readonly Button changeTokenButton = Ui.Button("Change token", false);
    private readonly Button cancelButton = Ui.Button("Cancel operation", false);
    private readonly Button closeButton = Ui.Button("Close", false);
    private CancellationTokenSource? operationCancellation;

    public bool catalogueChanged { get; private set; }

    public catalogueManagerForm(AuthenticationService session, DbContextOptions<TvScheduleContext> options)
    {
        Permissions.Require(Permissions.CanManageUsers(session));
        this.session = session;
        this.options = options;
        httpClient = createHttpClient();
        string? token = Environment.GetEnvironmentVariable(tokenVariable);
        service = new tmdbAdminCatalogueService(session, options, new TmdbApiClient(httpClient, token));
        tokenConfigured = !string.IsNullOrWhiteSpace(token);
        if (!tokenConfigured)
        {
            tokenLabel.Text = "TMDB token: not configured. Select Validate token.";
        }
        else
        {
            tokenLabel.Text = "TMDB token: configured, not checked";
        }
        Text = "ChannelGuru - Catalogue Manager";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(860, 760);
        MinimumSize = new Size(760, 680);
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        BackColor = Ui.Background;
        Font = Ui.SharedFont("Segoe UI", 10);
        DoubleBuffered = true;
        buildLayout();
        Shown += async delegate { await loadHistoryAsync(); };
        checkButton.Click += async delegate { await validateTokenAsync(); };
        changeTokenButton.Click += async delegate { await configureTokenAsync(); };
        cancelButton.Click += delegate { requestCancellation(); };
        closeButton.Click += delegate { Close(); };
        FormClosing += (sender, args) =>
        {
            if (operationCancellation != null)
            {
                args.Cancel = true;
                requestCancellation();
            }
        };
        updateButtons();
    }

    private void buildLayout()
    {
        TableLayoutPanel layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 8,
            Padding = new Padding(18, 12, 18, 12),
            Margin = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 110));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));

        Panel headingArea = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        Panel headingIcon = popupStyle.createIconTile("clapperboard", "blue", Ui.PaleBlue);
        headingIcon.Location = new Point(0, 4);
        Label heading = Ui.Label("Catalogue Manager", 18, true);
        heading.Font = Ui.DisplayFont(18);
        heading.Location = new Point(60, 1);
        Label subtitle = Ui.Label("Import programmes from TMDB with the AI agent and review past imports.", 10, false);
        subtitle.ForeColor = Ui.Muted;
        subtitle.Location = new Point(62, 33);
        headingArea.Controls.AddRange(new Control[] { headingIcon, heading, subtitle });
        layout.Controls.Add(headingArea, 0, 0);

        TableLayoutPanel databaseRows = createSection(2);
        databaseRows.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        databaseRows.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        databaseRows.Controls.Add(formatStatusLabel(databaseLabel), 0, 0);
        databaseRows.Controls.Add(formatStatusLabel(installedLabel), 0, 1);
        layout.Controls.Add(createSectionCard(databaseRows), 0, 1);

        TableLayoutPanel tokenRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 2, RowCount = 1
        };
        tokenRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32));
        tokenRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        tokenRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        PictureBox tokenIcon = new PictureBox
        {
            Dock = DockStyle.Fill, Image = Ui.SmallIcon("shield-check", "blue", 21),
            SizeMode = PictureBoxSizeMode.CenterImage, Margin = Padding.Empty
        };
        tokenRow.Controls.Add(tokenIcon, 0, 0);
        tokenRow.Controls.Add(formatStatusLabel(tokenLabel), 1, 0);
        layout.Controls.Add(createSectionCard(tokenRow), 0, 2);

        applyButtonIcon(checkButton, "shield-check", "blue");
        applyButtonIcon(changeTokenButton, "lock", "muted");
        TableLayoutPanel actions = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty
        };
        actions.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Button[] buttons = { checkButton, changeTokenButton };
        for (int index = 0; index < buttons.Length; index++)
        {
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            buttons[index].Dock = DockStyle.Fill;
            buttons[index].Margin = new Padding(3, 3, 3, 5);
            actions.Controls.Add(buttons[index], index, 0);
        }
        layout.Controls.Add(actions, 0, 3);

        Label agentPlaceholder = Ui.Label("The AI import form will appear here.", 10, false);
        agentPlaceholder.ForeColor = Ui.Muted;
        agentPlaceholder.Dock = DockStyle.Top;
        agentTab.Controls.Add(agentPlaceholder);
        Label historyPlaceholder = Ui.Label("Past imports will be listed here.", 10, false);
        historyPlaceholder.ForeColor = Ui.Muted;
        historyPlaceholder.Dock = DockStyle.Top;
        historyTab.Controls.Add(historyPlaceholder);
        tabs.TabPages.Add(agentTab);
        tabs.TabPages.Add(historyTab);
        tabs.Margin = new Padding(0, 0, 0, 6);
        layout.Controls.Add(tabs, 0, 4);
        layout.Controls.Add(formatStatusLabel(progressLabel), 0, 5);

        TableLayoutPanel operationRows = createSection(2);
        operationRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 16));
        operationRows.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        progressBar.Margin = new Padding(0, 0, 0, 4);
        resultBox.Font = Ui.SharedFont("Segoe UI", 10);
        resultBox.ForeColor = Ui.Ink;
        resultBox.BorderStyle = BorderStyle.None;
        resultBox.Margin = new Padding(0, 8, 0, 0);
        operationRows.Controls.Add(progressBar, 0, 0);
        operationRows.Controls.Add(resultBox, 0, 1);
        layout.Controls.Add(createSectionCard(operationRows), 0, 6);

        FlowLayoutPanel footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false, Margin = Padding.Empty, Padding = new Padding(0, 5, 0, 0)
        };
        closeButton.Size = new Size(112, 36);
        cancelButton.Size = new Size(148, 36);
        closeButton.Margin = new Padding(6, 0, 0, 0);
        cancelButton.Margin = new Padding(6, 0, 0, 0);
        footer.Controls.Add(closeButton);
        footer.Controls.Add(cancelButton);
        layout.Controls.Add(footer, 0, 7);
        Controls.Add(layout);
        resultBox.Text = "No TMDB requests are made until you validate a token or run an import. Token entry is session-only.";
    }

    private static TableLayoutPanel createSection(int rowCount)
    {
        TableLayoutPanel section = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = rowCount,
            Margin = Padding.Empty, BackColor = Color.White
        };
        section.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return section;
    }

    private static Panel createSectionCard(Control content)
    {
        Panel card = Ui.Card();
        card.Dock = DockStyle.Fill;
        card.Padding = new Padding(12, 6, 12, 6);
        card.Margin = new Padding(0, 0, 0, 6);
        card.Controls.Add(content);
        return card;
    }

    private static Label formatStatusLabel(Label label)
    {
        label.AutoSize = false;
        label.Dock = DockStyle.Fill;
        label.Margin = Padding.Empty;
        label.TextAlign = ContentAlignment.MiddleLeft;
        return label;
    }

    private static void applyButtonIcon(Button button, string iconName, string colour)
    {
        button.Image = Ui.SmallIcon(iconName, colour, 16);
        button.TextImageRelation = TextImageRelation.ImageBeforeText;
        button.ImageAlign = ContentAlignment.MiddleLeft;
    }

    private async Task loadHistoryAsync()
    {
        await runOperationAsync("Checking the database...", async (token, progress) =>
        {
            showHistory(await service.getHistoryAsync(token));
        });
    }

    private void showHistory(tmdbCatalogueStatus history)
    {
        databaseLabel.Text = $"Database: {history.databaseName}  |  Server: {history.serverName}";
        if (history.installedVersions.Count == 0)
        {
            installedLabel.Text = "Imports so far: none";
        }
        else
        {
            seedHistory latest = history.installedVersions[0];
            installedLabel.Text = $"Imports so far: {history.installedVersions.Count} " +
                $"(latest {latest.datasetVersion} on {latest.completedAtUtc.ToLocalTime():d MMM yyyy})";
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
        if (operationCancellation != null)
        {
            return;
        }

        if (!tokenConfigured || tokenRejected)
        {
            await configureTokenAsync();
            return;
        }

        tmdbTokenValidationResult? validation = null;
        await runOperationAsync("Validating TMDB token...", async (token, progress) =>
        {
            validation = await service.validateTokenAsync(token);
            tokenRejected = validation.status == tmdbTokenStatus.invalid ||
                validation.status == tmdbTokenStatus.missing;
            tokenLabel.Text = validation.message;
            resultBox.Text = validation.message;
        });
        showValidationFailure(validation);
    }

    private async Task<bool> configureTokenAsync()
    {
        if (operationCancellation != null || !Permissions.CanManageUsers(session))
        {
            return false;
        }

        string proposedToken;
        using (tmdbTokenEntryForm dialog = new tmdbTokenEntryForm())
        {
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return false;
            }
            proposedToken = dialog.takeToken();
        }

        bool accepted = false;
        tmdbTokenValidationResult? validation = null;
        await runOperationAsync("Validating new TMDB token...", async (token, progress) =>
        {
            HttpClient candidateClient = createHttpClient();
            try
            {
                tmdbAdminCatalogueService candidateService = new tmdbAdminCatalogueService(
                    session, options, new TmdbApiClient(candidateClient, proposedToken));
                validation = await candidateService.validateTokenAsync(token);
                token.ThrowIfCancellationRequested();
                if (!validation.isValid)
                {
                    resultBox.Text = validation.message + "\r\nExisting token configuration was not changed.";
                    return;
                }

                Permissions.Require(Permissions.CanManageUsers(session));
                // Adopt the replacement only after validation succeeds.
                Environment.SetEnvironmentVariable(tokenVariable, proposedToken, EnvironmentVariableTarget.Process);
                HttpClient previousClient = httpClient;
                httpClient = candidateClient;
                service = candidateService;
                accepted = true;
                tokenConfigured = true;
                tokenRejected = false;
                previousClient.Dispose();
                tokenLabel.Text = "TMDB token: validated (current application session)";
                resultBox.Text = "TMDB authentication successful. Token configured for this application session.";
            }
            finally
            {
                if (!accepted)
                {
                    candidateClient.Dispose();
                }
            }
        });
        proposedToken = string.Empty;
        showValidationFailure(validation);
        return accepted;
    }

    private void showValidationFailure(tmdbTokenValidationResult? validation)
    {
        if (validation != null && !validation.isValid)
        {
            progressLabel.Text = "Token validation unsuccessful";
            progressBar.Style = ProgressBarStyle.Blocks;
            progressBar.Value = 0;
        }
    }

    private async Task runOperationAsync(string message, Func<CancellationToken, IProgress<string>, Task> operation)
    {
        if (operationCancellation != null)
        {
            return;
        }
        using CancellationTokenSource cancellation = new CancellationTokenSource();
        operationCancellation = cancellation;
        progressLabel.Text = message;
        progressBar.Style = ProgressBarStyle.Marquee;
        progressBar.MarqueeAnimationSpeed = 25;
        updateButtons();
        IProgress<string> progress = new Progress<string>(stage =>
        {
            if (operationCancellation == cancellation && !cancellation.IsCancellationRequested)
            {
                progressLabel.Text = stage;
            }
        });
        try
        {
            await operation(cancellation.Token, progress);
            progressLabel.Text = "Operation finished";
            progressBar.Style = ProgressBarStyle.Blocks;
            progressBar.Value = progressBar.Maximum;
        }
        catch (OperationCanceledException)
        {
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
            progressBar.Style = ProgressBarStyle.Blocks;
            progressBar.Value = 0;
        }
        catch (Exception error)
        {
            progressLabel.Text = "Operation could not complete";
            resultBox.Text = safeMessage(error);
            if (error is tmdbTokenValidationException validation &&
                (validation.validationResult.status == tmdbTokenStatus.invalid ||
                 validation.validationResult.status == tmdbTokenStatus.missing))
            {
                tokenRejected = true;
                tokenLabel.Text = "TMDB token: rejected or missing. Select Validate token to replace it.";
            }
            progressBar.Style = ProgressBarStyle.Blocks;
            progressBar.Value = 0;
        }
        finally
        {
            operationCancellation = null;
            updateButtons();
        }
    }

    private static string safeMessage(Exception error)
    {
        if (error is tmdbTokenValidationException validation)
        {
            return validation.validationResult.message;
        }
        else if (error is tmdbCatalogueSchemaException)
        {
            return "Catalogue schema is incomplete. Run TvProgrammeSchedulingSystem.sql on a new database and retry.";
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
            progressLabel.Text = "Cancelling safely...";
        }
    }

    private void updateButtons()
    {
        bool idle = operationCancellation == null;
        checkButton.Enabled = idle;
        changeTokenButton.Enabled = idle && tokenConfigured;
        closeButton.Enabled = idle;
        cancelButton.Enabled = !idle;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            httpClient.Dispose();
        }
        base.Dispose(disposing);
    }
}
