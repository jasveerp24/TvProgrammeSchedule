using System.Text.Json.Serialization;

namespace TvProgrammeSchedule.Core.Api;

// These models describe only the TMDB fields needed for catalogue preparation.
public class TmdbDiscoveryPage<T>
{
    // The page number of this page of results.
    public int page { get; set; }

    // The total number of pages available.
    [JsonPropertyName("total_pages")]
    public int totalPages { get; set; }

    // The total number of results across all pages.
    [JsonPropertyName("total_results")]
    public int totalResults { get; set; }

    // The items on this page.
    public List<T> results { get; set; } = new();
}

// Optional discover filters from the agent's description. The defaults add nothing.
public class TmdbDiscoveryFilters
{
    public double minimumRating { get; set; }               // 0 = no minimum
    public int minimumVotes { get; set; }                   // 0 = no minimum
    public string language { get; set; } = string.Empty;    // empty = any; "ja,ko" = any of these
    // The kind of match: "title", "keyword", "collection", "company", "network", "family", "anime" or "cast". Empty
    // means no match.
    public string matchKind { get; set; } = string.Empty;

    // The text to match, for example a title or an actor's name.
    public string matchText { get; set; } = string.Empty;

    // The TMDB ID found for the match text (a keyword, collection or company ID).
    internal int matchId { get; set; }
    internal List<int>? keywordIds { get; set; }                // any of these TMDB keywords ('football' has no exact keyword)
    
    // The movies of a collection, when the match type is "collection".
    internal List<TmdbMovieSummary>? collectionMovies { get; set; }
    internal List<int>? castIds { get; set; }                   // TMDB person IDs for matchKind "cast"
    internal List<TmdbSeriesSummary>? castSeries { get; set; }  // series with those people, from their TV credits
    
    // True when a match type has been set.
    internal bool hasMatch => !string.IsNullOrEmpty(matchKind);

    // The language codes as a list, split from the comma-separated language text.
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

// A short summary of a movie, as returned by a TMDB search or discover request.
public class TmdbMovieSummary
{
    // The movie's TMDB ID.
    public int id { get; set; }

    // The movie's title.
    public string? title { get; set; }

    // The movie's title in its original language.
    [JsonPropertyName("original_title")]
    public string? originalTitle { get; set; }

    // The language the movie was made in, as a two-letter code.
    [JsonPropertyName("original_language")]
    public string? originalLanguage { get; set; }

    // The average rating from 0 to 10.
    [JsonPropertyName("vote_average")]
    public double? voteAverage { get; set; }

    // How many people voted.
    [JsonPropertyName("vote_count")]
    public int? voteCount { get; set; }

    // True when TMDB marks the movie as adult content.
    public bool adult { get; set; }

    // The release date as text (yyyy-MM-dd).
    [JsonPropertyName("release_date")]
    public string? releaseDate { get; set; }

    // The IDs of the movie's genres.
    [JsonPropertyName("genre_ids")]
    public List<int> genreIds { get; set; } = new();
}

// A short summary of a TV series, as returned by a TMDB search or discover request.
public class TmdbSeriesSummary
{
    // The series' TMDB ID.
    public int id { get; set; }

    // The series' name.
    public string? name { get; set; }

    // The series' name in its original language.
    [JsonPropertyName("original_name")]
    public string? originalName { get; set; }

    // The language the series was made in, as a two-letter code.
    [JsonPropertyName("original_language")]
    public string? originalLanguage { get; set; }

    // The average rating from 0 to 10.
    [JsonPropertyName("vote_average")]
    public double? voteAverage { get; set; }

    // How many people voted.
    [JsonPropertyName("vote_count")]
    public int? voteCount { get; set; }

    // True when TMDB marks the series as adult content.
    public bool adult { get; set; }

    // The date the series first aired, as text (yyyy-MM-dd).
    [JsonPropertyName("first_air_date")]
    public string? firstAirDate { get; set; }

    // The IDs of the series' genres.
    [JsonPropertyName("genre_ids")]
    public List<int> genreIds { get; set; } = new();
}

// A TMDB genre: an ID and a name.
public class TmdbGenre
{
    // The genre's TMDB ID.
    public int id { get; set; }

