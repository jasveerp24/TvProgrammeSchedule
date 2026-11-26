using System.Text.Json;

namespace TvProgrammeSchedule.Core.Api;

public class TmdbApiClient
{
    private readonly HttpClient httpClient;
    private static readonly JsonSerializerOptions jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);

    public TmdbApiClient(HttpClient httpClient)
    {
        if (httpClient == null)
        {
            throw new ArgumentNullException(nameof(httpClient));
        }

        this.httpClient = httpClient;
    }

    // Keep the Phase 2 methods available for the original connection test.
    public async Task<JsonDocument> GetMovieAsync(int movieId)
    {
        validateId(movieId);
        return await getJsonDocumentAsync($"movie/{movieId}?language=en-US");
    }

    public async Task<JsonDocument> GetSeriesAsync(int seriesId)
    {
        validateId(seriesId);
        return await getJsonDocumentAsync($"tv/{seriesId}?language=en-US");
    }

    public async Task<tmdbDiscoveryPage<tmdbMovieSummary>> discoverMoviesAsync(
        DateOnly minimumDate, DateOnly maximumDate, int page, int genreId,
        CancellationToken cancellationToken = default)
    {
        validateDiscovery(minimumDate, maximumDate, page, genreId);

        string endpoint = "discover/movie" +
            $"?primary_release_date.gte={minimumDate:yyyy-MM-dd}" +
            $"&primary_release_date.lte={maximumDate:yyyy-MM-dd}" +
            "&include_adult=false&language=en-US&sort_by=popularity.desc" +
            $"&with_genres={genreId}&page={page}";

        return await getAsync<tmdbDiscoveryPage<tmdbMovieSummary>>(endpoint, cancellationToken);
    }

    public async Task<tmdbDiscoveryPage<tmdbSeriesSummary>> discoverSeriesAsync(
        DateOnly minimumDate, DateOnly maximumDate, int page, int genreId,
        CancellationToken cancellationToken = default)
    {
        validateDiscovery(minimumDate, maximumDate, page, genreId);

        string endpoint = "discover/tv" +
            $"?first_air_date.gte={minimumDate:yyyy-MM-dd}" +
            $"&first_air_date.lte={maximumDate:yyyy-MM-dd}" +
            "&include_adult=false&include_null_first_air_dates=false" +
            "&language=en-US&sort_by=popularity.desc" +
            $"&with_genres={genreId}&page={page}";

        return await getAsync<tmdbDiscoveryPage<tmdbSeriesSummary>>(endpoint, cancellationToken);
    }

    public async Task<List<tmdbGenre>> getMovieGenresAsync(CancellationToken cancellationToken = default)
    {
        tmdbGenreResponse response = await getAsync<tmdbGenreResponse>(
            "genre/movie/list?language=en-US", cancellationToken);
        return response.genres ?? new List<tmdbGenre>();
    }

    public async Task<List<tmdbGenre>> getSeriesGenresAsync(CancellationToken cancellationToken = default)
    {
        tmdbGenreResponse response = await getAsync<tmdbGenreResponse>(
            "genre/tv/list?language=en-US", cancellationToken);
        return response.genres ?? new List<tmdbGenre>();
    }

    public async Task<tmdbMovieDetails> getMovieDetailsAsync(int movieId, CancellationToken cancellationToken = default)
    {
        validateId(movieId);
        return await getAsync<tmdbMovieDetails>($"movie/{movieId}?language=en-US", cancellationToken);
    }

    public async Task<tmdbSeriesDetails> getSeriesDetailsAsync(int seriesId, CancellationToken cancellationToken = default)
    {
        validateId(seriesId);
        return await getAsync<tmdbSeriesDetails>($"tv/{seriesId}?language=en-US", cancellationToken);
    }

    public async Task<tmdbSeasonDetails> getSeasonDetailsAsync(
        int seriesId, int seasonNumber, CancellationToken cancellationToken = default)
    {
        validateId(seriesId);
        if (seasonNumber <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seasonNumber), "Season zero specials are excluded.");
        }

        return await getAsync<tmdbSeasonDetails>(
            $"tv/{seriesId}/season/{seasonNumber}?language=en-US", cancellationToken);
    }

    private static void validateId(int id)
    {
        if (id <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(id));
        }
    }

    private static void validateDiscovery(DateOnly minimumDate, DateOnly maximumDate, int page, int genreId)
    {
        if (minimumDate > maximumDate)
        {
            throw new ArgumentException("The minimum date must not be after the maximum date.");
        }

        if (page <= 0 || page > 500)
        {
            throw new ArgumentOutOfRangeException(nameof(page));
        }

        if (genreId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(genreId));
        }
    }

    private async Task<T> getAsync<T>(string endpoint, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await httpClient.GetAsync(
            endpoint, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using Stream responseStream = await response.Content.ReadAsStreamAsync(cancellationToken);
        T? result = await JsonSerializer.DeserializeAsync<T>(responseStream, jsonOptions, cancellationToken);

        if (result == null)
        {
            throw new JsonException("TMDB returned an empty or invalid response.");
        }

        return result;
    }

    private async Task<JsonDocument> getJsonDocumentAsync(string endpoint)
    {
        using HttpResponseMessage response = await httpClient.GetAsync(endpoint);
        response.EnsureSuccessStatusCode();

        await using Stream responseStream = await response.Content.ReadAsStreamAsync();
        return await JsonDocument.ParseAsync(responseStream);
    }
}
