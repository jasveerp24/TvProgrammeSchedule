using System.Collections.Concurrent;
using System.ComponentModel;
using Microsoft.SemanticKernel;
using TvProgrammeSchedule.Core.Api;

namespace TvProgrammeSchedule.Core.Services;

// The agent's two tools. count_available asks TMDB (step 11); step 12 extends
// propose_import. Keep the names, parameters and descriptions stable.
public class TmdbAgentPlugin
{
    // 3 pages of 20 titles: enough for an estimate at 1 request per page.
    private const int pagesToCheck = 3;

    private readonly AgentImportRequest request;
    private readonly TmdbApiClient apiClient;
    private readonly HashSet<int> existingMovieIds;
    private readonly HashSet<int> existingSeriesIds;
    // Per content type ('movie' or 'tv'): the last match count_available checked, and whether one was tried.
    private readonly ConcurrentDictionary<string, CheckedMatch> verifiedMatches = new();
    private readonly ConcurrentDictionary<string, bool> attemptedMatches = new();

    private sealed record CheckedMatch(string kind, string text, double rating, int votes, string language, int newCount);

    public TmdbAgentPlugin(AgentImportRequest request, TmdbApiClient apiClient,
        HashSet<int> existingMovieIds, HashSet<int> existingSeriesIds)
    {
        this.request = request ?? throw new ArgumentNullException(nameof(request));
        this.apiClient = apiClient ?? throw new ArgumentNullException(nameof(apiClient));
        this.existingMovieIds = existingMovieIds ?? throw new ArgumentNullException(nameof(existingMovieIds));
        this.existingSeriesIds = existingSeriesIds ?? throw new ArgumentNullException(nameof(existingSeriesIds));
    }

    public AgentImportProposal? proposal { get; private set; }

