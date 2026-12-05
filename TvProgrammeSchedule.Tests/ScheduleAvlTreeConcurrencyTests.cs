using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.DataStructures;
using TvProgrammeSchedulingSystem.DataStructures;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Tests;

// The schedule tree has no lock of its own. In the app it sits inside a SnapshotCache,
// like the hash tables, so these tests go through SnapshotCache the same way as
// IntHashTableConcurrencyTests: every change runs inside WriteAsync, every read uses
// GetAllAsync, GetByIdAsync or QueryAsync.
[TestClass]
public class ScheduleAvlTreeConcurrencyTests
{
    private static readonly DateTime Monday = new DateTime(2027, 1, 11);

    // Broadcast "id" is 30 minutes long on one of 5 channels. Each channel gets one broadcast
    // per hour, so no two broadcasts ever overlap and there is always a free half hour after each.
    private static Schedule MakeBroadcast(int id)
    {
        DateTime start = Monday.AddHours(id / 5);
        return new Schedule
        {
            ScheduleId = id,
            ChannelId = (id % 5) + 1,
            ProgrammeId = 1,
            CreatedBy = 1,
            BroadcastDate = start.Date,
            StartTime = start.TimeOfDay,
            EndTime = start.AddMinutes(30).TimeOfDay
        };
    }

    // The same broadcast moved 30 minutes later, into its free half hour.
    private static Schedule MovedBroadcast(int id)
    {
        Schedule moved = MakeBroadcast(id);
        DateTime start = moved.StartsAt.AddMinutes(30);
        moved.StartTime = start.TimeOfDay;
        // TimeOfDay wraps 24:00 round to 00:00, which is how the app stores a broadcast ending at midnight
        moved.EndTime = start.AddMinutes(30).TimeOfDay;
        return moved;
    }

    private static List<Schedule> Broadcasts(int total) =>
        Enumerable.Range(1, total).Select(MakeBroadcast).ToList();

    // A cache over a ScheduleAvlTree, loading these rows.
    // The tree is returned too, so the tests can check its invariants afterwards.
    private static (SnapshotCache<Schedule> Cache, ScheduleAvlTree Tree) NewCache(List<Schedule> rows)
    {
        ScheduleAvlTree tree = new ScheduleAvlTree();
        SnapshotCache<Schedule> cache = new SnapshotCache<Schedule>(
            () => tree,
            () => Task.FromResult(rows.Select(ScheduleAvlTree.CopySchedule).ToList()),
            ScheduleAvlTree.CopySchedule);

        return (cache, tree);
    }

    // Tree questions go through QueryAsync, so they run under the cache's read lock.
    private static Task<List<Schedule>> GetDayAsync(SnapshotCache<Schedule> cache, DateTime day, int? channelId) =>
        cache.QueryAsync(table => ((ScheduleAvlTree)table).GetDay(day, channelId));

    private static Task<Schedule?> FindOverlapAsync(SnapshotCache<Schedule> cache, Schedule wanted) =>
        cache.QueryAsync(table => ((ScheduleAvlTree)table).FindOverlap(
            wanted.ChannelId, wanted.StartsAt, wanted.EndsAt, wanted.ScheduleId));

    // No two broadcasts on the same channel overlap, and the list is in channel then time order.
    private static void AssertNoOverlaps(Schedule[] all)
    {
        for (int i = 1; i < all.Length; i++)
        {
            Schedule before = all[i - 1];
            Schedule after = all[i];
            if (before.ChannelId == after.ChannelId)
            {
                Assert.IsTrue(before.EndsAt <= after.StartsAt, "Broadcasts " + before.ScheduleId + " and " + after.ScheduleId + " overlap.");
            }
            else
            {
                Assert.IsTrue(before.ChannelId < after.ChannelId, "Broadcasts are not sorted by channel.");
            }
        }
    }

    [TestMethod]
    public async Task ParallelInsertionsKeepEveryBroadcastAndStayBalanced()
    {
        const int total = 5_000;
        var (cache, tree) = NewCache(new List<Schedule>());
        await cache.GetAllAsync(); // load the empty tree first

        await Parallel.ForEachAsync(Enumerable.Range(1, total), async (id, _) =>
            await cache.WriteAsync(() =>
            {
                cache.Put(MakeBroadcast(id));
                return Task.CompletedTask;
            }));

        Schedule[] all = await cache.GetAllAsync();
        Assert.AreEqual(total, all.Length);
        AssertNoOverlaps(all);

        for (int id = 1; id <= total; id++)
        {
            Schedule found = (await cache.GetByIdAsync(id))!;
            Assert.AreEqual(MakeBroadcast(id).StartsAt, found.StartsAt);
        }

        Assert.IsTrue(tree.ValidateInvariants());
        Assert.IsTrue(tree.Height <= 18, "5000 broadcasts should give a height of at most 1.44 * log2(5000).");
    }

