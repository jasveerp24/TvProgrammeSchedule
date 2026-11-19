using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Services;

public class ScheduleService
{
    private readonly DbContextOptions<TvScheduleContext> _options;

    public ScheduleService(DbContextOptions<TvScheduleContext> options)
    {
        _options = options;
    }

    public async Task<List<Schedule>> GetAllAsync()
    {
        await using var db = new TvScheduleContext(_options);

        // Include loads the channel, the programme and the user who created the slot
        List<Schedule> schedules = await db.Schedules
            .AsNoTracking()
            .Include(s => s.Channel)
            .Include(s => s.Programme)
            .Include(s => s.Creator)
            .OrderBy(s => s.BroadcastDate)
            .ThenBy(s => s.StartTime)
            .ToListAsync();

        return schedules;
    }

        // Every broadcast on one day, with the programme's genre and series loaded for the details panel
    public async Task<List<Schedule>> GetByDateAsync(DateTime date)
    {
        await using var db = new TvScheduleContext(_options);

        DateTime day = date.Date;

        List<Schedule> schedules = await db.Schedules
            .AsNoTracking()
            .Include(s => s.Channel)
            .Include(s => s.Programme)
                .ThenInclude(p => p!.Genre)
            .Include(s => s.Programme)
                .ThenInclude(p => p!.Series)
            .Where(s => s.BroadcastDate == day)
            .OrderBy(s => s.StartTime)
            .ToListAsync();

        return schedules;
    }

    public async Task<List<Schedule>> GetByChannelAndDateAsync(int channelId, DateTime date)
    {
        await using var db = new TvScheduleContext(_options);

        DateTime day = date.Date;

        List<Schedule> schedules = await db.Schedules
            .AsNoTracking()
            .Include(s => s.Channel)
            .Include(s => s.Programme)
            .Include(s => s.Creator)
            .Where(s => s.ChannelId == channelId && s.BroadcastDate == day)
            .OrderBy(s => s.StartTime)
            .ToListAsync();

        return schedules;
    }

    public async Task<Schedule?> GetByIdAsync(int id)
    {
        await using var db = new TvScheduleContext(_options);

        Schedule? schedule = await db.Schedules
            .AsNoTracking()
            .Include(s => s.Programme)
            .FirstOrDefaultAsync(s => s.ScheduleId == id);

        return schedule;
    }

    public async Task<Schedule> AddAsync(Schedule schedule)
    {
        ValidateTimes(schedule.StartTime, schedule.EndTime);

        schedule.BroadcastDate = schedule.BroadcastDate.Date;

        await using var db = new TvScheduleContext(_options);

        await CheckParentsExistAsync(db, schedule);

        await CheckOverlapAsync(
            db,
            schedule.ChannelId,
            schedule.BroadcastDate,
            schedule.StartTime,
            schedule.EndTime,
            0);

        db.Schedules.Add(schedule);
        await db.SaveChangesAsync();

        return schedule;
    }

    public async Task<bool> UpdateTimesAsync(int id, TimeSpan startTime, TimeSpan endTime)
    {
        ValidateTimes(startTime, endTime);

        await using var db = new TvScheduleContext(_options);

        // FindAsync returns a tracked entity, so changing its properties
        // and calling SaveChangesAsync sends an UPDATE
        Schedule? schedule = await db.Schedules.FindAsync(id);

        if (schedule == null)
        {
            return false;
        }

       
        await CheckOverlapAsync(
            db,
            schedule.ChannelId,
            schedule.BroadcastDate,
            startTime,
            endTime,
            schedule.ScheduleId);

        schedule.StartTime = startTime;
        schedule.EndTime = endTime;

        await db.SaveChangesAsync();

        return true;
    }

    public async Task<bool> DeleteAsync(int id)
    {
        await using var db = new TvScheduleContext(_options);

        Schedule? schedule = await db.Schedules.FindAsync(id);

        if (schedule == null)
        {
            return false;
        }

        db.Schedules.Remove(schedule);
        await db.SaveChangesAsync();

        return true;
    }

    
    private static async Task CheckParentsExistAsync(TvScheduleContext db, Schedule schedule)
    {
        bool channelExists = await db.Channels.AnyAsync(c => c.ChannelId == schedule.ChannelId);

        if (!channelExists)
        {
            throw new ArgumentException("Channel not found.");
        }

        bool programmeExists = await db.Programmes.AnyAsync(p => p.ProgrammeId == schedule.ProgrammeId);

        if (!programmeExists)
        {
            throw new ArgumentException("Programme not found.");
        }

        bool userExists = await db.Users.AnyAsync(u => u.UserId == schedule.CreatedBy);

        if (!userExists)
        {
            throw new ArgumentException("User not found.");
        }
    }

    
    private static async Task CheckOverlapAsync(
        TvScheduleContext db,
        int channelId,
        DateTime date,
        TimeSpan startTime,
        TimeSpan endTime,
        int ignoreId)
    {
        bool overlaps = await db.Schedules.AnyAsync(s =>
            s.ChannelId == channelId &&
            s.BroadcastDate == date &&
            s.ScheduleId != ignoreId &&
            s.StartTime < endTime &&
            s.EndTime > startTime);

        if (overlaps)
        {
            throw new ArgumentException(
                "This channel already has a programme scheduled in that time slot.");
        }
    }

    
    private static void ValidateTimes(TimeSpan startTime, TimeSpan endTime)
    {
        if (endTime <= startTime)
        {
            throw new ArgumentException("End time must be after the start time.");
        }
    }
}