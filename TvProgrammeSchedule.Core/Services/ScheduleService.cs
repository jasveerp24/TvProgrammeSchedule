using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using TvProgrammeSchedule.Core.DataStructures;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.DataStructures;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Services;

// Manages broadcasts in SQL and keeps a copy of them in a ScheduleAvlTree.
// Reads come from the tree. Every change runs inside cache.WriteAsync, saves to SQL first,
// and only then updates the tree. Lock order: cache gate, then ScheduleDbLock, then the tree's WriteLock.
public class ScheduleService
{
    // Shown for an overlap found by our check and for a duplicate slot rejected by SQL
    private const string OverlapMessage =
        "This channel already has a programme scheduled in that time slot.";

    // The database options used to open a new context for each operation.
    private readonly DbContextOptions<TvScheduleContext> _options;
    
    // The cache that holds every broadcast in a ScheduleAvlTree.
    private readonly SnapshotCache<Schedule> cache;

    // Creates the service and sets up the broadcast cache. The tree already copies its records, so no extra copy is
    // needed.
    public ScheduleService(DbContextOptions<TvScheduleContext> options)
    {
        _options = options;
        cache = new SnapshotCache<Schedule>(
            () => new ScheduleAvlTree(),
            LoadAllAsync,
            schedule => schedule); // The AVL tree already copies records.
    }

    // Every broadcast with what the pages show: channel, programme (with genre and series) and creator
    private async Task<List<Schedule>> LoadAllAsync()
    {
        await using var db = new TvScheduleContext(_options);

        return await db.Schedules
            .AsNoTracking()
            .Include(s => s.Channel)
            .Include(s => s.Programme)
                .ThenInclude(p => p!.Genre)
            .Include(s => s.Programme)
                .ThenInclude(p => p!.Series)
            .Include(s => s.Creator)
            .ToListAsync();
    }

    // Reloads every broadcast from SQL, to pick up changes made by other users.
    // If the reload fails, the previous tree is kept.
    public Task RefreshAsync()
    {
        return cache.RefreshAsync();
    }

    // Returns every broadcast sorted by start time, then by channel.
    public async Task<List<Schedule>> GetAllAsync()
    {
        Schedule[] schedules = await cache.GetAllAsync();
        return schedules.OrderBy(s => s.StartsAt).ThenBy(s => s.ChannelId).ToList();
    }

    // Every broadcast on air during one day, with the programme's genre and series loaded for the details panel.
    // This includes broadcasts that started the day before and run past midnight into this day.
    // channelId limits the result to one channel; null returns every channel.
    public async Task<List<Schedule>> GetByDateAsync(DateTime date, int? channelId = null)
    {
        DateTime day = date.Date;
        List<Schedule> schedules = await cache.QueryAsync(table => Tree(table).GetDay(day, channelId));

        // The tree sorts by channel first; the pages want the day in time order
        return schedules.OrderBy(s => s.StartsAt).ThenBy(s => s.ChannelId).ToList();
    }

    // Broadcasts on one channel that start on this day, in time order
    public Task<List<Schedule>> GetByChannelAndDateAsync(int channelId, DateTime date)
    {
        DateTime day = date.Date;
        return cache.QueryAsync(table => Tree(table).GetRange(channelId, day, day.AddDays(1)));
    }

    // Returns the broadcast with this ID, or null when there is none.
    public Task<Schedule?> GetByIdAsync(int id)
    {
        return cache.GetByIdAsync(id);
    }

    // The cache holds a ScheduleAvlTree, so its day, range and overlap searches can be used
    private static ScheduleAvlTree Tree(IIdTable<Schedule> table)
    {
        return (ScheduleAvlTree)table;
    }

