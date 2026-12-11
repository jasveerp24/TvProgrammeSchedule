using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace TvProgrammeSchedule.Core.Api;

// Talks to the TMDB web service. It checks the token once, limits how many requests run at the same time and retries
// when TMDB says "too many requests".
public class TmdbApiClient
{
    // The HTTP client used to send every request.
    private readonly HttpClient httpClient;
    
    // The TMDB read access token, with spaces trimmed. Null when none was given.
    private readonly string? accessToken;
    
    // The lock that protects the token check state (validationTask, retryValidation and lastValidationResult).
    // Mutual exclusion with the lock statement
    // Adapted so that callers share one token check instead of each starting their own.
    private readonly object validationGate = new object();
    
    // The token check that is running or finished. Callers share it.
    private Task<TmdbTokenValidationResult>? validationTask;
    
    // True when the last check failed for a temporary reason, so the next caller should try again.
    private bool retryValidation;
    
    // The outcome of the last token check.
    private TmdbTokenValidationResult? lastValidationResult;
    
    // Limiting concurrent requests with SemaphoreSlim
    // Adapted to allow at most 4 TMDB requests at the same time.
    private readonly SemaphoreSlim requestSlots = new SemaphoreSlim(4, 4);
    
    // The lock that makes "send a request" and "check the token was not rejected" one short step. Also protects
    // retryNotBefore.
    private readonly object dispatchGate = new object();
    
    // Cancelled as soon as TMDB rejects the token, which stops every request that is still waiting.
    private readonly CancellationTokenSource invalidTokenCancellation = new();
    
    // True once TMDB has rejected the token. After that, no more requests are sent.
    private volatile bool tokenRejected;
    
    // The earliest time the next request may be sent after TMDB asked us to slow down.
    private DateTimeOffset retryNotBefore = DateTimeOffset.MinValue;
    
    // How many times one request is retried after a "too many requests" reply.
    private const int maximumRetries = 2;
    
    // The most related keywords used when a theme has no exact TMDB keyword.
    private const int maximumRelatedKeywords = 5;
    
    // The longest wait for a retry that the client accepts. A longer wait is treated as a failure.
    private static readonly TimeSpan maximumRetryWait = TimeSpan.FromSeconds(30);
    
