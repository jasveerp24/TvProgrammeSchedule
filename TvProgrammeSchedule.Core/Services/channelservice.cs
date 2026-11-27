using System.Threading;
using TvProgrammeSchedulingSystem.DataStructures;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Services;

public class ChannelService
{
    // The main timezones a channel can use, west to east, written the same way as the existing channels (e.g. UTC+6)
    public static readonly string[] Timezones =
    {
        "UTC-8", "UTC-5", "UTC+0", "UTC+1", "UTC+2", "UTC+3",
        "UTC+4", "UTC+5:30", "UTC+6", "UTC+8", "UTC+9", "UTC+10"
    };

    private readonly SemaphoreSlim cacheGate = new(1, 1);
    private ChannelHashTable? cache;

    private readonly DbContextOptions<TvScheduleContext> _options;

    public ChannelService(DbContextOptions<TvScheduleContext> options)
    {
        _options = options;
    }

    private async Task<List<Channel>> GetAllCoreAsync()
    {
        await EnsureLoadedAsync();
        return cache!.ToArray().OrderBy(c => c.ChannelNum).ToList();
    }

    private async Task<Channel?> GetByIdCoreAsync(int id)
    {
        if (id <= 0) return null;
        await EnsureLoadedAsync();
        return cache!.FindById(id);
    }

    private async Task<Channel> AddCoreAsync(string name, int channelNum, string timezone)
    {
        ValidateChannel(name, channelNum, timezone);

        await using var db = new TvScheduleContext(_options);

        await CheckNumberIsFreeAsync(db, channelNum, 0);
        await CheckNameIsFreeAsync(db, name, 0);

        var channel = new Channel
        {
            Name = name.Trim(),
            ChannelNum = channelNum,
            Timezone = NormaliseTimezone(timezone)
        };

        db.Channels.Add(channel);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (DbErrors.IsDuplicate(ex))
        {
            throw new ArgumentException(
                "Another channel already uses that name or channel number. Refresh and try again.", ex);
        }
        UpdateCache(channel);

        return channel;
    }

    private async Task<bool> UpdateCoreAsync(int id, string name, int channelNum, string timezone)
    {
        ValidateChannel(name, channelNum, timezone);

        await using var db = new TvScheduleContext(_options);

        Channel? channel = await db.Channels.FindAsync(id);

        if (channel == null)
        {
            if (id > 0) cache?.Delete(id);
            return false;
        }

        await CheckNumberIsFreeAsync(db, channelNum, id);
        await CheckNameIsFreeAsync(db, name, id);

        channel.Name = name.Trim();
        channel.ChannelNum = channelNum;
        channel.Timezone = NormaliseTimezone(timezone);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (DbErrors.IsDuplicate(ex))
        {
            throw new ArgumentException(
                "Another channel already uses that name or channel number. Refresh and try again.", ex);
        }
        UpdateCache(channel);

        return true;
    }

    private async Task<bool> DeleteCoreAsync(int id)
    {
        await using var db = new TvScheduleContext(_options);

        Channel? channel = await db.Channels.FindAsync(id);

        if (channel == null)
        {
            if (id > 0) cache?.Delete(id);
            return false;
        }

        bool scheduled = await db.Schedules.AnyAsync(s => s.ChannelId == id);

        if (scheduled)
        {
            throw new ArgumentException(
                "This channel has scheduled broadcasts. Remove them before deleting the channel.");
        }

        var assignments = await db.ChannelGenres.Where(link => link.ChannelId == id).ToListAsync();
        db.ChannelGenres.RemoveRange(assignments);
        db.Channels.Remove(channel);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (DbErrors.IsInUse(ex))
        {
            throw new ArgumentException(
                "This channel has scheduled broadcasts. Remove them before deleting the channel. Refresh and try again.", ex);
        }
        cache?.Delete(id);

        return true;
    }

    private static async Task CheckNumberIsFreeAsync(TvScheduleContext db, int channelNum, int ignoreId)
    {
        bool taken = await db.Channels.AnyAsync(c => c.ChannelNum == channelNum && c.ChannelId != ignoreId);

        if (taken)
        {
            throw new ArgumentException("Another channel already uses that channel number.");
        }
    }

    // Ignores case, like the database's unique rule on channels.name
    private static async Task CheckNameIsFreeAsync(TvScheduleContext db, string name, int ignoreId)
    {
        string lowerName = name.Trim().ToLower();

        bool taken = await db.Channels.AnyAsync(c => c.Name.ToLower() == lowerName && c.ChannelId != ignoreId);

        if (taken)
        {
            throw new ArgumentException("Another channel already uses that name.");
        }
    }

