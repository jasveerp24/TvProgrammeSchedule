using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace TvProgrammeSchedule.Core.Api;

public class TmdbApiClient
{
    private readonly HttpClient httpClient;
    private readonly string? accessToken;
    private readonly object validationGate = new object();
    private Task<TmdbTokenValidationResult>? validationTask;
    private bool retryValidation;
    private TmdbTokenValidationResult? lastValidationResult;
    private readonly SemaphoreSlim requestSlots = new SemaphoreSlim(4, 4);
    private readonly object dispatchGate = new object();
    private readonly CancellationTokenSource invalidTokenCancellation = new();
    private volatile bool tokenRejected;
    private DateTimeOffset retryNotBefore = DateTimeOffset.MinValue;
    private const int maximumRetries = 2;
    private const int maximumRelatedKeywords = 5;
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

    private HttpRequestMessage createRequest(string endpoint)
    {
        HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return request;
    }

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

    private static List<TmdbMovieSummary> keepMatchingMovies(List<TmdbMovieSummary> movies,
        DateOnly minimumDate, DateOnly maximumDate, IReadOnlyCollection<int> genreId, TmdbDiscoveryFilters filters)
    {
        return movies.Where(movie => TmdbMatchCriteria.matchesMovie(movie, minimumDate, maximumDate, genreId, filters)).ToList();
    }

    private static List<TmdbSeriesSummary> keepMatchingSeries(List<TmdbSeriesSummary> series,
        DateOnly minimumDate, DateOnly maximumDate, IReadOnlyCollection<int> genreId, TmdbDiscoveryFilters filters)
    {
        return series.Where(show => TmdbMatchCriteria.matchesSeries(show, minimumDate, maximumDate, genreId, filters)).ToList();
    }

    public async Task<List<TmdbGenre>> getMovieGenresAsync(CancellationToken cancellationToken = default)
    {
        TmdbGenreResponse response = await getAsync<TmdbGenreResponse>(
            "genre/movie/list?language=en-US", cancellationToken);
        return response.genres ?? new List<TmdbGenre>();
    }

    public async Task<List<TmdbGenre>> getSeriesGenresAsync(CancellationToken cancellationToken = default)
    {
        TmdbGenreResponse response = await getAsync<TmdbGenreResponse>(
            "genre/tv/list?language=en-US", cancellationToken);
        return response.genres ?? new List<TmdbGenre>();
    }

    public async Task<TmdbMovieDetails> getMovieDetailsAsync(int movieId, CancellationToken cancellationToken = default)
    {
        validateId(movieId);
        return await getAsync<TmdbMovieDetails>($"movie/{movieId}?language=en-US", cancellationToken);
    }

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

    private static IReadOnlyCollection<int> effectiveGenre(IReadOnlyCollection<int> genreId, TmdbDiscoveryFilters? filters)
    {
        // 16 is TMDB's Animation genre, used as an approximation for anime.
        if (genreId.Count == 0 && filters?.matchKind == "anime") return new[] { 16 };
        return genreId;
    }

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
                                       // throw new InvalidDataException("TMDB has no actor or actress called '" + name + "'." + suggestion +
                    throw new ArgumentException("TMDB has no actor or actress called '" + name + "'." + suggestion +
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

    private sealed class TmdbCastCredits
    {
        public TmdbCastCredits() { }
        public List<TmdbSeriesSummary> cast { get; set; } = new();
    }

    private sealed class TmdbNamedMatch
    {
        public TmdbNamedMatch() { }
        public int id { get; set; }
        public string? name { get; set; }
        public string? title { get; set; }   // movies have a title instead of a name
    }

    private sealed class TmdbCollectionMatch
    {
        public TmdbCollectionMatch() { }
        public int id { get; set; }
        public List<TmdbMovieSummary> parts { get; set; } = new();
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

    private static readonly TmdbTokenValidationResult rejectedResult = new(TmdbTokenStatus.invalid,
        "TMDB rejected the configured access token. Further requests have been stopped. Check your API Read Access Token.",
        HttpStatusCode.Unauthorized);

    private static TmdbTokenValidationResult rejectedTokenResult()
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
            throw new TmdbTokenValidationException(rejectedTokenResult());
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
