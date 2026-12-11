using TvProgrammeSchedule.Core.Api;

namespace TvProgrammeSchedule.Core.Services;

// The titles in a selection, one line each, for the proposal panel and the run log.
public static class AgentTitleList
{
    // Turns a preview into one text line per movie or series, listing the episodes of each series.
    public static List<string> describe(TmdbDatasetPreview? preview)
    {
        List<string> lines = new List<string>();
        if (preview == null)
        {
            return lines;
        }
        foreach (TmdbMovieDetails movie in preview.movies)
        {
            lines.Add("Movie: " + movie.title + yearOf(movie.releaseDate));
        }
        foreach (TmdbSeriesPreview item in preview.series)
        {
            List<string> episodes = new List<string>();
            foreach (TmdbEpisode episode in item.episodes)
            {
                episodes.Add($"S{episode.seasonNumber}E{episode.episodeNumber} {episode.name}");
            }
            lines.Add("Series: " + item.series.name + yearOf(item.series.firstAirDate) +
                $", {item.episodes.Count} episodes: " + string.Join(", ", episodes));
        }
        return lines;
    }

    // Returns the year of a date as " (2024)", or empty text when the date is missing.
    private static string yearOf(string? date)
    {
        if (date == null || date.Length < 4)
        {
            return string.Empty;
        }
        return " (" + date.Substring(0, 4) + ")";
    }
}
