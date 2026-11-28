using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.DataStructures;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Services;

public class ChannelService
{
    public static readonly string[] Timezones =
    {
        "UTC-8", "UTC-5", "UTC+0", "UTC+1", "UTC+2", "UTC+3",
        "UTC+4", "UTC+5:30", "UTC+6", "UTC+8", "UTC+9", "UTC+10"
    };

    private readonly SemaphoreSlim cacheGate = new(1, 1);
    private readonly WriteLock cacheLock = new WriteLock();

    private readonly DbContextOptions<TvScheduleContext> options;
    private readonly AuthenticationService? authentication;

    private ChannelHashTable? cache;

    public ChannelService(
        DbContextOptions<TvScheduleContext> options,
        AuthenticationService? authentication = null)
    {
        this.options = options
            ?? throw new ArgumentNullException(nameof(options));

        this.authentication = authentication;
    }

    public async Task<List<Channel>> GetAllAsync()
    {
        while (true)
        {
            // ChannelHashTable already returns copies.
            Channel[]? records =
                cacheLock.Read(() => cache?.ToArray());

            if (records != null)
            {
                return records
                    .OrderBy(channel => channel.ChannelNum)
                    .ToList();
            }

            await EnsureLoadedAsync();
        }
    }

    public async Task<Channel?> GetByIdAsync(int id)
    {
        if (id <= 0) return null;

        while (true)
        {
            bool loaded = false;

            Channel? record = cacheLock.Read(() =>
            {
                if (cache == null) return null;

                loaded = true;
                return cache.FindById(id);
            });

            if (loaded) return record;

            await EnsureLoadedAsync();
        }
    }

    public async Task<Channel> AddAsync(
        string name,
        int channelNum,
        string timezone)
    {
        int actorId =
            ServiceAuthorization.RequireWriter(authentication);

        timezone = ValidateChannel(name, channelNum, timezone);

        await cacheGate.WaitAsync();

        try
        {
            await using var db = new TvScheduleContext(options);

            AssertUnlocked();
            await ServiceAuthorization.CheckWriterAsync(
                db, authentication, actorId);

            await CheckNumberIsFreeAsync(db, channelNum, 0);
            await CheckNameIsFreeAsync(db, name, 0);

            var channel = new Channel
            {
                Name = name.Trim(),
                ChannelNum = channelNum,
                Timezone = timezone
            };

            db.Channels.Add(channel);

            await SaveAsync(db, authentication, actorId);
            UpdateCache(channel);

            return channel;
        }
        finally
        {
            cacheGate.Release();
        }
    }

    public async Task<bool> UpdateAsync(
        int id,
        string name,
        int channelNum,
        string timezone)
    {
        int actorId =
            ServiceAuthorization.RequireWriter(authentication);

        timezone = ValidateChannel(name, channelNum, timezone);

        await cacheGate.WaitAsync();

        try
        {
            await using var db = new TvScheduleContext(options);

            AssertUnlocked();
            await ServiceAuthorization.CheckWriterAsync(
                db, authentication, actorId);

            AssertUnlocked();
            Channel? channel = await db.Channels.FindAsync(id);

            if (channel == null)
            {
                RemoveCachedChannel(id);
                return false;
            }

            await CheckNumberIsFreeAsync(db, channelNum, id);
            await CheckNameIsFreeAsync(db, name, id);

            channel.Name = name.Trim();
            channel.ChannelNum = channelNum;
            channel.Timezone = timezone;

            await SaveAsync(db, authentication, actorId);
            UpdateCache(channel);

            return true;
        }
        finally
        {
            cacheGate.Release();
        }
    }