    // The JSON settings used to read TMDB replies (camelCase names).
    private static readonly JsonSerializerOptions jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);

    // Creates a client that uses the bearer token already set on the HTTP client.
    public TmdbApiClient(HttpClient httpClient)
        : this(httpClient, readBearerToken(httpClient))
    {
    }

    // Creates a client with an explicit token. Throws an exception when no HTTP client is given.
    public TmdbApiClient(HttpClient httpClient, string? accessToken)
    {
        if (httpClient == null)
        {
            throw new ArgumentNullException(nameof(httpClient));
        }

        this.httpClient = httpClient;
        this.accessToken = accessToken?.Trim();
    }

    // Reads the bearer token from the HTTP client's Authorization header, or returns null when there is none.
    private static string? readBearerToken(HttpClient? client)
    {
        AuthenticationHeaderValue? header = client?.DefaultRequestHeaders.Authorization;
        if (header != null && header.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase))
        {
            return header.Parameter;
        }
        return null;
    }

    // Checks the token with TMDB once and shares the result. A temporary failure can be retried later. Cancelling one
    // caller does not cancel the check for the others.
    public Task<TmdbTokenValidationResult> ValidateTokenAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Task<TmdbTokenValidationResult> sharedTask;
        lock (validationGate)
        {
            if (tokenRejected)
            {
                if (validationTask != null && (!validationTask.IsCompleted ||
                    lastValidationResult?.status == TmdbTokenStatus.invalid))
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

    // Runs the token check and records whether a later caller should retry.
    private async Task<TmdbTokenValidationResult> checkTokenAsync()
    {
        TmdbTokenValidationResult result = await requestValidationAsync().ConfigureAwait(false);
        lock (validationGate)
        {
            lastValidationResult = result;
            retryValidation = result.status == TmdbTokenStatus.unavailable ||
                result.status == TmdbTokenStatus.rateLimited;
        }
        return result;
    }

    // Sends the token check to TMDB and turns the reply into a result: valid, missing, invalid, rate limited or
    // unavailable.
    private async Task<TmdbTokenValidationResult> requestValidationAsync()
    {
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            return new TmdbTokenValidationResult(TmdbTokenStatus.missing,
                "TMDB_READ_ACCESS_TOKEN is missing. Configure your local token and retry.");
        }

        if (accessToken.Any(character => !(char.IsAsciiLetterOrDigit(character) ||
            character == '-' || character == '.' || character == '_' || character == '~' ||
            character == '+' || character == '/' || character == '=')))
        {
            return new TmdbTokenValidationResult(TmdbTokenStatus.invalid,
                "The configured TMDB access token has an invalid format.");
        }

        try
        {
            using HttpResponseMessage response = await sendWithRetryAsync("authentication", CancellationToken.None).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                return new TmdbTokenValidationResult(TmdbTokenStatus.valid, "TMDB authentication successful.");
            }
            else if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
            {
                return new TmdbTokenValidationResult(TmdbTokenStatus.invalid,
                    "TMDB rejected the configured access token. Check your API Read Access Token.", response.StatusCode);
            }
            else if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                return new TmdbTokenValidationResult(TmdbTokenStatus.rateLimited,
                    "TMDB is temporarily limiting requests. Retry later.", response.StatusCode);
            }
            else
            {
                return new TmdbTokenValidationResult(TmdbTokenStatus.unavailable,
                    "TMDB token validation is temporarily unavailable. Retry later.", response.StatusCode);
            }
        }
        catch (TmdbTokenValidationException exception)
        {
            return exception.validationResult;
        }
        catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.TooManyRequests)
        {
            return new TmdbTokenValidationResult(TmdbTokenStatus.rateLimited,
                "TMDB is temporarily limiting requests. Retry later.", exception.StatusCode);
        }
        catch (Exception)
        {
            // Do not expose response bodies, headers or exception details containing credentials.
            return new TmdbTokenValidationResult(TmdbTokenStatus.unavailable,
                "Could not validate the TMDB token. Check your internet connection and retry.");
        }
    }

    // Builds a GET request for an endpoint with the bearer token attached.
    private HttpRequestMessage createRequest(string endpoint)
    {
        HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return request;
    }

    // Throws an exception unless the token has been checked and is valid.
    private async Task ensureValidatedAsync(CancellationToken cancellationToken)
    {
        TmdbTokenValidationResult result = await ValidateTokenAsync(cancellationToken).ConfigureAwait(false);
        if (!result.isValid)
        {
            throw new TmdbTokenValidationException(result);
        }
    }

    // Keep the Phase 2 methods available for the original connection test.
    public async Task<JsonDocument> GetMovieAsync(int movieId)
    {
        validateId(movieId);
        return await getJsonDocumentAsync($"movie/{movieId}?language=en-US");
    }

    // Returns the raw JSON for a series.
    public async Task<JsonDocument> GetSeriesAsync(int seriesId)
    {
        validateId(seriesId);
        return await getJsonDocumentAsync($"tv/{seriesId}?language=en-US");
    }

    // genreId 0 means all genres.
    public Task<TmdbDiscoveryPage<TmdbMovieSummary>> discoverMoviesAsync(
        DateOnly minimumDate, DateOnly maximumDate, int page, int genreId,
        CancellationToken cancellationToken = default, TmdbDiscoveryFilters? filters = null)
    {
        return discoverMoviesAsync(minimumDate, maximumDate, page, genreList(genreId), cancellationToken, filters);
    }

    // Titles whose main genre is any of genreIds; an empty list means all genres.
    public async Task<TmdbDiscoveryPage<TmdbMovieSummary>> discoverMoviesAsync(
        DateOnly minimumDate, DateOnly maximumDate, int page, IReadOnlyCollection<int> genreId,
        CancellationToken cancellationToken = default, TmdbDiscoveryFilters? filters = null)
    {
        validateDiscovery(minimumDate, maximumDate, page, genreId);

        bool hasMatch = filters != null && filters.hasMatch;
        if (hasMatch)
        {
            await resolveMatchAsync(filters!, "movie", genreId, cancellationToken);

            // A collection is a fixed list of movies, so it is paged here instead of asking TMDB.
            if (filters!.matchKind == "collection")
            {
                List<TmdbMovieSummary> items = filters.collectionMovies!;
                List<TmdbMovieSummary> pageItems = items.Skip((page - 1) * 20).Take(20).ToList();
                return new TmdbDiscoveryPage<TmdbMovieSummary>
                {
                    page = page,
                    totalPages = (items.Count + 19) / 20,
                    totalResults = items.Count,
                    results = keepMatchingMovies(pageItems, minimumDate, maximumDate, genreId, filters)
                };
            }

            if (filters.matchKind == "title")
            {
                // Each named title is searched on its own and the pages are combined.
                TmdbDiscoveryPage<TmdbMovieSummary> combined = new TmdbDiscoveryPage<TmdbMovieSummary> { page = page };
                foreach (string name in TmdbMatchCriteria.titleNames(filters.matchText))
                {
                    string search = "search/movie?include_adult=false&language=en-US" +
                        "&query=" + Uri.EscapeDataString(name) + $"&page={page}";
                    var result = await getAsync<TmdbDiscoveryPage<TmdbMovieSummary>>(search, cancellationToken);
                    combined.totalPages = Math.Max(combined.totalPages, result.totalPages);
                    combined.totalResults += result.totalResults;
                    combined.results.AddRange(result.results.Where(item => combined.results.All(other => other.id != item.id)));
                }
                combined.results = keepMatchingMovies(combined.results, minimumDate, maximumDate, genreId, filters);
                return combined;
            }
        }

        string endpoint = "discover/movie" +
            $"?primary_release_date.gte={minimumDate:yyyy-MM-dd}" +
            $"&primary_release_date.lte={maximumDate:yyyy-MM-dd}" +
            "&include_adult=false&language=en-US&sort_by=popularity.desc" +
            buildFilterQuery(effectiveGenre(genreId, filters), filters) + advancedQuery(filters) + $"&page={page}";

        var movies = await getAsync<TmdbDiscoveryPage<TmdbMovieSummary>>(endpoint, cancellationToken);
        if (hasMatch)
        {
            movies.results = keepMatchingMovies(movies.results, minimumDate, maximumDate, genreId, filters!);
        }
        return movies;
    }

    // genreId 0 means all genres.
    public Task<TmdbDiscoveryPage<TmdbSeriesSummary>> discoverSeriesAsync(
        DateOnly minimumDate, DateOnly maximumDate, int page, int genreId,
        CancellationToken cancellationToken = default, TmdbDiscoveryFilters? filters = null)
    {
        return discoverSeriesAsync(minimumDate, maximumDate, page, genreList(genreId), cancellationToken, filters);
    }

    // Series whose main genre is any of genreIds; an empty list means all genres.
    public async Task<TmdbDiscoveryPage<TmdbSeriesSummary>> discoverSeriesAsync(
        DateOnly minimumDate, DateOnly maximumDate, int page, IReadOnlyCollection<int> genreId,
        CancellationToken cancellationToken = default, TmdbDiscoveryFilters? filters = null)
    {
        validateDiscovery(minimumDate, maximumDate, page, genreId);

        bool hasMatch = filters != null && filters.hasMatch;
        if (hasMatch)
        {
            await resolveMatchAsync(filters!, "tv", genreId, cancellationToken);

            if (filters!.matchKind == "cast")
            {
                // A person's series are a fixed list, so they are paged here like a collection.
                List<TmdbSeriesSummary> matching = keepMatchingSeries(filters.castSeries!, minimumDate, maximumDate, genreId, filters);
                return new TmdbDiscoveryPage<TmdbSeriesSummary>
                {
                    page = page,
                    totalPages = Math.Max(1, (matching.Count + 19) / 20),
                    totalResults = matching.Count,
                    results = matching.Skip((page - 1) * 20).Take(20).ToList()
                };
            }

            if (filters.matchKind == "title")
            {
                TmdbDiscoveryPage<TmdbSeriesSummary> combined = new TmdbDiscoveryPage<TmdbSeriesSummary> { page = page };
                foreach (string name in TmdbMatchCriteria.titleNames(filters.matchText))
                {
                    string search = "search/tv?include_adult=false&language=en-US" +
                        "&query=" + Uri.EscapeDataString(name) + $"&page={page}";
                    var result = await getAsync<TmdbDiscoveryPage<TmdbSeriesSummary>>(search, cancellationToken);
                    combined.totalPages = Math.Max(combined.totalPages, result.totalPages);
                    combined.totalResults += result.totalResults;
                    combined.results.AddRange(result.results.Where(item => combined.results.All(other => other.id != item.id)));
                }
                combined.results = keepMatchingSeries(combined.results, minimumDate, maximumDate, genreId, filters);
                return combined;
            }
        }

        string endpoint = "discover/tv" +
            $"?first_air_date.gte={minimumDate:yyyy-MM-dd}" +
            $"&first_air_date.lte={maximumDate:yyyy-MM-dd}" +
            "&include_adult=false&include_null_first_air_dates=false" +
            "&language=en-US&sort_by=popularity.desc" +
            buildFilterQuery(effectiveGenre(genreId, filters), filters) + advancedQuery(filters) + $"&page={page}";

        var series = await getAsync<TmdbDiscoveryPage<TmdbSeriesSummary>>(endpoint, cancellationToken);
        if (hasMatch)
        {
            series.results = keepMatchingSeries(series.results, minimumDate, maximumDate, genreId, filters!);
        }
        return series;
    }

    // Keeps only the movies that fit the dates, genres and filters.
    private static List<TmdbMovieSummary> keepMatchingMovies(List<TmdbMovieSummary> movies,
        DateOnly minimumDate, DateOnly maximumDate, IReadOnlyCollection<int> genreId, TmdbDiscoveryFilters filters)
    {
        return movies.Where(movie => TmdbMatchCriteria.matchesMovie(movie, minimumDate, maximumDate, genreId, filters)).ToList();
    }

    // Keeps only the series that fit the dates, genres and filters.
    private static List<TmdbSeriesSummary> keepMatchingSeries(List<TmdbSeriesSummary> series,
        DateOnly minimumDate, DateOnly maximumDate, IReadOnlyCollection<int> genreId, TmdbDiscoveryFilters filters)
    {
        return series.Where(show => TmdbMatchCriteria.matchesSeries(show, minimumDate, maximumDate, genreId, filters)).ToList();
    }

    // Returns TMDB's list of movie genres.
    public async Task<List<TmdbGenre>> getMovieGenresAsync(CancellationToken cancellationToken = default)
    {
        TmdbGenreResponse response = await getAsync<TmdbGenreResponse>(
            "genre/movie/list?language=en-US", cancellationToken);
        return response.genres ?? new List<TmdbGenre>();
    }

    // Returns TMDB's list of series genres.
    public async Task<List<TmdbGenre>> getSeriesGenresAsync(CancellationToken cancellationToken = default)
    {
        TmdbGenreResponse response = await getAsync<TmdbGenreResponse>(
            "genre/tv/list?language=en-US", cancellationToken);
        return response.genres ?? new List<TmdbGenre>();
    }

    // Returns the full details of one movie.
    public async Task<TmdbMovieDetails> getMovieDetailsAsync(int movieId, CancellationToken cancellationToken = default)
    {
        validateId(movieId);
        return await getAsync<TmdbMovieDetails>($"movie/{movieId}?language=en-US", cancellationToken);
    }

    // Returns the full details of one series.
    public async Task<TmdbSeriesDetails> getSeriesDetailsAsync(int seriesId, CancellationToken cancellationToken = default)
    {
        validateId(seriesId);
        return await getAsync<TmdbSeriesDetails>($"tv/{seriesId}?language=en-US", cancellationToken);
    }

    // TMDB's own title search, used to look up a title the administrator names.
    public async Task<TmdbDiscoveryPage<TmdbMovieSummary>> searchMoviesAsync(string query, CancellationToken cancellationToken = default)
    {
        return await getAsync<TmdbDiscoveryPage<TmdbMovieSummary>>(
            "search/movie?query=" + Uri.EscapeDataString(query) + "&include_adult=false&language=en-US&page=1", cancellationToken);
    }

    // Searches TMDB for series by name.
    public async Task<TmdbDiscoveryPage<TmdbSeriesSummary>> searchSeriesAsync(string query, CancellationToken cancellationToken = default)
    {
        return await getAsync<TmdbDiscoveryPage<TmdbSeriesSummary>>(
            "search/tv?query=" + Uri.EscapeDataString(query) + "&include_adult=false&language=en-US&page=1", cancellationToken);
    }

    // TMDB's person search: the names of the people it finds, most popular first.
    public async Task<List<string>> searchPeopleAsync(string query, CancellationToken cancellationToken = default)
    {
        var people = await getAsync<TmdbDiscoveryPage<TmdbNamedMatch>>(
            "search/person?include_adult=false&query=" + Uri.EscapeDataString(query) + "&page=1", cancellationToken);
        return people.results.Where(item => item.id > 0 && !string.IsNullOrEmpty(item.name)).Select(item => item.name!).ToList();
    }

    // Returns one season of a series with its episodes. Season 0 (specials) is not allowed.
    public async Task<TmdbSeasonDetails> getSeasonDetailsAsync(
        int seriesId, int seasonNumber, CancellationToken cancellationToken = default)
    {
        validateId(seriesId);
        if (seasonNumber <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seasonNumber), "Season zero specials are excluded.");
        }

        return await getAsync<TmdbSeasonDetails>(
            $"tv/{seriesId}/season/{seasonNumber}?language=en-US", cancellationToken);
    }

    // Throws an exception when the ID is not positive.
    private static void validateId(int id)
    {
        if (id <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(id));
        }
    }

    // 0 means all genres, which is an empty list.
    internal static IReadOnlyCollection<int> genreList(int genreId)
    {
        if (genreId < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(genreId));
        }
        if (genreId == 0)
        {
            return Array.Empty<int>();
        }
        return new[] { genreId };
    }

    // Throws an exception when the dates are the wrong way round, the page is outside 1 to 500 or a genre ID is
    // invalid.
    private static void validateDiscovery(DateOnly minimumDate, DateOnly maximumDate, int page, IReadOnlyCollection<int> genreId)
    {
        if (minimumDate > maximumDate)
        {
            throw new ArgumentException("The minimum date must not be after the maximum date.");
        }

        if (page <= 0 || page > 500)
        {
            throw new ArgumentOutOfRangeException(nameof(page));
        }

        if (genreId == null || genreId.Any(id => id <= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(genreId));
        }
    }

    // Builds the genre, rating, vote and language part of a discover request.
    private static string buildFilterQuery(IReadOnlyCollection<int> genreId, TmdbDiscoveryFilters? filters)
    {
        string query = string.Empty;
        if (genreId.Count > 0)
        {
            // TMDB reads "|" as "any of" these genres.
            query += "&with_genres=" + Uri.EscapeDataString(string.Join("|", genreId));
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
        // Several languages are searched separately (see byLanguage); results are still checked below.
        if (filters.languageCodes.Count == 1)
        {
            query += "&with_original_language=" + Uri.EscapeDataString(filters.language.Trim());
        }
        return query;
    }

    // Returns the genres to search with. Anime defaults to Animation when no genre was chosen.
    private static IReadOnlyCollection<int> effectiveGenre(IReadOnlyCollection<int> genreId, TmdbDiscoveryFilters? filters)
    {
        // 16 is TMDB's Animation genre, used as an approximation for anime.
        if (genreId.Count == 0 && filters?.matchKind == "anime") return new[] { 16 };
        return genreId;
    }

    // Builds the extra part of a discover request for the chosen match type (keyword, company, network, cast or
    // family).
    private static string advancedQuery(TmdbDiscoveryFilters? filters)
    {
        if (filters == null) return string.Empty;
        if (filters.matchKind == "keyword")
        {
            // TMDB reads "|" as any of these keywords.
            List<int> ids = filters.keywordIds ?? new List<int> { filters.matchId };
            return "&with_keywords=" + Uri.EscapeDataString(string.Join("|", ids));
        }
        if (filters.matchKind == "company") return $"&with_companies={filters.matchId}";
        if (filters.matchKind == "network") return $"&with_networks={filters.matchId}";
        if (filters.matchKind == "cast" && filters.castIds != null)
        {
            // TMDB reads "," as all of these people and "|" as any of them.
            string separator = "|";
            if (TmdbMatchCriteria.castNames(filters.matchText).everyone) separator = ",";
            return "&with_cast=" + Uri.EscapeDataString(string.Join(separator, filters.castIds));
        }
        if (filters.matchKind == "family") return "&region=US&certification_country=US&certification.gte=G&certification.lte=PG";
        return string.Empty;
    }

    // Looks up the TMDB ID behind the match text (a keyword, company, collection and so on) and stores it in the
    // filters. Throws an exception when the name is unknown or unclear.
    internal async Task resolveMatchAsync(TmdbDiscoveryFilters filters, string type, IReadOnlyCollection<int> genreId, CancellationToken token)
    {
        string? problem = TmdbMatchCriteria.validate(filters.matchKind, filters.matchText, type, genreId);
        if (problem != null) throw new ArgumentException(problem);
        if (filters.matchKind == "title" || filters.matchKind == "family" || filters.matchKind == "anime" || !filters.hasMatch) return;
        if (filters.matchKind == "cast")
        {
            await resolveCastAsync(filters, type, token);
            return;
        }
        if (filters.matchId > 0 && (filters.matchKind != "collection" || filters.collectionMovies != null)) return;
        if (filters.matchKind == "network")
        {
            // Verify the known Netflix network ID with TMDB; never guess network IDs.
            TmdbNamedMatch network = await getAsync<TmdbNamedMatch>("network/213", token);
            if (network.id != 213 || TmdbMatchCriteria.normalise(network.name) != "netflix")
                throw new InvalidDataException("Netflix network could not be verified with TMDB.");
            filters.matchId = network.id;
            return;
        }
        string query = filters.matchText;
        if (filters.matchKind == "company" && TmdbMatchCriteria.normalise(query) == "marvel") query = "Marvel Studios";
        string search = "search/" + filters.matchKind + "?query=" + Uri.EscapeDataString(query) + "&page=1";
        var matches = await getAsync<TmdbDiscoveryPage<TmdbNamedMatch>>(search, token);
        string expected = TmdbMatchCriteria.normalise(query);
        List<TmdbNamedMatch> exact = matches.results.Where(item => item.id > 0 &&
            (TmdbMatchCriteria.normalise(item.name) == expected ||
            (filters.matchKind == "collection" && TmdbMatchCriteria.normalise(item.name) == expected + "collection"))).ToList();
        if (filters.matchKind == "keyword" && exact.Count == 0)
        {
            // A theme with no exact TMDB keyword ('football') uses the keywords that contain it as words
            // ('football (soccer)', 'american football'), any of them.
            exact = matches.results.Where(item => item.id > 0 && TmdbMatchCriteria.hasWords(item.name, query))
                .Take(maximumRelatedKeywords).ToList();
            if (exact.Count > 0) filters.keywordIds = exact.Select(item => item.id).ToList();
        }
        if (exact.Count != 1 && filters.keywordIds == null)
        {
            string found = "it found nothing with that name";
            string? closest = null;
            if (exact.Count == 0 && matches.results.Count == 0) closest = await closestNameAsync(filters.matchKind, query, token);
            if (exact.Count > 1) found = "several share that name";
            else if (matches.results.Count > 0)
                found = "the closest names are " + string.Join(", ", matches.results.Take(3).Select(item => "'" + item.name + "'"));
            else if (closest != null)
                found = "did you mean '" + closest + "'?";
            if (!found.EndsWith("?", StringComparison.Ordinal)) found += ".";
            throw new InvalidDataException("TMDB has no single " + filters.matchKind + " called '" + filters.matchText + "': " + found +
                " Check the spelling, or use the exact name.");
        }
        if (filters.matchKind == "collection")
        {
            var collection = await getAsync<TmdbCollectionMatch>($"collection/{exact[0].id}?language=en-US", token);
            if (collection.id != exact[0].id) throw new InvalidDataException("TMDB returned a different collection.");
            filters.collectionMovies = collection.parts;
        }
        filters.matchId = exact[0].id;
    }

    // Turns the actors' names into TMDB person IDs, checking each name carefully so the wrong person is never used.
    private async Task resolveCastAsync(TmdbDiscoveryFilters filters, string type, CancellationToken token)
    {
        (List<string> names, bool everyone) = TmdbMatchCriteria.castNames(filters.matchText);
        if (filters.castIds == null)
        {
            List<int> ids = new();
            foreach (string name in names)
            {
                var people = await getAsync<TmdbDiscoveryPage<TmdbNamedMatch>>(
                    "search/person?include_adult=false&query=" + Uri.EscapeDataString(name) + "&page=1", token);
                // TMDB lists the most popular person first, so a shared name picks the best-known one.
                TmdbNamedMatch? person = people.results.FirstOrDefault(item => item.id > 0 &&
                    TmdbMatchCriteria.normalise(item.name) == TmdbMatchCriteria.normalise(name));
                if (person == null)
                {
                    string? closest = await closestNameAsync("person", name, token);
                    string suggestion = "";
                    if (closest != null) suggestion = " Did you mean '" + closest + "'?";
                    throw new InvalidDataException("TMDB has no actor or actress called '" + name + "'." + suggestion +
                        " Check the spelling of the name.");
                }
                ids.Add(person.id);
            }
            filters.castIds = ids;
        }
        if (type != "tv" || filters.castSeries != null) return;

        // TMDB's TV search has no cast filter, so the series come from each person's TV credits.
        List<TmdbSeriesSummary>? kept = null;
        foreach (int id in filters.castIds)
        {
            var credits = await getAsync<TmdbCastCredits>($"person/{id}/tv_credits?language=en-US", token);
            // Talk and news shows are guest appearances, not acting roles.
            List<TmdbSeriesSummary> shows = credits.cast
                .Where(show => show.id > 0 && !show.genreIds.Contains(10767) && !show.genreIds.Contains(10763))
                .GroupBy(show => show.id).Select(group => group.First()).ToList();
            if (kept == null) kept = shows;
            else if (everyone) kept = kept.Where(show => shows.Any(other => other.id == show.id)).ToList();
            else kept = kept.Concat(shows.Where(show => kept.All(other => other.id != show.id))).ToList();
        }
        filters.castSeries = (kept ?? new List<TmdbSeriesSummary>()).OrderByDescending(show => show.voteCount ?? 0).ToList();
    }

    // The closest TMDB name to a misspelled one, or null. kind is person, movie, tv, collection, keyword or company.
    public Task<string?> suggestNameAsync(string kind, string query, CancellationToken token = default)
    {
        return closestNameAsync(kind, query, token);
    }

    // Only called after a search found nothing: searches single words and the first letters of a
    // misspelled name ('Tom Hollnd', 'Deadpol') and returns the closest name, or null when none is close.
    private async Task<string?> closestNameAsync(string kind, string query, CancellationToken token)
    {
        string wanted = TmdbMatchCriteria.normalise(query);
        List<string> searches = query.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(word => word.Length >= 3).ToList();
        if (query.Length >= 4) searches.Add(query.Substring(0, Math.Max(4, query.Length - 2)));
        // The first half finds a name misspelled early on (Lokki: Lok, Spidr-Mn: Spid).
        if (query.Length >= 5) searches.Add(query.Substring(0, Math.Max(3, query.Length / 2)));
        string? best = null;
        int bestDistance = int.MaxValue;
        foreach (string text in searches.Distinct().Take(4))
        {
            var found = await getAsync<TmdbDiscoveryPage<TmdbNamedMatch>>(
                "search/" + kind + "?include_adult=false&query=" + Uri.EscapeDataString(text) + "&page=1", token);
            foreach (TmdbNamedMatch item in found.results.Where(item => !string.IsNullOrEmpty(item.name ?? item.title)))
            {
                string shown = item.name ?? item.title ?? "";
                string name = TmdbMatchCriteria.normalise(shown);
                // 'Deadpool Collection' is compared as 'Deadpool'.
                if (kind == "collection" && name.EndsWith("collection", StringComparison.Ordinal))
                    name = name.Substring(0, name.Length - "collection".Length);
                int distance = editDistance(wanted, name);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = shown;
                }
            }
        }
        if (bestDistance <= Math.Max(2, wanted.Length / 4)) return best;
        return null;
    }

    // Returns how many single-letter changes turn one text into the other (the Levenshtein distance). Used to suggest
    // the closest name.
    internal static int editDistance(string first, string second)
    {
        int[] previous = Enumerable.Range(0, second.Length + 1).ToArray();
        for (int row = 1; row <= first.Length; row++)
        {
            int[] current = new int[second.Length + 1];
            current[0] = row;
            for (int column = 1; column <= second.Length; column++)
            {
                int change = 1;
                if (first[row - 1] == second[column - 1]) change = 0;
                current[column] = Math.Min(Math.Min(current[column - 1] + 1, previous[column] + 1), previous[column - 1] + change);
            }
            previous = current;
        }
        return previous[second.Length];
    }

    // A movie collection whose name is the query ("Deadpool" finds "Deadpool Collection"), or null.
    public async Task<(string name, List<TmdbMovieSummary> movies)?> findCollectionAsync(string query, CancellationToken token = default)
    {
        string expected = TmdbMatchCriteria.normalise(query);
        var found = await getAsync<TmdbDiscoveryPage<TmdbNamedMatch>>(
            "search/collection?query=" + Uri.EscapeDataString(query) + "&page=1", token);
        TmdbNamedMatch? match = found.results.FirstOrDefault(item => item.id > 0 &&
            (TmdbMatchCriteria.normalise(item.name) == expected || TmdbMatchCriteria.normalise(item.name) == expected + "collection"));
        if (match == null) return null;
        var collection = await getAsync<TmdbCollectionMatch>($"collection/{match.id}?language=en-US", token);
        return (match.name ?? query, collection.parts);
    }

    // The part of a TMDB "person credits" reply that holds the series the person was in.
    private sealed class TmdbCastCredits
    {
        // Creates an empty credits object. Needed so the JSON reader can build it.
        public TmdbCastCredits() { }
        // The series the person appears in.
        public List<TmdbSeriesSummary> cast { get; set; } = new();
    }

    // A TMDB search result with an ID and a name (or a title for movies).
    private sealed class TmdbNamedMatch
    {
        // Creates an empty match. Needed so the JSON reader can build it.
        public TmdbNamedMatch() { }
        // The TMDB ID of the match.
        public int id { get; set; }
        // The name of the match.
        public string? name { get; set; }
        public string? title { get; set; }   // movies have a title instead of a name
    }

    // A TMDB movie collection with its movies.
    private sealed class TmdbCollectionMatch
    {
        // Creates an empty collection. Needed so the JSON reader can build it.
        public TmdbCollectionMatch() { }
        // The collection's TMDB ID.
        public int id { get; set; }
        // The movies that belong to the collection.
        public List<TmdbMovieSummary> parts { get; set; } = new();
    }

    // Sends a GET request and reads the JSON reply into an object. Checks the token first and turns every failure
    // into a safe message that never shows the token.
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
        catch (TmdbTokenValidationException)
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

    // The result returned for every request once TMDB has rejected the token.
    private static readonly TmdbTokenValidationResult rejectedResult = new(TmdbTokenStatus.invalid,
        "TMDB rejected the configured access token. Further requests have been stopped. Check your API Read Access Token.",
        HttpStatusCode.Unauthorized);

    // Returns the shared "token rejected" result.
    private static TmdbTokenValidationResult rejectedTokenResult()
    {
        return rejectedResult;
    }

    // Marks the token as rejected and cancels every request that is still waiting.
    private void rejectToken()
    {
        lock (dispatchGate)
        {
            tokenRejected = true;
        }
        // Cancel outside the lock because cancellation can invoke callbacks.
        invalidTokenCancellation.Cancel();
    }

    // Throws an exception when the token has already been rejected.
    private void ensureTokenNotRejected()
    {
        if (tokenRejected)
        {
            throw new TmdbTokenValidationException(rejectedTokenResult());
        }
    }

    // Releasing the semaphore slot in a finally block adapted from the SemaphoreSlim example in Microsoft (2026a).
    // Adapted to retry a "too many requests" reply up to twice, waiting as TMDB asks and sharing the cooldown between
    // all requests.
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
                        throw new TmdbTokenValidationException(rejectedTokenResult());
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
            throw new TmdbTokenValidationException(rejectedTokenResult());
        }
    }

    // Returns how long every request must still wait before the next one may be sent.
    private TimeSpan remainingCooldown()
    {
        lock (dispatchGate)
        {
            return retryNotBefore - DateTimeOffset.UtcNow;
        }
    }

    // Works out how long to wait before a retry: TMDB's Retry-After time when given, otherwise one more second each
    // time.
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

    // Reads a TMDB reply as raw JSON, without a cancellation token.
    private async Task<JsonDocument> getJsonDocumentAsync(string endpoint)
    {
        return await getAsync<JsonDocument>(endpoint, CancellationToken.None).ConfigureAwait(false);
    }

    // Throws a safe error when TMDB did not reply with a success code.
    private static void ensureSuccess(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw safeHttpError(response.StatusCode);
        }
    }

    // Builds an error that shows the HTTP code but never any reply content, so no secret can leak.
    private static HttpRequestException safeHttpError(HttpStatusCode? status)
    {
        if (status.HasValue)
        {
            return new HttpRequestException($"TMDB returned HTTP {(int)status.Value}.", null, status);
        }
        return new HttpRequestException("Could not contact TMDB. Check your internet connection.");
    }
}
