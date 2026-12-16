using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedule.Core.Services;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.WinForms.Forms;

// Step 16: the Import History tab. One row per finished import (seed_history), newest first.
public sealed partial class CatalogueManagerForm
{
    // The table of past imports.
    private readonly DataGridView historyGrid = Ui.Grid();

    // The label that shows the database name and server.
    private readonly Label databaseDetailsLabel = Ui.Label("Database not yet checked", 9, false);
    
    // The button that fetches missing artwork for the imported titles.
    private readonly Button refreshArtworkButton = Ui.Button("Refresh missing artwork", false);

    // Builds the Import History tab.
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
        card.Padding = Padding.Empty;
        createLightHeading(card, "Completed catalogue imports", "Review previously completed catalogue installations.", "history");
        databaseDetailsLabel.AutoSize = false;
        databaseDetailsLabel.AutoEllipsis = true;
        databaseDetailsLabel.ForeColor = Ui.Muted;
        databaseDetailsLabel.Location = new Point(14, 58);
        databaseDetailsLabel.Height = 24;
        card.Controls.Add(databaseDetailsLabel);
        historyGrid.Dock = DockStyle.None;
        card.Controls.Add(historyGrid);
        void arrange()
        {
            databaseDetailsLabel.Width = Math.Max(1, card.ClientSize.Width - 28);
            historyGrid.SetBounds(14, 84, Math.Max(1, card.ClientSize.Width - 28), Math.Max(1, card.ClientSize.Height - 98));
        }
        card.Resize += delegate { arrange(); };
        arrange();
        return card;
    }

    // Fetches missing artwork from TMDB and shows the result in a dialog. Admin only.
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
            TmdbArtworkRefreshResult result = await service.refreshMissingArtworkAsync(progress, token);
            resultBox.Text = $"Artwork refresh complete. Movies: {result.moviesUpdated}; series: {result.seriesUpdated}; " +
                $"episodes: {result.episodesUpdated}; series genres: {result.seriesGenresUpdated}. Unavailable: {result.unavailable}; changed or removed: {result.changedOrRemoved}.";
        });
    }

    // Fills the history table with one row per installed dataset version, newest first.
    private void fillHistoryGrid(TmdbCatalogueStatus history)
    {
        historyGrid.Rows.Clear();
        foreach (SeedHistory import in history.installedVersions)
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
