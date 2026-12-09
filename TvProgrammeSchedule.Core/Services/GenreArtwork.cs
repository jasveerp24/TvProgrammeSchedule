using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;

namespace TvProgrammeSchedulingSystem.Services;

public static class GenreArtwork
{
    private static readonly Dictionary<string, string> artworkKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        { "action", "action" },
        { "adventure", "adventure" },
        { "action & adventure", "action-adventure" },
        { "animation", "animation" },
        { "anime", "animation" },
        { "comedy", "comedy" },
        { "crime", "crime" },
        { "documentary", "documentary" },
        { "drama", "drama" },
        { "family", "family" },
        { "fantasy", "fantasy" },
        { "history", "history" },
        { "horror", "horror" },
        { "kids", "kids" },
        { "children", "kids" },
        { "music", "music" },
        { "mystery", "mystery" },
        { "news", "news" },
        { "reality", "reality" },
        { "reality tv", "reality" },
        { "romance", "romance" },
        { "science fiction", "science-fiction" },
        { "sci-fi", "science-fiction" },
        { "sci-fi & fantasy", "sci-fi-fantasy" },
        { "science fiction & fantasy", "sci-fi-fantasy" },
        { "soap", "soap" },
        { "sport", "sports" },
        { "sports", "sports" },
        { "talk", "talk" },
        { "talk show", "talk" },
        { "thriller", "thriller" },
        { "tv movie", "tv-movie" },
        { "war", "war" },
        { "war & politics", "war-politics" },
        { "western", "western" },
    };

    public static string getKey(string? genreName)
    {
                // string name = (genreName ?? string.Empty).Trim();
        string name = genreName ?? string.Empty;
        if (artworkKeys.TryGetValue(name, out string? key))
        {
            return key;
        }
        return "general";
    }

    internal static async Task<string> getKeyAsync(TvScheduleContext database, int? genreId)
    {
        if (!genreId.HasValue)
        {
            return getKey(null);
        }
        string? name = await database.Genres.AsNoTracking()
            .Where(genre => genre.GenreId == genreId.Value)
            .Select(genre => genre.Name).SingleOrDefaultAsync();
        return getKey(name);
    }
}