    [TestMethod]
    public async Task ParallelDeletionsRemoveEachBroadcastExactlyOnce()
    {
        const int total = 2_000;
        var (cache, tree) = NewCache(Broadcasts(total));
        await cache.GetAllAsync();
        int successfulDeletes = 0;

        // Each ID is deleted by two workers at once. Find, then delete, inside one WriteAsync,
        // the same pattern the services use, so only one of them can succeed.
        IEnumerable<int> twice = Enumerable.Range(1, total).Concat(Enumerable.Range(1, total));
        await Parallel.ForEachAsync(twice, async (id, _) =>
        {
            bool deleted = await cache.WriteAsync(async () =>
            {
                if (await cache.GetByIdAsync(id) == null)
                {
                    return false;
                }

                cache.Remove(id);
                return true;
            });

            if (deleted)
            {
                Interlocked.Increment(ref successfulDeletes);
            }
        });

        Assert.AreEqual(total, successfulDeletes);
        Assert.AreEqual(0, tree.Count);
        Assert.AreEqual(0, (await cache.GetAllAsync()).Length);
        Assert.AreEqual(0, (await GetDayAsync(cache, Monday, null)).Count);
        Assert.IsTrue(tree.ValidateInvariants());
    }

    [TestMethod]
    public async Task ParallelMovesPutEveryBroadcastInItsNewSlot()
    {
        const int total = 2_000;
        var (cache, tree) = NewCache(Broadcasts(total));
        await cache.GetAllAsync();

        // A move is a Put with the same ID: the tree takes the old node out and adds the new one
        await Parallel.ForEachAsync(Enumerable.Range(1, total), async (id, _) =>
            await cache.WriteAsync(() =>
            {
                cache.Put(MovedBroadcast(id));
                return Task.CompletedTask;
            }));

        Assert.AreEqual(total, tree.Count);
        AssertNoOverlaps(await cache.GetAllAsync());

        for (int id = 1; id <= total; id++)
        {
            Schedule found = (await cache.GetByIdAsync(id))!;
            Assert.AreEqual(MovedBroadcast(id).StartsAt, found.StartsAt);

            // The old slot is free now, so a new broadcast there does not clash
            Schedule oldSlot = MakeBroadcast(id);
            oldSlot.ScheduleId = 0;
            Assert.IsNull(await FindOverlapAsync(cache, oldSlot));
        }

        Assert.IsTrue(tree.ValidateInvariants());
    }

    [TestMethod]
    public async Task OverlapCheckAndAddInOneWriteLetsOnlyOneBroadcastIntoASlot()
    {
        var (cache, tree) = NewCache(new List<Schedule>());
        await cache.GetAllAsync();
        int added = 0;

        // 50 workers all try to book channel 1 at 09:00, each with its own ID.
        // Check and add run inside one WriteAsync, so the second worker always sees the first.
        await Parallel.ForEachAsync(Enumerable.Range(1, 50), async (id, _) =>
        {
            Schedule wanted = new Schedule
            {
                ScheduleId = id, ChannelId = 1, ProgrammeId = 1, CreatedBy = 1,
                BroadcastDate = Monday,
                StartTime = TimeSpan.FromHours(9).Add(TimeSpan.FromMinutes(id % 10)),
                EndTime = TimeSpan.FromHours(10)
            };

            bool saved = await cache.WriteAsync(async () =>
            {
                if (await FindOverlapAsync(cache, wanted) != null)
                {
                    return false;
                }

                cache.Put(wanted);
                return true;
            });

            if (saved)
            {
                Interlocked.Increment(ref added);
            }
        });

        Assert.AreEqual(1, added);
        Assert.AreEqual(1, tree.Count);
        Assert.AreEqual(1, (await GetDayAsync(cache, Monday, 1)).Count);
        Assert.IsTrue(tree.ValidateInvariants());
    }

