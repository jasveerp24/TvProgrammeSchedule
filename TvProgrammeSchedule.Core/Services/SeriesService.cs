using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.DataStructures;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Services;

// Manages series: listing, adding, editing and deleting. A cache of the series sits in front of the database.
public class SeriesService
{
    // The database options used to open a new context for each operation.
    private readonly DbContextOptions<TvScheduleContext> _options;

    // Holds the SeriesHashTable and both locks (see SnapshotCache for the locking rules)
    private readonly SnapshotCache<Series> cache;

    // Creates the service and sets up the series cache.
    public SeriesService(DbContextOptions<TvScheduleContext> options)
    {
        _options = options;

        cache = new SnapshotCache<Series>(
            () => new SeriesHashTable(),
            LoadAllAsync,
            CopySeries);
    }

    // Returns every series sorted by name. Episodes are not included.
    public async Task<List<Series>> GetAllAsync()
    {
        Series[] series = await cache.GetAllAsync();
        return series.OrderBy(s => s.SeriesName).ToList();
    }

    // Returns the series with this ID, or null when there is none.
    public Task<Series?> GetByIdAsync(int id) => cache.GetByIdAsync(id);

    // Picks up changes made by another PC, the TMDB import or SSMS
    public Task RefreshAsync() => cache.RefreshAsync();

    // Adds a series after checking its values and artwork. An uploaded image, when given, is saved with it.
    public async Task<Series> AddAsync(Series series, byte[]? customImageData = null, AuthenticationService? artworkSession = null)
    {
        Validate(series);
        ArtworkReferences.validate(series.imageSource, series.imagePath, series.customImageId);
        CustomArtwork? attachment = null;
        if (customImageData != null)
        {
            attachment = CustomArtworkService.prepareAttachment(customImageData, artworkSession);
        }

        return await cache.WriteAsync(async () =>
        {
            await using var db = new TvScheduleContext(_options);

            await ArtworkReferences.checkCustomImageExistsAsync(db, series.customImageId);
            await ArtworkReferences.checkPrimaryGenreExistsAsync(db, series.primaryGenreId);

            // A new series has no episodes, so no schedule lock is needed.
            // Trimmed here because SeriesHashTable trims too, so SQL and the table hold the same name
            series.SeriesName = series.SeriesName.Trim();
            if (attachment != null)
            {
                series.imageSource = "custom";
                series.imagePath = null;
                series.customImageId = null;
                series.attachedArtwork = attachment;
            }
            else if (series.imageSource == null && series.ExternalSource == null)
            {
                series.imageSource = "default";
                series.imagePath = await GenreArtwork.getKeyAsync(db, series.primaryGenreId);
            }
            db.SeriesList.Add(series);
            if (attachment != null)
            {
                Permissions.Require(Permissions.CanManageProgrammes(artworkSession!));
            }
            await SaveAsync(db);

            cache.Put(series);
            return series;
        });
    }

    // Older editors do not supply artwork or primary genre; preserve those values unless requested.
    public async Task<bool> UpdateAsync(int id, Series changes, bool updateArtwork = false, bool updatePrimaryGenre = false,
        byte[]? customImageData = null, AuthenticationService? artworkSession = null)
    {
        Validate(changes);
        if (updateArtwork)
        {
            ArtworkReferences.validate(changes.imageSource, changes.imagePath, changes.customImageId);
        }

        CustomArtwork? attachment = null;
        if (customImageData != null)
        {
            if (!updateArtwork)
            {
                throw new ArgumentException("An upload requires an artwork update.");
            }
            attachment = CustomArtworkService.prepareAttachment(customImageData, artworkSession);
        }

        return await cache.WriteAsync(async () =>
        {
            await using var db = new TvScheduleContext(_options);

            Series? series;

            // Same lock as schedule bookings: the date check and the save cannot be split
            // by another user booking an episode outside the new dates
            await using (IDbContextTransaction? transaction = await ScheduleDbLock.BeginAsync(db))
            {
                series = await db.SeriesList.FindAsync(id);

                if (series != null)
                {
                    // Episodes already in the schedule must stay inside the new start/end dates
                    List<DateTime> scheduledDates = await db.Schedules
                        .Where(s => s.Programme != null && s.Programme.SeriesId == id)
                        .Select(s => s.BroadcastDate)
                        .ToListAsync();

                    if (scheduledDates.Any(date => !changes.CoversDate(date)))
                    {
                        throw new ArgumentException(
                            "Some episodes of this series are scheduled outside the new start/end dates. Move or remove those broadcasts first.");
                    }

                    bool genreChanged = updatePrimaryGenre && series.primaryGenreId != changes.primaryGenreId;
                    series.SeriesName = changes.SeriesName.Trim();
                    series.Description = changes.Description;
                    series.StartDate = changes.StartDate;
                    series.EndDate = changes.EndDate;
                    if (updateArtwork)
                    {
                        await ArtworkReferences.checkCustomImageExistsAsync(db, changes.customImageId);
                        int? oldImageId = series.customImageId;
                        series.imageSource = changes.imageSource;
                        series.imagePath = changes.imagePath;
                        series.customImageId = changes.customImageId;
                        if (attachment != null)
                        {
                            series.imageSource = "custom";
                            series.imagePath = null;
                            series.customImageId = null;
                            series.attachedArtwork = attachment;
                        }
                        await ArtworkReferences.deleteImageIfUnusedAsync(db, oldImageId, series.customImageId);
                    }
                    if (updatePrimaryGenre)
                    {
                        await ArtworkReferences.checkPrimaryGenreExistsAsync(db, changes.primaryGenreId);
                        series.primaryGenreId = changes.primaryGenreId;
                    }

                    if (!updateArtwork && genreChanged && series.imageSource == "default")
                    {
                        series.imagePath = await GenreArtwork.getKeyAsync(db, series.primaryGenreId);
                    }
                    if (attachment != null)
                    {
                        Permissions.Require(Permissions.CanManageProgrammes(artworkSession!));
                    }
                    await SaveAsync(db);
                }

                if (transaction != null)
                {
                    await transaction.CommitAsync();
                }
            }

            if (series == null)
            {
                // Another user deleted it, so take it out of the table too
                cache.Remove(id);
                return false;
            }

            cache.Put(series);
            return true;
        });
    }

