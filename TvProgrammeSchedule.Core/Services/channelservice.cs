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

    private readonly DbContextOptions<TvScheduleContext> _options;

    public ChannelService(DbContextOptions<TvScheduleContext> options)
    {
        _options = options;
    }

    public async Task<List<Channel>> GetAllAsync()
    {
        await using var db = new TvScheduleContext(_options);

        List<Channel> channels = await db.Channels
            .AsNoTracking()
            .OrderBy(c => c.ChannelNum)
            .ToListAsync();

        return channels;
    }

    public async Task<Channel?> GetByIdAsync(int id)
    {
        await using var db = new TvScheduleContext(_options);

        Channel? channel = await db.Channels
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.ChannelId == id);

        return channel;
    }

    public async Task<Channel> AddAsync(string name, int channelNum, string timezone)
    {
        ValidateChannel(name, channelNum, timezone);

        await using var db = new TvScheduleContext(_options);

        await CheckNumberIsFreeAsync(db, channelNum, 0);
        await CheckNameIsFreeAsync(db, name, 0);

        var channel = new Channel
        {
            Name = name,
            ChannelNum = channelNum,
            // Timezone = NormaliseTimezone(timezone)
Timezone = timezone
        };

        db.Channels.Add(channel);
        await db.SaveChangesAsync();

        return channel;
    }

    public async Task<bool> UpdateAsync(int id, string name, int channelNum, string timezone)
    {
        ValidateChannel(name, channelNum, timezone);

        await using var db = new TvScheduleContext(_options);

        Channel? channel = await db.Channels.FindAsync(id);

        if (channel == null)
        {
            return false;
        }

        await CheckNumberIsFreeAsync(db, channelNum, id);
        await CheckNameIsFreeAsync(db, name, id);

        channel.Name = name;
        channel.ChannelNum = channelNum;
        channel.Timezone = NormaliseTimezone(timezone);

        await db.SaveChangesAsync();

        return true;
    }

    public async Task<bool> DeleteAsync(int id)
    {
        await using var db = new TvScheduleContext(_options);

        Channel? channel = await db.Channels.FindAsync(id);

        if (channel == null)
        {
            return false;
        }

        bool scheduled = await db.Schedules.AnyAsync(s => s.ChannelId == id);

        if (scheduled)
        {
            throw new ArgumentException(
                "This channel has scheduled broadcasts. Remove them before deleting the channel.");
        }

        db.Channels.Remove(channel);
        await db.SaveChangesAsync();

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
}