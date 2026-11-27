using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.DataStructures;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Services;

public class GenreService
{
    private readonly SemaphoreSlim cacheGate = new(1, 1);
    private readonly WriteLock cacheLock = new WriteLock();

    private GenreHashTable? cache;

    private readonly DbContextOptions<TvScheduleContext> _options;

    public GenreService(DbContextOptions<TvScheduleContext> options)
    {
        _options = options;
    }

    private async Task<List<Genre>> GetAllCoreAsync()
    {
        while (true)
        {
            Genre[]? genres = cacheLock.Read<Genre[]?>(() =>
            {
                if (cache == null) return null;

                Genre[] records = cache.ToArray();
                var copies = new Genre[records.Length];

                for (int i = 0; i < records.Length; i++)
                {
                    copies[i] = CopyGenre(records[i])!;
                }

                return copies;
            });

            if (genres != null)
            {
                // Sort the copies after releasing the read lock.
                return genres.OrderBy(genre => genre.Name).ToList();
            }

            await EnsureLoadedAsync();
        }
    }

    private async Task<Genre?> GetByIdCoreAsync(int id)
    {
        if (id <= 0) return null;

        while (true)
        {
            bool cacheLoaded = false;

            Genre? genre = cacheLock.Read<Genre?>(() =>
            {
                if (cache == null) return null;

                cacheLoaded = true;
                return CopyGenre(cache.FindById(id));
            });

            if (cacheLoaded) return genre;

            await EnsureLoadedAsync();
        }
    }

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
            Debug.Assert(!cacheLock.IsHeldByCurrentThread);
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (DbErrors.IsDuplicate(ex))
        {
            throw new ArgumentException(
                "Another genre already uses that name. " +
                "Refresh and try again.", ex);
        }

