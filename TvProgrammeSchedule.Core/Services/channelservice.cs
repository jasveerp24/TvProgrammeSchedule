using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Services;

public class ChannelService
{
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

        var channel = new Channel
        {
            Name = name,
            ChannelNum = channelNum,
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

        channel.Name = name;
        channel.ChannelNum = channelNum;
        channel.Timezone = timezone;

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
    }
}