    // The end time is worked out from the programme's duration, so any EndTime passed in is replaced
    public async Task<Schedule> AddAsync(Schedule schedule)
    {
        ValidateStartTime(schedule.StartTime);

        schedule.BroadcastDate = schedule.BroadcastDate.Date;

        return await cache.WriteAsync(async () =>
        {
            await using var db = new TvScheduleContext(_options);

            // Only one schedule change at a time, across every PC (see ScheduleDbLock)
            await using (IDbContextTransaction? transaction = await ScheduleDbLock.BeginAsync(db))
            {
                Programme programme = await CheckParentsExistAsync(db, schedule);
                schedule.EndTime = EndTimeFor(programme, schedule.StartTime);

                // Fast check in the tree first, then SQL, which also sees other PCs' changes.
                // Both run inside the locks, so nobody can book the slot before the save.
                await CheckOverlapInTreeAsync(schedule, 0);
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

            await PutSavedScheduleAsync(db, schedule.ScheduleId);
            return schedule;
        });
    }

    // Moves a broadcast to a new start time; the end time follows from the programme's duration
    public async Task<bool> UpdateTimesAsync(int id, TimeSpan startTime)
    {
        ValidateStartTime(startTime);

        return await cache.WriteAsync(async () =>
        {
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
                    // Another user deleted it, so take it out of the tree too
                    cache.Remove(id);
                    return false;
                }

                Programme? programme = await db.Programmes.FindAsync(schedule.ProgrammeId);

                if (programme == null)
                {
                    throw new ArgumentException("Programme not found.");
                }

                TimeSpan endTime = EndTimeFor(programme, startTime);

                // The broadcast at its new times, ignoring itself, checked in the tree and then in SQL
                Schedule moved = new Schedule
                {
                    ChannelId = schedule.ChannelId,
                    BroadcastDate = schedule.BroadcastDate,
                    StartTime = startTime,
                    EndTime = endTime
                };
                await CheckOverlapInTreeAsync(moved, schedule.ScheduleId);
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

            await PutSavedScheduleAsync(db, id);
            return true;
        });
    }

    // Deletes a broadcast. Returns false when it no longer exists. Takes no database lock, because removing a
    // broadcast can never cause an overlap.
    public async Task<bool> DeleteAsync(int id)
    {
        return await cache.WriteAsync(async () =>
        {
            await using var db = new TvScheduleContext(_options);

            // No ScheduleDbLock here: removing a broadcast can never create an overlap
            Schedule? schedule = await db.Schedules.FindAsync(id);

            if (schedule == null)
            {
                // Already gone from SQL, so make sure the tree agrees
                cache.Remove(id);
                return false;
            }

            db.Schedules.Remove(schedule);
            await db.SaveChangesAsync();

            cache.Remove(id);
            return true;
        });
    }

    // After SQL has saved, reads the row back with its channel, programme and creator and puts it in the tree.
    // If that read fails, the tree is thrown away and reloaded on the next read, because SQL has already saved.
    private async Task PutSavedScheduleAsync(TvScheduleContext db, int id)
    {
        try
        {
            Schedule? saved = await db.Schedules
                .AsNoTracking()
                .Include(s => s.Channel)
                .Include(s => s.Programme)
                    .ThenInclude(p => p!.Genre)
                .Include(s => s.Programme)
                    .ThenInclude(p => p!.Series)
                .Include(s => s.Creator)
                .FirstOrDefaultAsync(s => s.ScheduleId == id);

            if (saved == null)
            {
                cache.Remove(id);
            }
            else
            {
                cache.Put(saved);
            }
        }
        catch (Exception error)
        {
            cache.Invalidate();
            Debug.WriteLine(error);
        }
    }

    // Overlap check in memory: the tree only has to look at one broadcast (see ScheduleAvlTree.FindOverlap).
    // A broadcast added on another PC is not in the tree until a refresh, so the SQL check still runs after this.
    private async Task CheckOverlapInTreeAsync(Schedule wanted, int ignoreId)
    {
        Schedule? clash = await cache.QueryAsync(table =>
            Tree(table).FindOverlap(wanted.ChannelId, wanted.StartsAt, wanted.EndsAt, ignoreId));

        if (clash != null)
        {
            throw new ArgumentException(OverlapMessage);
        }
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

    
    // Throws an exception when another broadcast on the channel overlaps the given time, including broadcasts that
    // run past midnight.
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

    
    // Throws an exception when the start time is not between 00:00 and 23:59.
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
