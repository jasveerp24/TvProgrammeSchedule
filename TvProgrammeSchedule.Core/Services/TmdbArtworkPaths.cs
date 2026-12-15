using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Core.Services;

// Helps check and store TMDB image paths.
internal static class TmdbArtworkPaths
{
    // Returns true when the path is a safe TMDB image path (for example "/abc123.jpg").
    internal static bool isValid(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }
        try
        {
            ArtworkReferences.validate("tmdb", path, null);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    // Returns the first valid path from the list, or null when none is valid.
    internal static string? select(params string?[] paths)
    {
        foreach (string? path in paths)
        {
            if (isValid(path))
            {
                return path;
            }
        }
        return null;
    }

    // Returns true when the record has no custom image and its TMDB path is missing or invalid, so it should be
    // refreshed.
    internal static bool needsRefresh(string? source, string? path, int? customId)
    {
        return customId == null && (source == null || (source == "tmdb" && !isValid(path)));
    }

    // Gives the programme a TMDB image, but only when the path is valid. Clears any custom image.
    internal static void assign(Programme programme, string? path)
    {
        if (isValid(path))
        {
            programme.imageSource = "tmdb";
            programme.imagePath = path;
            programme.customImageId = null;
        }
    }

    // Gives the series a TMDB image, but only when the path is valid. Clears any custom image.
    internal static void assign(Series series, string? path)
    {
        if (isValid(path))
        {
            series.imageSource = "tmdb";
            series.imagePath = path;
            series.customImageId = null;
        }
    }
}
