using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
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

    private ChannelHashTable? cache;

    private readonly DbContextOptions<TvScheduleContext> _options;

    public ChannelService(DbContextOptions<TvScheduleContext> options)
    {
        _options = options;
    }

    private async Task<List<Channel>> GetAllCoreAsync()
    {
        while (true)
        {
            Channel[]? channels = cacheLock.Read<Channel[]?>(() =>
            {
                if (cache == null) return null;

                Channel[] records = cache.ToArray();
                var copies = new Channel[records.Length];

                for (int i = 0; i < records.Length; i++)
                {
                    copies[i] = CopyChannel(records[i])!;
                }

                return copies;
            });

            if (channels != null)
            {
                return channels
                    .OrderBy(channel => channel.ChannelNum)
                    .ToList();
            }

            await EnsureLoadedAsync();
        }
    }

    private async Task<Channel?> GetByIdCoreAsync(int id)
    {
        if (id <= 0) return null;

        while (true)
        {
            bool cacheLoaded = false;

            Channel? channel = cacheLock.Read<Channel?>(() =>
            {
                if (cache == null) return null;

                cacheLoaded = true;
                return CopyChannel(cache.FindById(id));
            });

            if (cacheLoaded) return channel;

            await EnsureLoadedAsync();
        }
    }

    private async Task<Channel> AddCoreAsync(
        string name, int channelNum, string timezone)
    {
        await using var db = new TvScheduleContext(_options);

        await CheckNumberIsFreeAsync(db, channelNum, 0);
        await CheckNameIsFreeAsync(db, name, 0);

        var channel = new Channel
        {
            Name = name.Trim(),
            ChannelNum = channelNum,
            Timezone = timezone
        };

        db.Channels.Add(channel);

        try
        {
            Debug.Assert(!cacheLock.IsHeldByCurrentThread);
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (DbErrors.IsDuplicate(ex))
        {
            throw new ArgumentException(
                "Another channel already uses that name or channel number. " +
                "Refresh and try again.", ex);
        }

        UpdateCache(channel);
        return CopyChannel(channel)!;
    }

    private async Task<bool> UpdateCoreAsync(
        int id, string name, int channelNum, string timezone)
    {
        await using var db = new TvScheduleContext(_options);

        Debug.Assert(!cacheLock.IsHeldByCurrentThread);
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

        try
        {
            Debug.Assert(!cacheLock.IsHeldByCurrentThread);
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (DbErrors.IsDuplicate(ex))
        {
            throw new ArgumentException(
                "Another channel already uses that name or channel number. " +
                "Refresh and try again.", ex);
        }

        UpdateCache(channel);
        return true;
    }

    private async Task<bool> DeleteCoreAsync(int id)
    {
        await using var db = new TvScheduleContext(_options);

        Debug.Assert(!cacheLock.IsHeldByCurrentThread);
        Channel? channel = await db.Channels.FindAsync(id);

        if (channel == null)
        {
            RemoveCachedChannel(id);
            return false;
        }

        Debug.Assert(!cacheLock.IsHeldByCurrentThread);
        bool scheduled = await db.Schedules.AnyAsync(
            schedule => schedule.ChannelId == id);

        if (scheduled)
        {
            throw new ArgumentException(
                "This channel has scheduled broadcasts. " +
                "Remove them before deleting the channel.");
        }

        Debug.Assert(!cacheLock.IsHeldByCurrentThread);
        var assignments = await db.ChannelGenres
            .Where(link => link.ChannelId == id)
            .ToListAsync();

        db.ChannelGenres.RemoveRange(assignments);
        db.Channels.Remove(channel);

        try
        {
            Debug.Assert(!cacheLock.IsHeldByCurrentThread);
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (DbErrors.IsInUse(ex))
        {
            throw new ArgumentException(
                "This channel has scheduled broadcasts. " +
                "Remove them before deleting the channel. " +
                "Refresh and try again.", ex);
        }

        RemoveCachedChannel(id);
        return true;
    }

    private async Task CheckNumberIsFreeAsync(
        TvScheduleContext db, int channelNum, int ignoreId)
    {
        Debug.Assert(!cacheLock.IsHeldByCurrentThread);
        bool taken = await db.Channels.AnyAsync(
            channel => channel.ChannelNum == channelNum &&
                       channel.ChannelId != ignoreId);

        if (taken)
        {
            throw new ArgumentException(
                "Another channel already uses that channel number.");
        }
    }

    private async Task CheckNameIsFreeAsync(
        TvScheduleContext db, string name, int ignoreId)
    {
        string lowerName = name.Trim().ToLower();

        Debug.Assert(!cacheLock.IsHeldByCurrentThread);
        bool taken = await db.Channels.AnyAsync(
            channel => channel.Name.ToLower() == lowerName &&
                       channel.ChannelId != ignoreId);

        if (taken)
        {
            throw new ArgumentException(
                "Another channel already uses that name.");
        }
    }

    private static void ValidateChannel(
        string name, int channelNum, string timezone)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException(
                "Channel name cannot be empty.");
        }

        if (channelNum <= 0)
        {
            throw new ArgumentException(
                "Channel number must be a positive number.");
        }

        if (string.IsNullOrWhiteSpace(timezone))
        {
            throw new ArgumentException(
                "Timezone cannot be empty.");
        }

        NormaliseTimezone(timezone);
    }

    private static string NormaliseTimezone(string timezone)
    {
        string text = timezone.Trim().ToUpperInvariant()
            .Replace(" ", "")
            .Replace("GMT", "UTC");

        if (text == "UTC" || text == "Z")
        {
            text = "UTC+0";
        }

        if (!text.StartsWith("UTC"))
        {
            text = "UTC" + text;
        }

        Match match = Regex.Match(
            text, @"^UTC([+-])(\d{1,2})(?::?(\d{2}))?$");

        if (match.Success)
        {
            int hours = int.Parse(match.Groups[2].Value);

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
        var records = await db.Channels
            .AsNoTracking()
            .ToListAsync();

        var loaded = new ChannelHashTable();

        foreach (Channel record in records)
        {
            loaded.Insert(CopyChannel(record)!);
        }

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
                Channel stored = CopyChannel(record)!;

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
            catch
            {
                cache = null;
            }
        });
    }

    private static Channel? CopyChannel(Channel? record)
    {
        if (record == null) return null;

        return new Channel
        {
            ChannelId = record.ChannelId,
            Name = record.Name,
            ChannelNum = record.ChannelNum,
            Timezone = record.Timezone
        };
    }

    public Task<List<Channel>> GetAllAsync()
    {
        return GetAllCoreAsync();
    }

    public Task<Channel?> GetByIdAsync(int id)
    {
        return GetByIdCoreAsync(id);
    }

    public async Task<Channel> AddAsync(
        string name, int channelNum, string timezone)
    {
        ValidateChannel(name, channelNum, timezone);
        timezone = NormaliseTimezone(timezone);

        await cacheGate.WaitAsync();

        try
        {
            return await AddCoreAsync(name, channelNum, timezone);
        }
        finally
        {
            cacheGate.Release();
        }
    }

    public async Task<bool> UpdateAsync(
        int id, string name, int channelNum, string timezone)
    {
        ValidateChannel(name, channelNum, timezone);
        timezone = NormaliseTimezone(timezone);

        await cacheGate.WaitAsync();

        try
        {
            return await UpdateCoreAsync(id, name, channelNum, timezone);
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

    public async Task<List<Genre>> GetGenresAsync(int channelId)
    {
        if (channelId <= 0)
        {
            throw new ArgumentException("Select a saved channel.");
        }

        await using var db = new TvScheduleContext(_options);

        Debug.Assert(!cacheLock.IsHeldByCurrentThread);
        return await db.ChannelGenres
            .AsNoTracking()
            .Where(link => link.ChannelId == channelId)
            .Select(link => link.Genre)
            .OrderBy(genre => genre.Name)
            .ToListAsync();
    }

    // Assignments describe the channel; they do not restrict broadcasts.
    // Empty selections are valid. AddAsync/UpdateAsync preserve assignments.
    public async Task<Channel> SaveWithGenresAsync(
        int id,
        string name,
        int channelNum,
        string timezone,
        int[] genreIds,
        AuthenticationService authentication)
    {
        Permissions.Require(
            Permissions.CanManageChannels(authentication));

        if (id < 0)
        {
            throw new ArgumentException("Invalid channel ID.");
        }

        if (genreIds == null)
        {
            throw new ArgumentNullException(nameof(genreIds));
        }

        // Keep a private copy before awaiting.
        var selectedIds = (int[])genreIds.Clone();

        for (int i = 0; i < selectedIds.Length; i++)
        {
            if (selectedIds[i] <= 0)
            {
                throw new ArgumentException("Invalid genre ID.");
            }

            for (int j = 0; j < i; j++)
            {
                if (selectedIds[j] == selectedIds[i])
                {
                    throw new ArgumentException(
                        "A genre can only be assigned once.");
                }
            }
        }

        ValidateChannel(name, channelNum, timezone);
        timezone = NormaliseTimezone(timezone);

        await cacheGate.WaitAsync();

        try
        {
            // The session may have changed while waiting.
            Permissions.Require(
                Permissions.CanManageChannels(authentication));

            await using var db = new TvScheduleContext(_options);

            await CheckNumberIsFreeAsync(db, channelNum, id);
            await CheckNameIsFreeAsync(db, name, id);

            foreach (int genreId in selectedIds)
            {
                Debug.Assert(!cacheLock.IsHeldByCurrentThread);
                bool exists = await db.Genres.AnyAsync(
                    genre => genre.GenreId == genreId);

                if (!exists)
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
                Debug.Assert(!cacheLock.IsHeldByCurrentThread);
                Channel? existingChannel =
                    await db.Channels.FindAsync(id);

                if (existingChannel == null)
                {
                    RemoveCachedChannel(id);

                    throw new ArgumentException(
                        "This channel no longer exists.");
                }

                channel = existingChannel;
            }

            channel.Name = name.Trim();
            channel.ChannelNum = channelNum;
            channel.Timezone = timezone;

            Debug.Assert(!cacheLock.IsHeldByCurrentThread);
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
                    {
                        keep = true;
                    }
                }

                if (!keep)
                {
                    db.ChannelGenres.Remove(link);
                }
            }

            foreach (int genreId in selectedIds)
            {
                bool exists = false;

                foreach (ChannelGenre link in existing)
                {
                    if (link.GenreId == genreId)
                    {
                        exists = true;
                    }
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

            // One save keeps the channel and its assignments atomic.
            try
            {
                Debug.Assert(!cacheLock.IsHeldByCurrentThread);
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException ex)
                when (DbErrors.IsDuplicate(ex))
            {
                throw new ArgumentException(
                    "The channel name, number or selected genres " +
                    "conflict with an existing record. " +
                    "Refresh and try again.", ex);
            }
            catch (DbUpdateException ex)
                when (DbErrors.IsInUse(ex))
            {
                throw new ArgumentException(
                    "A selected genre no longer exists. " +
                    "Refresh and try again.", ex);
            }

            UpdateCache(channel);
            return CopyChannel(channel)!;
        }
        finally
        {
            cacheGate.Release();
        }
    }
}
