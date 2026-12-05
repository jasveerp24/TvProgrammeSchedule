using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedule.Core.Services;

namespace TvProgrammeSchedule.WinForms.Forms;

// Step 16: the Import History tab. One row per finished import (seed_history), newest first.
public sealed partial class catalogueManagerForm
{
    private readonly DataGridView historyGrid = Ui.Grid();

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
        card.Controls.Add(historyGrid);
        return card;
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