    // Deletes a series. Throws an exception while episodes still belong to it. Returns false when the series no
    // longer exists.
    public Task<bool> DeleteAsync(int id)
    {
        return cache.WriteAsync(async () =>
        {
            await using var db = new TvScheduleContext(_options);

            Series? series = await db.SeriesList.FindAsync(id);

            if (series == null)
            {
                cache.Remove(id);
                return false;
            }

            bool inUse = await db.Programmes.AnyAsync(p => p.SeriesId == id);

            if (inUse)
            {
                throw new ArgumentException(
                    "This series has programmes (episodes). Remove them from the series first.");
            }

            await ArtworkReferences.deleteImageIfUnusedAsync(db, series.customImageId, null);
            db.SeriesList.Remove(series);

            try
            {
                await SaveAsync(db);
            }
            catch (DbUpdateException ex) when (DbErrors.IsInUse(ex))
            {
                // Another user added an episode after the check above
                throw UserFacingErrors.CreateException(
                    "This series has programmes (episodes). Remove them from the series first. " +
                    "Refresh and try again.", ex);
            }

            cache.Remove(id);
            return true;
        });
    }

    // Another app (or SSMS) changed or deleted the row after it was read
    private static async Task SaveAsync(TvScheduleContext db)
    {
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw UserFacingErrors.CreateException(
                "This series was changed or removed by another user. Refresh and try again.", ex);
        }
    }

    // Limits match the series table: series_name nvarchar(150), description nvarchar(500)
    private static void Validate(Series series)
    {
        if (string.IsNullOrWhiteSpace(series.SeriesName))
        {
            throw new ArgumentException("Series name cannot be empty.");
        }

        if (series.SeriesName.Trim().Length > 150)
        {
            throw new ArgumentException("Series name cannot be longer than 150 characters.");
        }

        if (series.Description != null && series.Description.Length > 500)
        {
            throw new ArgumentException("Series description cannot be longer than 500 characters.");
        }

        if (series.StartDate != null && series.EndDate != null && series.EndDate.Value.Date < series.StartDate.Value.Date)
        {
            throw new ArgumentException("End date cannot be before the start date.");
        }
    }

    // Reads every series from the database. Used to fill the cache.
    private async Task<List<Series>> LoadAllAsync()
    {
        await using var db = new TvScheduleContext(_options);
        return await db.SeriesList.AsNoTracking().ToListAsync();
    }

    // Episodes are not cached here; the Series page reads them from ProgrammeService
    private static Series CopySeries(Series source)
    {
        return new Series
        {
            SeriesId = source.SeriesId,
            SeriesName = source.SeriesName,
            Description = source.Description,
            StartDate = source.StartDate,
            EndDate = source.EndDate,
            ExternalSource = source.ExternalSource,
            ExternalId = source.ExternalId,
            OriginalFirstAirDate = source.OriginalFirstAirDate,
            AudienceRating = source.AudienceRating,
            VoteCount = source.VoteCount,
            imageSource = source.imageSource,
            imagePath = source.imagePath,
            customImageId = source.customImageId,
            primaryGenreId = source.primaryGenreId
        };
    }
}
