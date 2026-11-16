using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Services;

public class ProgrammeService
{
    private readonly DbContextOptions<TvScheduleContext> _options;

    public ProgrammeService(DbContextOptions<TvScheduleContext> options)
    {
        _options = options;
    }

    public async Task<List<Programme>> GetAllAsync()
    {
        await using var db = new TvScheduleContext(_options);

        
        List<Programme> programmes = await db.Programmes
            .AsNoTracking()
            .Include(p => p.Genre)
            .Include(p => p.Series)
            .OrderBy(p => p.BroadcastDate)
            .ToListAsync();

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
            .OrderBy(p => p.BroadcastDate)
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

    public async Task<Programme?> GetByIdAsync(int id)
    {
        await using var db = new TvScheduleContext(_options);

        Programme? programme = await db.Programmes
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.ProgrammeId == id);

        return programme;
    }

    public async Task<Programme> AddAsync(Programme programme)
    {
        Validate(programme);

        await using var db = new TvScheduleContext(_options);

        await CheckParentsExistAsync(db, programme);

        db.Programmes.Add(programme);
        await db.SaveChangesAsync();

        return programme;
    }

    public async Task<bool> UpdateAsync(int id, Programme changes)
    {
        Validate(changes);

        await using var db = new TvScheduleContext(_options);

        // FindAsync returns a tracked entity, so changing its properties
        // and calling SaveChangesAsync sends an UPDATE
        Programme? programme = await db.Programmes.FindAsync(id);

        if (programme == null)
        {
            return false;
        }

        await CheckParentsExistAsync(db, changes);

        programme.Title = changes.Title;
        programme.Description = changes.Description;
        programme.AgeRating = changes.AgeRating;
        programme.GenreId = changes.GenreId;
        programme.SeriesId = changes.SeriesId;
        programme.EpisodeNumber = changes.EpisodeNumber;
        programme.SeasonNumber = changes.SeasonNumber;
        programme.BroadcastDate = changes.BroadcastDate;

        await db.SaveChangesAsync();

        return true;
    }

        public async Task<bool> DeleteAsync(int id)
    {
        await using var db = new TvScheduleContext(_options);

        Programme? programme = await db.Programmes.FindAsync(id);

        if (programme == null)
        {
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

        return true;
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

    
    private static void Validate(Programme programme)
    {
        if (string.IsNullOrWhiteSpace(programme.Title))
        {
            throw new ArgumentException("Title cannot be empty.");
        }

        if (programme.EpisodeNumber != null && programme.EpisodeNumber < 1)
        {
            throw new ArgumentException("Episode number must be 1 or more.");
        }

        if (programme.SeasonNumber != null && programme.SeasonNumber < 1)
        {
            throw new ArgumentException("Season number must be 1 or more.");
        }
    }
}