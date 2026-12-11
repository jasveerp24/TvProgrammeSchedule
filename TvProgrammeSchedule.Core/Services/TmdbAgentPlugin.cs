using System.Collections.Concurrent;
using System.ComponentModel;
using Microsoft.SemanticKernel;
using TvProgrammeSchedule.Core.Api;

namespace TvProgrammeSchedule.Core.Services;

// The agent's two tools. count_available asks TMDB ;extends
// propose_import. Keep the names, parameters and descriptions stable.
public class TmdbAgentPlugin
{
    // 3 pages of 20 titles: enough for an estimate at 1 request per page.
    private const int pagesToCheck = 3;

    // The most languages one search may use.
    private const int maximumLanguages = 5;

    // The most seasons one named series may ask for.
    private const int maximumSeasons = 20;

    // The most separate movie groups one proposal may have.
    private const int maximumMoviePicks = 5;

    // The administrator's form.
    private readonly AgentImportRequest request;

    // The TMDB client used to count titles.
    private readonly TmdbApiClient apiClient;

    // The TMDB IDs of the movies already in the database, so they are not counted as new.
    private readonly HashSet<int> existingMovieIds;

    // The TMDB IDs of the series already in the database, so they are not counted as new.
    private readonly HashSet<int> existingSeriesIds;

    // Per content type, match type and phrase: the matches count_available checked; and per type, whether one was tried.
    // Thread-safe dictionaries, because the AI may run several tool calls at once.
    private readonly ConcurrentDictionary<string, CheckedMatch> verifiedMatches = new();
    
    private readonly ConcurrentDictionary<string, bool> attemptedMatches = new();

    // The settings of a match that count_available has already checked, and how many new titles it found.
    private sealed record CheckedMatch(string kind, string text, double rating, int votes, string language, int newCount);

    // Creates the plugin. Throws an exception when any of the four values is missing.
    public TmdbAgentPlugin(AgentImportRequest request, TmdbApiClient apiClient,
        HashSet<int> existingMovieIds, HashSet<int> existingSeriesIds)
    {
        this.request = request ?? throw new ArgumentNullException(nameof(request));
        this.apiClient = apiClient ?? throw new ArgumentNullException(nameof(apiClient));
        this.existingMovieIds = existingMovieIds ?? throw new ArgumentNullException(nameof(existingMovieIds));
        this.existingSeriesIds = existingSeriesIds ?? throw new ArgumentNullException(nameof(existingSeriesIds));
    }

    // The proposal the AI recorded with propose_import. Null until it calls that tool.
    public AgentImportProposal? proposal { get; private set; }