        UpdateCache(genre);
        return CopyGenre(genre)!;
    }

    private async Task<bool> UpdateCoreAsync(
        int id, string name, string? description)
    {
        await using var db = new TvScheduleContext(_options);

        Debug.Assert(!cacheLock.IsHeldByCurrentThread);
        Genre? genre = await db.Genres.FindAsync(id);

        if (genre == null)
        {
            RemoveCachedGenre(id);
            return false;
        }

        await CheckNameIsFreeAsync(db, name, id);

        genre.Name = name.Trim();
        genre.Description = description?.Trim();

        try
        {
            Debug.Assert(!cacheLock.IsHeldByCurrentThread);
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (DbErrors.IsDuplicate(ex))
        {
            throw new ArgumentException(
                "Another genre already uses that name. " +
                "Refresh and try again.", ex);
        }

        UpdateCache(genre);
        return true;
    }

    private async Task<bool> DeleteCoreAsync(int id)
    {
        await using var db = new TvScheduleContext(_options);

        Debug.Assert(!cacheLock.IsHeldByCurrentThread);
        Genre? genre = await db.Genres.FindAsync(id);

        if (genre == null)
        {
            RemoveCachedGenre(id);
            return false;
        }

        Debug.Assert(!cacheLock.IsHeldByCurrentThread);
        bool inUse = await db.Programmes.AnyAsync(
            programme => programme.GenreId == id);

        if (inUse)
        {
            throw new ArgumentException(
                "This genre is used by one or more programmes. " +
                "Change or delete those programmes first.");
        }

        Debug.Assert(!cacheLock.IsHeldByCurrentThread);
        var assignments = await db.ChannelGenres
            .Where(link => link.GenreId == id)
            .ToListAsync();

        db.ChannelGenres.RemoveRange(assignments);
        db.Genres.Remove(genre);

        try
        {
            Debug.Assert(!cacheLock.IsHeldByCurrentThread);
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (DbErrors.IsInUse(ex))
        {
            throw new ArgumentException(
                "This genre is used by one or more programmes. " +
                "Change or delete those programmes first. " +
                "Refresh and try again.", ex);
        }

        RemoveCachedGenre(id);
        return true;
    }

    // Keeps the existing case-insensitive name check.
    private async Task CheckNameIsFreeAsync(
        TvScheduleContext db, string name, int ignoreId)
    {
        string lowerName = name.Trim().ToLower();

        Debug.Assert(!cacheLock.IsHeldByCurrentThread);
        bool taken = await db.Genres.AnyAsync(
            genre => genre.Name.ToLower() == lowerName &&
                     genre.GenreId != ignoreId);

        if (taken)
        {
            throw new ArgumentException(
                "Another genre already uses that name.");
        }
    }

    private static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Genre name cannot be empty.");
        }
    }

    // Refresh is required for changes made by another service instance or app.
    public async Task RefreshAsync()
    {
        await cacheGate.WaitAsync();

        try
        {
            await LoadSnapshotAsync();
        }
        finally
        {
            cacheGate.Release();
        }
    }

    private async Task EnsureLoadedAsync()
    {
        if (cacheLock.Read(() => cache != null)) return;

        await cacheGate.WaitAsync();

        try
        {
            // Another caller may have loaded the cache while we waited.
            if (cacheLock.Read(() => cache == null))
            {
                await LoadSnapshotAsync();
            }
        }
        finally
        {
            cacheGate.Release();
        }
    }

    // Called only while cacheGate is held.
    private async Task LoadSnapshotAsync()
    {
        await using var db = new TvScheduleContext(_options);

        Debug.Assert(!cacheLock.IsHeldByCurrentThread);
        var records = await db.Genres.AsNoTracking().ToListAsync();

        var loaded = new GenreHashTable();

        foreach (Genre record in records)
        {
            loaded.Insert(CopyGenre(record)!);
        }

        // Publish only the complete replacement.
        // A failed load leaves the previous cache available.
        cacheLock.Write(() =>
        {
            cache = loaded;
        });
    }

    private void UpdateCache(Genre record)
    {
        cacheLock.Write(() =>
        {
            if (cache == null) return;

            try
            {
                Genre stored = CopyGenre(record)!;

                if (!cache.Update(stored))
                {
                    cache.Insert(stored);
                }
            }
            catch
            {
                // SQL already saved. The next read reloads from SQL.
                cache = null;
            }
        });
    }

    private void RemoveCachedGenre(int id)
    {
        if (id <= 0) return;

        cacheLock.Write(() =>
        {
            if (cache == null) return;

            try
            {
                cache.Delete(id);
            }
            catch
            {
                // Reload on the next read if the cache operation failed.
                cache = null;
            }
        });
    }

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

    public Task<List<Genre>> GetAllAsync()
    {
        return GetAllCoreAsync();
    }

    public Task<Genre?> GetByIdAsync(int id)
    {
        return GetByIdCoreAsync(id);
    }

    public async Task<Genre> AddAsync(
        string name, string? description)
    {
        ValidateName(name);

        await cacheGate.WaitAsync();

        try
        {
            return await AddCoreAsync(name, description);
        }
        finally
        {
            cacheGate.Release();
        }
    }

    public async Task<bool> UpdateAsync(
        int id, string name, string? description)
    {
        ValidateName(name);

        await cacheGate.WaitAsync();

        try
        {
            return await UpdateCoreAsync(id, name, description);
        }
        finally
        {
            cacheGate.Release();
        }
    }

    public async Task<bool> DeleteAsync(int id)
    {
        await cacheGate.WaitAsync();

        try
        {
            return await DeleteCoreAsync(id);
        }
        finally
        {
            cacheGate.Release();
        }
    }

    public async Task<List<Channel>> GetChannelsAsync(int genreId)
    {
        if (genreId <= 0)
        {
            throw new ArgumentException("Select a saved genre.");
        }

        await using var db = new TvScheduleContext(_options);

        Debug.Assert(!cacheLock.IsHeldByCurrentThread);
        return await db.ChannelGenres
            .AsNoTracking()
            .Where(link => link.GenreId == genreId)
            .Select(link => link.Channel)
            .OrderBy(channel => channel.ChannelNum)
            .ToListAsync();
    }
}
