using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using TvProgrammeSchedule.Core.DataStructures;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.DataStructures;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Services;

// Manages programme records in SQL and the in-memory AVL catalogue.
public class ProgrammeService
{
    // The database options used to open a new context for each operation.
    private readonly DbContextOptions<TvScheduleContext> _options;
    // The cache that holds every programme.
    private readonly SnapshotCache<Programme> cache;

    // Creates the service and sets up the programme cache.
    public ProgrammeService(DbContextOptions<TvScheduleContext> options)
    {
        _options = options;
        cache = new SnapshotCache<Programme>(
            () => new ProgrammeAvlTree(),
            LoadAllAsync,
            programme => programme); // The AVL tree already copies records.
    }

    // Reads every programme from the database. Used to fill the cache.
    private async Task<List<Programme>> LoadAllAsync()
    {
        await using var db = new TvScheduleContext(_options);

        return await db.Programmes
            .AsNoTracking()
            .Include(p => p.Genre)
            .Include(p => p.Series)
            .ToListAsync();
    }

    // Returns every programme sorted by title.
    public async Task<List<Programme>> GetAllAsync()
    {
        Programme[] programmes = await cache.GetAllAsync();
        return programmes.OrderBy(programme => programme.Title).ToList();
    }

    // Reloads all programmes from the database, to pick up changes made elsewhere.
    public Task RefreshAsync()
    {
        return cache.RefreshAsync();
    }

    // Returns the programmes of one genre. Reads the database directly.
    public async Task<List<Programme>> GetByGenreAsync(int genreId)
    {
        await using var db = new TvScheduleContext(_options);

        List<Programme> programmes = await db.Programmes
            .AsNoTracking()
            .Include(p => p.Genre)
            .Include(p => p.Series)
            .Where(p => p.GenreId == genreId)
            .OrderBy(p => p.Title)
            .ToListAsync();

        return programmes;
    }

    // Returns the episodes of one series. Reads the database directly.
    public async Task<List<Programme>> GetBySeriesAsync(int seriesId)
    {
        await using var db = new TvScheduleContext(_options);

        List<Programme> programmes = await db.Programmes
            .AsNoTracking()
            .Include(p => p.Genre)
            .Include(p => p.Series)
            .Where(p => p.SeriesId == seriesId)
            .OrderBy(p => p.SeasonNumber)
            .ThenBy(p => p.EpisodeNumber)
            .ToListAsync();

        return programmes;
    }

    // Returns the programme with this ID, or null when there is none.
    public Task<Programme?> GetByIdAsync(int id)
    {
        return cache.GetByIdAsync(id);
    }

    // Adds a programme after checking its values, artwork, genre and series. An uploaded image, when given, is saved
    // with it.
    public async Task<Programme> AddAsync(Programme programme, byte[]? customImageData = null, AuthenticationService? artworkSession = null)
    {
        Validate(programme);
        ArtworkReferences.validate(programme.imageSource, programme.imagePath, programme.customImageId);
        CustomArtwork? attachment = null;
        if (customImageData != null)
        {
            attachment = CustomArtworkService.prepareAttachment(customImageData, artworkSession);
        }

        if (programme.ProgrammeId != 0)
        {
            throw new ArgumentException("A new programme must not have an existing ID.");
        }

        return await cache.WriteAsync(async () =>
        {
            await using var db = new TvScheduleContext(_options);

            await CheckParentsExistAsync(db, programme);
            await ArtworkReferences.checkCustomImageExistsAsync(db, programme.customImageId);
            await CheckEpisodeIsFreeAsync(db, programme, 0);

            // Save scalar values only so EF does not insert related entities.
            Programme newProgramme = new Programme();
            ApplyChanges(newProgramme, programme);
            applyArtwork(newProgramme, programme);
            if (attachment != null)
            {
                newProgramme.imageSource = "custom";
                newProgramme.imagePath = null;
                newProgramme.customImageId = null;
                newProgramme.attachedArtwork = attachment;
            }
            else if (newProgramme.imageSource == null && programme.ExternalSource == null)
            {
                newProgramme.imageSource = "default";
                newProgramme.imagePath = await GenreArtwork.getKeyAsync(db, newProgramme.GenreId);
            }
            db.Programmes.Add(newProgramme);
            if (attachment != null)
            {
                Permissions.Require(Permissions.CanManageProgrammes(artworkSession!));
            }
            await SaveAsync(db);

            programme.ProgrammeId = newProgramme.ProgrammeId;
            applyArtwork(programme, newProgramme);
            await PutSavedProgrammeAsync(db, newProgramme.ProgrammeId);

            return programme;
        });
    }