    // Tool for the AI: counts the TMDB titles that match the filters and how many of them are not yet in our
    // database.
    [KernelFunction("count_available")]
    [Description("Counts TMDB titles that match the filters, and how many of them " +
        "are not yet in our database.")]
    public async Task<string> countAvailableAsync(
        [Description("Either 'movie' or 'tv'")] string type,
        [Description("First release year")] int yearFrom,
        [Description("Last release year")] int yearTo,
        [Description("Minimum TMDB rating from 0 to 10, or 0 for none")]
        double minimumRating,
        [Description("Minimum number of TMDB votes, or 0 for none")] int minimumVotes,
        [Description("Original language codes separated by commas, such as 'en' or 'ja,ko' (any of them), or empty for any")]
        string language,
        CancellationToken cancellationToken = default,
        [Description("Optional match type: title, cast, keyword, collection, company, network, anime or family; empty for none")] string matchKind = "",
        [Description("Exact phrase from the instructions to match; Netflix for network, anime for anime, family-friendly for family; for cast the names joined by ', ' (all of them) or ' | ' (any of them)")] string matchText = "")
    {
        string? problem = checkFilters(minimumRating, minimumVotes, language);
        if (problem == null)
        {
            problem = checkSearch(type, yearFrom, yearTo);
        }
        if (problem != null)
        {
            return "Rejected: " + problem;
        }

        if (!string.IsNullOrEmpty(matchKind) || !string.IsNullOrEmpty(matchText))
        {
            attemptedMatches[type] = true;
            verifiedMatches.TryRemove(matchKey(type, matchKind, matchText), out _);
            if (yearFrom != request.yearFrom || yearTo != request.yearTo)
                return "Rejected: advanced matching must use the form's year range.";
        }
        // The form's ticked genres always apply; Gemini cannot change them.
        IReadOnlyCollection<int> genreId = formGenres(type);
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

        // Each language is counted separately and the counts are added up.
        foreach (TmdbDiscoveryFilters part in filters.byLanguage())
        {
            int partTotal = 0;
            for (int page = 1; page <= pagesToCheck; page++)
            {
                List<int> ids = new List<int>();
                int totalPages;
                if (type == "movie")
                {
                    TmdbDiscoveryPage<TmdbMovieSummary> result = await apiClient.discoverMoviesAsync(
                        firstDate, lastDate, page, genreId, cancellationToken, part);
                    partTotal = result.totalResults;
                    totalPages = result.totalPages;
                    foreach (TmdbMovieSummary movie in result.results)
                    {
                        ids.Add(movie.id);
                    }
                }
                else
                {
                    TmdbDiscoveryPage<TmdbSeriesSummary> result = await apiClient.discoverSeriesAsync(
                        firstDate, lastDate, page, genreId, cancellationToken, part);
                    partTotal = result.totalResults;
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
            total += partTotal;
        }

        if (filters.hasMatch)
        {
            verifiedMatches[matchKey(type, matchKind, matchText)] = new CheckedMatch(matchKind, matchText, minimumRating, minimumVotes, language, newCount);
            if (checkedCount == 0)
                return "Not found: " + await explainNoMatchAsync(type, matchKind, matchText, yearFrom, yearTo, cancellationToken);
            if (newCount == 0)
                return $"Not found: all {checkedCount} matching titles sampled are already in the catalogue.";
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

    // Tool for the AI: checks the proposal against the form and what count_available found, then records it. Nothing
    // is saved to the database.
    [KernelFunction("propose_import")]
    [Description("Proposes an import within the administrator's criteria. " +
        "It never writes to the database.")]
    public async Task<string> proposeImportAsync(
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
        [Description("Match type used in the movie availability check (and for series too when seriesMatchKind is empty)")] string matchKind = "",
        [Description("Match phrase used in the movie availability check (and for series too when seriesMatchKind is empty)")] string matchText = "",
        [Description("The seasons the description asks for (season 1 of Loki means [1]; seasons 2 to 4 means [2,3,4]), or empty for any")] int[]? seasonNumbers = null,
        [Description("Series match type when series need a different match from movies; 'none' when only movies have a match; empty to share the movie match")] string seriesMatchKind = "",
        [Description("Series match phrase used in the series availability check, when seriesMatchKind is set")] string seriesMatchText = "",
        [Description("Named series, each with its own seasons, exact episodes and episode count; when given they replace the series match and seriesCount must equal their number")] SeriesPick[]? seriesPicks = null,
        [Description("Groups of movies, each with its own checked match and count (all Deadpool movies and 2 Tom Holland movies); when given matchKind stays empty and movieCount must equal their total")] MoviePick[]? moviePicks = null,
        CancellationToken cancellationToken = default)
    {
        if (movieCount < 0 || movieCount > request.movieCount ||
            seriesCount < 0 || seriesCount > request.seriesCount)
        {
            return "Rejected: a count is above the administrator's number.";
        }
        string? problem = checkFilters(minimumRating, minimumVotes, language);
        if (problem != null)
        {
            return "Rejected: " + problem;
        }
        List<int> seasons = (seasonNumbers ?? Array.Empty<int>()).Distinct().OrderBy(number => number).ToList();
        if (seasons.Any(number => number < 1 || number > 999) || seasons.Count > maximumSeasons ||
            (seasons.Count > 0 && seriesCount == 0))
        {
            return $"Rejected: seasons need at least one series, at most {maximumSeasons} of them, each from 1 to 999.";
        }

        if (matchKind == null || matchText == null || seriesMatchKind == null || seriesMatchText == null)
            return "Rejected: match criteria cannot be null.";
        List<MoviePick> movieGroups = (moviePicks ?? Array.Empty<MoviePick>()).ToList();
        if (movieGroups.Count > 0)
        {
            string? groupProblem = checkMoviePicks(movieGroups, movieCount, matchKind, minimumRating, minimumVotes, language);
            if (groupProblem != null) return "Rejected: " + groupProblem;
        }
        List<SeriesPick> picks = (seriesPicks ?? Array.Empty<SeriesPick>()).ToList();
        if (picks.Count > 0)
        {
            string? pickProblem = checkPicks(picks, seriesCount);
            if (pickProblem == null) pickProblem = await findMissingSeriesAsync(picks, cancellationToken);
            if (pickProblem != null) return "Rejected: " + pickProblem;
            // The picks name the series, so no series match is searched.
            seriesMatchKind = "none";
            seriesMatchText = "";
            seasons = new List<int>();
        }
        // Movies and series may each have their own match (Deadpool movies and Naruto episodes).
        string seriesKind = matchKind;
        string seriesText = matchText;
        if (seriesMatchKind.Length != 0)
        {
            seriesKind = seriesMatchKind;
            seriesText = seriesMatchText;
            if (seriesMatchKind == "none")
            {
                seriesKind = "";
                seriesText = "";
            }
        }
        bool anyMatch = matchKind.Length != 0 || matchText.Length != 0 || seriesKind.Length != 0 || seriesText.Length != 0;
        if (anyMatch && movieCount == 0 && seriesCount == 0)
            return "Rejected: nothing would be imported. Do not call propose_import again; tell the administrator what was not found.";
        int movieGroupTotal = movieGroups.Sum(group => group.movieCount);
        string? matchProblem = checkProposedMatch("movie", movieCount - movieGroupTotal, matchKind, matchText, minimumRating, minimumVotes, language);
        if (matchProblem == null)
            matchProblem = checkProposedMatch("tv", seriesCount - picks.Count, seriesKind, seriesText, minimumRating, minimumVotes, language);
        if (matchProblem != null) return "Rejected: " + matchProblem;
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
            seriesMatchKind = seriesMatchKind,
            seriesMatchText = seriesMatchText,
            seasonNumbers = seasons,
            seriesPicks = picks,
            moviePicks = movieGroups,
            suggestedYearFrom = suggestedYearFrom,
            suggestedYearTo = suggestedYearTo
        };
        return "Proposal recorded for administrator approval.";
    }

    // Returns null when every movie group was checked and they add up to movieCount, otherwise the reason for Gemini.
    private string? checkMoviePicks(List<MoviePick> groups, int movieCount, string matchKind, double rating, int votes, string language)
    {
        if (matchKind.Length != 0)
            return "use either matchKind or moviePicks for movies, not both.";
        if (groups.Count > maximumMoviePicks || groups.Any(group => group == null))
            return $"give at most {maximumMoviePicks} movie picks.";
        if (groups.Any(group => group.movieCount < 1) || groups.Sum(group => group.movieCount) != movieCount)
            return "each movie pick needs at least 1 movie, and movieCount must equal their total.";
        foreach (MoviePick group in groups)
        {
            group.matchKind = (group.matchKind ?? "").Trim();
            group.matchText = (group.matchText ?? "").Trim();
            if (group.matchKind.Length == 0)
                return "each movie pick needs a match type.";
            string? problem = checkMatch(group.matchKind, group.matchText, "movie", formGenres("movie"));
            if (problem != null) return problem;
            if (!wasMatchChecked("movie", group.matchKind, group.matchText, rating, votes, language, group.movieCount))
                return $"the movie pick {group.matchKind} '{group.matchText}' was not checked with count_available " +
                    "using the same filters, or has fewer new titles than its count.";
        }
        if (groups.Select(group => matchKey("movie", group.matchKind, group.matchText)).Distinct().Count() != groups.Count)
            return "each movie pick must be a different match.";
        return null;
    }

    // Why a checked match found no titles: a name TMDB does not have (with the closest spelling),
    // a movie outside the form's years, or the form's other filters.
    private async Task<string> explainNoMatchAsync(string type, string kind, string text, int yearFrom, int yearTo, CancellationToken cancellationToken)
    {
        string what = "series";
        if (type == "movie") what = "movie";
        string filtersNote = $" in {yearFrom}-{yearTo} that fits the form's genres, rating and language.";
        if (kind == "cast") return $"TMDB has no {what} with {text}" + filtersNote;
        if (kind != "title") return $"TMDB has no {what} for {kind} '{text}'" + filtersNote;
        foreach (string name in TmdbMatchCriteria.titleNames(text))
        {
            List<string?> dates;
            if (type == "movie")
            {
                dates = (await apiClient.searchMoviesAsync(name, cancellationToken)).results
                    .Where(item => TmdbMatchCriteria.hasWords(item.title, name) || TmdbMatchCriteria.hasWords(item.originalTitle, name))
                    .Select(item => item.releaseDate).ToList();
            }
            else
            {
                dates = (await apiClient.searchSeriesAsync(name, cancellationToken)).results
                    .Where(item => TmdbMatchCriteria.hasWords(item.name, name) || TmdbMatchCriteria.hasWords(item.originalName, name))
                    .Select(item => item.firstAirDate).ToList();
            }
            if (dates.Count == 0)
                return $"TMDB has no {what} called '{name}'." + await suggestionAsync(type, name, cancellationToken) +
                    " Check the spelling, or leave it out.";
            List<string> years = dates.Where(date => date != null && date.Length >= 4).Select(date => date!.Substring(0, 4))
                .Distinct().OrderBy(year => year).ToList();
            if (type == "movie" && years.Count > 0 && years.All(year => int.Parse(year) < yearFrom || int.Parse(year) > yearTo))
                return $"'{name}' is on TMDB ({string.Join(", ", years)}) but not in {yearFrom}-{yearTo}. Widen the years to include it.";
        }
        return $"TMDB has '{text}' but no {what}" + filtersNote;
    }

    // Returns " Did you mean 'X'?" for the closest TMDB name, or empty text when there is none.
    private async Task<string> suggestionAsync(string kind, string name, CancellationToken cancellationToken)
    {
        string? closest = await apiClient.suggestNameAsync(kind, name, cancellationToken);
        if (closest == null) return "";
        return " Did you mean '" + closest + "'?";
    }

    // Returns null when TMDB has a series for every pick, otherwise which one it does not have.
    private async Task<string?> findMissingSeriesAsync(List<SeriesPick> picks, CancellationToken cancellationToken)
    {
        foreach (SeriesPick pick in picks)
        {
            TmdbDiscoveryPage<TmdbSeriesSummary> found = await apiClient.searchSeriesAsync(pick.title, cancellationToken);
            if (!found.results.Any(item => TmdbMatchCriteria.hasWords(item.name, pick.title) || TmdbMatchCriteria.hasWords(item.originalName, pick.title)))
                return $"TMDB has no series called '{pick.title}'." + await suggestionAsync("tv", pick.title, cancellationToken) +
                    " Check the spelling, or leave it out and propose the rest.";
        }
        return null;
    }

    // Returns null when the picks fit the form, otherwise the reason for Gemini.
    private string? checkPicks(List<SeriesPick> picks, int seriesCount)
    {
        if (picks.Count != seriesCount)
            return "seriesCount must equal the number of seriesPicks.";
        string instructions = TmdbMatchCriteria.normalise(request.description);
        foreach (SeriesPick pick in picks)
        {
            if (pick == null || string.IsNullOrWhiteSpace(pick.title) || pick.seasonNumbers == null || pick.episodeNumbers == null)
                return "each pick needs a title.";
            if (!instructions.Contains(TmdbMatchCriteria.normalise(pick.title), StringComparison.Ordinal))
                return $"the pick title '{pick.title}' must occur in the administrator's instructions.";
            pick.seasonNumbers = pick.seasonNumbers.Distinct().OrderBy(number => number).ToList();
            pick.episodeNumbers = pick.episodeNumbers.Distinct().OrderBy(number => number).ToList();
            if (pick.seasonNumbers.Any(number => number < 1 || number > 999) || pick.seasonNumbers.Count > maximumSeasons)
                return $"each pick has at most {maximumSeasons} seasons, each from 1 to 999.";
            if (pick.episodeNumbers.Count > 0)
            {
                if (pick.seasonNumbers.Count != 1 || pick.episodeNumbers.Any(number => number < 1 || number > 9999))
                    return "exact episode numbers need exactly one season, and each number from 1.";
                // The exact episodes are the count.
                pick.episodeCount = pick.episodeNumbers.Count;
            }
            if (pick.episodeCount < 1 || pick.episodeCount > request.episodesPerSeries)
                return $"each pick has from 1 to {request.episodesPerSeries} episodes (the form's episodes per series).";
        }
        return null;
    }

    // Returns an error message when the proposed match was not checked first, or null when it is fine.
    private string? checkProposedMatch(string type, int count, string kind, string text, double rating, int votes, string language)
    {
        if (count == 0) return null;
        string name = "series";
        if (type == "movie") name = "movie";
        if (kind.Length != 0 || text.Length != 0)
        {
            if (!wasMatchChecked(type, kind, text, rating, votes, language, count))
                return name + " match was not successfully checked with the same filters and sufficient sampled titles.";
            return null;
        }
        if (attemptedMatches.ContainsKey(type))
            return "an attempted " + name + " match cannot be silently removed. Adjust the instructions and run again.";
        return null;
    }

    // Returns true when the same match, with the same filters, was already checked and found enough new titles.
    private bool wasMatchChecked(string type, string kind, string text, double rating, int votes, string language, int requested)
    {
        if (!verifiedMatches.TryGetValue(matchKey(type, kind, text), out CheckedMatch? match))
        {
            return false;
        }

        bool sameFilters = match.kind == kind && match.text == text && match.rating == rating &&
            match.votes == votes && match.language == language;
        return sameFilters && match.newCount >= requested;
    }

    // Builds the key used to store a checked match: the type, match kind and match text joined together.
    private static string matchKey(string type, string? kind, string? text)
    {
        return type + "|" + kind + "|" + text;
    }

    // Returns the genre IDs from the form for movies or for series.
    private IReadOnlyCollection<int> formGenres(string type)
    {
        if (type == "movie")
        {
            return request.movieGenreIds;
        }
        return request.seriesGenreIds;
    }

    // Returns an error message when the match type or text is not valid for these genres, or null when it is fine.
    private string? checkMatch(string kind, string text, string type, IReadOnlyCollection<int> genreId)
    {
        string? problem = TmdbMatchCriteria.validate(kind, text, type, genreId);
        if (problem != null) return problem;
        string instructions = TmdbMatchCriteria.normalise(request.description);
        // Actors are joined with ',' or '|' here but with 'and'/'or' in the instructions, so each name is checked.
        List<string> phrases = new List<string> { text };
        if (kind == "cast") phrases = TmdbMatchCriteria.castNames(text).names;
        if (kind == "title") phrases = TmdbMatchCriteria.titleNames(text);
        string? missing = phrases.FirstOrDefault(phrase => !instructions.Contains(TmdbMatchCriteria.normalise(phrase), StringComparison.Ordinal));
        if (kind.Length > 0 && missing != null)
            return "The match phrase must occur in the administrator's instructions: '" + missing + "' is not in the description.";
        return null;
    }

    // Returns null when the search matches the form, otherwise the reason for Gemini.
    private string? checkSearch(string type, int yearFrom, int yearTo)
    {
        bool inForm = (type == "movie" && request.contentType != "tv") ||
            (type == "tv" && request.contentType != "movie");
        if (!inForm)
        {
            return "type must be 'movie' or 'tv' and be part of the form.";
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
        if (language == null)
        {
            return "language must be two-letter lowercase codes such as 'en' or 'ja,ko'.";
        }
        string[] codes = language.Split(',', StringSplitOptions.TrimEntries);
        if (language.Length != 0 && (codes.Length > maximumLanguages || codes.Distinct().Count() != codes.Length ||
            codes.Any(code => code.Length != 2 || !char.IsAsciiLetterLower(code[0]) || !char.IsAsciiLetterLower(code[1]))))
        {
            return $"language must be up to {maximumLanguages} different two-letter lowercase codes such as 'en' or 'ja,ko'.";
        }
        return null;
    }
}
