using System.Threading;
using TvProgrammeSchedulingSystem.DataStructures;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Services;

public class GenreService
{
    private readonly SemaphoreSlim cacheGate = new(1, 1);
    private GenreHashTable? cache;

    private readonly DbContextOptions<TvScheduleContext> _options;

    public GenreService(DbContextOptions<TvScheduleContext> options)
    {
        _options = options;
    }

    private async Task<List<Genre>> GetAllCoreAsync()
    {
        await EnsureLoadedAsync();
        return cache!.ToArray().OrderBy(c => c.Name).ToList();
    }

    private async Task<Genre?> GetByIdCoreAsync(int id)
    {
        if (id <= 0) return null;
        await EnsureLoadedAsync();
        return cache!.FindById(id);
    }

    private async Task<Genre> AddCoreAsync(string name, string? description)
    {
        ValidateName(name);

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
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (DbErrors.IsDuplicate(ex))
        {
            throw new ArgumentException(
                "Another genre already uses that name. Refresh and try again.", ex);
        }
        UpdateCache(genre);

        return genre;
    }

    private async Task<bool> UpdateCoreAsync(int id, string name, string? description)
    {
        ValidateName(name);

        await using var db = new TvScheduleContext(_options);

        Genre? genre = await db.Genres.FindAsync(id);

        if (genre == null)
        {
            if (id > 0) cache?.Delete(id);
            return false;
        }

        await CheckNameIsFreeAsync(db, name, id);

        genre.Name = name.Trim();
        genre.Description = description?.Trim();

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (DbErrors.IsDuplicate(ex))
        {
            throw new ArgumentException(
                "Another genre already uses that name. Refresh and try again.", ex);
        }
        UpdateCache(genre);

        return true;
    }

    private async Task<bool> DeleteCoreAsync(int id)
    {
        await using var db = new TvScheduleContext(_options);

        Genre? genre = await db.Genres.FindAsync(id);

        if (genre == null)
        {
            if (id > 0) cache?.Delete(id);
            return false;
        }

        bool inUse = await db.Programmes.AnyAsync(p => p.GenreId == id);

        if (inUse)
        {
            throw new ArgumentException(
                "This genre is used by one or more programmes. Change or delete those programmes first.");
        }

        var assignments = await db.ChannelGenres.Where(link => link.GenreId == id).ToListAsync();
        db.ChannelGenres.RemoveRange(assignments);
        db.Genres.Remove(genre);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (DbErrors.IsInUse(ex))
        {
            throw new ArgumentException(
                "This genre is used by one or more programmes. Change or delete those programmes first. Refresh and try again.", ex);
        }
        cache?.Delete(id);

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

    // Explicit refresh is required for changes from another service instance or application.
    public async Task RefreshAsync()
    {
        await cacheGate.WaitAsync();
        try { await LoadSnapshotAsync(); }
        finally { cacheGate.Release(); }
    }

    private async Task EnsureLoadedAsync()
    {
        if (cache == null) await LoadSnapshotAsync();
    }

    private async Task LoadSnapshotAsync()
    {
        await using var db = new TvScheduleContext(_options);
        var records = await db.Genres.AsNoTracking().ToListAsync();
        var loaded = new GenreHashTable();
        foreach (var record in records) loaded.Insert(record);
        // Publish only a complete load. A failed refresh retains the previous snapshot.
        cache = loaded;
    }

    private void UpdateCache(Genre record)
    {
        if (cache == null) return;
        try
        {
            if (!cache.Update(record)) cache.Insert(record);
        }
        catch
        {
            // SQL already saved. Discard this snapshot; the next read reloads it.
            cache = null;
        }
    }

    public async Task<List<Genre>> GetAllAsync()
    {
        await cacheGate.WaitAsync();
        try { return await GetAllCoreAsync(); }
        catch { cache = null; throw; }
        finally { cacheGate.Release(); }
    }

    public async Task<Genre?> GetByIdAsync(int id)
    {
        await cacheGate.WaitAsync();
        try { return await GetByIdCoreAsync(id); }
        catch { cache = null; throw; }
        finally { cacheGate.Release(); }
    }

    public async Task<Genre> AddAsync(string name, string? description)
    {
        await cacheGate.WaitAsync();
        try { return await AddCoreAsync(name, description); }
        catch { cache = null; throw; }
        finally { cacheGate.Release(); }
    }

    public async Task<bool> UpdateAsync(int id, string name, string? description)
    {
        await cacheGate.WaitAsync();
        try { return await UpdateCoreAsync(id, name, description); }
        catch { cache = null; throw; }
        finally { cacheGate.Release(); }
    }

    public async Task<bool> DeleteAsync(int id)
    {
        await cacheGate.WaitAsync();
        try { return await DeleteCoreAsync(id); }
        catch { cache = null; throw; }
        finally { cacheGate.Release(); }
    }

    public async Task<List<Channel>> GetChannelsAsync(int genreId)
    {
        if (genreId <= 0) throw new ArgumentException("Select a saved genre.");
        await using var db = new TvScheduleContext(_options);
        return await db.ChannelGenres.AsNoTracking().Where(link => link.GenreId == genreId)
            .Select(link => link.Channel).OrderBy(channel => channel.ChannelNum).ToListAsync();
    }
}
