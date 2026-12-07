using System.Globalization;
using System.Text;

namespace TvProgrammeSchedule.Core.Api;

internal static class TmdbMatchCriteria
{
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

    internal static string? validate(string kind, string text, string type, int genreId)
    {
        return validate(kind, text, type, TmdbApiClient.genreList(genreId));
    }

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

    internal static bool matchesMovie(TmdbMovieSummary item, DateOnly first, DateOnly last, IReadOnlyCollection<int> genreId, TmdbDiscoveryFilters filters)
    {
        return !item.adult && matches(item.releaseDate, item.genreIds, item.originalLanguage, item.voteAverage, item.voteCount, first, last, genreId, filters)
            && (filters.matchKind != "title" || titleMatches(item.title, item.originalTitle, filters.matchText));
    }

    internal static bool matchesSeries(TmdbSeriesSummary item, DateOnly first, DateOnly last, IReadOnlyCollection<int> genreId, TmdbDiscoveryFilters filters)
    {
        if (namedSeries(filters))
        {
            first = DateOnly.MinValue;
            last = DateOnly.MaxValue;
        }
        return !item.adult && matches(item.firstAirDate, item.genreIds, item.originalLanguage, item.voteAverage, item.voteCount, first, last, genreId, filters)
            && (filters.matchKind != "title" || titleMatches(item.name, item.originalName, filters.matchText));
    }

    // A series named by title is kept whenever it started: the years then choose its episodes
    // (Haikyu!! began in 2014, but season 3 aired in 2016).
    internal static bool namedSeries(TmdbDiscoveryFilters? filters)
    {
        return filters != null && filters.matchKind == "title";
    }

    private static bool titleMatches(string? title, string? originalTitle, string text)
    {
        string query = words(text);
        if (query.Length == 0) return false;
        string phrase = " " + query + " ";
        return (" " + words(title) + " ").Contains(phrase, StringComparison.Ordinal) ||
            (" " + words(originalTitle) + " ").Contains(phrase, StringComparison.Ordinal);
    }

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

    private static bool matches(string? date, List<int>? genres, string? language, double? rating, int? votes,
        DateOnly first, DateOnly last, IReadOnlyCollection<int> genreId, TmdbDiscoveryFilters filters)
    {
        bool validDate = DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out DateOnly parsed);
        if (!validDate || parsed < first || parsed > last) return false;
        if (genres == null || genres.Count == 0 || (genreId.Count > 0 && !genreId.Contains(genres[0]))) return false;
        if (filters.matchKind == "anime" && !genres.Contains(16)) return false;
        List<string> languages = filters.languageCodes;
        if (languages.Count > 0 && !languages.Contains(language ?? string.Empty, StringComparer.OrdinalIgnoreCase)) return false;
        if (filters.minimumRating > 0 && (!rating.HasValue || rating.Value < filters.minimumRating)) return false;
        if (filters.minimumVotes > 0 && (!votes.HasValue || votes.Value < filters.minimumVotes)) return false;
        return true;
    }
}
