using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Services;

// Series rules and database access, used by the Series page
public class SeriesService
{
    private readonly DbContextOptions<TvScheduleContext> _options;

    public SeriesService(DbContextOptions<TvScheduleContext> options)
    {
        _options = options;
    }

    // Read-only list sorted by name AsNoTracking because nothing is edited here
    public async Task<List<Series>> GetAllAsync()
    {
        await using var db = new TvScheduleContext(_options);

        List<Series> series = await db.SeriesList
            .AsNoTracking()
            .OrderBy(s => s.SeriesName)
            .ToListAsync();

        return series;
    }

    // Returns null when no series has this ID
    public async Task<Series?> GetByIdAsync(int id)
    {
        await using var db = new TvScheduleContext(_options);

        Series? series = await db.SeriesList
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.SeriesId == id);

        return series;
    }

    // Validates, saves and returns the series with its new ID
    public async Task<Series> AddAsync(Series series)
    {
        Validate(series);

        await using var db = new TvScheduleContext(_options);

        db.SeriesList.Add(series);
        await db.SaveChangesAsync();

        return series;
    }

    public async Task<bool> UpdateAsync(int id, Series changes)
    {
        Validate(changes);

        await using var db = new TvScheduleContext(_options);

        // Load the stored row; false is returned if it no longer exists
        Series? series = await db.SeriesList.FindAsync(id);

        if (series == null)
        {
            return false;
        }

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
        // Copy only the fields the user can edit and imported TMDB details stay unchanged
        series.SeriesName = changes.SeriesName;
        series.Description = changes.Description;
        series.StartDate = changes.StartDate;
        series.EndDate = changes.EndDate;

        await db.SaveChangesAsync();

        return true;
    }

        public async Task<bool> DeleteAsync(int id)
    {
        await using var db = new TvScheduleContext(_options);

        Series? series = await db.SeriesList.FindAsync(id);

        if (series == null)
        {
            return false;
        }

        // A series with episodes is kept, so no episode loses its parent
        bool inUse = await db.Programmes.AnyAsync(p => p.SeriesId == id);

        if (inUse)
        {
            throw new ArgumentException(
                "This series has programmes (episodes). Remove them from the series first.");
        }

        // Safe to delete because no programme uses this series
        db.SeriesList.Remove(series);
        await db.SaveChangesAsync();

        return true;
    }

    // Rejects bad input before anything is saved
    private static void Validate(Series series)
    {
        if (string.IsNullOrWhiteSpace(series.SeriesName))
        {
            throw new ArgumentException("Series name cannot be empty.");
        }

        

        if (series.StartDate != null && series.EndDate != null && series.EndDate < series.StartDate)
        {
            throw new ArgumentException("End date cannot be before the start date.");
        }
    }
}