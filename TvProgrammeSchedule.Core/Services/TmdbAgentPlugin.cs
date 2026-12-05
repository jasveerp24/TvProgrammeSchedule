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

    private readonly agentImportRequest request;
    private readonly TmdbApiClient apiClient;
    private readonly HashSet<int> existingMovieIds;
    private readonly HashSet<int> existingSeriesIds;

    public TmdbAgentPlugin(agentImportRequest request, TmdbApiClient apiClient,
        HashSet<int> existingMovieIds, HashSet<int> existingSeriesIds)
    {
        this.request = request ?? throw new ArgumentNullException(nameof(request));
        this.apiClient = apiClient ?? throw new ArgumentNullException(nameof(apiClient));
        this.existingMovieIds = existingMovieIds ?? throw new ArgumentNullException(nameof(existingMovieIds));
        this.existingSeriesIds = existingSeriesIds ?? throw new ArgumentNullException(nameof(existingSeriesIds));
    }

    public agentImportProposal? proposal { get; private set; }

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
        CancellationToken cancellationToken = default)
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

        tmdbDiscoveryFilters filters = new tmdbDiscoveryFilters
        {
            minimumRating = minimumRating,
            minimumVotes = minimumVotes,
            language = language
        };
        DateOnly firstDate = new DateOnly(yearFrom, 1, 1);
        DateOnly lastDate = new DateOnly(yearTo, 12, 31);
        int total = 0;
        int checkedCount = 0;
        int newCount = 0;

        for (int page = 1; page <= pagesToCheck; page++)
        {
            List<int> ids = new List<int>();
            int totalPages;
            if (type == "movie")
            {
                tmdbDiscoveryPage<tmdbMovieSummary> result = await apiClient.discoverMoviesAsync(
                    firstDate, lastDate, page, genreId, cancellationToken, filters);
                total = result.totalResults;
                totalPages = result.totalPages;
                foreach (tmdbMovieSummary movie in result.results)
                {
                    ids.Add(movie.id);
                }
            }
            else
            {
                tmdbDiscoveryPage<tmdbSeriesSummary> result = await apiClient.discoverSeriesAsync(
                    firstDate, lastDate, page, genreId, cancellationToken, filters);
                total = result.totalResults;
                totalPages = result.totalPages;
                foreach (tmdbSeriesSummary series in result.results)
                {
                    ids.Add(series.id);
                }
            }

            foreach (int id in ids)
            {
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
        int suggestedYearTo = 0)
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

        proposal = new agentImportProposal
        {
            movieCount = movieCount,
            seriesCount = seriesCount,
            minimumRating = minimumRating,
            minimumVotes = minimumVotes,
            language = language,
            notApplied = notApplied,
            suggestedYearFrom = suggestedYearFrom,
            suggestedYearTo = suggestedYearTo
        };
        return Task.FromResult("Proposal recorded for administrator approval.");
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
        int firstYear = tmdbDateLimits.firstDate.Year;
        int lastYear = tmdbDateLimits.lastDate.Year;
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
        if (minimumRating < 0 || minimumRating > 10)
        {
            return "minimum rating must be between 0 and 10.";
        }
        if (minimumVotes < 0)
        {
            return "minimum votes cannot be negative.";
        }
        if (language.Length != 0 && (language.Length != 2 ||
            !char.IsAsciiLetterLower(language[0]) || !char.IsAsciiLetterLower(language[1])))
        {
            return "language must be a two-letter lowercase code such as 'en'.";
        }
        return null;
    }
}