    [TestMethod]
    public async Task ConcurrentReadersAndWritersOnlySeeCompleteSchedules()
    {
        const int total = 2_500;
        var (cache, tree) = NewCache(new List<Schedule>());
        await cache.GetAllAsync();

        // Writers add every broadcast, move every third one and delete every seventh one
        Task writer = Parallel.ForEachAsync(Enumerable.Range(1, total), async (id, _) =>
            await cache.WriteAsync(() =>
            {
                cache.Put(MakeBroadcast(id));
                if (id % 3 == 0)
                {
                    cache.Put(MovedBroadcast(id));
                }

                if (id % 7 == 0)
                {
                    cache.Remove(id);
                }

                return Task.CompletedTask;
            }));

        Task[] readers = Enumerable.Range(0, 6).Select(worker => Task.Run(async () =>
        {
            while (!writer.IsCompleted)
            {
                // Readers only ever see a complete, sorted schedule with no clashes
                Schedule[] seen = await cache.GetAllAsync();
                Assert.IsTrue(seen.Length <= total);
                Assert.AreEqual(seen.Length, seen.Select(s => s.ScheduleId).Distinct().Count());
                AssertNoOverlaps(seen);

                List<Schedule> monday = await GetDayAsync(cache, Monday, (worker % 5) + 1);
                Assert.IsTrue(monday.All(s => s.ChannelId == (worker % 5) + 1));

                Schedule? one = await cache.GetByIdAsync(worker + 1);
                if (one != null)
                {
                    Assert.AreEqual(worker + 1, one.ScheduleId);
                }

                // Checking the tree's structure counts as touching it, so it goes through the gate too
                await cache.WriteAsync(() =>
                {
                    Assert.IsTrue(tree.ValidateInvariants());
                    return Task.CompletedTask;
                });
            }
        })).ToArray();

        await Task.WhenAll(readers.Append(writer));

        int expectedCount = Enumerable.Range(1, total).Count(id => id % 7 != 0);
        Assert.AreEqual(expectedCount, tree.Count);
        for (int id = 1; id <= total; id++)
        {
            Schedule? found = await cache.GetByIdAsync(id);
            if (id % 7 == 0)
            {
                Assert.IsNull(found);
            }
            else if (id % 3 == 0)
            {
                Assert.AreEqual(MovedBroadcast(id).StartsAt, found!.StartsAt);
            }
            else
            {
                Assert.AreEqual(MakeBroadcast(id).StartsAt, found!.StartsAt);
            }
        }

        Assert.IsTrue(tree.ValidateInvariants());
    }

    [TestMethod]
    public async Task PutThatClashesThrowsTheTreeAwayAndTheNextReadReloads()
    {
        List<Schedule> rows = Broadcasts(10);
        var (cache, _) = NewCache(rows);
        await cache.GetAllAsync();

        // ID 99 in broadcast 1's slot cannot go in the tree, so the cache discards it
        await cache.WriteAsync(() =>
        {
            Schedule clash = MakeBroadcast(1);
            clash.ScheduleId = 99;
            cache.Put(clash);
            return Task.CompletedTask;
        });

        Assert.IsFalse(cache.IsLoaded);
        Assert.AreEqual(10, (await cache.GetAllAsync()).Length);
        Assert.IsNull(await cache.GetByIdAsync(99));
    }

    [TestMethod]
    public void PutReplacesABroadcastAndRejectsBadOnes()
    {
        ScheduleAvlTree tree = new ScheduleAvlTree();
        IIdTable<Schedule> table = tree;
        table.Put(MakeBroadcast(1));
        table.Put(MakeBroadcast(2));

        table.Put(MovedBroadcast(1));
        Assert.AreEqual(2, tree.Count);
        Assert.AreEqual(MovedBroadcast(1).StartsAt, table.FindById(1)!.StartsAt);

        // Changing the returned copy does not change the tree
        table.FindById(1)!.ChannelId = 5;
        Assert.AreEqual(MovedBroadcast(1).ChannelId, table.FindById(1)!.ChannelId);

        Schedule invalid = MakeBroadcast(3);
        invalid.ProgrammeId = 0;
        Assert.ThrowsExactly<ArgumentException>(() => table.Put(invalid));
        Assert.IsNull(table.FindById(0));
        Assert.IsNull(table.FindById(3));
        Assert.IsTrue(table.Delete(2));
        Assert.IsFalse(table.Delete(2));
        Assert.AreEqual(1, table.ToArray().Length);
        Assert.IsTrue(tree.ValidateInvariants());
    }
}