    public async Task<bool> DeleteAsync(int id)
    {
        int actorId =
            ServiceAuthorization.RequireWriter(authentication);

        await cacheGate.WaitAsync();

        try
        {
            await using var db = new TvScheduleContext(options);

            AssertUnlocked();
            await ServiceAuthorization.CheckWriterAsync(
                db, authentication, actorId);

            AssertUnlocked();
            Channel? channel = await db.Channels.FindAsync(id);

            if (channel == null)
            {
                RemoveCachedChannel(id);
                return false;
            }

            AssertUnlocked();

            if (await db.Schedules.AnyAsync(
                schedule => schedule.ChannelId == id))
            {
                throw new ArgumentException(
                    "This channel has scheduled broadcasts. " +
                    "Remove them before deleting the channel.");
            }

            AssertUnlocked();

            var links = await db.ChannelGenres
                .Where(link => link.ChannelId == id)
                .ToListAsync();

            db.ChannelGenres.RemoveRange(links);
            db.Channels.Remove(channel);

            await SaveAsync(
                db, authentication, actorId, deleting: true);

            RemoveCachedChannel(id);
            return true;
        }
        finally
        {
            cacheGate.Release();
        }
    }

    public async Task<Channel> SaveWithGenresAsync(
        int id,
        string name,
        int channelNum,
        string timezone,
        int[] genreIds,
        AuthenticationService authentication)
    {
        int actorId =
            ServiceAuthorization.RequireWriter(authentication);

        if (id < 0)
            throw new ArgumentException("Invalid channel ID.");

        if (genreIds == null)
            throw new ArgumentNullException(nameof(genreIds));

        var selectedIds = (int[])genreIds.Clone();

        for (int i = 0; i < selectedIds.Length; i++)
        {
            if (selectedIds[i] <= 0)
                throw new ArgumentException("Invalid genre ID.");

            for (int j = 0; j < i; j++)
            {
                if (selectedIds[j] == selectedIds[i])
                {
                    throw new ArgumentException(
                        "A genre can only be assigned once.");
                }
            }
        }

        timezone = ValidateChannel(name, channelNum, timezone);

        await cacheGate.WaitAsync();

        try
        {
            await using var db = new TvScheduleContext(options);

            AssertUnlocked();
            await ServiceAuthorization.CheckWriterAsync(
                db, authentication, actorId);

            await CheckNumberIsFreeAsync(db, channelNum, id);
            await CheckNameIsFreeAsync(db, name, id);

            foreach (int genreId in selectedIds)
            {
                AssertUnlocked();

                if (!await db.Genres.AnyAsync(
                    genre => genre.GenreId == genreId))
                {
                    throw new ArgumentException(
                        "A selected genre no longer exists. " +
                        "Refresh and try again.");
                }
            }

            Channel channel;

            if (id == 0)
            {
                channel = new Channel();
                db.Channels.Add(channel);
            }
            else
            {
                AssertUnlocked();
                Channel? found = await db.Channels.FindAsync(id);

                if (found == null)
                {
                    RemoveCachedChannel(id);

                    throw new ArgumentException(
                        "This channel no longer exists.");
                }

                channel = found;
            }

            channel.Name = name.Trim();
            channel.ChannelNum = channelNum;
            channel.Timezone = timezone;

            AssertUnlocked();

            var existing = id == 0
                ? new List<ChannelGenre>()
                : await db.ChannelGenres
                    .Where(link => link.ChannelId == id)
                    .ToListAsync();

            foreach (ChannelGenre link in existing)
            {
                bool keep = false;

                foreach (int genreId in selectedIds)
                {
                    if (link.GenreId == genreId)
                        keep = true;
                }

                if (!keep)
                    db.ChannelGenres.Remove(link);
            }

            foreach (int genreId in selectedIds)
            {
                bool exists = false;

                foreach (ChannelGenre link in existing)
                {
                    if (link.GenreId == genreId)
                        exists = true;
                }

                if (!exists)
                {
                    db.ChannelGenres.Add(new ChannelGenre
                    {
                        Channel = channel,
                        GenreId = genreId
                    });
                }
            }

            // The channel and its assignments are saved together.
            await SaveAsync(
                db, authentication, actorId, withGenres: true);

            UpdateCache(channel);
            return channel;
        }
        finally
        {
            cacheGate.Release();
        }
    }