    private static void ValidateChannel(string name, int channelNum, string timezone)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Channel name cannot be empty.");
        }

        if (channelNum <= 0)
        {
            throw new ArgumentException("Channel number must be a positive number.");
        }

        if (string.IsNullOrWhiteSpace(timezone))
        {
            throw new ArgumentException("Timezone cannot be empty.");
        }

        NormaliseTimezone(timezone);
    }

    // Accepts "UTC+4", "utc+04:00", "GMT+4" or "+4" and returns the matching entry from Timezones,
    // so the same offset is always saved the same way and the timezone filter groups channels correctly
    private static string NormaliseTimezone(string timezone)
    {
        string text = timezone.Trim().ToUpperInvariant().Replace(" ", "").Replace("GMT", "UTC");

        if (text == "UTC" || text == "Z")
        {
            text = "UTC+0";
        }

        if (!text.StartsWith("UTC"))
        {
            text = "UTC" + text;
        }

        Match match = Regex.Match(text, @"^UTC([+-])(\d{1,2})(?::?(\d{2}))?$");

        if (match.Success)
        {
            int hours = int.Parse(match.Groups[2].Value);
            string minutes = match.Groups[3].Success && match.Groups[3].Value != "00" ? ":" + match.Groups[3].Value : "";
            string sign = hours == 0 && minutes.Length == 0 ? "+" : match.Groups[1].Value;
            text = "UTC" + sign + hours + minutes;
        }

        if (!Timezones.Contains(text))
        {
            throw new ArgumentException("Choose a timezone from the list, for example UTC+4 or UTC+5:30.");
        }

        return text;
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
        var records = await db.Channels.AsNoTracking().ToListAsync();
        var loaded = new ChannelHashTable();
        foreach (var record in records) loaded.Insert(record);
        // Publish only a complete load. A failed refresh retains the previous snapshot.
        cache = loaded;
    }

    private void UpdateCache(Channel record)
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

    public async Task<List<Channel>> GetAllAsync()
    {
        await cacheGate.WaitAsync();
        try { return await GetAllCoreAsync(); }
        catch { cache = null; throw; }
        finally { cacheGate.Release(); }
    }

    public async Task<Channel?> GetByIdAsync(int id)
    {
        await cacheGate.WaitAsync();
        try { return await GetByIdCoreAsync(id); }
        catch { cache = null; throw; }
        finally { cacheGate.Release(); }
    }

    public async Task<Channel> AddAsync(string name, int channelNum, string timezone)
    {
        await cacheGate.WaitAsync();
        try { return await AddCoreAsync(name, channelNum, timezone); }
        catch { cache = null; throw; }
        finally { cacheGate.Release(); }
    }

    public async Task<bool> UpdateAsync(int id, string name, int channelNum, string timezone)
    {
        await cacheGate.WaitAsync();
        try { return await UpdateCoreAsync(id, name, channelNum, timezone); }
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

    public async Task<List<Genre>> GetGenresAsync(int channelId)
    {
        if (channelId <= 0) throw new ArgumentException("Select a saved channel.");
        await using var db = new TvScheduleContext(_options);
        return await db.ChannelGenres.AsNoTracking()
            .Where(link => link.ChannelId == channelId)
            .Select(link => link.Genre).OrderBy(genre => genre.Name).ToListAsync();
    }

    // Assignments describe the channel; they do not restrict scheduled programme genres.
    // Zero selections is valid. Existing AddAsync/UpdateAsync callers preserve assignments.
    public async Task<Channel> SaveWithGenresAsync(int id, string name, int channelNum,
        string timezone, int[] genreIds, AuthenticationService authentication)
    {
        Permissions.Require(Permissions.CanManageChannels(authentication));
        if (id < 0) throw new ArgumentException("Invalid channel ID.");
        if (genreIds == null) throw new ArgumentNullException(nameof(genreIds));
        // Copy the caller's array before awaiting.
        var selectedIds = (int[])genreIds.Clone();
        for (int i = 0; i < selectedIds.Length; i++)
        {
            if (selectedIds[i] <= 0) throw new ArgumentException("Invalid genre ID.");
            for (int j = 0; j < i; j++)
                if (selectedIds[j] == selectedIds[i])
                    throw new ArgumentException("A genre can only be assigned once.");
        }
        ValidateChannel(name, channelNum, timezone);
        await cacheGate.WaitAsync();
        try
        {
            // Recheck after waiting in case the session was signed out meanwhile.
            Permissions.Require(Permissions.CanManageChannels(authentication));
            await using var db = new TvScheduleContext(_options);
            await CheckNumberIsFreeAsync(db, channelNum, id);
            await CheckNameIsFreeAsync(db, name, id);
            // SQL queries here verify current references, not the custom-search requirement.
            foreach (int genreId in selectedIds)
                if (!await db.Genres.AnyAsync(genre => genre.GenreId == genreId))
                    throw new ArgumentException("A selected genre no longer exists. Refresh and try again.");

            Channel channel;
            if (id == 0)
            {
                channel = new Channel();
                db.Channels.Add(channel);
            }
            else
            {
                channel = await db.Channels.FindAsync(id)
                    ?? throw new ArgumentException("This channel no longer exists.");
            }
            channel.Name = name.Trim();
            channel.ChannelNum = channelNum;
            channel.Timezone = NormaliseTimezone(timezone);

            var existing = id == 0 ? new List<ChannelGenre>()
                : await db.ChannelGenres.Where(link => link.ChannelId == id).ToListAsync();
            foreach (var link in existing)
            {
                bool keep = false;
                foreach (int genreId in selectedIds)
                    if (link.GenreId == genreId) keep = true;
                if (!keep) db.ChannelGenres.Remove(link);
            }
            foreach (int genreId in selectedIds)
            {
                bool exists = false;
                foreach (var link in existing)
                    if (link.GenreId == genreId) exists = true;
                if (!exists) db.ChannelGenres.Add(new ChannelGenre
                    { Channel = channel, GenreId = genreId });
            }
            // SQL Server makes this SaveChanges atomic, including a new generated ID.
            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (DbErrors.IsDuplicate(ex))
            {
                throw new ArgumentException(
                    "The channel name, number or selected genres conflict with an existing record. Refresh and try again.", ex);
            }
            catch (DbUpdateException ex) when (DbErrors.IsInUse(ex))
            {
                throw new ArgumentException(
                    "A selected genre no longer exists. Refresh and try again.", ex);
            }
            UpdateCache(channel);
            return new Channel { ChannelId = channel.ChannelId, Name = channel.Name,
                ChannelNum = channel.ChannelNum, Timezone = channel.Timezone };
        }
        catch { cache = null; throw; }
        finally { cacheGate.Release(); }
    }
}
