using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Services;

public class GenreService
{
    private readonly DbContextOptions<TvScheduleContext> _options;

    public GenreService(DbContextOptions<TvScheduleContext> options)
    {
        _options = options;
    }

    public async Task<List<Genre>> GetAllAsync()
    {
        await using var db = new TvScheduleContext(_options);

        List<Genre> genres = await db.Genres
            .AsNoTracking()
            .OrderBy(g => g.Name)
            .ToListAsync();

        return genres;
    }

    public async Task<Genre?> GetByIdAsync(int id)
    {
        await using var db = new TvScheduleContext(_options);

        Genre? genre = await db.Genres
            .AsNoTracking()
            .FirstOrDefaultAsync(g => g.GenreId == id);

        return genre;
    }

    public async Task<Genre> AddAsync(string name, string? description)
    {
        ValidateName(name);

        await using var db = new TvScheduleContext(_options);

        await CheckNameIsFreeAsync(db, name, 0);

        var genre = new Genre
        {
            Name = name,
            Description = description
        };

        db.Genres.Add(genre);
        await db.SaveChangesAsync();

        return genre;
    }

    public async Task<bool> UpdateAsync(int id, string name, string? description)
    {
        ValidateName(name);

        await using var db = new TvScheduleContext(_options);

        Genre? genre = await db.Genres.FindAsync(id);

        if (genre == null)
        {
            return false;
        }

        await CheckNameIsFreeAsync(db, name, id);

        genre.Name = name;
        genre.Description = description;

        await db.SaveChangesAsync();

        return true;
    }

        public async Task<bool> DeleteAsync(int id)
    {
        await using var db = new TvScheduleContext(_options);

        Genre? genre = await db.Genres.FindAsync(id);

        if (genre == null)
        {
            return false;
        }

        bool inUse = await db.Programmes.AnyAsync(p => p.GenreId == id);

        if (inUse)
        {
            throw new ArgumentException(
                "This genre is used by one or more programmes. Change or delete those programmes first.");
        }

        db.Genres.Remove(genre);
        await db.SaveChangesAsync();

        return true;
    }

    // Ignores case, like the database's unique rule on genres.name
    private static async Task CheckNameIsFreeAsync(TvScheduleContext db, string name, int ignoreId)
    {
        string lowerName = name.Trim().ToLower();

        bool taken = await db.Genres.AnyAsync(g => g.Name.ToLower() == lowerName && g.GenreId != ignoreId);

        if (taken)
        {
            throw new ArgumentException("Another genre already uses that name.");
        }
    }

    private static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Genre name cannot be empty.");
        }
    }
}