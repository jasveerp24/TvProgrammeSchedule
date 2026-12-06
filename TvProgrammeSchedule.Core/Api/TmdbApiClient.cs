using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace TvProgrammeSchedule.Core.Api;

public class TmdbApiClient
{
    private readonly HttpClient httpClient;
    private readonly string? accessToken;
    private readonly object validationGate = new object();
    private Task<tmdbTokenValidationResult>? validationTask;
    private bool retryValidation;
    private tmdbTokenValidationResult? lastValidationResult;
    private readonly SemaphoreSlim requestSlots = new SemaphoreSlim(4, 4);
    private readonly object dispatchGate = new object();
    private readonly CancellationTokenSource invalidTokenCancellation = new();
    private volatile bool tokenRejected;
    private DateTimeOffset retryNotBefore = DateTimeOffset.MinValue;
    private const int maximumRetries = 2;
    private static readonly TimeSpan maximumRetryWait = TimeSpan.FromSeconds(30);
    private static readonly JsonSerializerOptions jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);

    public TmdbApiClient(HttpClient httpClient)
        : this(httpClient, readBearerToken(httpClient))
    {
    }

    public TmdbApiClient(HttpClient httpClient, string? accessToken)
    {
        if (httpClient == null)
        {
            throw new ArgumentNullException(nameof(httpClient));
        }

        this.httpClient = httpClient;
        this.accessToken = accessToken?.Trim();
    }

    private static string? readBearerToken(HttpClient? client)
    {
        AuthenticationHeaderValue? header = client?.DefaultRequestHeaders.Authorization;
        if (header != null && header.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase))
        {
            return header.Parameter;
        }
        return null;
    }

    public Task<tmdbTokenValidationResult> ValidateTokenAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Task<tmdbTokenValidationResult> sharedTask;
        lock (validationGate)
        {
            if (tokenRejected)
            {
                if (validationTask != null && (!validationTask.IsCompleted ||
                    lastValidationResult?.status == tmdbTokenStatus.invalid))
                {
                    return validationTask.WaitAsync(cancellationToken);
                }
                return Task.FromResult(rejectedTokenResult());
            }
            // A temporary failure may be retried, but concurrent callers share one task.
            if (validationTask == null || (validationTask.IsCompleted && retryValidation))
            {
                retryValidation = false;
                validationTask = checkTokenAsync();
            }
            sharedTask = validationTask;
        }

        // Cancelling one caller must not cancel validation for everyone else.
        return sharedTask.WaitAsync(cancellationToken);
    }

    private async Task<tmdbTokenValidationResult> checkTokenAsync()
    {
        tmdbTokenValidationResult result = await requestValidationAsync().ConfigureAwait(false);
        lock (validationGate)
        {
            lastValidationResult = result;
            retryValidation = result.status == tmdbTokenStatus.unavailable ||
                result.status == tmdbTokenStatus.rateLimited;
        }
        return result;
    }

    private async Task<tmdbTokenValidationResult> requestValidationAsync()
    {
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            return new tmdbTokenValidationResult(tmdbTokenStatus.missing,
                "TMDB_READ_ACCESS_TOKEN is missing. Configure your local token and retry.");
        }

        if (accessToken.Any(character => !(char.IsAsciiLetterOrDigit(character) ||
            character == '-' || character == '.' || character == '_' || character == '~' ||
            character == '+' || character == '/' || character == '=')))
        {
            return new tmdbTokenValidationResult(tmdbTokenStatus.invalid,
                "The configured TMDB access token has an invalid format.");
        }

        try
        {
            using HttpResponseMessage response = await sendWithRetryAsync("authentication", CancellationToken.None).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                return new tmdbTokenValidationResult(tmdbTokenStatus.valid, "TMDB authentication successful.");
            }
            else if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
            {
                return new tmdbTokenValidationResult(tmdbTokenStatus.invalid,
                    "TMDB rejected the configured access token. Check your API Read Access Token.", response.StatusCode);
            }
            else if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                return new tmdbTokenValidationResult(tmdbTokenStatus.rateLimited,
                    "TMDB is temporarily limiting requests. Retry later.", response.StatusCode);
            }
            else
            {
                return new tmdbTokenValidationResult(tmdbTokenStatus.unavailable,
                    "TMDB token validation is temporarily unavailable. Retry later.", response.StatusCode);
            }
        }
        catch (tmdbTokenValidationException exception)
        {
            return exception.validationResult;
        }
        catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.TooManyRequests)
        {
            return new tmdbTokenValidationResult(tmdbTokenStatus.rateLimited,
                "TMDB is temporarily limiting requests. Retry later.", exception.StatusCode);
        }
        catch (Exception)
        {
            // Do not expose response bodies, headers or exception details containing credentials.
            return new tmdbTokenValidationResult(tmdbTokenStatus.unavailable,
                "Could not validate the TMDB token. Check your internet connection and retry.");
        }
    }

    private HttpRequestMessage createRequest(string endpoint)
    {
        HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return request;
    }

    private async Task ensureValidatedAsync(CancellationToken cancellationToken)
    {
        tmdbTokenValidationResult result = await ValidateTokenAsync(cancellationToken).ConfigureAwait(false);
        if (!result.isValid)
        {
            throw new tmdbTokenValidationException(result);
        }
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

    // genreId 0 means all genres.
    public async Task<tmdbDiscoveryPage<tmdbMovieSummary>> discoverMoviesAsync(
        DateOnly minimumDate, DateOnly maximumDate, int page, int genreId,
        CancellationToken cancellationToken = default, tmdbDiscoveryFilters? filters = null)
    {
        validateDiscovery(minimumDate, maximumDate, page, genreId);

        if (filters != null && filters.hasMatch)
        {
            await resolveMatchAsync(filters, "movie", genreId, cancellationToken);
            if (filters.matchKind == "collection")
            {
                List<tmdbMovieSummary> items = filters.collectionMovies!;
                return new tmdbDiscoveryPage<tmdbMovieSummary>
                {
                    page = page, totalPages = (items.Count + 19) / 20, totalResults = items.Count,
                    results = items.Skip((page - 1) * 20).Take(20).Where(item => tmdbMatchCriteria.matchesMovie(item, minimumDate, maximumDate, genreId, filters)).ToList()
                };
            }
            if (filters.matchKind == "title")
            {
                var result = await getAsync<tmdbDiscoveryPage<tmdbMovieSummary>>("search/movie?include_adult=false&language=en-US&query=" + Uri.EscapeDataString(filters.matchText) + $"&page={page}", cancellationToken);
                result.results = result.results.Where(item => tmdbMatchCriteria.matchesMovie(item, minimumDate, maximumDate, genreId, filters)).ToList();
                return result;
            }
        }
        string endpoint = "discover/movie" +
            $"?primary_release_date.gte={minimumDate:yyyy-MM-dd}" +
            $"&primary_release_date.lte={maximumDate:yyyy-MM-dd}" +
            "&include_adult=false&language=en-US&sort_by=popularity.desc" +
            buildFilterQuery(effectiveGenre(genreId, filters), filters) + advancedQuery(filters) + $"&page={page}";

        var movies = await getAsync<tmdbDiscoveryPage<tmdbMovieSummary>>(endpoint, cancellationToken);
        if (filters != null && filters.hasMatch) movies.results = movies.results.Where(item => tmdbMatchCriteria.matchesMovie(item, minimumDate, maximumDate, genreId, filters)).ToList();
        return movies;
    }

    // genreId 0 means all genres.
    public async Task<tmdbDiscoveryPage<tmdbSeriesSummary>> discoverSeriesAsync(
        DateOnly minimumDate, DateOnly maximumDate, int page, int genreId,
        CancellationToken cancellationToken = default, tmdbDiscoveryFilters? filters = null)
    {
        validateDiscovery(minimumDate, maximumDate, page, genreId);

        if (filters != null && filters.hasMatch)
        {
            await resolveMatchAsync(filters, "tv", genreId, cancellationToken);
            if (filters.matchKind == "title")
            {
                var result = await getAsync<tmdbDiscoveryPage<tmdbSeriesSummary>>("search/tv?include_adult=false&language=en-US&query=" + Uri.EscapeDataString(filters.matchText) + $"&page={page}", cancellationToken);
                result.results = result.results.Where(item => tmdbMatchCriteria.matchesSeries(item, minimumDate, maximumDate, genreId, filters)).ToList();
                return result;
            }
        }
        string endpoint = "discover/tv" +
            $"?first_air_date.gte={minimumDate:yyyy-MM-dd}" +
            $"&first_air_date.lte={maximumDate:yyyy-MM-dd}" +
            "&include_adult=false&include_null_first_air_dates=false" +
            "&language=en-US&sort_by=popularity.desc" +
            buildFilterQuery(effectiveGenre(genreId, filters), filters) + advancedQuery(filters) + $"&page={page}";

        var series = await getAsync<tmdbDiscoveryPage<tmdbSeriesSummary>>(endpoint, cancellationToken);
        if (filters != null && filters.hasMatch) series.results = series.results.Where(item => tmdbMatchCriteria.matchesSeries(item, minimumDate, maximumDate, genreId, filters)).ToList();
        return series;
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

        if (genreId < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(genreId));
        }
    }

    private static string buildFilterQuery(int genreId, tmdbDiscoveryFilters? filters)
    {
        string query = string.Empty;
        if (genreId > 0)
        {
            query += $"&with_genres={genreId}";
        }
        if (filters == null)
        {
            return query;
        }
        if (filters.minimumRating > 0)
        {
            query += "&vote_average.gte=" +
                filters.minimumRating.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        if (filters.minimumVotes > 0)
        {
            query += $"&vote_count.gte={filters.minimumVotes}";
        }
        if (filters.language.Length > 0)
        {
            query += "&with_original_language=" + Uri.EscapeDataString(filters.language);
        }
        return query;
    }

    private static int effectiveGenre(int genreId, tmdbDiscoveryFilters? filters)
    {
        if (genreId == 0 && filters?.matchKind == "anime") return 16;
        return genreId;
    }

    private static string advancedQuery(tmdbDiscoveryFilters? filters)
    {
        if (filters == null) return string.Empty;
        if (filters.matchKind == "keyword") return $"&with_keywords={filters.matchId}";
        if (filters.matchKind == "company") return $"&with_companies={filters.matchId}";
        if (filters.matchKind == "network") return $"&with_networks={filters.matchId}";
        if (filters.matchKind == "family") return "&region=US&certification_country=US&certification.gte=G&certification.lte=PG";
        if (filters.matchKind == "anime") return string.Empty; // genre is set by the caller
        return string.Empty;
    }

    internal async Task resolveMatchAsync(tmdbDiscoveryFilters filters, string type, int genreId, CancellationToken token)
    {
        string? problem = tmdbMatchCriteria.validate(filters.matchKind, filters.matchText, type, genreId);
        if (problem != null) throw new ArgumentException(problem);
        if (filters.matchKind == "title" || filters.matchKind == "family" || filters.matchKind == "anime" || !filters.hasMatch) return;
        if (filters.matchId > 0 && (filters.matchKind != "collection" || filters.collectionMovies != null)) return;
        if (filters.matchKind == "network")
        {
            // Verify the known Netflix network ID with TMDB; never guess network IDs.
            tmdbNamedMatch network = await getAsync<tmdbNamedMatch>("network/213", token);
            if (network.id != 213 || tmdbMatchCriteria.normalise(network.name) != "netflix")
                throw new InvalidDataException("Netflix network could not be verified with TMDB.");
            filters.matchId = network.id;
            return;
        }
        string query = filters.matchText;
        if (filters.matchKind == "company" && tmdbMatchCriteria.normalise(query) == "marvel") query = "Marvel Studios";
        var matches = await getAsync<tmdbDiscoveryPage<tmdbNamedMatch>>("search/" + filters.matchKind + "?query=" + Uri.EscapeDataString(query) + "&page=1", token);
        string expected = tmdbMatchCriteria.normalise(query);
        List<tmdbNamedMatch> exact = matches.results.Where(item => item.id > 0 &&
            (tmdbMatchCriteria.normalise(item.name) == expected ||
            (filters.matchKind == "collection" && tmdbMatchCriteria.normalise(item.name) == expected + "collection"))).ToList();
        if (exact.Count != 1) throw new InvalidDataException("TMDB did not return a unique exact match for the requested " + filters.matchKind + ". Adjust the search phrase.");
        if (filters.matchKind == "collection")
        {
            var collection = await getAsync<tmdbCollectionMatch>($"collection/{exact[0].id}?language=en-US", token);
            if (collection.id != exact[0].id) throw new InvalidDataException("TMDB returned a different collection.");
            filters.collectionMovies = collection.parts;
        }
        filters.matchId = exact[0].id;
    }

    private sealed class tmdbNamedMatch
    {
        public tmdbNamedMatch() { }
        public int id { get; set; }
        public string? name { get; set; }
    }

    private sealed class tmdbCollectionMatch
    {
        public tmdbCollectionMatch() { }
        public int id { get; set; }
        public List<tmdbMovieSummary> parts { get; set; } = new();
    }

    private async Task<T> getAsync<T>(string endpoint, CancellationToken cancellationToken)
    {
        await ensureValidatedAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using HttpResponseMessage response = await sendWithRetryAsync(endpoint, cancellationToken).ConfigureAwait(false);
            ensureSuccess(response);
            await using Stream responseStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            T? result = await JsonSerializer.DeserializeAsync<T>(responseStream, jsonOptions, cancellationToken).ConfigureAwait(false);
            if (result == null)
            {
                throw new JsonException("TMDB returned an empty response.");
            }
            return result;
        }
        catch (tmdbTokenValidationException)
        {
            throw;
        }
        catch (HttpRequestException exception)
        {
            throw safeHttpError(exception.StatusCode);
        }
        catch (JsonException)
        {
            throw new JsonException("TMDB returned an unexpected JSON response.");
        }
        catch (OperationCanceledException)
        {
            throw new OperationCanceledException("The TMDB request was cancelled or timed out.", cancellationToken);
        }
        catch (Exception)
        {
            throw new HttpRequestException("Could not complete the TMDB request.");
        }
    }

    private static readonly tmdbTokenValidationResult rejectedResult = new(tmdbTokenStatus.invalid,
        "TMDB rejected the configured access token. Further requests have been stopped. Check your API Read Access Token.",
        HttpStatusCode.Unauthorized);

    private static tmdbTokenValidationResult rejectedTokenResult()
    {
        return rejectedResult;
    }

    private void rejectToken()
    {
        lock (dispatchGate)
        {
            tokenRejected = true;
        }
        // Cancel outside the lock because cancellation can invoke callbacks.
        invalidTokenCancellation.Cancel();
    }

    private void ensureTokenNotRejected()
    {
        if (tokenRejected)
        {
            throw new tmdbTokenValidationException(rejectedTokenResult());
        }
    }

    private async Task<HttpResponseMessage> sendWithRetryAsync(string endpoint, CancellationToken cancellationToken)
    {
        ensureTokenNotRejected();
        using CancellationTokenSource linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, invalidTokenCancellation.Token);
        CancellationToken requestToken = linkedCancellation.Token;
        int retryCount = 0;
        try
        {
            while (true)
            {
                ensureTokenNotRejected();
                requestToken.ThrowIfCancellationRequested();
                TimeSpan wait = remainingCooldown();
                if (wait > maximumRetryWait)
                {
                    throw safeHttpError(HttpStatusCode.TooManyRequests);
                }
                if (wait > TimeSpan.Zero)
                {
                    await Task.Delay(wait, requestToken).ConfigureAwait(false);
                    continue;
                }

                await requestSlots.WaitAsync(requestToken).ConfigureAwait(false);
                try
                {
                    using HttpRequestMessage request = createRequest(endpoint);
                    Task<HttpResponseMessage> pendingResponse;
                    lock (dispatchGate)
                    {
                        ensureTokenNotRejected();
                        requestToken.ThrowIfCancellationRequested();
                        if (retryNotBefore > DateTimeOffset.UtcNow)
                        {
                            continue;
                        }
                        // Dispatch and the rejected-token check form one short atomic step.
                        pendingResponse = httpClient.SendAsync(request, HttpCompletionOption.ResponseContentRead, requestToken);
                    }
                    HttpResponseMessage response = await pendingResponse.ConfigureAwait(false);
                    if (response.StatusCode == HttpStatusCode.Unauthorized)
                    {
                        response.Dispose();
                        rejectToken();
                        throw new tmdbTokenValidationException(rejectedTokenResult());
                    }
                    if (tokenRejected)
                    {
                        response.Dispose();
                        ensureTokenNotRejected();
                    }
                    if (response.StatusCode != HttpStatusCode.TooManyRequests)
                    {
                        return response;
                    }

                    using (response)
                    {
                        TimeSpan delay = getRetryDelay(response, retryCount);
                        lock (dispatchGate)
                        {
                            DateTimeOffset now = DateTimeOffset.UtcNow;
                            DateTimeOffset nextAttempt = DateTimeOffset.MaxValue;
                            if (delay < DateTimeOffset.MaxValue - now)
                            {
                                nextAttempt = now.Add(delay);
                            }
                            if (nextAttempt > retryNotBefore)
                            {
                                retryNotBefore = nextAttempt;
                            }
                        }
                        if (retryCount >= maximumRetries || delay > maximumRetryWait)
                        {
                            throw safeHttpError(HttpStatusCode.TooManyRequests);
                        }
                    }
                    retryCount++;
                }
                finally
                {
                    requestSlots.Release();
                }
                // The next iteration waits outside the semaphore using the shared cooldown.
            }
        }
        catch (OperationCanceledException) when (tokenRejected)
        {
            throw new tmdbTokenValidationException(rejectedTokenResult());
        }
    }

    private TimeSpan remainingCooldown()
    {
        lock (dispatchGate)
        {
            return retryNotBefore - DateTimeOffset.UtcNow;
        }
    }

    private static TimeSpan getRetryDelay(HttpResponseMessage response, int retryCount)
    {
        RetryConditionHeaderValue? retryAfter = response.Headers.RetryAfter;
        TimeSpan delay = TimeSpan.FromSeconds(retryCount + 1);
        if (retryAfter?.Delta != null)
        {
            delay = retryAfter.Delta.Value;
        }
        else if (retryAfter?.Date != null)
        {
            delay = retryAfter.Date.Value - DateTimeOffset.UtcNow;
        }
        if (delay < TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }
        return delay;
    }

    private async Task<JsonDocument> getJsonDocumentAsync(string endpoint)
    {
        return await getAsync<JsonDocument>(endpoint, CancellationToken.None).ConfigureAwait(false);
    }

    private static void ensureSuccess(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw safeHttpError(response.StatusCode);
        }
    }

    private static HttpRequestException safeHttpError(HttpStatusCode? status)
    {
        if (status.HasValue)
        {
            return new HttpRequestException($"TMDB returned HTTP {(int)status.Value}.", null, status);
        }
        return new HttpRequestException("Could not contact TMDB. Check your internet connection.");
    }
}
