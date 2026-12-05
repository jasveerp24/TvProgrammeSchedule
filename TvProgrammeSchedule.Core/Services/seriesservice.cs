using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Services;

public class SeriesService
{
    private readonly DbContextOptions<TvScheduleContext> _options;

    public SeriesService(DbContextOptions<TvScheduleContext> options)
    {
        _options = options;
    }

    public async Task<List<Series>> GetAllAsync()
    {
        await using var db = new TvScheduleContext(_options);

        List<Series> series = await db.SeriesList
            .AsNoTracking()
            .OrderBy(s => s.SeriesName)
            .ToListAsync();

        return series;
    }

    public async Task<Series?> GetByIdAsync(int id)
    {
        await using var db = new TvScheduleContext(_options);

        Series? series = await db.SeriesList
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.SeriesId == id);

        return series;
    }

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

        series.SeriesName = changes.SeriesName;
        series.Description = changes.Description;
        series.StartDate = changes.StartDate;
        series.EndDate = changes.EndDate;
        series.OriginalFirstAirDate = changes.StartDate;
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

        bool inUse = await db.Programmes.AnyAsync(p => p.SeriesId == id);

        if (inUse)
        {
            throw new ArgumentException(
                "This series has programmes (episodes). Remove them from the series first.");
        }

        db.SeriesList.Remove(series);
        await db.SaveChangesAsync();

        return true;
    }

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