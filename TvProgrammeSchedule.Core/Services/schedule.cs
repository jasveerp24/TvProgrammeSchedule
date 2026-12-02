using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Services;

public class ScheduleService
{
    // Shown for an overlap found by our check and for a duplicate slot rejected by SQL
    private const string OverlapMessage =
        "This channel already has a programme scheduled in that time slot.";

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

        // Every broadcast on air during one day, with the programme's genre and series loaded for the details panel.
    // This includes broadcasts that started the day before and run past midnight into this day.
    // channelId limits the result to one channel; null returns every channel.
    public async Task<List<Schedule>> GetByDateAsync(DateTime date, int? channelId = null)
    {
        await using var db = new TvScheduleContext(_options);

        DateTime day = date.Date;
        DateTime dayBefore = day.AddDays(-1);

        List<Schedule> schedules = await db.Schedules
            .AsNoTracking()
            .Include(s => s.Channel)
            .Include(s => s.Programme)
                .ThenInclude(p => p!.Genre)
            .Include(s => s.Programme)
                .ThenInclude(p => p!.Series)
            .Where(s => channelId == null || s.ChannelId == channelId)
            .Where(s => s.BroadcastDate == day ||
                        (s.BroadcastDate == dayBefore && s.EndTime < s.StartTime && s.EndTime > TimeSpan.Zero))
            .OrderBy(s => s.BroadcastDate)
            .ThenBy(s => s.StartTime)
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

    // The end time is worked out from the programme's duration, so any EndTime passed in is replaced
    public async Task<Schedule> AddAsync(Schedule schedule)
    {
        ValidateStartTime(schedule.StartTime);

        schedule.BroadcastDate = schedule.BroadcastDate.Date;

        await using var db = new TvScheduleContext(_options);

        // Only one schedule change at a time, across every PC (see ScheduleDbLock)
        await using (IDbContextTransaction? transaction = await ScheduleDbLock.BeginAsync(db))
        {
            Programme programme = await CheckParentsExistAsync(db, schedule);
            schedule.EndTime = EndTimeFor(programme, schedule.StartTime);

            // Checked inside the lock, so nobody can book the slot between this check and the save
            await CheckOverlapAsync(
                db,
                schedule.ChannelId,
                schedule.BroadcastDate,
                schedule.StartTime,
                schedule.EndTime,
                0);

            db.Schedules.Add(schedule);
            await SaveAsync(db);

            // Committing saves the row and lets go of the lock
            if (transaction != null)
            {
                await transaction.CommitAsync();
            }
        }

        return schedule;
    }

    // Moves a broadcast to a new start time; the end time follows from the programme's duration
    public async Task<bool> UpdateTimesAsync(int id, TimeSpan startTime)
    {
        ValidateStartTime(startTime);

        await using var db = new TvScheduleContext(_options);

        // Only one schedule change at a time, across every PC (see ScheduleDbLock)
        await using (IDbContextTransaction? transaction = await ScheduleDbLock.BeginAsync(db))
        {
            // Read inside the lock, so another user cannot move it before we save.
            // FindAsync returns a tracked entity, so changing its properties
            // and calling SaveChangesAsync sends an UPDATE
            Schedule? schedule = await db.Schedules.FindAsync(id);

            if (schedule == null)
            {
                return false;
            }

            Programme? programme = await db.Programmes.FindAsync(schedule.ProgrammeId);

            if (programme == null)
            {
                throw new ArgumentException("Programme not found.");
            }

            TimeSpan endTime = EndTimeFor(programme, startTime);

            // Checked inside the lock, so nobody can book the slot between this check and the save
            await CheckOverlapAsync(
                db,
                schedule.ChannelId,
                schedule.BroadcastDate,
                startTime,
                endTime,
                schedule.ScheduleId);

            schedule.StartTime = startTime;
            schedule.EndTime = endTime;

            await SaveAsync(db);

            if (transaction != null)
            {
                await transaction.CommitAsync();
            }
        }

        return true;
    }

    public async Task<bool> DeleteAsync(int id)
    {
        await using var db = new TvScheduleContext(_options);

        // No ScheduleDbLock here: removing a broadcast can never create an overlap
        Schedule? schedule = await db.Schedules.FindAsync(id);

        if (schedule == null)
        {
            return false;
        }

        db.Schedules.Remove(schedule);
        await db.SaveChangesAsync();

        return true;
    }

    // Saves a new or moved broadcast. SQL's UQ_schedule_slot rejects a second broadcast
    // with the same channel, date and start time. Inside the lock our own overlap check stops
    // that first, so this only happens when a row was added without the lock (for example in SSMS).
    // The user sees the same message as a normal overlap.
    private static async Task SaveAsync(TvScheduleContext db)
    {
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException error)
        {
            // Delete does not take the lock, so another user can delete a broadcast while it is being moved
            throw new ArgumentException(
                "This broadcast was removed by another user. Refresh and try again.", error);
        }
        catch (DbUpdateException error) when (DbErrors.IsDuplicate(error))
        {
            throw new ArgumentException(OverlapMessage, error);
        }
    }

    
    // Returns the programme, which is needed for its duration
    private static async Task<Programme> CheckParentsExistAsync(TvScheduleContext db, Schedule schedule)
    {
        bool channelExists = await db.Channels.AnyAsync(c => c.ChannelId == schedule.ChannelId);

        if (!channelExists)
        {
            throw new ArgumentException("Channel not found.");
        }

        Programme? programme = await db.Programmes
            .AsNoTracking()
            .Include(p => p.Series)
            .FirstOrDefaultAsync(p => p.ProgrammeId == schedule.ProgrammeId);

        if (programme == null)
        {
            throw new ArgumentException("Programme not found.");
        }

        // A series is only supplied between its start and end dates, so its episodes can only air then
        if (programme.Series != null && !programme.Series.CoversDate(schedule.BroadcastDate))
        {
            throw new ArgumentException(
                $"'{programme.Series.SeriesName}' can only be scheduled between " +
                $"{programme.Series.StartDate:dd MMM yyyy} and {programme.Series.EndDate:dd MMM yyyy}.");
        }

        bool userExists = await db.Users.AnyAsync(u => u.UserId == schedule.CreatedBy);

        if (!userExists)
        {
            throw new ArgumentException("User not found.");
        }

        return programme;
    }

    
    private static async Task CheckOverlapAsync(
        TvScheduleContext db,
        int channelId,
        DateTime date,
        TimeSpan startTime,
        TimeSpan endTime,
        int ignoreId)
    {
        Schedule wanted = new Schedule { BroadcastDate = date, StartTime = startTime, EndTime = endTime };

        // A broadcast can run past midnight, so slots on the day before and the day after can clash too.
        // Their full start/end date-times are compared in memory.
        DateTime dayBefore = date.Date.AddDays(-1);
        DateTime dayAfter = date.Date.AddDays(1);
        List<Schedule> nearby = await db.Schedules
            .AsNoTracking()
            .Where(s => s.ChannelId == channelId &&
                        s.ScheduleId != ignoreId &&
                        s.BroadcastDate >= dayBefore &&
                        s.BroadcastDate <= dayAfter)
            .ToListAsync();

        bool overlaps = nearby.Any(s => s.StartsAt < wanted.EndsAt && s.EndsAt > wanted.StartsAt);

        if (overlaps)
        {
            throw new ArgumentException(OverlapMessage);
        }
    }

    
    private static void ValidateStartTime(TimeSpan startTime)
    {
        if (startTime < TimeSpan.Zero || startTime >= TimeSpan.FromDays(1))
        {
            throw new ArgumentException("Times must be between 00:00 and 23:59.");
        }
    }

    // Start time plus the programme's duration. It can pass midnight: 23:00 + 2h50 ends at 01:50 the next day.
    internal static TimeSpan EndTimeFor(Programme programme, TimeSpan startTime)
    {
        if (programme.DurationMinutes < 1 || programme.DurationMinutes > 1439)
        {
            throw new ArgumentException("Set the programme's duration on the Programmes page before scheduling it.");
        }

        return TimeSpan.FromMinutes((startTime.TotalMinutes + programme.DurationMinutes) % 1440);
    }
}