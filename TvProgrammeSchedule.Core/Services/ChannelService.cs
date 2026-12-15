using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.DataStructures;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Services;

// Manages channels: listing, adding, editing and deleting, and the genres each channel carries. A cache of the
// channels sits in front of the database.
public class ChannelService
{
    // The time zones a channel may use.
    public static readonly string[] Timezones =
    {
        "UTC-8", "UTC-5", "UTC+0", "UTC+1", "UTC+2", "UTC+3",
        "UTC+4", "UTC+5:30", "UTC+6", "UTC+8", "UTC+9", "UTC+10"
    };

    // The database options used to open a new context for each operation.
    private readonly DbContextOptions<TvScheduleContext> _options;

    // Holds the ChannelHashTable and both locks (see SnapshotCache for the locking rules)
    private readonly SnapshotCache<Channel> cache;

    // Creates the service and sets up the channel cache.
    public ChannelService(DbContextOptions<TvScheduleContext> options)
    {
        _options = options;

        cache = new SnapshotCache<Channel>(
            () => new ChannelHashTable(),
            LoadAllAsync,
            channel => CopyChannel(channel)!);
    }

    // Adds a channel to the database and the cache. Runs inside the cache gate.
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
            await SaveAsync(db);
        }
        catch (DbUpdateException ex) when (DbErrors.IsDuplicate(ex))
        {
            throw UserFacingErrors.CreateException(
                "Another channel already uses that name or channel number. " +
                "Refresh and try again.", ex);
        }

        cache.Put(channel);
        return CopyChannel(channel)!;
    }

    // Changes a channel in the database and the cache. Runs inside the cache gate. Returns false when the channel no
    // longer exists.
    private async Task<bool> UpdateCoreAsync(
        int id, string name, int channelNum, string timezone)
    {
        await using var db = new TvScheduleContext(_options);

        Channel? channel = await db.Channels.FindAsync(id);

        if (channel == null)
        {
            cache.Remove(id);
            return false;
        }

        await CheckNumberIsFreeAsync(db, channelNum, id);
        await CheckNameIsFreeAsync(db, name, id);

        channel.Name = name.Trim();
        channel.ChannelNum = channelNum;
        channel.Timezone = timezone;

        try
        {
            await SaveAsync(db);
        }
        catch (DbUpdateException ex) when (DbErrors.IsDuplicate(ex))
        {
            throw UserFacingErrors.CreateException(
                "Another channel already uses that name or channel number. " +
                "Refresh and try again.", ex);
        }

        cache.Put(channel);
        return true;
    }

    // Deletes a channel from the database and the cache. Runs inside the cache gate. Returns false when the channel
    // no longer exists.
    private async Task<bool> DeleteCoreAsync(int id)
    {
        await using var db = new TvScheduleContext(_options);

        Channel? channel = await db.Channels.FindAsync(id);

        if (channel == null)
        {
            cache.Remove(id);
            return false;
        }

        bool scheduled = await db.Schedules.AnyAsync(
            schedule => schedule.ChannelId == id);

        if (scheduled)
        {
            throw new ArgumentException(
                "This channel has scheduled broadcasts. " +
                "Remove them before deleting the channel.");
        }

        var assignments = await db.ChannelGenres
            .Where(link => link.ChannelId == id)
            .ToListAsync();

        db.ChannelGenres.RemoveRange(assignments);
        db.Channels.Remove(channel);

        try
        {
            await SaveAsync(db);
        }
        catch (DbUpdateException ex) when (DbErrors.IsInUse(ex))
        {
            throw UserFacingErrors.CreateException(
                "This channel has scheduled broadcasts. " +
                "Remove them before deleting the channel. " +
                "Refresh and try again.", ex);
        }

        cache.Remove(id);
        return true;
    }

    // Throws an exception when another channel already uses this channel number.
    private async Task CheckNumberIsFreeAsync(
        TvScheduleContext db, int channelNum, int ignoreId)
    {
        bool taken = await db.Channels.AnyAsync(
            channel => channel.ChannelNum == channelNum &&
                       channel.ChannelId != ignoreId);

        if (taken)
        {
            throw new ArgumentException(
                "Another channel already uses that channel number.");
        }
    }

    // Throws an exception when another channel already uses this name (ignoring capital letters).
    private async Task CheckNameIsFreeAsync(
        TvScheduleContext db, string name, int ignoreId)
    {
        string lowerName = name.Trim().ToLower();

        bool taken = await db.Channels.AnyAsync(
            channel => channel.Name.ToLower() == lowerName &&
                       channel.ChannelId != ignoreId);

        if (taken)
        {
            throw new ArgumentException(
                "Another channel already uses that name.");
        }
    }

    // Throws an exception when the name, channel number or time zone is not valid.
    private static void ValidateChannel(
        string name, int channelNum, string timezone)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException(
                "Channel name cannot be empty.");
        }

        // Matches channels.name varchar(100)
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
        {
            throw new ArgumentException(
                "Timezone cannot be empty.");
        }

        NormaliseTimezone(timezone);
    }

    // Converts the time zone text to the standard form, for example "gmt+4" becomes "UTC+4".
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

            string minutes = "";
            if (match.Groups[3].Success && match.Groups[3].Value != "00")
            {
                minutes = ":" + match.Groups[3].Value;
            }

            string sign = match.Groups[1].Value;
            if (hours == 0 && minutes.Length == 0)
            {
                sign = "+";
            }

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
                "This channel or its genre assignments changed or were " +
                "removed while saving. Refresh and try again.", ex);
        }
    }

    // Reads every channel from the database. Used to fill the cache.
    private async Task<List<Channel>> LoadAllAsync()
    {
        await using var db = new TvScheduleContext(_options);
        return await db.Channels.AsNoTracking().ToListAsync();
    }

    // Returns a copy of the channel, or null when there is none.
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

    // Returns every channel sorted by channel number.
    public async Task<List<Channel>> GetAllAsync()
    {
        Channel[] channels = await cache.GetAllAsync();
        return channels.OrderBy(channel => channel.ChannelNum).ToList();
    }

    // Returns the channel with this ID, or null when there is none.
    public Task<Channel?> GetByIdAsync(int id) => cache.GetByIdAsync(id);

    // Picks up changes made by another service instance or app
    public Task RefreshAsync() => cache.RefreshAsync();

    // Adds a channel after checking its values. Throws an exception when the name or number is already used.
    public async Task<Channel> AddAsync(
        string name, int channelNum, string timezone)
    {
        ValidateChannel(name, channelNum, timezone);
        timezone = NormaliseTimezone(timezone);
        return await cache.WriteAsync(() => AddCoreAsync(name, channelNum, timezone));
    }

    // Changes a channel after checking its values. Returns false when the channel no longer exists.
    public async Task<bool> UpdateAsync(
        int id, string name, int channelNum, string timezone)
    {
        ValidateChannel(name, channelNum, timezone);
        timezone = NormaliseTimezone(timezone);
        return await cache.WriteAsync(() => UpdateCoreAsync(id, name, channelNum, timezone));
    }

    // Deletes a channel. Throws an exception while it still has scheduled broadcasts. Returns false when the channel
    // no longer exists.
    public Task<bool> DeleteAsync(int id) =>
        cache.WriteAsync(() => DeleteCoreAsync(id));

    // Returns the genres that this channel carries.
    public async Task<List<Genre>> GetGenresAsync(int channelId)
    {
        if (channelId <= 0)
        {
            throw new ArgumentException("Select a saved channel.");
        }

        await using var db = new TvScheduleContext(_options);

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

        return await cache.WriteAsync(async () =>
        {
            // The session may have changed while waiting.
            Permissions.Require(
                Permissions.CanManageChannels(authentication));

            await using var db = new TvScheduleContext(_options);

            await CheckNumberIsFreeAsync(db, channelNum, id);
            await CheckNameIsFreeAsync(db, name, id);

            foreach (int genreId in selectedIds)
            {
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
                Channel? existingChannel =
                    await db.Channels.FindAsync(id);

                if (existingChannel == null)
                {
                    cache.Remove(id);

                    throw new ArgumentException(
                        "This channel no longer exists.");
                }

                channel = existingChannel;
            }

            channel.Name = name.Trim();
            channel.ChannelNum = channelNum;
            channel.Timezone = timezone;

            var existing = new List<ChannelGenre>();
            if (id != 0)
            {
                existing = await db.ChannelGenres
                    .Where(link => link.ChannelId == id)
                    .ToListAsync();
            }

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
                await SaveAsync(db);
            }
            catch (DbUpdateException ex)
                when (DbErrors.IsDuplicate(ex))
            {
                throw UserFacingErrors.CreateException(
                    "Another channel already uses that name or channel number. " +
                    "Refresh and try again.", ex);
            }
            catch (DbUpdateException ex)
                when (DbErrors.IsInUse(ex))
            {
                throw UserFacingErrors.CreateException(
                    "A selected genre no longer exists. " +
                    "Refresh and try again.", ex);
            }

            cache.Put(channel);
            return CopyChannel(channel)!;
        });
    }
}