    private async Task SaveAsync(
        TvScheduleContext db,
        AuthenticationService? session,
        int actorId,
        bool deleting = false,
        bool withGenres = false)
    {
        ServiceAuthorization.RequireSameWriter(session, actorId);

        AssertUnlocked();

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException error)
        {
            throw new ArgumentException(
                "This channel or its assignments changed or were " +
                "removed while saving. Refresh and try again.", error);
        }
        catch (DbUpdateException error)
            when (DbErrors.IsDuplicate(error))
        {
            string message = withGenres
                ? "The channel name, number or selected genres " +
                  "conflict with an existing record."
                : "Another channel already uses that name or channel number.";

            throw new ArgumentException(
                message + " Refresh and try again.", error);
        }
        catch (DbUpdateException error)
            when ((deleting || withGenres) && DbErrors.IsInUse(error))
        {
            string message = deleting
                ? "This channel has scheduled broadcasts. " +
                  "Remove them before deleting the channel."
                : "A selected genre no longer exists.";

            throw new ArgumentException(
                message + " Refresh and try again.", error);
        }
    }

    private async Task CheckNumberIsFreeAsync(
        TvScheduleContext db,
        int channelNum,
        int ignoreId)
    {
        AssertUnlocked();

        if (await db.Channels.AnyAsync(
            channel => channel.ChannelNum == channelNum &&
                       channel.ChannelId != ignoreId))
        {
            throw new ArgumentException(
                "Another channel already uses that channel number.");
        }
    }

    private async Task CheckNameIsFreeAsync(
        TvScheduleContext db,
        string name,
        int ignoreId)
    {
        string lowerName = name.Trim().ToLower();

        AssertUnlocked();

        if (await db.Channels.AnyAsync(
            channel => channel.Name.ToLower() == lowerName &&
                       channel.ChannelId != ignoreId))
        {
            throw new ArgumentException(
                "Another channel already uses that name.");
        }
    }

    // Returns the normalized timezone so it is calculated only once.
    private static string ValidateChannel(
        string name,
        int channelNum,
        string timezone)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Channel name cannot be empty.");

        if (name.Trim().Length > 100)
        {
            throw new ArgumentException(
                "Channel name cannot be longer than 100 characters.");
        }

        if (channelNum <= 0)
        {
            throw new ArgumentException(
                "Channel number must be a positive number.");
        }

        if (string.IsNullOrWhiteSpace(timezone))
            throw new ArgumentException("Timezone cannot be empty.");

        return NormaliseTimezone(timezone);
    }

    private static string NormaliseTimezone(string timezone)
    {
        string text = timezone.Trim().ToUpperInvariant()
            .Replace(" ", "")
            .Replace("GMT", "UTC");

        if (text == "UTC" || text == "Z")
            text = "UTC+0";

        if (!text.StartsWith("UTC"))
            text = "UTC" + text;

        Match match = Regex.Match(
            text, @"^UTC([+-])(\d{1,2})(?::?(\d{2}))?$");

        if (match.Success &&
            int.TryParse(match.Groups[2].Value, out int hours))
        {
            string minutes =
                match.Groups[3].Success &&
                match.Groups[3].Value != "00"
                    ? ":" + match.Groups[3].Value
                    : "";

            string sign =
                hours == 0 && minutes.Length == 0
                    ? "+"
                    : match.Groups[1].Value;

            text = "UTC" + sign + hours + minutes;
        }

        if (!Timezones.Contains(text))
        {
            throw new ArgumentException(
                "Choose a timezone from the list, " +
                "for example UTC+4 or UTC+5:30.");
        }

        return text;
    }

    public async Task<List<Genre>> GetGenresAsync(int channelId)
    {
        if (channelId <= 0)
            throw new ArgumentException("Select a saved channel.");

        await using var db = new TvScheduleContext(options);

        AssertUnlocked();

        return await db.ChannelGenres
            .AsNoTracking()
            .Where(link => link.ChannelId == channelId)
            .Select(link => link.Genre)
            .OrderBy(genre => genre.Name)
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

        var records = await db.Channels
            .AsNoTracking()
            .ToListAsync();

        var loaded = new ChannelHashTable();

        foreach (Channel record in records)
            loaded.Insert(record);

        cacheLock.Write(() =>
        {
            cache = loaded;
        });
    }

    private void UpdateCache(Channel record)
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

    private void RemoveCachedChannel(int id)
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