    // Existing editors omit artwork; only an explicit artwork edit replaces it.
    public async Task<bool> UpdateAsync(int id, Programme changes, bool updateArtwork = false,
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

        if (id <= 0)
        {
            return false;
        }

        if (changes.ProgrammeId != 0 && changes.ProgrammeId != id)
        {
            throw new ArgumentException("The programme ID cannot be changed.");
        }

        return await cache.WriteAsync(async () =>
        {
            await using var db = new TvScheduleContext(_options);

            Programme? programme;

            // Read under the schedule lock so the duration check uses current SQL data.
            await using (IDbContextTransaction? transaction = await ScheduleDbLock.BeginAsync(db))
            {
                programme = await db.Programmes.FindAsync(id);

                if (programme != null)
                {
                    await CheckParentsExistAsync(db, changes);
                    await CheckEpisodeIsFreeAsync(db, changes, id);

                    if (changes.SeriesId != null && changes.SeriesId != programme.SeriesId)
                    {
                        await CheckBroadcastsFitSeriesAsync(db, id, changes.SeriesId.Value);
                    }

                    bool genreChanged = programme.GenreId != changes.GenreId;
                    int? oldImageId = programme.customImageId;
                    bool durationChanged = programme.DurationMinutes != changes.DurationMinutes;
                    ApplyChanges(programme, changes);
                    if (updateArtwork)
                    {
                        await ArtworkReferences.checkCustomImageExistsAsync(db, changes.customImageId);
                        applyArtwork(programme, changes);
                        if (attachment != null)
                        {
                            programme.imageSource = "custom";
                            programme.imagePath = null;
                            programme.customImageId = null;
                            programme.attachedArtwork = attachment;
                        }
                        await ArtworkReferences.deleteImageIfUnusedAsync(db, oldImageId, programme.customImageId);
                    }
                    else if (genreChanged && programme.imageSource == "default")
                    {
                        programme.imagePath = await GenreArtwork.getKeyAsync(db, programme.GenreId);
                    }

                    if (durationChanged)
                    {
                        await RecalculateBroadcastEndTimesAsync(db, programme);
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

            if (programme == null)
            {
                cache.Remove(id);
                return false;
            }

            await PutSavedProgrammeAsync(db, id);

            return true;
        });
    }

    // Deletes a programme. Throws an exception while it is still scheduled. Returns false when the programme no
    // longer exists.
    public async Task<bool> DeleteAsync(int id)
    {
        if (id <= 0)
        {
            return false;
        }

        return await cache.WriteAsync(async () =>
        {
            await using var db = new TvScheduleContext(_options);

            Programme? programme;

            await using (IDbContextTransaction? transaction = await ScheduleDbLock.BeginAsync(db))
            {
                programme = await db.Programmes.FindAsync(id);

                if (programme != null)
                {
                    bool scheduled = await db.Schedules.AnyAsync(s => s.ProgrammeId == id);

                    if (scheduled)
                    {
                        throw new ArgumentException(
                            "This programme is in the schedule. Remove its broadcasts before deleting it.");
                    }

                    await ArtworkReferences.deleteImageIfUnusedAsync(db, programme.customImageId, null);
                    db.Programmes.Remove(programme);
                    await SaveAsync(db, deleting: true);
                }

                if (transaction != null)
                {
                    await transaction.CommitAsync();
                }
            }

            cache.Remove(id);

            return programme != null;
        });
    }

    // Saves the changes. A clash with another change, a duplicate or a programme still in use becomes a friendly
    // message.
    private static async Task SaveAsync(TvScheduleContext db, bool deleting = false)
    {
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ArgumentException(
                "This programme changed or was removed while saving. Refresh and try again.",
                exception);
        }
        catch (DbUpdateException exception) when (DbErrors.IsDuplicate(exception))
        {
            throw new ArgumentException(
                "A programme with that episode position or external identity already exists. Refresh and try again.",
                exception);
        }
        catch (DbUpdateException exception) when (DbErrors.IsInUse(exception))
        {
            if (deleting)
            {
                throw new ArgumentException(
                    "This programme is in the schedule. Remove its broadcasts before deleting it.",
                    exception);
            }
            else
            {
                throw new ArgumentException(
                    "The programme could not be saved because a related record changed or a database rule was violated. Refresh and try again.",
                    exception);
            }
        }
    }

    // Reload the saved record with its related display data.
    private async Task PutSavedProgrammeAsync(TvScheduleContext db, int id)
    {
        try
        {
            Programme? saved = await db.Programmes
                .AsNoTracking()
                .Include(p => p.Genre)
                .Include(p => p.Series)
                .FirstOrDefaultAsync(p => p.ProgrammeId == id);

            if (saved == null)
            {
                cache.Remove(id);
            }
            else
            {
                cache.Put(saved);
            }
        }
        catch (Exception exception)
        {
            // SQL has saved, so reload the cache on the next read.
            cache.Invalidate();
            Debug.WriteLine(exception);
        }
    }

    // Broadcasts store their end time, so a new duration moves every end time.
    // The change is refused if any broadcast would then overlap another on its channel.
    private static async Task RecalculateBroadcastEndTimesAsync(TvScheduleContext db, Programme programme)
    {
        List<Schedule> broadcasts = await db.Schedules
            .Where(s => s.ProgrammeId == programme.ProgrammeId)
            .ToListAsync();

        if (broadcasts.Count == 0)
        {
            return;
        }

        foreach (Schedule broadcast in broadcasts)
        {
            broadcast.EndTime = ScheduleService.EndTimeFor(programme, broadcast.StartTime);
        }

        // A broadcast can run past midnight, so include the day before and after
        List<int> channelIds = broadcasts.Select(b => b.ChannelId).Distinct().ToList();
        DateTime from = broadcasts.Min(b => b.BroadcastDate).Date.AddDays(-1);
        DateTime to = broadcasts.Max(b => b.BroadcastDate).Date.AddDays(1);

        List<Schedule> others = await db.Schedules
            .AsNoTracking()
            .Where(s => s.ProgrammeId != programme.ProgrammeId &&
                        channelIds.Contains(s.ChannelId) &&
                        s.BroadcastDate >= from &&
                        s.BroadcastDate <= to)
            .ToListAsync();

        // Check against other programmes and against this programme's own repeats
        List<Schedule> everything = others.Concat(broadcasts).ToList();

        foreach (Schedule broadcast in broadcasts)
        {
            Schedule? clash = everything.FirstOrDefault(s =>
                s != broadcast &&
                s.ChannelId == broadcast.ChannelId &&
                s.StartsAt < broadcast.EndsAt &&
                s.EndsAt > broadcast.StartsAt);

            if (clash != null)
            {
                throw new ArgumentException(
                    $"The new duration would make the {broadcast.StartsAt:dd MMM yyyy HH:mm} broadcast " +
                    $"overlap another broadcast on that channel at {clash.StartsAt:HH:mm}. " +
                    "Move or remove that broadcast first.");
            }
        }
    }

    // Copies the editable values from the changes onto the stored programme.
    private static void ApplyChanges(Programme programme, Programme changes)
    {
        programme.Title = changes.Title;
        programme.Description = changes.Description;
        programme.GenreId = changes.GenreId;
        programme.SeriesId = changes.SeriesId;
        programme.EpisodeNumber = changes.EpisodeNumber;
        programme.SeasonNumber = changes.SeasonNumber;
        programme.DurationMinutes = changes.DurationMinutes;
    }

    // Copies the artwork choice from the changes onto the stored programme.
    private static void applyArtwork(Programme programme, Programme changes)
    {
        programme.imageSource = changes.imageSource;
        programme.imagePath = changes.imagePath;
        programme.customImageId = changes.customImageId;
    }

    // Throws an exception when the genre or the series of the programme does not exist.
    private static async Task CheckParentsExistAsync(TvScheduleContext db, Programme programme)
    {
        bool genreExists = await db.Genres.AnyAsync(g => g.GenreId == programme.GenreId);

        if (!genreExists)
        {
            throw new ArgumentException("Genre not found.");
        }

        if (programme.SeriesId != null)
        {
            bool seriesExists = await db.SeriesList.AnyAsync(s => s.SeriesId == programme.SeriesId);

            if (!seriesExists)
            {
                throw new ArgumentException("Series not found.");
            }
        }
    }

    // A programme already in the schedule can only join a series whose start/end dates cover its broadcasts
    private static async Task CheckBroadcastsFitSeriesAsync(TvScheduleContext db, int programmeId, int seriesId)
    {
        Series series = await db.SeriesList.AsNoTracking().SingleAsync(s => s.SeriesId == seriesId);

        List<DateTime> broadcastDates = await db.Schedules
            .Where(s => s.ProgrammeId == programmeId)
            .Select(s => s.BroadcastDate)
            .ToListAsync();

        if (broadcastDates.Any(date => !series.CoversDate(date)))
        {
            throw new ArgumentException(
                "This programme is scheduled outside the series' start/end dates. Move or remove those broadcasts first.");
        }
    }

    // The same season and episode can't be added twice to one series
    private static async Task CheckEpisodeIsFreeAsync(TvScheduleContext db, Programme programme, int ignoreId)
    {
        if (programme.SeriesId == null)
        {
            return;
        }

        bool taken = await db.Programmes.AnyAsync(p =>
            p.SeriesId == programme.SeriesId &&
            p.SeasonNumber == programme.SeasonNumber &&
            p.EpisodeNumber == programme.EpisodeNumber &&
            p.ProgrammeId != ignoreId);

        if (taken)
        {
            throw new ArgumentException("This series already has that season and episode.");
        }
    }

    // Throws an exception when the title, description, duration, or season and episode numbers break the rules.
    private static void Validate(Programme programme)
    {
        if (programme == null)
        {
            throw new ArgumentException("Programme is required.");
        }

        if (string.IsNullOrWhiteSpace(programme.Title))
        {
            throw new ArgumentException("Title cannot be empty.");
        }

        // These limits match the column sizes in the programs table
        if (programme.Title.Length > 150)
        {
            throw new ArgumentException("Title cannot exceed 150 characters.");
        }

        if (programme.Description != null && programme.Description.Length > 500)
        {
            throw new ArgumentException("Description cannot exceed 500 characters.");
        }

        if (programme.EpisodeNumber != null && programme.EpisodeNumber < 1)
        {
            throw new ArgumentException("Episode number must be 1 or more.");
        }

        if (programme.SeasonNumber != null && programme.SeasonNumber < 1)
        {
            throw new ArgumentException("Season number must be 1 or more.");
        }

        // Under 24 hours, so a broadcast never ends at the same time it starts
        if (programme.DurationMinutes < 1 || programme.DurationMinutes > 1439)
        {
            throw new ArgumentException("Duration must be between 1 minute and 23 hours 59 minutes.");
        }

        // A film (no series) has no season or episode number
        if (programme.SeriesId == null && (programme.EpisodeNumber != null || programme.SeasonNumber != null))
        {
            throw new ArgumentException("Only a series episode can have a season or episode number.");
        }
    }
}
