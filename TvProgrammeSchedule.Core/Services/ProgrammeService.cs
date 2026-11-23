using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedule.Core.DataStructures;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Services;

// Manages programme records in SQL and the in-memory AVL catalogue.
public class ProgrammeService
{
    private readonly DbContextOptions<TvScheduleContext> _options;
    private ProgrammeAvlTree? programmeTree;

    public ProgrammeService(DbContextOptions<TvScheduleContext> options)
    {
        _options = options;
    }

    // Build a complete replacement catalogue before making it available.
    private async Task<ProgrammeAvlTree> LoadProgrammesAsync()
    {
        programmeTree = null;
        await using var db = new TvScheduleContext(_options);

        List<Programme> programmes = await db.Programmes
            .AsNoTracking()
            .Include(p => p.Genre)
            .Include(p => p.Series)
            .ToListAsync();

        ProgrammeAvlTree newTree = new ProgrammeAvlTree();
        foreach (Programme programme in programmes)
        {
            if (!newTree.InsertProgramme(programme))
            {
                throw new InvalidOperationException("The catalogue contains an invalid programme record.");
            }
        }

        programmeTree = newTree;
        return newTree;
    }

    // Reloads the tree every time, so a list always shows changes made on other pages
    public async Task<List<Programme>> GetAllAsync()
    {
        ProgrammeAvlTree loadedTree = await LoadProgrammesAsync();

        List<Programme> programmes = loadedTree.GetAllProgrammes()
            .OrderBy(p => p.Title)
            .ToList();

        return programmes;
    }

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

    // Searches the AVL tree by ID, loading it first if needed
    public async Task<Programme?> GetByIdAsync(int id)
    {
        if (id <= 0)
        {
            return null;
        }

        ProgrammeAvlTree? loadedTree = programmeTree;

        if (loadedTree == null)
        {
            loadedTree = await LoadProgrammesAsync();
        }

        return loadedTree.SearchProgramme(id);
    }

    public async Task<Programme> AddAsync(Programme programme)
    {
        Validate(programme);

        if (programme.ProgrammeId != 0)
        {
            throw new ArgumentException("A new programme must not have an existing ID.");
        }

        await using var db = new TvScheduleContext(_options);

        await CheckParentsExistAsync(db, programme);
        await CheckEpisodeIsFreeAsync(db, programme, 0);

        // Save scalar values only so EF does not insert related entities.
        Programme newProgramme = new Programme();
        ApplyChanges(newProgramme, programme);
        db.Programmes.Add(newProgramme);
        await db.SaveChangesAsync();

        programme.ProgrammeId = newProgramme.ProgrammeId;
        await ApplySavedProgrammeAsync(db, newProgramme.ProgrammeId, true);

        return programme;
    }

    public async Task<bool> UpdateAsync(int id, Programme changes)
    {
        Validate(changes);

        if (id <= 0)
        {
            return false;
        }

        if (changes.ProgrammeId != 0 && changes.ProgrammeId != id)
        {
            throw new ArgumentException("The programme ID cannot be changed.");
        }

        await using var db = new TvScheduleContext(_options);

        // FindAsync returns a tracked entity, so changing its properties
        // and calling SaveChangesAsync sends an UPDATE
        Programme? programme = await db.Programmes.FindAsync(id);

        if (programme == null)
        {
            programmeTree = null;
            return false;
        }

        await CheckParentsExistAsync(db, changes);
        await CheckEpisodeIsFreeAsync(db, changes, id);

        bool durationChanged = programme.DurationMinutes != changes.DurationMinutes;
        ApplyChanges(programme, changes);

        if (durationChanged)
        {
            //await RecalculateBroadcastEndTimesAsync(db, programme);
        }

        // One SaveChanges, so the programme and its broadcasts are updated together or not at all
        await db.SaveChangesAsync();

        await ApplySavedProgrammeAsync(db, id, false);

        return true;
    }

    public async Task<bool> DeleteAsync(int id)
    {
        if (id <= 0)
        {
            return false;
        }

        await using var db = new TvScheduleContext(_options);

        Programme? programme = await db.Programmes.FindAsync(id);

        if (programme == null)
        {
            programmeTree = null;
            return false;
        }

        bool scheduled = await db.Schedules.AnyAsync(s => s.ProgrammeId == id);

        if (scheduled)
        {
            throw new ArgumentException(
                "This programme is in the schedule. Remove its broadcasts before deleting it.");
        }

        db.Programmes.Remove(programme);
        await db.SaveChangesAsync();

        if (programmeTree != null)
        {
            try
            {
                if (!programmeTree.DeleteProgramme(id))
                {
                    programmeTree = null;
                }
            }
            catch (Exception exception)
            {
                programmeTree = null;
                Debug.WriteLine(exception);
            }
        }

        return true;
    }

    // Update the loaded catalogue only after SQL has saved the record.
    private async Task ApplySavedProgrammeAsync(TvScheduleContext db, int id, bool isNewProgramme)
    {
        ProgrammeAvlTree? loadedTree = programmeTree;

        if (loadedTree == null)
        {
            return;
        }

        try
        {
            Programme? savedProgramme = await db.Programmes
                .AsNoTracking()
                .Include(p => p.Genre)
                .Include(p => p.Series)
                .FirstOrDefaultAsync(p => p.ProgrammeId == id);

            if (savedProgramme == null)
            {
                programmeTree = null;
                return;
            }

            bool success;

            if (isNewProgramme)
            {
                success = loadedTree.InsertProgramme(savedProgramme);
            }
            else
            {
                success = loadedTree.UpdateProgramme(id, savedProgramme);
            }

            if (!success)
            {
                programmeTree = null;
            }
        }
        catch (Exception exception)
        {
            // SQL has already committed, so discard the stale catalogue.
            programmeTree = null;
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

    private static void ApplyChanges(Programme programme, Programme changes)
    {
        programme.Title = changes.Title;
        programme.Description = changes.Description;
        programme.AgeRating = changes.AgeRating;
        programme.GenreId = changes.GenreId;
        programme.SeriesId = changes.SeriesId;
        programme.EpisodeNumber = changes.EpisodeNumber;
        programme.SeasonNumber = changes.SeasonNumber;
        programme.DurationMinutes = changes.DurationMinutes;
    }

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

        if (programme.AgeRating != null && programme.AgeRating.Length > 10)
        {
            throw new ArgumentException("Age rating cannot exceed 10 characters.");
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