    // The genre's name.
    public string? name { get; set; }
}

// The response TMDB sends when asked for its list of genres.
public class TmdbGenreResponse
{
    // The genres in the list.
    public List<TmdbGenre> genres { get; set; } = new();
}

// The full details of one movie.
public class TmdbMovieDetails
{
    // The path of the movie's wide backdrop image.
    [JsonPropertyName("backdrop_path")]
    public string? backdropPath { get; set; }

    // The path of the movie's poster image.
    [JsonPropertyName("poster_path")]
    public string? posterPath { get; set; }

    // The average rating from 0 to 10.
    [JsonPropertyName("vote_average")]
    public decimal? voteAverage { get; set; }

    // How many people voted.
    [JsonPropertyName("vote_count")]
    public int? voteCount { get; set; }

    // The movie's TMDB ID.
    public int id { get; set; }
    // The movie's title.
    public string? title { get; set; }
    // The movie's description.
    public string? overview { get; set; }
    // True when TMDB marks the movie as adult content.
    public bool adult { get; set; }
    // The running time in minutes.
    public int? runtime { get; set; }

    // The release date as text (yyyy-MM-dd).
    [JsonPropertyName("release_date")]
    public string? releaseDate { get; set; }

    // The movie's genres.
    public List<TmdbGenre> genres { get; set; } = new();
}

// The full details of one TV series.
public class TmdbSeriesDetails
{
    // The path of the series' wide backdrop image.
    [JsonPropertyName("backdrop_path")]
    public string? backdropPath { get; set; }

    // The path of the series' poster image.
    [JsonPropertyName("poster_path")]
    public string? posterPath { get; set; }

    // The average rating from 0 to 10.
    [JsonPropertyName("vote_average")]
    public decimal? voteAverage { get; set; }

    // How many people voted.
    [JsonPropertyName("vote_count")]
    public int? voteCount { get; set; }

    // The series' TMDB ID.
    public int id { get; set; }

    // The series' name.
    public string? name { get; set; }

    // The series' description.
    public string? overview { get; set; }

    // True when TMDB marks the series as adult content.
    public bool adult { get; set; }

    // The date the series first aired, as text (yyyy-MM-dd).
    [JsonPropertyName("first_air_date")]
    public string? firstAirDate { get; set; }

    // The series' genres.
    public List<TmdbGenre> genres { get; set; } = new();

    // The series' seasons.
    public List<TmdbSeasonSummary> seasons { get; set; } = new();
}

// A short summary of one season of a series.
public class TmdbSeasonSummary
{
    // The season number.
    [JsonPropertyName("season_number")]
    public int seasonNumber { get; set; }

    // How many episodes the season has.
    [JsonPropertyName("episode_count")]
    public int episodeCount { get; set; }

    // The date the season first aired, as text (yyyy-MM-dd).
    [JsonPropertyName("air_date")]
    public string? airDate { get; set; }
}

// The details of one season, including its episodes.
public class TmdbSeasonDetails
{
    // The season number.
    [JsonPropertyName("season_number")]
    public int seasonNumber { get; set; }

    // The season's episodes.
    public List<TmdbEpisode> episodes { get; set; } = new();
}

// The details of one episode.
public class TmdbEpisode
{
    // The path of the episode's still image.
    [JsonPropertyName("still_path")]
    public string? stillPath { get; set; }

    // The average rating from 0 to 10.
    [JsonPropertyName("vote_average")]
    public decimal? voteAverage { get; set; }

    // How many people voted.
    [JsonPropertyName("vote_count")]
    public int? voteCount { get; set; }

    // The episode's TMDB ID.
    public int id { get; set; }

    // The episode's name.
    public string? name { get; set; }

    // The episode's description.
    public string? overview { get; set; }
    
    // The running time in minutes.
    public int? runtime { get; set; }

    // The date the episode aired, as text (yyyy-MM-dd).
    [JsonPropertyName("air_date")]
    public string? airDate { get; set; }

    // The season the episode belongs to.
    [JsonPropertyName("season_number")]
    public int seasonNumber { get; set; }

    // The episode's number within its season.
    [JsonPropertyName("episode_number")]
    public int episodeNumber { get; set; }
}
