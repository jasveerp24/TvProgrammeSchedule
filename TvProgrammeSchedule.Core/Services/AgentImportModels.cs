using System.Text.Json.Serialization;

namespace TvProgrammeSchedule.Core.Services;

// The admin's criteria from the AI Agent form. Agreed contract: keep it stable.
public class AgentImportRequest
{
    public string contentType { get; set; } = "both";   // "movie", "tv" or "both"
    public int yearFrom { get; set; }
    public int yearTo { get; set; }
    public List<int> movieGenreIds { get; set; } = new();    // any of these genres; empty = all genres
    public List<int> seriesGenreIds { get; set; } = new();   // any of these genres; empty = all genres
    public int movieCount { get; set; }          // 0-200
    public int seriesCount { get; set; }         // 0-30
    public int episodesPerSeries { get; set; }   // 1-12
    public string description { get; set; } = string.Empty;   // optional, max 300
}

// What the agent proposes. Agreed contract: keep it stable.
public class AgentImportProposal
{
    public int movieCount { get; set; }
    public int seriesCount { get; set; }
    public double minimumRating { get; set; }    // 0 = no minimum
    public int minimumVotes { get; set; }        // 0 = no minimum
    public string language { get; set; } = string.Empty;     // empty = any
    public string notApplied { get; set; } = string.Empty;   // shown to the admin
    public string matchKind { get; set; } = string.Empty;
    public string matchText { get; set; } = string.Empty;
    // Empty = series share the movie match; "none" = no series match; otherwise the series' own match.
    public string seriesMatchKind { get; set; } = string.Empty;
    public string seriesMatchText { get; set; } = string.Empty;
    public List<int> seasonNumbers { get; set; } = new();   // empty = any season; [1, 3] = seasons 1 and 3 only
    // Named series, each with its own seasons, episodes and count; when set they replace the series match.
    public List<SeriesPick> seriesPicks { get; set; } = new();
    // Groups of movies, each with its own match and count; when set they replace the movie match.
    public List<MoviePick> moviePicks { get; set; } = new();
    public int suggestedYearFrom { get; set; }   // 0 = no suggestion
    public int suggestedYearTo { get; set; }
    public string explanation { get; set; } = string.Empty;

    // Step 12: filled by CatalogueAgentService.buildManifestAsync, held in memory
    // until the admin approves. Nothing is written to the database before that.
    [JsonIgnore]
    public TmdbDatasetPreview? preview { get; set; }
    [JsonIgnore]
    public TmdbDatasetManifest? manifest { get; set; }
    public string selectionProblem { get; set; } = string.Empty;   // shown if the selection fell short
}

// One named series in a proposal: 'Demon Slayer season 2 episode 10' or 'Jujutsu Kaisen, 2 episodes from season 1'.
public class SeriesPick
{
    [System.ComponentModel.Description("The series title, as written in the description")]
    public string title { get; set; } = string.Empty;
    [System.ComponentModel.Description("The seasons asked for, or empty for any season")]
    public List<int> seasonNumbers { get; set; } = new();
    [System.ComponentModel.Description("Exact episode numbers within the one season given, or empty for any episodes")]
    public List<int> episodeNumbers { get; set; } = new();
    [System.ComponentModel.Description("How many episodes of this series")]
    public int episodeCount { get; set; }
}

// One group of movies in a proposal: 'all Deadpool movies' or '2 Tom Holland movies'.
public class MoviePick
{
    [System.ComponentModel.Description("Match type, as checked with count_available: title, cast, keyword, collection, company, anime or family")]
    public string matchKind { get; set; } = string.Empty;
    [System.ComponentModel.Description("Match phrase, as checked with count_available")]
    public string matchText { get; set; } = string.Empty;
    [System.ComponentModel.Description("How many movies of this group")]
    public int movieCount { get; set; }
}

// Checks the form in C# before anything is sent to Gemini.
public static class AgentImportRequestValidator
{
    public const int firstYear = 2010;
    public const int maximumMovies = 200;
    public const int maximumSeries = 30;
    public const int maximumEpisodesPerSeries = 12;
    public const int maximumEpisodes = 300;
    public const int maximumDescriptionLength = 300;

    // Returns null when the request is valid, otherwise a message for the admin.
    public static string? validate(AgentImportRequest request)
    {
        if (request == null)
        {
            return "No criteria were provided.";
        }
        if (request.contentType != "movie" && request.contentType != "tv" &&
            request.contentType != "both")
        {
            return "Choose Movies, TV Series or Both.";
        }

        int lastYear = DateTime.Today.Year;
        if (request.yearFrom < firstYear || request.yearTo > lastYear ||
            request.yearFrom > request.yearTo)
        {
            return $"Choose years between {firstYear} and {lastYear}, with From no later than To.";
        }

        bool wantsMovies = request.contentType != "tv";
        bool wantsSeries = request.contentType != "movie";
        if (wantsMovies)
        {
            if (request.movieCount < 1 || request.movieCount > maximumMovies)
            {
                return $"Number of movies must be between 1 and {maximumMovies}.";
            }
        }
        else if (request.movieCount != 0)
        {
            return "Movies are not selected, so the number of movies must be 0.";
        }

        if (wantsSeries)
        {
            if (request.seriesCount < 1 || request.seriesCount > maximumSeries)
            {
                return $"Number of series must be between 1 and {maximumSeries}.";
            }
            if (request.episodesPerSeries < 1 || request.episodesPerSeries > maximumEpisodesPerSeries)
            {
                return $"Episodes per series must be between 1 and {maximumEpisodesPerSeries}.";
            }
            if (request.seriesCount * request.episodesPerSeries > maximumEpisodes)
            {
                return $"Series x episodes per series cannot be more than {maximumEpisodes}.";
            }
        }
        else if (request.seriesCount != 0)
        {
            return "TV series are not selected, so the number of series must be 0.";
        }

        if (!validGenres(request.movieGenreIds) || !validGenres(request.seriesGenreIds))
        {
            return "Choose genres from the list.";
        }
        if (request.description != null && request.description.Length > maximumDescriptionLength)
        {
            return $"The description can be at most {maximumDescriptionLength} characters.";
        }
        return null;
    }

    private static bool validGenres(List<int>? genreIds)
    {
        return genreIds != null && genreIds.All(id => id > 0) && genreIds.Distinct().Count() == genreIds.Count;
    }
}