using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;

namespace TvProgrammeSchedulingSystem.Services;

internal static class artworkReferences
{
    internal static void validate(string? source, string? path, int? customId)
    {
        if (source == null && path == null && customId == null)
        {
            return;
        }

        if (source == "tmdb" && customId == null && path != null && path.Length <= 300 &&
            Regex.IsMatch(path, @"\A/[A-Za-z0-9_-]+\.(jpg|jpeg|png|webp)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            return;
        }
        else if (source == "default" && customId == null && path != null && path.Length <= 300 &&
            Regex.IsMatch(path, @"\A[a-z0-9]+(?:-[a-z0-9]+)*\z", RegexOptions.CultureInvariant))
        {
            return;
        }
        else if (source == "custom" && path == null && customId.HasValue && customId.Value > 0)
        {
            return;
        }

        throw new ArgumentException("Choose a valid artwork reference.");
    }

    internal static async Task checkCustomImageExistsAsync(TvScheduleContext database, int? customId)
    {
        if (customId.HasValue && !await database.customArtworkRecords.AsNoTracking()
            .AnyAsync(image => image.imageId == customId.Value))
        {
            throw new ArgumentException("The selected custom image no longer exists. Choose another image.");
        }
    }

    internal static async Task checkPrimaryGenreExistsAsync(TvScheduleContext database, int? genreId)
    {
        if (genreId.HasValue && (genreId.Value <= 0 || !await database.Genres.AsNoTracking()
            .AnyAsync(genre => genre.GenreId == genreId.Value)))
        {
            throw new ArgumentException("The selected series genre does not exist.");
        }
    }
}
