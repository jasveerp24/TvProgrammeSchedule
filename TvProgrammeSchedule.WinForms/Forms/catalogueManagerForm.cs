using System.Globalization;
using System.IO;
using System.Net.Http;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedule.Core.Api;
using TvProgrammeSchedule.Core.Services;
using TvProgrammeSchedulingSystem.Data;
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
    private readonly ComboBox versionList = Ui.Combo();
    private readonly Label databaseLabel = Ui.Label("Database: checking...", 9, false);
    private readonly Label installedLabel = Ui.Label("Installed versions: checking...", 9, false);
    private readonly Label tokenLabel = Ui.Label("TMDB token: not checked", 9, false);
    private readonly Label manifestLabel = Ui.Label("Select an approved dataset.", 10, true);
    private readonly Label missingLabel = Ui.Label("", 10, false);
    private readonly Label progressLabel = Ui.Label("Ready", 10, true);
    private readonly TextBox resultBox = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, BackColor = Color.White };
    private readonly ProgressBar progressBar = new ProgressBar { Dock = DockStyle.Fill, Style = ProgressBarStyle.Blocks, MarqueeAnimationSpeed = 25 };
    private readonly Button checkButton = Ui.Button("Validate token", false);
    private readonly Button statusButton = Ui.Button("Check status", false);
    private readonly Button importButton = Ui.Button("Import dataset", true);
    private readonly Button changeTokenButton = Ui.Button("Change token", false);
    private readonly Button cancelButton = Ui.Button("Cancel operation", false);
    private readonly Button closeButton = Ui.Button("Close", false);
    private CancellationTokenSource? operationCancellation;
    private tmdbDatasetManifest? selectedManifest;
    private tmdbCatalogueStatus? selectedStatus;
    private bool loadingVersions;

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
        Size = new Size(840, 650);
        MinimumSize = new Size(730, 560);
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        BackColor = Ui.Background;
        Font = Ui.SharedFont("Segoe UI", 10);
        DoubleBuffered = true;
        buildLayout();
        Shown += async delegate { await loadVersionsAsync(); };
        versionList.SelectedIndexChanged += async delegate
        {
            if (!loadingVersions)
            {
                await checkStatusAsync();
            }
        };
        statusButton.Click += async delegate { await checkStatusAsync(); };
        checkButton.Click += async delegate { await validateTokenAsync(); };
        importButton.Click += async delegate { await importAsync(); };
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
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));

        Panel headingArea = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        Panel headingIcon = popupStyle.createIconTile("clapperboard", "blue", Ui.PaleBlue);
        headingIcon.Location = new Point(0, 4);
        Label heading = Ui.Label("Catalogue Manager", 18, true);
        heading.Font = Ui.DisplayFont(18);
        heading.Location = new Point(60, 1);
        Label subtitle = Ui.Label("Manage approved datasets and import programme metadata.", 10, false);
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

        TableLayoutPanel datasetRows = createSection(3);
        datasetRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        datasetRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 23));
        datasetRows.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        FlowLayoutPanel versions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty
        };
        Label datasetTitle = Ui.Label("Available dataset", 10, true);
        datasetTitle.Margin = new Padding(0, 4, 12, 0);
        versionList.Width = 225;
        versionList.Margin = new Padding(0, 0, 0, 0);
        versions.Controls.Add(datasetTitle);
        versions.Controls.Add(versionList);
        datasetRows.Controls.Add(versions, 0, 0);
        datasetRows.Controls.Add(formatStatusLabel(manifestLabel), 0, 1);
        datasetRows.Controls.Add(formatStatusLabel(missingLabel), 0, 2);
        layout.Controls.Add(createSectionCard(datasetRows), 0, 3);

        applyButtonIcon(statusButton, "database", "blue");
        applyButtonIcon(checkButton, "shield-check", "blue");
        applyButtonIcon(changeTokenButton, "key-round", "muted");
        applyButtonIcon(importButton, "download", "white");
        TableLayoutPanel actions = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = Padding.Empty
        };
        actions.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Button[] buttons = { statusButton, checkButton, changeTokenButton, importButton };
        for (int index = 0; index < buttons.Length; index++)
        {
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            buttons[index].Dock = DockStyle.Fill;
            buttons[index].Margin = new Padding(3, 3, 3, 5);
            actions.Controls.Add(buttons[index], index, 0);
        }
        layout.Controls.Add(actions, 0, 4);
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
        resultBox.Text = "Approved manifests are packaged with the application. No API requests are made until you validate a token or import missing records. Token entry is session-only.";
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

    private async Task loadVersionsAsync()
    {
        loadingVersions = true;
        try
        {
            string directory = Path.Combine(AppContext.BaseDirectory, "catalogueManifests");
            List<(int number, string name)> versions = new();
            if (Directory.Exists(directory))
            {
                foreach (string file in Directory.EnumerateFiles(directory, "channelguru-v*.json"))
                {
                    string name = Path.GetFileNameWithoutExtension(file);
                    if (int.TryParse(name.AsSpan("channelguru-v".Length), NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number > 0)
                    {
                        versions.Add((number, name));
                    }
                }
            }
            foreach (var version in versions.OrderByDescending(item => item.number))
            {
                versionList.Items.Add(version.name);
            }
            if (versionList.Items.Count > 0)
            {
                versionList.SelectedIndex = 0;
            }
            else
            {
                resultBox.Text = "No approved channelguru-vN.json manifests were found. Check the catalogueManifests folder and rebuild WinForms.";
            }
        }
        catch (IOException)
        {
            resultBox.Text = "The packaged catalogue manifests could not be read.";
        }
        catch (UnauthorizedAccessException)
        {
            resultBox.Text = "The packaged catalogue manifests could not be read.";
        }
        finally
        {
            loadingVersions = false;
        }
        if (versionList.SelectedItem != null)
        {
            await checkStatusAsync();
        }
        else
        {
            updateButtons();
        }
    }

    private async Task checkStatusAsync()
    {
        if (operationCancellation != null || versionList.SelectedItem is not string version)
        {
            return;
        }
        selectedManifest = null;
        selectedStatus = null;
        manifestLabel.Text = version + ": checking...";
        missingLabel.Text = "";
        await runOperationAsync("Checking selected dataset and database...", async (token, progress) =>
        {
            string path = Path.Combine(AppContext.BaseDirectory, "catalogueManifests", version + ".json");
            tmdbDatasetManifest manifest = await tmdbDatasetManifestService.loadManifestAsync(path, token);
            if (!string.Equals(version, manifest.datasetVersion, StringComparison.Ordinal))
            {
                throw new InvalidDataException("The manifest filename does not match its dataset version.");
            }
            tmdbCatalogueStatus status = await service.getStatusAsync(manifest, token);
            showStatus(manifest, status);
            resultBox.Text = "Status checked locally. No TMDB requests or SQL writes were made.";
        });
    }

    private void showStatus(tmdbDatasetManifest manifest, tmdbCatalogueStatus status)
    {
        selectedManifest = manifest;
        selectedStatus = status;
        databaseLabel.Text = $"Database: {status.databaseName}  |  Server: {status.serverName}";
        installedLabel.Text = "Installed versions: " + string.Join(", ", status.installedVersions.Select(item => item.datasetVersion));
        if (status.installedVersions.Count == 0)
        {
            installedLabel.Text = "Installed versions: none";
        }
        manifestLabel.Text = $"{manifest.datasetVersion}: {manifest.movieIds.Count} movies, {manifest.series.Count} series, {manifest.series.Sum(item => item.episodes.Count)} episodes";
        if (status.plan.alreadyInstalled)
        {
            missingLabel.Text = "This version is already installed. No import required.";
        }
        else
        {
            missingLabel.Text = $"Missing: {status.plan.missingMovies} movies, {status.plan.missingSeries} series, {status.plan.missingEpisodes} episodes";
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

    private async Task importAsync()
    {
        if (selectedManifest == null || selectedStatus == null || selectedStatus.plan.alreadyInstalled)
        {
            return;
        }
        bool requiresRetrieval = selectedStatus.plan.missingMovies > 0 ||
            selectedStatus.plan.missingSeries > 0 || selectedStatus.plan.missingEpisodes > 0;
        if (requiresRetrieval && (!tokenConfigured || tokenRejected))
        {
            if (!await configureTokenAsync())
            {
                return;
            }
        }

        tmdbDatasetManifest manifest = selectedManifest;
        string confirmation = $"Install {manifest.datasetVersion} into {selectedStatus.databaseName}?\n\n{missingLabel.Text}\n\nExisting programmes and schedules will not be overwritten.";
        if (!Feedback.Confirm(this, "Confirm import", confirmation, "Import", false))
        {
            return;
        }
        selectedStatus = null;
        // Reload on exit even after an interrupted write, because a commit may already have completed.
        catalogueChanged = true;
        await runOperationAsync("Preparing catalogue import...", async (token, progress) =>
        {
            tmdbSeedResult result = await service.installAsync(manifest, progress, token);
            if (result.alreadyInstalled)
            {
                resultBox.Text = "This version is already installed. No new records were added.";
            }
            else
            {
                resultBox.Text = $"Import completed.\r\nAdded {result.imported.importedMovies} movies, {result.imported.importedSeries} series, {result.imported.importedEpisodes} episodes and {result.imported.createdGenres} genres.";
            }
            await reloadAfterWriteAsync(manifest, token);
        });
    }

    private async Task reloadAfterWriteAsync(tmdbDatasetManifest manifest, CancellationToken token)
    {
        try
        {
            showStatus(manifest, await service.getStatusAsync(manifest, token));
        }
        catch (Exception)
        {
            resultBox.AppendText("\r\nThe operation completed, but status could not be reloaded. Select Check status to verify the database.");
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
                resultBox.Text = "The operation was cancelled. Check status before retrying; a database commit that already completed is not undone.";
            }
            else
            {
                progressLabel.Text = "Request timed out";
                resultBox.Text = "The request timed out. Check your internet connection or database and check status before retrying.";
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
            return "The approved manifest or provider metadata could not be validated. Check the dataset file and retry.";
        }
        else
        {
            return "Catalogue operation failed. Check the database, dataset version and existing record identities. Check status before retrying.";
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
        versionList.Enabled = idle;
        checkButton.Enabled = idle;
        statusButton.Enabled = idle && versionList.SelectedItem != null;
        importButton.Enabled = idle && selectedStatus != null && !selectedStatus.plan.alreadyInstalled;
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
