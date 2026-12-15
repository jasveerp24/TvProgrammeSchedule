using System.Globalization;
using System.Text;

namespace TvProgrammeSchedule.Core.Api;

// Decides whether a TMDB title matches what the administrator asked for (years, genres, language, rating and the
// optional title, cast or keyword match).
internal static class TmdbMatchCriteria
{
    // Turns text into lowercase letters and digits only, so names can be compared without caring about spaces or
    // punctuation.
    internal static string normalise(string? value)
    {
        StringBuilder text = new();
        foreach (char character in value ?? string.Empty)
        {
            if (char.IsLetterOrDigit(character)) text.Append(char.ToLowerInvariant(character));
        }
        return text.ToString();
    }

    // "Tom Holland, Zendaya" means both must appear; "Tom Holland | Zendaya" means either one.
    internal static (List<string> names, bool everyone) castNames(string text)
    {
        bool anyOf = text.Contains('|');
        char[] separators = { ',', '&' };
        if (anyOf) separators = new[] { '|' };
        List<string> names = text.Split(separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return (names, !anyOf);
    }

    // Checks the match type and text for one genre. Returns an error message, or null when they are acceptable.
    internal static string? validate(string kind, string text, string type, int genreId)
    {
        return validate(kind, text, type, TmdbApiClient.genreList(genreId));
    }

    // Checks the match type and text against the chosen genres. Returns an error message, or null when they are
    // acceptable.
    internal static string? validate(string kind, string text, string type, IReadOnlyCollection<int> genreId)
    {
        if (kind == null || text == null) return "Match criteria cannot be null.";
        if (kind.Length == 0)
        {
            if (text.Length != 0) return "Choose a match type for the supplied text.";
            return null;
        }
        if (text.Length > 100 || text.Any(char.IsControl) || normalise(text).Length == 0)
            return "Use a specific search phrase, up to 100 characters.";
        if (kind != "title" && kind != "keyword" && kind != "collection" && kind != "company" && kind != "network" && kind != "family" && kind != "anime" && kind != "cast")
            return "Unsupported match type.";
        if (kind == "title")
        {
            List<string> titles = titleNames(text);
            if (titles.Count < 1 || titles.Count > 5 || titles.Any(name => normalise(name).Length == 0))
                return "Name one to five titles, joined with ' | '.";
        }
        if (kind == "cast")
        {
            if (text.Contains('|') && (text.Contains(',') || text.Contains('&')))
                return "Separate actors with ',' when all must appear, or with '|' when any may, not both.";
            List<string> names = castNames(text).names;
            if (names.Count < 1 || names.Count > 5 || names.Any(name => normalise(name).Length == 0))
                return "Name one to five actors or actresses.";
        }
        if ((kind == "collection" || kind == "family") && type != "movie")
            return "Collections and US G/PG certification are movie-only filters.";
        if (kind == "network" && (type != "tv" || normalise(text) != "netflix"))
            return "Network matching currently supports Netflix TV series only.";
        if (kind == "anime" && (normalise(text) != "anime" || genreId.Any(id => id != 16)))
            return "Anime uses Animation as an approximation; choose only Animation, or All genres.";
        if (kind == "family" && normalise(text) != "familyfriendly")
            return "Family-friendly matching uses US G/PG movie certification only.";
        return null;
    }

    // Returns true when a movie is not adult content and fits the date, genre, language, rating and title filters.
    internal static bool matchesMovie(TmdbMovieSummary item, DateOnly first, DateOnly last, IReadOnlyCollection<int> genreId, TmdbDiscoveryFilters filters)
    {
        return !item.adult && matches(item.releaseDate, item.genreIds, item.originalLanguage, item.voteAverage, item.voteCount, first, last, genreId, filters)
            && (filters.matchKind != "title" || titleMatches(item.title, item.originalTitle, filters.matchText));
    }

    // Returns true when a series is not adult content and fits the filters. A named title ignores the date range.
    internal static bool matchesSeries(TmdbSeriesSummary item, DateOnly first, DateOnly last, IReadOnlyCollection<int> genreId, TmdbDiscoveryFilters filters)
    {
        if (namedTitle(filters))
        {
            first = DateOnly.MinValue;
            last = DateOnly.MaxValue;
        }
        return !item.adult && matches(item.firstAirDate, item.genreIds, item.originalLanguage, item.voteAverage, item.voteCount, first, last, genreId, filters)
            && (filters.matchKind != "title" || titleMatches(item.name, item.originalName, filters.matchText));
    }

    // A title named by the administrator: a series is kept whenever it started, because the years then
    // choose its episodes (Haikyu!! began in 2014, season 3 aired in 2016), and any of its genres may
    // match the ticked ones (One Piece is Action & Adventure first, Animation third).
    internal static bool namedTitle(TmdbDiscoveryFilters? filters)
    {
        return filters != null && filters.matchKind == "title";
    }

    // Normally the title's main (first) genre must be one of the ticked genres; a named title may match on any of its genres.
    internal static bool genreFits(IReadOnlyList<int> titleGenres, IReadOnlyCollection<int> wanted, bool anyGenre)
    {
        if (wanted.Count == 0) return true;
        if (titleGenres.Count == 0) return false;
        if (anyGenre) return titleGenres.Any(wanted.Contains);
        return wanted.Contains(titleGenres[0]);
    }

    // Several named titles are joined with '|' ("Naruto | One Piece"); commas and '&' stay part of a title.
    internal static List<string> titleNames(string text)
    {
        return text.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    // Returns true when any of the named titles appears, as whole words, in the title or the original title.
    private static bool titleMatches(string? title, string? originalTitle, string text)
    {
        return titleNames(text).Any(name => titleMatchesOne(title, originalTitle, name));
    }

    // True when the phrase appears in the value as whole words ('football' in 'football (soccer)').
    internal static bool hasWords(string? value, string phrase)
    {
        return titleMatchesOne(value, null, phrase);
    }

    // Returns true when one phrase appears, as whole words, in the title or the original title.
    private static bool titleMatchesOne(string? title, string? originalTitle, string text)
    {
        string query = words(text);
        if (query.Length == 0) return false;
        string phrase = " " + query + " ";
        return (" " + words(title) + " ").Contains(phrase, StringComparison.Ordinal) ||
            (" " + words(originalTitle) + " ").Contains(phrase, StringComparison.Ordinal);
    }

    // Lowercases text and keeps letters and digits, replacing everything else with single spaces.
    private static string words(string? value)
    {
        StringBuilder result = new();
        foreach (char character in value ?? string.Empty)
        {
            if (char.IsLetterOrDigit(character)) result.Append(char.ToLowerInvariant(character));
            else if (result.Length > 0 && result[result.Length - 1] != ' ') result.Append(' ');
        }
        return result.ToString().Trim();
    }

    // Returns true when the date is in range and the genres, language, rating and vote count all pass the filters.
    private static bool matches(string? date, List<int>? genres, string? language, double? rating, int? votes,
        DateOnly first, DateOnly last, IReadOnlyCollection<int> genreId, TmdbDiscoveryFilters filters)
    {
        bool validDate = DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out DateOnly parsed);
        if (!validDate || parsed < first || parsed > last) return false;
        if (genres == null || genres.Count == 0 || !genreFits(genres, genreId, namedTitle(filters))) return false;
        if (filters.matchKind == "anime" && !genres.Contains(16)) return false;
        List<string> languages = filters.languageCodes;
        if (languages.Count > 0 && !languages.Contains(language ?? string.Empty, StringComparer.OrdinalIgnoreCase)) return false;
        if (filters.minimumRating > 0 && (!rating.HasValue || rating.Value < filters.minimumRating)) return false;
        if (filters.minimumVotes > 0 && (!votes.HasValue || votes.Value < filters.minimumVotes)) return false;
        return true;
    }
}
