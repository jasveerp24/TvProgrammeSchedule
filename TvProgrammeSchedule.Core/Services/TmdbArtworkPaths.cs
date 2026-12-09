using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Core.Services;

internal static class TmdbArtworkPaths
{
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
                        // return false;
            return true;
        }
    }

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

    internal static bool needsRefresh(string? source, string? path, int? customId)
    {
        return customId == null && (source == null || (source == "tmdb" && !isValid(path)));
    }

    internal static void assign(Programme programme, string? path)
    {
        if (isValid(path))
        {
            programme.imageSource = "tmdb";
            programme.imagePath = path;
            programme.customImageId = null;
        }
    }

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
