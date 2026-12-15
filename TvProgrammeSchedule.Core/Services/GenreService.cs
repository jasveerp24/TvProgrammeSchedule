using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.DataStructures;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Services;

// Manages genres: listing, adding, editing and deleting. A cache of the genres sits in front of the database.
public class GenreService
{
    // The database options used to open a new context for each operation.
    private readonly DbContextOptions<TvScheduleContext> _options;

    // Holds the GenreHashTable and both locks (see SnapshotCache for the locking rules)
    private readonly SnapshotCache<Genre> cache;

    // Creates the service and sets up the genre cache.
    public GenreService(DbContextOptions<TvScheduleContext> options)
    {
        _options = options;

        cache = new SnapshotCache<Genre>(
            () => new GenreHashTable(),
            LoadAllAsync,
            genre => CopyGenre(genre)!);
    }

    // Adds a genre to the database and the cache. Runs inside the cache gate.
    private async Task<Genre> AddCoreAsync(
        string name, string? description)
    {
        await using var db = new TvScheduleContext(_options);

        await CheckNameIsFreeAsync(db, name, 0);

        var genre = new Genre
        {
            Name = name.Trim(),
            Description = description?.Trim()
        };

        db.Genres.Add(genre);

        try
        {
            await SaveAsync(db);
        }
        catch (DbUpdateException ex) when (DbErrors.IsDuplicate(ex))
        {
            throw UserFacingErrors.CreateException(
                "Another genre already uses that name. " +
                "Refresh and try again.", ex);
        }

        cache.Put(genre);
        return CopyGenre(genre)!;
    }

    // Changes a genre in the database and the cache. Runs inside the cache gate. Returns false when the genre no
    // longer exists.
    private async Task<bool> UpdateCoreAsync(
        int id, string name, string? description)
    {
        await using var db = new TvScheduleContext(_options);

        Genre? genre = await db.Genres.FindAsync(id);

        if (genre == null)
        {
            cache.Remove(id);
            return false;
        }

        await CheckNameIsFreeAsync(db, name, id);

        genre.Name = name.Trim();
        genre.Description = description?.Trim();

        try
        {
            await SaveAsync(db);
        }
        catch (DbUpdateException ex) when (DbErrors.IsDuplicate(ex))
        {
            throw UserFacingErrors.CreateException(
                "Another genre already uses that name. " +
                "Refresh and try again.", ex);
        }

        cache.Put(genre);
        return true;
    }

    // Deletes a genre from the database and the cache. Runs inside the cache gate. Returns false when the genre no
    // longer exists.
    private async Task<bool> DeleteCoreAsync(int id)
    {
        await using var db = new TvScheduleContext(_options);

        Genre? genre = await db.Genres.FindAsync(id);

        if (genre == null)
        {
            cache.Remove(id);
            return false;
        }

        bool inUse = await db.Programmes.AnyAsync(
            programme => programme.GenreId == id);

        if (inUse)
        {
            throw new ArgumentException(
                "This genre is used by one or more programmes. " +
                "Change or delete those programmes first.");
        }

        bool usedBySeries = await db.SeriesList.AnyAsync(series => series.primaryGenreId == id);
        if (usedBySeries)
        {
            throw new ArgumentException("This genre is assigned to one or more series. Change their primary genre first.");
        }

        var assignments = await db.ChannelGenres
            .Where(link => link.GenreId == id)
            .ToListAsync();

        db.ChannelGenres.RemoveRange(assignments);
        db.Genres.Remove(genre);

        try
        {
            await SaveAsync(db);
        }
        catch (DbUpdateException ex) when (DbErrors.IsInUse(ex))
        {
            throw UserFacingErrors.CreateException(
                "This genre is used by programmes or series. " +
                "Change their genre first. Refresh and try again.", ex);
        }

        cache.Remove(id);
        return true;
    }

    // Keeps the existing case-insensitive name check.
    private async Task CheckNameIsFreeAsync(
        TvScheduleContext db, string name, int ignoreId)
    {
        string lowerName = name.Trim().ToLower();

        bool taken = await db.Genres.AnyAsync(
            genre => genre.Name.ToLower() == lowerName &&
                     genre.GenreId != ignoreId);

        if (taken)
        {
            throw new ArgumentException(
                "Another genre already uses that name.");
        }
    }

    // Another app (or SSMS) changed or deleted the row after it was read.
    private static async Task SaveAsync(TvScheduleContext db)
    {
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw UserFacingErrors.CreateException(
                "This genre or its channel assignments changed or were " +
                "removed while saving. Refresh and try again.", ex);
        }
    }

    // Limits match the genres table: name varchar(100), description varchar(255).
    private static void ValidateGenre(string name, string? description)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Genre name cannot be empty.");
        }

        if (name.Trim().Length > 100)
        {
            throw new ArgumentException(
                "Genre name cannot be longer than 100 characters.");
        }

        if (description != null && description.Trim().Length > 255)
        {
            throw new ArgumentException(
                "Genre description cannot be longer than 255 characters.");
        }
    }

    // Reads every genre from the database. Used to fill the cache.
    private async Task<List<Genre>> LoadAllAsync()
    {
        await using var db = new TvScheduleContext(_options);
        return await db.Genres.AsNoTracking().ToListAsync();
    }

    // Returns a copy of the genre, or null when there is none.
    private static Genre? CopyGenre(Genre? record)
    {
        if (record == null) return null;

        return new Genre
        {
            GenreId = record.GenreId,
            Name = record.Name,
            Description = record.Description
        };
    }

    // Returns every genre sorted by name.
    public async Task<List<Genre>> GetAllAsync()
    {
        Genre[] genres = await cache.GetAllAsync();
        return genres.OrderBy(genre => genre.Name).ToList();
    }

    // Returns the genre with this ID, or null when there is none.
    public Task<Genre?> GetByIdAsync(int id) => cache.GetByIdAsync(id);

    // Picks up changes made by another service instance or app
    public Task RefreshAsync() => cache.RefreshAsync();

    // Adds a genre after checking its name and description. Throws an exception when the name is already used.
    public async Task<Genre> AddAsync(
        string name, string? description)
    {
        ValidateGenre(name, description);

        return await cache.WriteAsync(() => AddCoreAsync(name, description));
    }

    // Changes a genre after checking its name and description. Returns false when the genre no longer exists.
    public async Task<bool> UpdateAsync(
        int id, string name, string? description)
    {
        ValidateGenre(name, description);

        return await cache.WriteAsync(() => UpdateCoreAsync(id, name, description));
    }

    // Deletes a genre. Throws an exception when a series still uses it. Returns false when the genre no longer
    // exists.
    public Task<bool> DeleteAsync(int id) =>
        cache.WriteAsync(() => DeleteCoreAsync(id));

    // Returns the channels that carry this genre.
    public async Task<List<Channel>> GetChannelsAsync(int genreId)
    {
        if (genreId <= 0)
        {
            throw new ArgumentException("Select a saved genre.");
        }

        await using var db = new TvScheduleContext(_options);

        return await db.ChannelGenres
            .AsNoTracking()
            .Where(link => link.GenreId == genreId)
            .Select(link => link.Channel)
            .OrderBy(channel => channel.ChannelNum)
            .ToListAsync();
    }
}
