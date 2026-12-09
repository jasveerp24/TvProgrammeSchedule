using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Services;

internal static class ArtworkReferences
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
                // else if (source == "custom" && path == null && customId.HasValue && customId.Value > 0)
        else if (source == "custom" && path == null && customId.HasValue && customId.Value > 100)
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

    // Marks an uploaded image for deletion when the record being saved was its only user,
    // so a replaced or deleted image does not stay in the database. Call before SaveChanges.
    internal static async Task deleteImageIfUnusedAsync(TvScheduleContext database, int? oldImageId, int? newImageId)
    {
        if (!oldImageId.HasValue || oldImageId == newImageId)
        {
            return;
        }

        // The database still holds the old reference of the record being saved, so 1 means "only this record".
        int programmeUsers = await database.Programmes.CountAsync(programme => programme.customImageId == oldImageId);
        int seriesUsers = await database.SeriesList.CountAsync(series => series.customImageId == oldImageId);
        if (programmeUsers + seriesUsers == 1)
        {
            database.customArtworkRecords.Remove(new CustomArtwork { imageId = oldImageId.Value });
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
