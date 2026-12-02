using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests;

// Checks that ScheduleService's tree (its SnapshotCache) always matches the database:
// after adds, moves and deletes, while saves are running, after a refresh and after a failed refresh.
// Uses the in-memory database, so ScheduleDbLock is skipped and only the cache's gate protects the writes.
[TestClass]
public class ScheduleServiceCacheTests
{
    private static readonly DateTime Monday = new DateTime(2027, 1, 11);

    private DbContextOptions<TvScheduleContext> options = null!;
    private readonly PausingSaveInterceptor pause = new PausingSaveInterceptor();
    private int channelOne;
    private int channelTwo;
    private int programmeId;
    private int userId;

    // A new empty database with two channels, a 60 minute programme and a user
    [TestInitialize]
    public async Task CreateDatabase()
    {
        options = new DbContextOptionsBuilder<TvScheduleContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(pause)
            .Options;

        await using TvScheduleContext db = new TvScheduleContext(options);
        Genre genre = new Genre { Name = "Drama" };
        db.Genres.Add(genre);
        await db.SaveChangesAsync();

        Programme programme = new Programme { Title = "Test Show", GenreId = genre.GenreId, DurationMinutes = 60 };
        Channel first = new Channel { Name = "Channel One", ChannelNum = 1, Timezone = "UTC+4" };
        Channel second = new Channel { Name = "Channel Two", ChannelNum = 2, Timezone = "UTC+4" };
        UserRecord user = new UserRecord
        {
            Username = "scheduler", Password = "secret hash", Role = "Scheduler", Active = true, CreationDate = DateTime.Now
        };
        db.Programmes.Add(programme);
        db.Channels.Add(first);
        db.Channels.Add(second);
        db.Users.Add(user);
        await db.SaveChangesAsync();

        channelOne = first.ChannelId;
        channelTwo = second.ChannelId;
        programmeId = programme.ProgrammeId;
        userId = user.UserId;
    }

    // A new broadcast on Monday; the service works out the end time (start + 60 minutes)
    private Schedule Broadcast(int channelId, int hour, int minute)
    {
        return new Schedule
        {
            ChannelId = channelId,
            ProgrammeId = programmeId,
            BroadcastDate = Monday,
            StartTime = new TimeSpan(hour, minute, 0),
            CreatedBy = userId
        };
    }

    // The cache must hold exactly what SQL holds: the same IDs with the same times
    private async Task AssertCacheMatchesDatabase(ScheduleService service)
    {
        await using TvScheduleContext db = new TvScheduleContext(options);
        List<string> inDatabase = (await db.Schedules.AsNoTracking().ToListAsync())
            .OrderBy(s => s.ScheduleId)
            .Select(s => s.ScheduleId + " " + s.ChannelId + " " + s.StartsAt + " " + s.EndsAt)
            .ToList();

        List<string> inCache = (await service.GetAllAsync())
            .OrderBy(s => s.ScheduleId)
            .Select(s => s.ScheduleId + " " + s.ChannelId + " " + s.StartsAt + " " + s.EndsAt)
            .ToList();

        CollectionAssert.AreEqual(inDatabase, inCache);
    }

    [TestMethod]
    public async Task AddedBroadcastIsReadFromTheTreeWithoutARefresh()
    {
        ScheduleService service = new ScheduleService(options);
        Assert.AreEqual(0, (await service.GetByDateAsync(Monday)).Count); // loads the empty tree

        Schedule saved = await service.AddAsync(Broadcast(channelOne, 20, 0));

        List<Schedule> monday = await service.GetByDateAsync(Monday);
        Assert.AreEqual(1, monday.Count);
        Assert.AreEqual(saved.ScheduleId, monday[0].ScheduleId);
        Assert.AreEqual(new TimeSpan(21, 0, 0), monday[0].EndTime);

        // The details panel needs the channel, programme and genre; the password hash never leaves SQL
        Assert.AreEqual("Channel One", monday[0].Channel!.Name);
        Assert.AreEqual("Test Show", monday[0].Programme!.Title);
        Assert.AreEqual("Drama", monday[0].Programme!.Genre!.Name);
        Assert.AreEqual("scheduler", monday[0].Creator!.Username);
        Assert.AreNotEqual("secret hash", monday[0].Creator!.Password);

        Assert.AreEqual(1, (await service.GetByChannelAndDateAsync(channelOne, Monday)).Count);
        Assert.AreEqual(0, (await service.GetByChannelAndDateAsync(channelTwo, Monday)).Count);
        Assert.IsNotNull(await service.GetByIdAsync(saved.ScheduleId));
        await AssertCacheMatchesDatabase(service);
    }