    [KernelFunction("count_available")]
    [Description("Counts TMDB titles that match the filters, and how many of them " +
        "are not yet in our database.")]
    public async Task<string> countAvailableAsync(
        [Description("Either 'movie' or 'tv'")] string type,
        [Description("First release year")] int yearFrom,
        [Description("Last release year")] int yearTo,
        [Description("TMDB genre ID from the form, or 0 for all genres")] int genreId,
        [Description("Minimum TMDB rating from 0 to 10, or 0 for none")]
        double minimumRating,
        [Description("Minimum number of TMDB votes, or 0 for none")] int minimumVotes,
        [Description("Two-letter language code such as 'en', or empty for any")]
        string language,
        CancellationToken cancellationToken = default,
        [Description("Optional match type: title, keyword, collection, company, network, anime or family; empty for none")] string matchKind = "",
        [Description("Exact phrase from the instructions to match; Netflix for network, anime for anime, family-friendly for family")] string matchText = "")
    {
        string? problem = checkFilters(minimumRating, minimumVotes, language);
        if (problem == null)
        {
            problem = checkSearch(type, yearFrom, yearTo, genreId);
        }
        if (problem != null)
        {
            return "Rejected: " + problem;
        }

        if (!string.IsNullOrEmpty(matchKind) || !string.IsNullOrEmpty(matchText))
        {
            attemptedMatches[type] = true;
            verifiedMatches.TryRemove(type, out _);
            if (yearFrom != request.yearFrom || yearTo != request.yearTo)
                return "Rejected: advanced matching must use the form's year range.";
        }
        problem = checkMatch(matchKind, matchText, type, genreId);
        if (problem != null) return "Rejected: " + problem;
        TmdbDiscoveryFilters filters = new TmdbDiscoveryFilters
        {
            minimumRating = minimumRating,
            minimumVotes = minimumVotes,
            language = language,
            matchKind = matchKind,
            matchText = matchText
        };
        DateOnly firstDate = new DateOnly(yearFrom, 1, 1);
        DateOnly lastDate = new DateOnly(yearTo, 12, 31);
        if (filters.hasMatch)
        {
            try
            {
                await apiClient.resolveMatchAsync(filters, type, genreId, cancellationToken);
            }
            catch (InvalidDataException error)
            {
                return "Rejected: " + error.Message;
            }
        }
        int total = 0;
        int checkedCount = 0;
        int newCount = 0;
        HashSet<int> sampledIds = new();

        for (int page = 1; page <= pagesToCheck; page++)
        {
            List<int> ids = new List<int>();
            int totalPages;
            if (type == "movie")
            {
                TmdbDiscoveryPage<TmdbMovieSummary> result = await apiClient.discoverMoviesAsync(
                    firstDate, lastDate, page, genreId, cancellationToken, filters);
                total = result.totalResults;
                totalPages = result.totalPages;
                foreach (TmdbMovieSummary movie in result.results)
                {
                    ids.Add(movie.id);
                }
            }
            else
            {
                TmdbDiscoveryPage<TmdbSeriesSummary> result = await apiClient.discoverSeriesAsync(
                    firstDate, lastDate, page, genreId, cancellationToken, filters);
                total = result.totalResults;
                totalPages = result.totalPages;
                foreach (TmdbSeriesSummary series in result.results)
                {
                    ids.Add(series.id);
                }
            }

            foreach (int id in ids)
            {
                if (filters.hasMatch && !sampledIds.Add(id)) continue;
                checkedCount++;
                if ((type == "movie" && !existingMovieIds.Contains(id)) ||
                    (type == "tv" && !existingSeriesIds.Contains(id)))
                {
                    newCount++;
                }
            }
            if (page >= totalPages)
            {
                break;
            }
        }

        if (filters.hasMatch)
        {
            verifiedMatches[type] = new CheckedMatch(matchKind, matchText, minimumRating, minimumVotes, language, newCount);
            return $"Sampled up to {pagesToCheck} pages: {newCount} new matching titles, {checkedCount} matching titles checked. This is a lower bound, not a full availability count.";
        }
        if (checkedCount >= total)
        {
            return $"{total} titles match; {newCount} are not yet in our database.";
        }
        int estimate = (int)Math.Round((double)total * newCount / checkedCount);
        return $"{total} titles match. {newCount} of the first {checkedCount} are not yet " +
            $"in our database, so about {estimate} are new.";
    }

    [KernelFunction("propose_import")]
    [Description("Proposes an import within the administrator's criteria. " +
        "It never writes to the database.")]
    public Task<string> proposeImportAsync(
        [Description("Movies to import, from 0 up to the administrator's number")]
        int movieCount,
        [Description("Series to import, from 0 up to the administrator's number")]
        int seriesCount,
        [Description("Minimum rating understood from the description, or 0")]
        double minimumRating = 0,
        [Description("Minimum votes understood from the description, or 0")]
        int minimumVotes = 0,
        [Description("Language code understood from the description, or empty")]
        string language = "",
        [Description("Parts of the description that no filter supports, or empty")]
        string notApplied = "",
        [Description("Suggested first year if too few titles were found, or 0")]
        int suggestedYearFrom = 0,
        [Description("Suggested last year if too few titles were found, or 0")]
        int suggestedYearTo = 0,
        [Description("Same optional match type used for the availability checks")] string matchKind = "",
        [Description("Same exact match phrase used for the availability checks")] string matchText = "")
    {
        if (movieCount < 0 || movieCount > request.movieCount ||
            seriesCount < 0 || seriesCount > request.seriesCount)
        {
            return Task.FromResult(
                "Rejected: a count is above the administrator's number.");
        }
        string? problem = checkFilters(minimumRating, minimumVotes, language);
        if (problem != null)
        {
            return Task.FromResult("Rejected: " + problem);
        }

        if (matchKind == null || matchText == null) return Task.FromResult("Rejected: match criteria cannot be null.");
        if (matchKind.Length != 0 || matchText.Length != 0)
        {
            if (movieCount == 0 && seriesCount == 0)
                return Task.FromResult("Rejected: no matching titles were proposed. Adjust the criteria.");
            if (movieCount > 0 && !wasMatchChecked("movie", matchKind, matchText, minimumRating, minimumVotes, language, movieCount))
                return Task.FromResult("Rejected: movie match was not successfully checked with the same filters and sufficient sampled titles.");
            if (seriesCount > 0 && !wasMatchChecked("tv", matchKind, matchText, minimumRating, minimumVotes, language, seriesCount))
                return Task.FromResult("Rejected: series match was not successfully checked with the same filters and sufficient sampled titles.");
        }
        else if ((movieCount > 0 && attemptedMatches.ContainsKey("movie")) ||
            (seriesCount > 0 && attemptedMatches.ContainsKey("tv")))
        {
            return Task.FromResult("Rejected: an attempted match cannot be silently removed. Adjust the instructions and run again.");
        }
        proposal = new AgentImportProposal
        {
            movieCount = movieCount,
            seriesCount = seriesCount,
            minimumRating = minimumRating,
            minimumVotes = minimumVotes,
            language = language,
            notApplied = notApplied,
            matchKind = matchKind,
            matchText = matchText,
            suggestedYearFrom = suggestedYearFrom,
            suggestedYearTo = suggestedYearTo
        };
        return Task.FromResult("Proposal recorded for administrator approval.");
    }

