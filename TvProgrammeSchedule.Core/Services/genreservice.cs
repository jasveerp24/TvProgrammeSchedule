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

    private readonly DbContextOptions<TvScheduleContext> options;
    private readonly AuthenticationService? authentication;

    private GenreHashTable? cache;

    public GenreService(
        DbContextOptions<TvScheduleContext> options,
        AuthenticationService? authentication = null)
    {
        this.options = options
            ?? throw new ArgumentNullException(nameof(options));

        this.authentication = authentication;
    }

    public async Task<List<Genre>> GetAllAsync()
    {
        while (true)
        {
            // GenreHashTable already returns copies.
            Genre[]? records =
                cacheLock.Read(() => cache?.ToArray());

            if (records != null)
                return records.OrderBy(genre => genre.Name).ToList();

            await EnsureLoadedAsync();
        }
    }

    public async Task<Genre?> GetByIdAsync(int id)
    {
        if (id <= 0) return null;

        while (true)
        {
            bool loaded = false;

            Genre? record = cacheLock.Read(() =>
            {
                if (cache == null) return null;

                loaded = true;
                return cache.FindById(id);
            });

            if (loaded) return record;

            await EnsureLoadedAsync();
        }
    }

    public async Task<Genre> AddAsync(
        string name,
        string? description)
    {
        int actorId = ServiceAuthorization.RequireWriter(
            authentication, allowScheduler: true);

        Validate(name, description);

        await cacheGate.WaitAsync();

        try
        {
            await using var db = new TvScheduleContext(options);

            AssertUnlocked();
            await ServiceAuthorization.CheckWriterAsync(
                db, authentication, actorId, allowScheduler: true);

            await CheckNameIsFreeAsync(db, name, 0);

            var genre = new Genre
            {
                Name = name.Trim(),
                Description = description?.Trim()
            };

            db.Genres.Add(genre);

            await SaveAsync(db, actorId);
            UpdateCache(genre);

            return genre;
        }
        finally
        {
            cacheGate.Release();
        }
    }

    public async Task<bool> UpdateAsync(
        int id,
        string name,
        string? description)
    {
        int actorId = ServiceAuthorization.RequireWriter(
            authentication, allowScheduler: true);

        Validate(name, description);

        await cacheGate.WaitAsync();

        try
        {
            await using var db = new TvScheduleContext(options);

            AssertUnlocked();
            await ServiceAuthorization.CheckWriterAsync(
                db, authentication, actorId, allowScheduler: true);

            AssertUnlocked();
            Genre? genre = await db.Genres.FindAsync(id);

            if (genre == null)
            {
                RemoveCachedGenre(id);
                return false;
            }

            await CheckNameIsFreeAsync(db, name, id);

            genre.Name = name.Trim();
            genre.Description = description?.Trim();

            await SaveAsync(db, actorId);
            UpdateCache(genre);

            return true;
        }
        finally
        {
            cacheGate.Release();
        }
    }

    public async Task<bool> DeleteAsync(int id)
    {
        int actorId = ServiceAuthorization.RequireWriter(
            authentication, allowScheduler: true);

        await cacheGate.WaitAsync();

        try
        {
            await using var db = new TvScheduleContext(options);

            AssertUnlocked();
            await ServiceAuthorization.CheckWriterAsync(
                db, authentication, actorId, allowScheduler: true);

            AssertUnlocked();
            Genre? genre = await db.Genres.FindAsync(id);

            if (genre == null)
            {
                RemoveCachedGenre(id);
                return false;
            }

            AssertUnlocked();

            if (await db.Programmes.AnyAsync(
                programme => programme.GenreId == id))
            {
                throw new ArgumentException(
                    "This genre is used by one or more programmes. " +
                    "Change or delete those programmes first.");
            }

            AssertUnlocked();

            var links = await db.ChannelGenres
                .Where(link => link.GenreId == id)
                .ToListAsync();

            db.ChannelGenres.RemoveRange(links);
            db.Genres.Remove(genre);

            await SaveAsync(db, actorId, deleting: true);
            RemoveCachedGenre(id);

            return true;
        }
        finally
        {
            cacheGate.Release();
        }
    }

    private async Task SaveAsync(
        TvScheduleContext db,
        int actorId,
        bool deleting = false)
    {
        ServiceAuthorization.RequireSameWriter(
            authentication, actorId, allowScheduler: true);

        AssertUnlocked();

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException error)
        {
            throw new ArgumentException(
                "This genre or its assignments changed or were " +
                "removed while saving. Refresh and try again.", error);
        }
        catch (DbUpdateException error)
            when (DbErrors.IsDuplicate(error))
        {
            throw new ArgumentException(
                "Another genre already uses that name. " +
                "Refresh and try again.", error);
        }
        catch (DbUpdateException error)
            when (deleting && DbErrors.IsInUse(error))
        {
            throw new ArgumentException(
                "This genre is used by programmes. Change or delete " +
                "those programmes first. Refresh and try again.", error);
        }
    }

    private async Task CheckNameIsFreeAsync(
        TvScheduleContext db,
        string name,
        int ignoreId)
    {
        string lowerName = name.Trim().ToLower();

        AssertUnlocked();

        if (await db.Genres.AnyAsync(
            genre => genre.Name.ToLower() == lowerName &&
                     genre.GenreId != ignoreId))
        {
            throw new ArgumentException(
                "Another genre already uses that name.");
        }
    }

    private static void Validate(
        string name,
        string? description)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Genre name cannot be empty.");

        if (name.Trim().Length > 100)
        {
            throw new ArgumentException(
                "Genre name cannot be longer than 100 characters.");
        }

        if (description != null &&
            description.Trim().Length > 255)
        {
            throw new ArgumentException(
                "Genre description cannot be longer than 255 characters.");
        }
    }

    public async Task<List<Channel>> GetChannelsAsync(int genreId)
    {
        if (genreId <= 0)
            throw new ArgumentException("Select a saved genre.");

        await using var db = new TvScheduleContext(options);

        AssertUnlocked();

        return await db.ChannelGenres
            .AsNoTracking()
            .Where(link => link.GenreId == genreId)
            .Select(link => link.Channel)
            .OrderBy(channel => channel.ChannelNum)
            .ToListAsync();
    }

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
            if (cacheLock.Read(() => cache == null))
                await LoadSnapshotAsync();
        }
        finally
        {
            cacheGate.Release();
        }
    }

    private async Task LoadSnapshotAsync()
    {
        await using var db = new TvScheduleContext(options);

        AssertUnlocked();

        var records = await db.Genres
            .AsNoTracking()
            .ToListAsync();

        var loaded = new GenreHashTable();

        foreach (Genre record in records)
            loaded.Insert(record);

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
                if (!cache.Update(record))
                    cache.Insert(record);
            }
            catch (Exception error)
            {
                Debug.WriteLine(error);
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
            catch (Exception error)
            {
                Debug.WriteLine(error);
                cache = null;
            }
        });
    }

    private void AssertUnlocked()
    {
        Debug.Assert(!cacheLock.IsHeldByCurrentThread);
    }
}
