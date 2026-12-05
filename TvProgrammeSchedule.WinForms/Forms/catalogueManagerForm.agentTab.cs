using System.Net.Http;
using TvProgrammeSchedule.Core.Api;
using TvProgrammeSchedule.Core.Services;

namespace TvProgrammeSchedule.WinForms.Forms;

// Step 15: the AI Agent tab. Left: the import criteria (same editor style as Add
// programme). Right: the agent's proposal with Approve, Adjust and Cancel.
public sealed partial class catalogueManagerForm
{
    private const string movieChoice = "Movies";
    private const string seriesChoice = "TV Series";
    private const string bothChoice = "Both";

    private readonly ComboBox contentType = Ui.Combo(bothChoice, movieChoice, seriesChoice);
    private readonly ComboBox movieGenre = Ui.Combo();
    private readonly ComboBox seriesGenre = Ui.Combo();
    private readonly ComboBox yearFrom = Ui.Combo();
    private readonly ComboBox yearTo = Ui.Combo();
    private readonly NumericUpDown movieCount = new NumericUpDown { Minimum = 0, Maximum = agentImportRequestValidator.maximumMovies, Value = 20 };
    private readonly NumericUpDown seriesCount = new NumericUpDown { Minimum = 0, Maximum = agentImportRequestValidator.maximumSeries, Value = 5 };
    private readonly NumericUpDown episodesPerSeries = new NumericUpDown { Minimum = 1, Maximum = agentImportRequestValidator.maximumEpisodesPerSeries, Value = 6 };
    private readonly TextBox description = Ui.TextBox("Optional, e.g. highly rated, English only");
    private readonly Label geminiLabel = Ui.Label("", 8, false);
    private readonly Button runAgentButton = Ui.IconButton("Run AI agent", "arrow-right", true, "white");
    private readonly Button runWithoutAiButton = Ui.Button("Run without AI", false);
    private readonly TextBox proposalBox = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, BackColor = Color.White };
    private readonly Button approveButton = Ui.IconButton("Approve", "check", true, "white");
    private readonly Button adjustButton = Ui.Button("Adjust", false);
    private readonly Button discardButton = Ui.Button("Cancel", false);
    private agentImportProposal? currentProposal;
    private readonly agentRunLog runLog = new agentRunLog(agentRunLog.defaultFilePath());
    private agentRunRecord? currentRun;   // the run waiting for Approve, Adjust or Cancel

    // A genre in a drop-down: TMDB ID 0 means all genres.
    private sealed class genreChoice
    {
        public int id { get; }
        public string name { get; }

        public genreChoice(int id, string name)
        {
            this.id = id;
            this.name = name;
        }

        public override string ToString()
        {
            return name;
        }
    }

    private Control buildAgentTab()
    {
        TableLayoutPanel columns = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        columns.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Control criteria = buildCriteriaCard();
        Control results = buildProposalCard();
        criteria.Margin = new Padding(0, 0, 12, 0);
        results.Margin = Padding.Empty;
        columns.Controls.Add(criteria, 0, 0);
        columns.Controls.Add(results, 1, 0);

        movieGenre.Items.Add(new genreChoice(0, "All genres"));
        movieGenre.SelectedIndex = 0;
        seriesGenre.Items.Add(new genreChoice(0, "All genres"));
        seriesGenre.SelectedIndex = 0;
        int lastYear = DateTime.Today.Year;
        for (int year = agentImportRequestValidator.firstYear; year <= lastYear; year++)
        {
            yearFrom.Items.Add(year);
            yearTo.Items.Add(year);
        }
        yearFrom.SelectedItem = Math.Max(agentImportRequestValidator.firstYear, lastYear - 5);
        yearTo.SelectedItem = lastYear;
        description.MaxLength = agentImportRequestValidator.maximumDescriptionLength;

        contentType.SelectedIndexChanged += delegate { updateAgentButtons(); };
        runAgentButton.Click += async delegate { await runImportAsync(true); };
        runWithoutAiButton.Click += async delegate { await runImportAsync(false); };
        approveButton.Click += async delegate { await approveAsync(); };
        adjustButton.Click += delegate { adjustCriteria(); };
        discardButton.Click += delegate
        {
            closeRun("cancelled");
            clearProposal("Proposal cancelled. Nothing was imported.");
        };
        clearProposal("Set the criteria on the left, then select Run AI agent. Nothing is imported until you approve.");
        return columns;
    }

    private Panel buildCriteriaCard()
    {
        // The card keeps its full height; the outer panel scrolls only on small screens.
        Panel scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        Panel card = Ui.Card();
        card.Dock = DockStyle.Top;
        Label title = Ui.Label("Import criteria", 11, true);
        card.Controls.Add(title);
        Ui.EditorPanel(card, title, "clapperboard");
        description.Multiline = true;
        description.ScrollBars = ScrollBars.Vertical;
        description.Height = 50;

        // Three columns per row keep the whole form visible without scrolling on most screens.
        int y = 66;
        y = Ui.FieldRow(card, y, ("Content type", contentType), ("From year", yearFrom), ("To year", yearTo));
        y = Ui.FieldRow(card, y, ("Movie genre", movieGenre), ("Series genre", seriesGenre));
        y = Ui.FieldRow(card, y, ("Movies (0-200)", movieCount), ("Series (0-30)", seriesCount),
            ("Episodes per series (1-12)", episodesPerSeries));
        y = Ui.FieldRow(card, y, ("Description (optional, max 300 characters)", description));
        y = Ui.ButtonRow(card, y + 6, runAgentButton, runWithoutAiButton);
        geminiLabel.ForeColor = Ui.Muted;
        geminiLabel.AutoSize = false;
        geminiLabel.AutoEllipsis = true;
        geminiLabel.SetBounds(14, y, Math.Max(100, card.ClientSize.Width - 28), 22);
        geminiLabel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        card.Controls.Add(geminiLabel);
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GEMINI_API_KEY")))
        {
            geminiLabel.Text = "Gemini: no GEMINI_API_KEY in .env. Use Run without AI.";
        }
        else
        {
            geminiLabel.Text = "Gemini: key found in .env.";
        }
        card.Height = y + 36;
        scroller.Controls.Add(card);
        return scroller;
    }

    private Panel buildProposalCard()
    {
        Panel card = Ui.Card();
        card.Dock = DockStyle.Fill;
        Label title = Ui.Label("Agent proposal", 11, true);
        card.Controls.Add(title);
        Ui.EditorPanel(card, title, "check");

        TableLayoutPanel body = new TableLayoutPanel { ColumnCount = 3, RowCount = 2, BackColor = card.BackColor };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        proposalBox.Dock = DockStyle.Fill;
        proposalBox.Font = Ui.SharedFont("Segoe UI", 10);
        proposalBox.ForeColor = Ui.Ink;
        proposalBox.Margin = new Padding(0, 0, 0, 8);
        body.Controls.Add(proposalBox, 0, 0);
        body.SetColumnSpan(proposalBox, 3);
        Button[] actions = { approveButton, adjustButton, discardButton };
        for (int index = 0; index < actions.Length; index++)
        {
            actions[index].Dock = DockStyle.Fill;
            actions[index].Margin = new Padding(3, 3, 3, 5);
            body.Controls.Add(actions[index], index, 1);
        }
        card.Controls.Add(body);
        // Below the navy title bar (54 px), filling the rest of the card.
        void place()
        {
            body.SetBounds(14, 66, Math.Max(100, card.ClientSize.Width - 28), Math.Max(100, card.ClientSize.Height - 78));
        }
        card.Resize += delegate { place(); };
        place();
        return card;
    }

    // Fills the genre lists from TMDB (2 requests). Without a token they stay at "All genres".
    private async Task loadGenresAsync()
    {
        if (!tokenConfigured || tokenRejected || movieGenre.Items.Count > 1)
        {
            return;
        }
        await runOperationAsync("Loading TMDB genres...", async (token, progress) =>
        {
            TmdbApiClient api = new TmdbApiClient(httpClient, Environment.GetEnvironmentVariable(tokenVariable));
            fillGenres(movieGenre, await api.getMovieGenresAsync(token));
            fillGenres(seriesGenre, await api.getSeriesGenresAsync(token));
            resultBox.Text = "TMDB genres loaded. Nothing is imported until you approve a proposal.";
        });
    }

    private static void fillGenres(ComboBox list, List<tmdbGenre> genres)
    {
        foreach (tmdbGenre genre in genres.OrderBy(item => item.name))
        {
            if (genre.id > 0 && !string.IsNullOrWhiteSpace(genre.name))
            {
                list.Items.Add(new genreChoice(genre.id, genre.name));
            }
        }
    }

    private agentImportRequest readCriteria()
    {
        agentImportRequest request = new agentImportRequest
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
            request.movieGenreId = ((genreChoice)movieGenre.SelectedItem!).id;
        }
        if (request.contentType != "movie")
        {
            request.seriesCount = (int)seriesCount.Value;
            request.seriesGenreId = ((genreChoice)seriesGenre.SelectedItem!).id;
            request.episodesPerSeries = (int)episodesPerSeries.Value;
        }
        return request;
    }

    private CatalogueAgentService createAgent()
    {
        return new CatalogueAgentService(session, options,
            new TmdbApiClient(httpClient, Environment.GetEnvironmentVariable(tokenVariable)));
    }

    private async Task runImportAsync(bool useAi)
    {
        if (operationCancellation != null)
        {
            return;
        }
        agentImportRequest request = readCriteria();
        string? problem = agentImportRequestValidator.validate(request);
        if (problem != null)
        {
            Feedback.Warning(problem);
            return;
        }
        if (!tokenConfigured || tokenRejected)
        {
            if (!await configureTokenAsync())
            {
                return;
            }
        }

        closeRun("replaced by a new run");
        clearProposal("Working...");
        agentRunRecord run = newRun(request, useAi);
        string outcome = string.Empty;   // set when the run ends early in a known way
        string message = "Building the selection from the form...";
        if (useAi)
        {
            message = "Asking the AI agent (up to 2 minutes)...";
        }
        await runOperationAsync(message, async (token, progress) =>
        {
            CatalogueAgentService agent = createAgent();
            agentImportProposal? proposal;
            if (useAi)
            {
                try
                {
                    proposal = await agent.runAsync(request, token);
                }
                catch (InvalidOperationException error)
                {
                    proposalBox.Text = error.Message;   // missing key or used-up quota: our own wording
                    outcome = "failed: " + error.Message;
                    return;
                }
                catch (TimeoutException error)
                {
                    proposalBox.Text = error.Message;
                    outcome = "failed: " + error.Message;
                    return;
                }
                finally
                {
                    run.toolCalls = agent.toolCalls;
                }
                if (proposal == null)
                {
                    proposalBox.Text = "The agent did not make a proposal. Try again, or use Run without AI.";
                    outcome = "no proposal";
                    return;
                }
            }
            else
            {
                // Run without AI: the form's numbers, no description filters.
                proposal = new agentImportProposal
                {
                    movieCount = request.movieCount,
                    seriesCount = request.seriesCount,
                    explanation = "Built from the form's numbers without the AI agent. The description was not used."
                };
            }
            run.proposal = proposal;
            progress.Report("Selecting titles from TMDB...");
            await agent.buildManifestAsync(request, proposal, stage => progress.Report(stage), token);
            currentProposal = proposal;
            currentRun = run;
            proposalBox.Text = describeProposal(request, proposal);
        });
        if (currentRun != run)
        {
            if (outcome.Length == 0)
            {
                // Cancelled, timed out or an error: runOperationAsync put the reason in resultBox.
                outcome = "stopped or failed: " + resultBox.Text;
            }
            writeRun(run, outcome);
        }
        updateAgentButtons();
    }

    private static string describeProposal(agentImportRequest request, agentImportProposal proposal)
    {
        List<string> lines = new List<string>();
        lines.Add($"Proposal: {proposal.movieCount} movies, {proposal.seriesCount} series x " +
            $"{request.episodesPerSeries} episodes ({proposal.seriesCount * request.episodesPerSeries} episodes), " +
            $"{request.yearFrom}-{request.yearTo}.");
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
        if (filters.Count == 0)
        {
            lines.Add("Filters: none.");
        }
        else
        {
            lines.Add("Filters: " + string.Join(", ", filters) + ".");
        }
        if (proposal.notApplied.Length > 0)
        {
            lines.Add("Not applied: " + proposal.notApplied);
        }
        if (proposal.suggestedYearFrom > 0 && proposal.suggestedYearTo > 0)
        {
            lines.Add($"Suggestion: widen the years to {proposal.suggestedYearFrom}-{proposal.suggestedYearTo} (select Adjust).");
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
            lines.AddRange(agentTitleList.describe(proposal.preview));
        }
        else
        {
            lines.Add("The selection could not be completed: " + proposal.selectionProblem);
            lines.Add("Select Adjust to change the criteria, or lower the numbers.");
        }
        return string.Join("\r\n", lines);
    }

    private async Task approveAsync()
    {
        if (currentProposal == null || currentProposal.manifest == null || operationCancellation != null)
        {
            return;
        }
        agentImportProposal proposal = currentProposal;
        tmdbDatasetManifest manifest = proposal.manifest;
        string confirmation = $"Import {manifest.movieIds.Count} movies, {manifest.series.Count} series and " +
            $"{manifest.series.Sum(item => item.episodes.Count)} episodes?\n\nExisting programmes and schedules will not be overwritten.";
        if (!Feedback.Confirm(this, "Approve import", confirmation, "Import", false))
        {
            return;
        }
        // Reload on exit even after an interrupted write, because a commit may already have completed.
        catalogueChanged = true;
        agentRunRecord? run = currentRun;
        currentRun = null;
        string decision = "approved, but the import failed or was stopped";
        await runOperationAsync("Importing the approved selection...", async (token, progress) =>
        {
            tmdbSeedResult result = await createAgent().installAsync(proposal, progress, token);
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
                run.approvedTitles = agentTitleList.describe(proposal.preview);
            }
            clearProposal(done);
            resultBox.Text = done;
            showHistory(await service.getHistoryAsync(token));
        });
        if (run != null)
        {
            writeRun(run, decision);
        }
    }

    // Puts the agent's suggested years into the form, then lets the admin run again.
    private void adjustCriteria()
    {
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
    private agentRunRecord newRun(agentImportRequest request, bool useAi)
    {
        agentRunRecord run = new agentRunRecord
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

    private void closeRun(string decision)
    {
        if (currentRun != null)
        {
            agentRunRecord run = currentRun;
            currentRun = null;
            writeRun(run, decision);
        }
    }

    private void writeRun(agentRunRecord run, string decision)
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

    private void clearProposal(string message)
    {
        currentProposal = null;
        proposalBox.Text = message;
        updateAgentButtons();
    }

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
        runAgentButton.Enabled = idle && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GEMINI_API_KEY"));
        runWithoutAiButton.Enabled = idle;
        approveButton.Enabled = idle && currentProposal != null && currentProposal.manifest != null;
        adjustButton.Enabled = idle && currentProposal != null;
        discardButton.Enabled = idle && currentProposal != null;
    }
}
