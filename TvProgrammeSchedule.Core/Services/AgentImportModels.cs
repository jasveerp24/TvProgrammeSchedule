using System.Text.Json.Serialization;

namespace TvProgrammeSchedule.Core.Services;

// The admin's criteria from the AI Agent form. Agreed contract: keep it stable.
public class AgentImportRequest
{
    public string contentType { get; set; } = "both";   // "movie", "tv" or "both"
    // The first release year to import from.
    public int yearFrom { get; set; }

    // The last release year to import from.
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
    // How many movies the agent proposes to import.
    public int movieCount { get; set; }

    // How many series the agent proposes to import.
    public int seriesCount { get; set; }
    public double minimumRating { get; set; }    // 0 = no minimum
    public int minimumVotes { get; set; }        // 0 = no minimum
    public string language { get; set; } = string.Empty;     // empty = any
    public string notApplied { get; set; } = string.Empty;   // shown to the admin

    // The kind of match used for movies: title, cast, keyword, collection, company, network, family or anime. Empty
    // means no match.
    public string matchKind { get; set; } = string.Empty;

    // The text for the movie match, for example a title or an actor's name.
    public string matchText { get; set; } = string.Empty;

    // Empty = series share the movie match; "none" = no series match; otherwise the series' own match.
    public string seriesMatchKind { get; set; } = string.Empty;

    // The text for the series match.
    public string seriesMatchText { get; set; } = string.Empty;

    public List<int> seasonNumbers { get; set; } = new();   // empty = any season; [1, 3] = seasons 1 and 3 only

    // Named series, each with its own seasons, episodes and count; when set they replace the series match.
    public List<SeriesPick> seriesPicks { get; set; } = new();

    // Groups of movies, each with its own match and count; when set they replace the movie match.
    public List<MoviePick> moviePicks { get; set; } = new();

    public int suggestedYearFrom { get; set; }   // 0 = no suggestion

    // The last year the agent suggests, when it suggests a different range.
    public int suggestedYearTo { get; set; }

    // A short plain-English explanation of the proposal, shown to the administrator.
    public string explanation { get; set; } = string.Empty;

    // filled by CatalogueAgentService.buildManifestAsync, held in memory
    // until the admin approves. Nothing is written to the database before that.
    [JsonIgnore]
    // The titles found on TMDB for this proposal. Kept in memory only and never saved in the log.
    public TmdbDatasetPreview? preview { get; set; }
    [JsonIgnore]
    // The list of TMDB IDs that will be imported if the administrator approves. Kept in memory only.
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
    // The earliest year the form allows.
    public const int firstYear = 2010;

    // The most movies one import may have.
    public const int maximumMovies = 200;

    // The most series one import may have.
    public const int maximumSeries = 30;

    // The most episodes per series one import may have.
    public const int maximumEpisodesPerSeries = 12;

    // The most episodes one import may have in total.
    public const int maximumEpisodes = 300;

    // The longest description allowed, in characters.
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

    // Returns true when every genre ID is positive and none is repeated.
    private static bool validGenres(List<int>? genreIds)
    {
        return genreIds != null && genreIds.All(id => id > 0) && genreIds.Distinct().Count() == genreIds.Count;
    }
}