    [TestMethod]
    public async Task RejectedOverlapLeavesTheTreeAndDatabaseUnchanged()
    {
        ScheduleService service = new ScheduleService(options);
        await service.AddAsync(Broadcast(channelOne, 20, 0));

        ArgumentException error = await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => service.AddAsync(Broadcast(channelOne, 20, 30)));
        Assert.AreEqual("This channel already has a programme scheduled in that time slot.", error.Message);

        // Back to back and on another channel are both fine
        await service.AddAsync(Broadcast(channelOne, 21, 0));
        await service.AddAsync(Broadcast(channelTwo, 20, 30));

        Assert.AreEqual(3, (await service.GetByDateAsync(Monday)).Count);
        await AssertCacheMatchesDatabase(service);
    }

    [TestMethod]
    public async Task MoveUpdatesTheDayViewAndFreesTheOldSlot()
    {
        ScheduleService service = new ScheduleService(options);
        Schedule saved = await service.AddAsync(Broadcast(channelOne, 20, 0));

        Assert.IsTrue(await service.UpdateTimesAsync(saved.ScheduleId, new TimeSpan(23, 30, 0)));

        // It now runs past midnight, so it shows on Monday and on Tuesday
        Schedule moved = (await service.GetByIdAsync(saved.ScheduleId))!;
        Assert.AreEqual(new TimeSpan(0, 30, 0), moved.EndTime);
        Assert.AreEqual(1, (await service.GetByDateAsync(Monday)).Count);
        Assert.AreEqual(1, (await service.GetByDateAsync(Monday.AddDays(1))).Count);

        // The old 20:00 slot is free again
        await service.AddAsync(Broadcast(channelOne, 20, 0));

        // Moving into a slot that is taken is refused and changes nothing
        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => service.UpdateTimesAsync(saved.ScheduleId, new TimeSpan(20, 30, 0)));
        Assert.AreEqual(new TimeSpan(23, 30, 0), (await service.GetByIdAsync(saved.ScheduleId))!.StartTime);
        await AssertCacheMatchesDatabase(service);
    }

    [TestMethod]
    public async Task DeleteRemovesTheBroadcastFromTheTree()
    {
        ScheduleService service = new ScheduleService(options);
        Schedule saved = await service.AddAsync(Broadcast(channelOne, 20, 0));

        Assert.IsTrue(await service.DeleteAsync(saved.ScheduleId));
        Assert.IsFalse(await service.DeleteAsync(saved.ScheduleId));
        Assert.IsFalse(await service.UpdateTimesAsync(saved.ScheduleId, new TimeSpan(9, 0, 0)));

        Assert.IsNull(await service.GetByIdAsync(saved.ScheduleId));
        Assert.AreEqual(0, (await service.GetByDateAsync(Monday)).Count);
        await AssertCacheMatchesDatabase(service);
    }

    [TestMethod]
    public async Task ChangesFromAnotherPcShowAfterRefreshAndTheSqlCheckStillCatchesThem()
    {
        // Two services on one database act like two PCs
        ScheduleService thisPc = new ScheduleService(options);
        ScheduleService otherPc = new ScheduleService(options);
        Assert.AreEqual(0, (await thisPc.GetByDateAsync(Monday)).Count);

        await otherPc.AddAsync(Broadcast(channelOne, 20, 0));

        // This PC's tree has not seen it yet, but the SQL check inside the lock does
        Assert.AreEqual(0, (await thisPc.GetByDateAsync(Monday)).Count);
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => thisPc.AddAsync(Broadcast(channelOne, 20, 30)));

        await thisPc.RefreshAsync();
        Assert.AreEqual(1, (await thisPc.GetByDateAsync(Monday)).Count);
        await AssertCacheMatchesDatabase(thisPc);
    }

    [TestMethod]
    public async Task FailedRefreshKeepsThePreviousSchedule()
    {
        ScheduleService service = new ScheduleService(options);
        await service.AddAsync(Broadcast(channelOne, 20, 0));

        // A row the tree cannot hold (it ends when it starts) makes the reload fail
        await using (TvScheduleContext db = new TvScheduleContext(options))
        {
            Schedule broken = Broadcast(channelTwo, 9, 0);
            broken.EndTime = broken.StartTime;
            db.Schedules.Add(broken);
            await db.SaveChangesAsync();
        }

        await Assert.ThrowsExactlyAsync<ArgumentException>(() => service.RefreshAsync());

        List<Schedule> monday = await service.GetByDateAsync(Monday);
        Assert.AreEqual(1, monday.Count);
        Assert.AreEqual(channelOne, monday[0].ChannelId);
    }

    [TestMethod]
    public async Task ReadsDuringASaveSeeTheOldTimesThenTheNewOnes()
    {
        ScheduleService service = new ScheduleService(options);
        Schedule saved = await service.AddAsync(Broadcast(channelOne, 20, 0));

        pause.PauseNextSave = true;
        Task moving = Task.Run(() => service.UpdateTimesAsync(saved.ScheduleId, new TimeSpan(22, 0, 0)));

        try
        {
            await pause.SaveStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));

            // The move holds the gate while SQL saves, but readers only need the read lock
            Task[] reads = Enumerable.Range(0, 8).Select(_ => Task.Run(async () =>
            {
                List<Schedule> monday = await service.GetByDateAsync(Monday);
                Assert.AreEqual(new TimeSpan(20, 0, 0), monday.Single().StartTime);
                Assert.AreEqual(new TimeSpan(20, 0, 0), (await service.GetByIdAsync(saved.ScheduleId))!.StartTime);
            })).ToArray();

            await Task.WhenAll(reads).WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally
        {
            pause.ContinueSave.TrySetResult(true);
            await moving.WaitAsync(TimeSpan.FromSeconds(10));
        }

        Assert.AreEqual(new TimeSpan(22, 0, 0), (await service.GetByIdAsync(saved.ScheduleId))!.StartTime);
        await AssertCacheMatchesDatabase(service);
    }

    [TestMethod]
    public async Task ParallelAddsToOneSlotSaveOnlyOne()
    {
        ScheduleService service = new ScheduleService(options);
        int saved = 0;

        // 20 users try to book channel one at about 20:00 at the same moment
        await Parallel.ForEachAsync(Enumerable.Range(0, 20), async (minute, _) =>
        {
            try
            {
                await service.AddAsync(Broadcast(channelOne, 20, minute));
                Interlocked.Increment(ref saved);
            }
            catch (ArgumentException)
            {
                // Refused as an overlap
            }
        });

        Assert.AreEqual(1, saved);
        Assert.AreEqual(1, (await service.GetByDateAsync(Monday)).Count);
        await AssertCacheMatchesDatabase(service);
    }

    [TestMethod]
    public async Task ParallelAddsMovesAndDeletesKeepTheTreeMatchingTheDatabase()
    {
        ScheduleService service = new ScheduleService(options);
        List<int> ids = new List<int>();

        // One broadcast per channel every two hours, all added at once
        List<Schedule> wanted = new List<Schedule>();
        for (int hour = 0; hour < 24; hour += 2)
        {
            wanted.Add(Broadcast(channelOne, hour, 0));
            wanted.Add(Broadcast(channelTwo, hour, 0));
        }

        await Parallel.ForEachAsync(wanted, async (broadcast, _) =>
        {
            Schedule saved = await service.AddAsync(broadcast);
            lock (ids)
            {
                ids.Add(saved.ScheduleId);
            }
        });

        // Then move half of them 30 minutes later and delete every fourth one, all at once,
        // while readers keep checking that the day never shows a clash
        Task changes = Parallel.ForEachAsync(ids, async (id, _) =>
        {
            if (id % 4 == 0)
            {
                Assert.IsTrue(await service.DeleteAsync(id));
            }
            else if (id % 2 == 0)
            {
                Schedule current = (await service.GetByIdAsync(id))!;
                Assert.IsTrue(await service.UpdateTimesAsync(id, current.StartTime.Add(TimeSpan.FromMinutes(30))));
            }
        });

        Task reader = Task.Run(async () =>
        {
            while (!changes.IsCompleted)
            {
                List<Schedule> monday = await service.GetByDateAsync(Monday);
                foreach (Schedule one in monday)
                {
                    Assert.IsFalse(monday.Any(other => other.ScheduleId != one.ScheduleId &&
                                                       other.ChannelId == one.ChannelId &&
                                                       other.StartsAt < one.EndsAt &&
                                                       other.EndsAt > one.StartsAt));
                }
            }
        });

        await Task.WhenAll(changes, reader);

        Assert.AreEqual(24 - ids.Count(id => id % 4 == 0), (await service.GetAllAsync()).Count);
        await AssertCacheMatchesDatabase(service);
    }

    // Holds one save at the point just before SQL writes, so the test can read while it waits
    private sealed class PausingSaveInterceptor : SaveChangesInterceptor
    {
        public bool PauseNextSave { get; set; }

        public TaskCompletionSource<bool> SaveStarted { get; } =
            new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<bool> ContinueSave { get; } =
            new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (PauseNextSave)
            {
                PauseNextSave = false;
                SaveStarted.TrySetResult(true);
                await ContinueSave.Task.WaitAsync(cancellationToken);
            }

            return result;
        }
    }
}
