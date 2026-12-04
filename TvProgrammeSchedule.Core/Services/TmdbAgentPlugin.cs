using System.ComponentModel;
using Microsoft.SemanticKernel;

namespace TvProgrammeSchedule.Core.Services;

// The agent's two tools. Step 5 dummy: count_available returns fixed numbers;
// step 11 replaces its body and step 12 extends propose_import. Keep the names,
// parameters and descriptions stable.
public class TmdbAgentPlugin
{
    private readonly agentImportRequest request;

    public TmdbAgentPlugin(agentImportRequest request)
    {
        this.request = request ?? throw new ArgumentNullException(nameof(request));
    }

    public agentImportProposal? proposal { get; private set; }

    [KernelFunction("count_available")]
    [Description("Counts TMDB titles that match the filters, and how many of them " +
        "are not yet in our database.")]
    public Task<string> countAvailableAsync(
        [Description("Either 'movie' or 'tv'")] string type,
        [Description("First release year")] int yearFrom,
        [Description("Last release year")] int yearTo,
        [Description("TMDB genre ID from the form, or 0 for all genres")] int genreId,
        [Description("Minimum TMDB rating from 0 to 10, or 0 for none")]
        double minimumRating,
        [Description("Minimum number of TMDB votes, or 0 for none")] int minimumVotes,
        [Description("Two-letter language code such as 'en', or empty for any")]
        string language)
    {
        string? problem = checkFilters(minimumRating, minimumVotes, language);
        if (problem != null)
        {
            return Task.FromResult("Rejected: " + problem);
        }
        // Dummy result for step 5; step 11 replaces it with real calls.
        return Task.FromResult("38 titles match; 26 are not yet in our database.");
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