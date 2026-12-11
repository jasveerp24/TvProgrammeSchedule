using System.ComponentModel;
using System.Text;
using Microsoft.SemanticKernel;
using TvProgrammeSchedule.Core.Api;

namespace TvProgrammeSchedule.Core.Services;

// The tools Gemini gets when it turns "What do you wish to import?" into the form.
// lookup_title only reads TMDB's title search; fill_form checks and records the values.
// Nothing is written to the database.
public sealed class AgentFormFillPlugin
{
    // The form values as they are now. Fields the AI does not change keep these values.
    private readonly AgentImportRequest current;

    // The movie genre IDs the form offers, used to reject a genre that does not exist.
    private readonly HashSet<int> movieGenres;

    // The series genre IDs the form offers, used to reject a genre that does not exist.
    private readonly HashSet<int> seriesGenres;

    // The TMDB client used to look up titles and people. Null when no lookups are allowed.
    private readonly TmdbApiClient? titles;
    
    // The most results one lookup returns to the AI.
    private const int maximumLookupResults = 3;

    // The form values the AI chose. Null until it calls fill_form.
    public AgentImportRequest? filled { get; private set; }

    // Creates the plugin with the current form, the genre IDs the form offers and an optional TMDB client.
    public AgentFormFillPlugin(AgentImportRequest current, IEnumerable<int> movieGenreIds, IEnumerable<int> seriesGenreIds,
        TmdbApiClient? titles = null)
    {
        this.titles = titles;
        this.current = current ?? throw new ArgumentNullException(nameof(current));
        movieGenres = new HashSet<int>(movieGenreIds);
        seriesGenres = new HashSet<int>(seriesGenreIds);
    }

    // Tool for the AI: looks up a title on TMDB and returns its years and, for a series, its seasons and episode
    // counts.
    [KernelFunction("lookup_title")]
    [Description("Looks up a movie or series by name on TMDB and returns its years, and for a series its seasons and episode counts.")]
    public async Task<string> lookupTitleAsync(
        [Description("The title as TMDB would know it, for example 'Loki' or 'Harry Potter and the Philosopher's Stone'")] string name,
        [Description("'movie', 'tv', or empty when the wish does not say")] string type = "",
        CancellationToken cancellationToken = default)
    {
        if (titles == null)
        {
            return "Title lookup is not available; keep the title in description.";
        }
        name = (name ?? "").Trim();
        type = (type ?? "").Trim().ToLowerInvariant();
        if (name.Length == 0 || name.Length > 100)
        {
            return "Rejected: give a title of 1 to 100 characters.";
        }
        StringBuilder found = new StringBuilder();
        if (type != "tv")
        {
            // "All Deadpool movies" is answered by the Deadpool Collection, with every film in it.
            var collection = await titles.findCollectionAsync(name, cancellationToken);
            if (collection != null)
            {
                found.AppendLine("Collection: " + collection.Value.name + ", " + collection.Value.movies.Count + " movies: " +
                    string.Join("; ", collection.Value.movies.OrderBy(movie => movie.releaseDate)
                        .Select(movie => movie.title + " (" + yearOf(movie.releaseDate) + ")")) + ".");
            }
            TmdbDiscoveryPage<TmdbMovieSummary> movies = await titles.searchMoviesAsync(name, cancellationToken);
            foreach (TmdbMovieSummary movie in movies.results.Where(item => !item.adult).Take(maximumLookupResults))
            {
                found.AppendLine("Movie: " + movie.title + ", released " + yearOf(movie.releaseDate) + ".");
            }
        }
        if (type != "movie")
        {
            TmdbDiscoveryPage<TmdbSeriesSummary> series = await titles.searchSeriesAsync(name, cancellationToken);
            List<TmdbSeriesSummary> top = series.results.Where(item => !item.adult).Take(maximumLookupResults).ToList();
            for (int index = 0; index < top.Count; index++)
            {
                found.Append("Series: " + top[index].name + ", first aired " + yearOf(top[index].firstAirDate) + ".");
                // Seasons are only fetched for the best match, to keep the lookup to a few TMDB calls.
                if (index == 0)
                {
                    TmdbSeriesDetails details = await titles.getSeriesDetailsAsync(top[index].id, cancellationToken);
                    foreach (TmdbSeasonSummary season in details.seasons.Where(item => item.seasonNumber > 0).OrderBy(item => item.seasonNumber))
                    {
                        found.Append(" Season " + season.seasonNumber + ": " + season.episodeCount + " episodes, from " + yearOf(season.airDate) + ".");
                    }
                }
                found.AppendLine();
            }
        }
        if (found.Length == 0)
        {
            string kind = "tv";
            if (type == "movie") kind = "movie";
            string? closest = await titles.suggestNameAsync(kind, name, cancellationToken);
            if (closest == null && type.Length == 0) closest = await titles.suggestNameAsync("movie", name, cancellationToken);
            // A close spelling is the same title misspelled, so the lookup answers for it (once, never in a loop).
            if (closest != null && TmdbMatchCriteria.normalise(closest) != TmdbMatchCriteria.normalise(name))
            {
                string corrected = await lookupTitleAsync(closest, type, cancellationToken);
                if (!corrected.StartsWith("Not found", StringComparison.Ordinal))
                    return "'" + name + "' is a misspelling of '" + closest + "'; use it.\n" + corrected;
            }
            return "Not found: TMDB has no title called '" + name + "'.";
        }
        return found.ToString().Trim();
    }

