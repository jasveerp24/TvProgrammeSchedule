using System.Text.Json.Serialization;

namespace TvProgrammeSchedule.Core.Api;

// These models describe only the TMDB fields needed for catalogue preparation.
public class TmdbDiscoveryPage<T>
{
    public int page { get; set; }

    [JsonPropertyName("total_pages")]
    public int totalPages { get; set; }

    [JsonPropertyName("total_results")]
    public int totalResults { get; set; }

    public List<T> results { get; set; } = new();
}

// Optional discover filters from the agent's description. The defaults add nothing.
public class TmdbDiscoveryFilters
{
    public double minimumRating { get; set; }               // 0 = no minimum
    public int minimumVotes { get; set; }                   // 0 = no minimum
    public string language { get; set; } = string.Empty;    // empty = any; "ja,ko" = any of these
    public string matchKind { get; set; } = string.Empty;
    public string matchText { get; set; } = string.Empty;
    internal int matchId { get; set; }
    internal List<int>? keywordIds { get; set; }                // any of these TMDB keywords ('football' has no exact keyword)
    internal List<TmdbMovieSummary>? collectionMovies { get; set; }
    internal List<int>? castIds { get; set; }                   // TMDB person IDs for matchKind "cast"
    internal List<TmdbSeriesSummary>? castSeries { get; set; }  // series with those people, from their TV credits
    internal bool hasMatch => !string.IsNullOrEmpty(matchKind);

    internal List<string> languageCodes
    {
        get { return language.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(); }
    }

    // TMDB documents one original language per search, so several languages are searched one at a time.
    internal List<TmdbDiscoveryFilters> byLanguage()
    {
        List<string> codes = languageCodes;
        if (codes.Count <= 1)
        {
            return new List<TmdbDiscoveryFilters> { this };
        }
        return codes.Select(code => new TmdbDiscoveryFilters
        {
            minimumRating = minimumRating,
            minimumVotes = minimumVotes,
            language = code,
            matchKind = matchKind,
            matchText = matchText,
            matchId = matchId,
            keywordIds = keywordIds,
            collectionMovies = collectionMovies,
            castIds = castIds,
            castSeries = castSeries
        }).ToList();
    }
}

public class TmdbMovieSummary
{
    public int id { get; set; }
    public string? title { get; set; }
    [JsonPropertyName("original_title")]
    public string? originalTitle { get; set; }
    [JsonPropertyName("original_language")]
    public string? originalLanguage { get; set; }
    [JsonPropertyName("vote_average")]
    public double? voteAverage { get; set; }
    [JsonPropertyName("vote_count")]
    public int? voteCount { get; set; }
    public bool adult { get; set; }

    [JsonPropertyName("release_date")]
    public string? releaseDate { get; set; }

    [JsonPropertyName("genre_ids")]
    public List<int> genreIds { get; set; } = new();
}

public class TmdbSeriesSummary
{
    public int id { get; set; }
    public string? name { get; set; }
    [JsonPropertyName("original_name")]
    public string? originalName { get; set; }
    [JsonPropertyName("original_language")]
    public string? originalLanguage { get; set; }
    [JsonPropertyName("vote_average")]
    public double? voteAverage { get; set; }
    [JsonPropertyName("vote_count")]
    public int? voteCount { get; set; }
    public bool adult { get; set; }

    [JsonPropertyName("first_air_date")]
    public string? firstAirDate { get; set; }

    [JsonPropertyName("genre_ids")]
    public List<int> genreIds { get; set; } = new();
}

public class TmdbGenre
{
    public int id { get; set; }
    public string? name { get; set; }
}

public class TmdbGenreResponse
{
    public List<TmdbGenre> genres { get; set; } = new();
}

public class TmdbMovieDetails
{
    [JsonPropertyName("backdrop_path")]
    public string? backdropPath { get; set; }

    [JsonPropertyName("poster_path")]
    public string? posterPath { get; set; }

    [JsonPropertyName("vote_average")]
    public decimal? voteAverage { get; set; }

    [JsonPropertyName("vote_count")]
    public int? voteCount { get; set; }

    public int id { get; set; }
    public string? title { get; set; }
    public string? overview { get; set; }
    public bool adult { get; set; }
    public int? runtime { get; set; }

    [JsonPropertyName("release_date")]
    public string? releaseDate { get; set; }

    public List<TmdbGenre> genres { get; set; } = new();
}

public class TmdbSeriesDetails
{
    [JsonPropertyName("backdrop_path")]
    public string? backdropPath { get; set; }

    [JsonPropertyName("poster_path")]
    public string? posterPath { get; set; }

    [JsonPropertyName("vote_average")]
    public decimal? voteAverage { get; set; }

    [JsonPropertyName("vote_count")]
    public int? voteCount { get; set; }

    public int id { get; set; }
    public string? name { get; set; }
    public string? overview { get; set; }
    public bool adult { get; set; }

    [JsonPropertyName("first_air_date")]
    public string? firstAirDate { get; set; }

    public List<TmdbGenre> genres { get; set; } = new();
    public List<TmdbSeasonSummary> seasons { get; set; } = new();
}

public class TmdbSeasonSummary
{
    [JsonPropertyName("season_number")]
    public int seasonNumber { get; set; }

    [JsonPropertyName("episode_count")]
    public int episodeCount { get; set; }

    [JsonPropertyName("air_date")]
    public string? airDate { get; set; }
}

public class TmdbSeasonDetails
{
    [JsonPropertyName("season_number")]
    public int seasonNumber { get; set; }

    public List<TmdbEpisode> episodes { get; set; } = new();
}

public class TmdbEpisode
{
    [JsonPropertyName("still_path")]
    public string? stillPath { get; set; }

    [JsonPropertyName("vote_average")]
    public decimal? voteAverage { get; set; }

    [JsonPropertyName("vote_count")]
    public int? voteCount { get; set; }

    public int id { get; set; }
    public string? name { get; set; }
    public string? overview { get; set; }
    public int? runtime { get; set; }

    [JsonPropertyName("air_date")]
    public string? airDate { get; set; }

    [JsonPropertyName("season_number")]
    public int seasonNumber { get; set; }

    [JsonPropertyName("episode_number")]
    public int episodeNumber { get; set; }
}