    private bool wasMatchChecked(string type, string kind, string text, double rating, int votes, string language, int requested)
    {
        if (!verifiedMatches.TryGetValue(type, out CheckedMatch? match))
        {
            return false;
        }

        bool sameFilters = match.kind == kind && match.text == text && match.rating == rating &&
            match.votes == votes && match.language == language;
        return sameFilters && match.newCount >= requested;
    }

    private string? checkMatch(string kind, string text, string type, int genreId)
    {
        string? problem = TmdbMatchCriteria.validate(kind, text, type, genreId);
        if (problem != null) return problem;
        string instructions = TmdbMatchCriteria.normalise(request.description);
        if (kind.Length > 0 && !instructions.Contains(TmdbMatchCriteria.normalise(text), StringComparison.Ordinal))
            return "The match phrase must occur in the administrator's instructions.";
        return null;
    }

    // Returns null when the search matches the form, otherwise the reason for Gemini.
    private string? checkSearch(string type, int yearFrom, int yearTo, int genreId)
    {
        int formGenreId;
        if (type == "movie" && request.contentType != "tv")
        {
            formGenreId = request.movieGenreId;
        }
        else if (type == "tv" && request.contentType != "movie")
        {
            formGenreId = request.seriesGenreId;
        }
        else
        {
            return "type must be 'movie' or 'tv' and be part of the form.";
        }
        if (genreId != formGenreId)
        {
            return $"genreId must be {formGenreId}, the genre chosen in the form.";
        }
        int firstYear = TmdbDateLimits.firstDate.Year;
        int lastYear = TmdbDateLimits.lastDate.Year;
        if (yearFrom < firstYear || yearTo > lastYear || yearFrom > yearTo)
        {
            return $"years must be between {firstYear} and {lastYear}, with yearFrom no later than yearTo.";
        }
        return null;
    }

    // Returns null when the filters are valid, otherwise the reason for Gemini.
    private static string? checkFilters(double minimumRating, int minimumVotes,
        string language)
    {
        if (!double.IsFinite(minimumRating) || minimumRating < 0 || minimumRating > 10)
        {
            return "minimum rating must be between 0 and 10.";
        }
        if (minimumVotes < 0)
        {
            return "minimum votes cannot be negative.";
        }
        if (language == null || (language.Length != 0 && (language.Length != 2 ||
            !char.IsAsciiLetterLower(language[0]) || !char.IsAsciiLetterLower(language[1]))))
        {
            return "language must be a two-letter lowercase code such as 'en'.";
        }
        return null;
    }
}