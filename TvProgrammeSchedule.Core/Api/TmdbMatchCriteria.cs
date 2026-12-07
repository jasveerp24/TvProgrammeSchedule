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

    internal static string? validate(string kind, string text, string type, int genreId)
    {
        if (kind == null || text == null) return "Match criteria cannot be null.";
        if (kind.Length == 0)
        {
            if (text.Length != 0) return "Choose a match type for the supplied text.";
            return null;
        }
        if (text.Length > 100 || text.Any(char.IsControl) || normalise(text).Length == 0)
            return "Use a specific search phrase, up to 100 characters.";
        if (kind != "title" && kind != "keyword" && kind != "collection" && kind != "company" && kind != "network" && kind != "family" && kind != "anime")
            return "Unsupported match type.";
        if ((kind == "collection" || kind == "family") && type != "movie")
            return "Collections and US G/PG certification are movie-only filters.";
        if (kind == "network" && (type != "tv" || normalise(text) != "netflix"))
            return "Network matching currently supports Netflix TV series only.";
        if (kind == "anime" && (normalise(text) != "anime" || (genreId != 0 && genreId != 16)))
            return "Anime uses Animation as an approximation; choose Animation or All genres.";
        if (kind == "family" && normalise(text) != "familyfriendly")
            return "Family-friendly matching uses US G/PG movie certification only.";
        return null;
    }

    internal static bool matchesMovie(TmdbMovieSummary item, DateOnly first, DateOnly last, int genreId, TmdbDiscoveryFilters filters)
    {
        return !item.adult && matches(item.releaseDate, item.genreIds, item.originalLanguage, item.voteAverage, item.voteCount, first, last, genreId, filters)
            && (filters.matchKind != "title" || titleMatches(item.title, item.originalTitle, filters.matchText));
    }

    internal static bool matchesSeries(TmdbSeriesSummary item, DateOnly first, DateOnly last, int genreId, TmdbDiscoveryFilters filters)
    {
        return !item.adult && matches(item.firstAirDate, item.genreIds, item.originalLanguage, item.voteAverage, item.voteCount, first, last, genreId, filters)
            && (filters.matchKind != "title" || titleMatches(item.name, item.originalName, filters.matchText));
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
        DateOnly first, DateOnly last, int genreId, TmdbDiscoveryFilters filters)
    {
        bool validDate = DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out DateOnly parsed);
        if (!validDate || parsed < first || parsed > last) return false;
        if (genres == null || genres.Count == 0 || (genreId > 0 && genres[0] != genreId)) return false;
        if (filters.matchKind == "anime" && !genres.Contains(16)) return false;
        if (filters.language.Length > 0 && !string.Equals(language, filters.language, StringComparison.OrdinalIgnoreCase)) return false;
        if (filters.minimumRating > 0 && (!rating.HasValue || rating.Value < filters.minimumRating)) return false;
        if (filters.minimumVotes > 0 && (!votes.HasValue || votes.Value < filters.minimumVotes)) return false;
        return true;
    }
}
