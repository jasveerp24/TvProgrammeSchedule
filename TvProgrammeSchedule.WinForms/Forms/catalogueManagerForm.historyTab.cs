using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedule.Core.Services;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.WinForms.Forms;

// Step 16: the Import History tab. One row per finished import (seed_history), newest first.
public sealed partial class catalogueManagerForm
{
    private readonly DataGridView historyGrid = Ui.Grid();
    private readonly Button refreshArtworkButton = Ui.Button("Refresh missing artwork", false);

    private Control buildHistoryTab()
    {
        Ui.setEmptyText(historyGrid, "No imports yet.");
        Ui.AddTextColumn(historyGrid, "Version", "Version", 26);
        Ui.AddTextColumn(historyGrid, "Source", "Source", 12);
        Ui.AddTextColumn(historyGrid, "Imported", "Imported on", 18);
        Ui.AddTextColumn(historyGrid, "Movies", "Movies added", 14);
        Ui.AddTextColumn(historyGrid, "Series", "Series added", 14);
        Ui.AddTextColumn(historyGrid, "Episodes", "Episodes added", 16);

        Panel card = Ui.Card();
        card.Dock = DockStyle.Fill;
        TableLayoutPanel historyLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty
        };
        historyLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        historyLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        historyLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        FlowLayoutPanel actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false
        };
        refreshArtworkButton.Size = new Size(205, 34);
        applyButtonIcon(refreshArtworkButton, "refresh-cw", "blue");
        refreshArtworkButton.Click += async delegate { await refreshMissingArtworkAsync(); };
        actions.Controls.Add(refreshArtworkButton);
        historyLayout.Controls.Add(actions, 0, 0);
        historyLayout.Controls.Add(historyGrid, 0, 1);
        card.Controls.Add(historyLayout);
        return card;
    }

    private async Task refreshMissingArtworkAsync()
    {
        if (operationCancellation != null || !Permissions.CanManageUsers(session))
        {
            return;
        }
        if (!Feedback.Confirm(this, "Refresh missing artwork?",
            "Retrieve missing TMDB artwork references and primary genres for existing imported records? Custom artwork, assigned genres and schedules will be preserved.",
            "Refresh", false))
        {
            return;
        }
        catalogueChanged = true;
        await runOperationAsync("Preparing artwork refresh...", async (token, progress) =>
        {
            tmdbArtworkRefreshResult result = await service.refreshMissingArtworkAsync(progress, token);
            resultBox.Text = $"Artwork refresh complete. Movies: {result.moviesUpdated}; series: {result.seriesUpdated}; " +
                $"episodes: {result.episodesUpdated}; series genres: {result.seriesGenresUpdated}. Unavailable: {result.unavailable}; changed or removed: {result.changedOrRemoved}.";
        });
    }

    private void fillHistoryGrid(tmdbCatalogueStatus history)
    {
        historyGrid.Rows.Clear();
        foreach (seedHistory import in history.installedVersions)
        {
            string source = "Setup";
            if (import.datasetVersion.StartsWith("agent-", StringComparison.Ordinal))
            {
                source = "AI Agent";
            }
            historyGrid.Rows.Add(
                import.datasetVersion,
                source,
                import.completedAtUtc.ToLocalTime().ToString("d MMM yyyy HH:mm"),
                $"{import.addedMovies} of {import.movieCount}",
                $"{import.addedSeries} of {import.seriesCount}",
                $"{import.addedEpisodes} of {import.episodeCount}");
        }
    }
}