    // Returns the year of a date as text, or empty text when the date is missing.
    private static string yearOf(string? date)
    {
        if (date != null && date.Length >= 4)
        {
            return date.Substring(0, 4);
        }
        return "an unknown year";
    }

    // Tool for the AI: looks up a person on TMDB so a real name is used for the cast filter.
    [KernelFunction("lookup_person")]
    [Description("Checks that an actor or actress exists on TMDB, by the name exactly as the administrator typed it.")]
    public async Task<string> lookupPersonAsync(
        [Description("The person's name exactly as typed, for example 'Tom Holland'")] string name,
        CancellationToken cancellationToken = default)
    {
        if (titles == null)
        {
            return "Person lookup is not available; keep the name in description.";
        }
        name = (name ?? "").Trim();
        if (name.Length == 0 || name.Length > 100)
        {
            return "Rejected: give a name of 1 to 100 characters.";
        }
        List<string> people = await titles.searchPeopleAsync(name, cancellationToken);
        string? exact = people.FirstOrDefault(person => TmdbMatchCriteria.normalise(person) == TmdbMatchCriteria.normalise(name));
        if (exact != null)
        {
            return "Person: " + exact + ".";
        }
        // A close spelling is the same person misspelled, so the lookup answers for them.
        string? closest = await titles.suggestNameAsync("person", name, cancellationToken);
        if (closest != null)
        {
            return "Person: " + closest + " ('" + name + "' is a misspelling; use " + closest + ").";
        }
        // 'Grunt Garfield' is no one, but saying who shares the surname helps the administrator.
        string lastWord = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Last();
        List<string> namesakes = (await titles.searchPeopleAsync(lastWord, cancellationToken))
            .Where(person => TmdbMatchCriteria.hasWords(person, lastWord)).Take(maximumLookupResults).ToList();
        string found = "Not found: TMDB has no person called '" + name + "'.";
        if (namesakes.Count > 0 && lastWord.Length >= 3)
        {
            found += " People named " + lastWord + " include " + string.Join(", ", namesakes) + ".";
        }
        return found;
    }

    // Tool for the AI: checks the values it chose against the form's limits and records them. Nothing is saved to the
    // database.
    [KernelFunction("fill_form")]
    [Description("Fills the administrator's import form. Leave a field at its keep value when the request does not mention it.")]
    public string fillForm(
        [Description("'movie', 'tv', 'both', or empty to keep")] string contentType = "",
        [Description("First release year, or 0 to keep")] int yearFrom = 0,
        [Description("Last release year, or 0 to keep")] int yearTo = 0,
        [Description("Movie genre IDs from the list (titles in any of them), an empty list for all genres, or omit to keep")] int[]? movieGenreIds = null,
        [Description("Series genre IDs from the list (series in any of them), an empty list for all genres, or omit to keep")] int[]? seriesGenreIds = null,
        [Description("Number of movies, or -1 to keep")] int movieCount = -1,
        [Description("Number of series, or -1 to keep")] int seriesCount = -1,
        [Description("Episodes per series, or -1 to keep")] int episodesPerSeries = -1,
        [Description("In English with TMDB's names: details no form field holds, such as rating, votes, language, titles, theme, actors, collection, company, Netflix, anime or family-friendly; empty for none")] string description = "")
    {
        if (contentType == null) contentType = "";
        if (description == null) description = "";
        contentType = contentType.Trim().ToLowerInvariant();
        if (contentType.Length != 0 && contentType != "movie" && contentType != "tv" && contentType != "both")
        {
            return "Rejected: contentType must be 'movie', 'tv', 'both' or empty.";
        }
        if (movieGenreIds != null && movieGenreIds.Any(id => !movieGenres.Contains(id)))
        {
            return "Rejected: a movie genre ID is not in the movie genre list.";
        }
        if (seriesGenreIds != null && seriesGenreIds.Any(id => !seriesGenres.Contains(id)))
        {
            return "Rejected: a series genre ID is not in the series genre list.";
        }

        AgentImportRequest form = new AgentImportRequest
        {
            contentType = current.contentType,
            yearFrom = current.yearFrom,
            yearTo = current.yearTo,
            movieGenreIds = new List<int>(current.movieGenreIds),
            seriesGenreIds = new List<int>(current.seriesGenreIds),
            movieCount = current.movieCount,
            seriesCount = current.seriesCount,
            episodesPerSeries = current.episodesPerSeries,
            description = description.Trim()
        };
        if (contentType.Length != 0) form.contentType = contentType;
        if (yearFrom != 0) form.yearFrom = yearFrom;
        if (yearTo != 0) form.yearTo = yearTo;
        if (movieGenreIds != null) form.movieGenreIds = movieGenreIds.Distinct().ToList();
        if (seriesGenreIds != null) form.seriesGenreIds = seriesGenreIds.Distinct().ToList();
        if (movieCount >= 0) form.movieCount = movieCount;
        if (seriesCount >= 0) form.seriesCount = seriesCount;
        if (episodesPerSeries >= 0) form.episodesPerSeries = episodesPerSeries;
        // The form holds 0 for the content type that is not selected.
        if (form.contentType == "tv") form.movieCount = 0;
        if (form.contentType == "movie") form.seriesCount = 0;

        string? problem = AgentImportRequestValidator.validate(form);
        if (problem != null)
        {
            return "Rejected: " + problem;
        }
        filled = form;
        return "Form filled.";
    }
}
