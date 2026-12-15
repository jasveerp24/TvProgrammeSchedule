using System.Text.Json;

namespace TvProgrammeSchedule.Core.Services;

// The result of comparing two downloads of the same titles.
public sealed class TmdbRetrievalComparisonResult
{
    // True when both downloads hold the same titles in the same order.
    public bool identitiesAndOrderMatch { get; internal set; } = true;

    // True when both downloads are exactly the same.
    public bool exactMatch { get; internal set; }

    // The vote counts that differ between the two downloads.
    public List<string> voteDifferences { get; } = new();
    
    // Any other differences found.
    public List<string> otherDifferences { get; } = new();

    public bool onlyVotesDiffer
    {
        get
        {
            return identitiesAndOrderMatch && !exactMatch &&
                voteDifferences.Count > 0 && otherDifferences.Count == 0;
        }
    }
}

// Compares a one-at-a-time download with a four-at-a-time download to show that concurrency does not change the data.
public static class TmdbRetrievalComparison
{
    // Compares the two downloads title by title and records every difference.
    public static TmdbRetrievalComparisonResult compare(
        TmdbDatasetPreview sequential, TmdbDatasetPreview concurrent)
    {
        TmdbRetrievalComparisonResult result = new();
        result.exactMatch = JsonSerializer.Serialize(sequential) == JsonSerializer.Serialize(concurrent);

        compareCount(sequential.movies.Count, concurrent.movies.Count, "Movies", result);
        for (int index = 0; index < Math.Min(sequential.movies.Count, concurrent.movies.Count); index++)
        {
            var first = sequential.movies[index];
            var second = concurrent.movies[index];
            if (first.id != second.id)
            {
                recordIdentityDifference($"Movie position {index + 1}: {first.id} vs {second.id}", result);
            }
            else
            {
                compareProperties(first, second, $"Movie {first.id}", result);
            }
        }

        compareCount(sequential.series.Count, concurrent.series.Count, "Series", result);
        for (int index = 0; index < Math.Min(sequential.series.Count, concurrent.series.Count); index++)
        {
            TmdbSeriesPreview first = sequential.series[index];
            TmdbSeriesPreview second = concurrent.series[index];
            if (first.series.id != second.series.id)
            {
                recordIdentityDifference($"Series position {index + 1}: {first.series.id} vs {second.series.id}", result);
                continue;
            }

            string seriesLabel = $"Series {first.series.id}";
            compareProperties(first.series, second.series, seriesLabel, result);
            compareCount(first.episodes.Count, second.episodes.Count, $"{seriesLabel} episodes", result);
            for (int episodeIndex = 0; episodeIndex < Math.Min(first.episodes.Count, second.episodes.Count); episodeIndex++)
            {
                var firstEpisode = first.episodes[episodeIndex];
                var secondEpisode = second.episodes[episodeIndex];
                if (firstEpisode.id != secondEpisode.id ||
                    firstEpisode.seasonNumber != secondEpisode.seasonNumber ||
                    firstEpisode.episodeNumber != secondEpisode.episodeNumber)
                {
                    recordIdentityDifference($"{seriesLabel}, episode position {episodeIndex + 1}: " +
                        $"{firstEpisode.id} (S{firstEpisode.seasonNumber} E{firstEpisode.episodeNumber}) vs " +
                        $"{secondEpisode.id} (S{secondEpisode.seasonNumber} E{secondEpisode.episodeNumber})", result);
                }
                else
                {
                    compareProperties(firstEpisode, secondEpisode, $"{seriesLabel}, episode {firstEpisode.id}", result);
                }
            }
        }
        return result;
    }

    // Records a difference when two counts are not equal.
    private static void compareCount(int first, int second, string label, TmdbRetrievalComparisonResult result)
    {
        if (first != second)
        {
            recordIdentityDifference($"{label} count: {first} vs {second}", result);
        }
    }

    // Records a difference in which titles were found or in what order.
    private static void recordIdentityDifference(string message, TmdbRetrievalComparisonResult result)
    {
        result.identitiesAndOrderMatch = false;
        result.otherDifferences.Add(message);
    }

    // Compares two objects property by property and records every difference.
    private static void compareProperties<T>(T first, T second, string label, TmdbRetrievalComparisonResult result)
    {
        JsonElement firstJson = JsonSerializer.SerializeToElement(first);
        JsonElement secondJson = JsonSerializer.SerializeToElement(second);
        foreach (JsonProperty property in firstJson.EnumerateObject())
        {
            if (!secondJson.TryGetProperty(property.Name, out JsonElement secondValue) ||
                property.Value.GetRawText() != secondValue.GetRawText())
            {
                string difference = $"{label}: {property.Name}";
                if (property.Name == "vote_average" || property.Name == "vote_count")
                {
                    result.voteDifferences.Add(difference);
                }
                else
                {
                    result.otherDifferences.Add(difference);
                }
            }
        }
    }
}
