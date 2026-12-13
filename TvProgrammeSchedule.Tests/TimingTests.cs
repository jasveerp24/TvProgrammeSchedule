using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.DataStructures;
using TvProgrammeSchedulingSystem.DataStructures;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Tests;

// Stopwatch timings for the data structures and the cache. No database: the cache uses a fake loader.
// Run: dotnet test -c Release --filter TestCategory=Timing --logger "console;verbosity=detailed"
// Each test also checks the results are correct, so a fast-but-wrong structure still fails.
//
// To time a new data structure, add one test that calls TimeAllOperations
// with its insert, find, update and delete.
[TestClass]
[DoNotParallelize] // other tests running at the same time would skew the times
[TestCategory("Timing")]
public class TimingTests
{
    private static readonly int[] Sizes = { 1_000, 10_000, 100_000 };

    private static Channel Ch(int id, string name = "")
    {
        if (name == "")
        {
            name = "Channel " + id;
        }

        return new() { ChannelId = id, Name = name, ChannelNum = id, Timezone = "UTC+0" };
    }

    private static Programme Prog(int id, string title) =>
        new() { ProgrammeId = id, Title = title, GenreId = 1 };

    private static UserRecord User(int id, string name) =>
        new() { UserId = id, Username = name, Password = "", Role = "Viewer", Active = true };

    // Runs the work once to warm up the JIT, then times a second run
    private static double Time(Action work)
    {
        work();
        var watch = Stopwatch.StartNew();
        work();
        watch.Stop();
        return watch.Elapsed.TotalMilliseconds;
    }

    private static void Report(string what, int n, double ms) =>
        Console.WriteLine($"{what,-42} n={n,7:N0}  total={ms,10:N2} ms  per item={ms * 1_000_000 / n,9:N0} ns");

    // Times insert, find, update and delete on any data structure, and checks each step worked.
    // insert: add item i with this name.  find: the stored name of item i, or null if missing.
    // update: rename item i, true if it was found.  delete: remove item i, true if it was found.
    private static TTable TimeAllOperations<TTable>(
        string name,
        int[] sizes,
        Func<TTable> create,
        Action<TTable, int, string> insert,
        Func<TTable, int, string?> find,
        Func<TTable, int, string, bool> update,
        Func<TTable, int, bool> delete)
    {
        // One small untimed round first, so compiling the code (JIT) is not counted
        RunAllOperations(200, create, insert, find, update, delete, null);

        TTable last = default!;
        foreach (int n in sizes)
        {
            last = RunAllOperations(n, create, insert, find, update, delete,
                (operation, ms) => Report($"{name} {operation}", n, ms));
        }

        return last;
    }

    private static TTable RunAllOperations<TTable>(
        int n,
        Func<TTable> create,
        Action<TTable, int, string> insert,
        Func<TTable, int, string?> find,
        Func<TTable, int, string, bool> update,
        Func<TTable, int, bool> delete,
        Action<string, double>? report)
    {
        TTable table = create();
        var watch = Stopwatch.StartNew();

        for (int i = 1; i <= n; i++) insert(table, i, "Item " + i);
        report?.Invoke("insert", watch.Elapsed.TotalMilliseconds);

        int found = 0;
        watch.Restart();
        for (int i = 1; i <= n; i++) if (find(table, i) != null) found++;
        report?.Invoke("find", watch.Elapsed.TotalMilliseconds);
        Assert.AreEqual(n, found, "insert/find: not every item was found");

        int updated = 0;
        watch.Restart();
        for (int i = 1; i <= n; i++) if (update(table, i, "Updated " + i)) updated++;
        report?.Invoke("update", watch.Elapsed.TotalMilliseconds);
        Assert.AreEqual(n, updated, "update: not every item was found");
        Assert.AreEqual("Updated 1", find(table, 1), "update: the first item was not changed");
        Assert.AreEqual("Updated " + n, find(table, n), "update: the last item was not changed");

        int deleted = 0;
        watch.Restart();
        for (int i = 1; i <= n; i++) if (delete(table, i)) deleted++;
        report?.Invoke("delete", watch.Elapsed.TotalMilliseconds);
        Assert.AreEqual(n, deleted, "delete: not every item was found");
        Assert.IsNull(find(table, 1), "delete: the first item is still there");
        Assert.IsNull(find(table, n), "delete: the last item is still there");

        return table;
    }

    [TestMethod]
    public void IntHashTable_AllOperations()
    {
        IntHashTable<Channel> table = TimeAllOperations("IntHashTable", Sizes,
            () => new IntHashTable<Channel>(),
            (t, i, name) => t.Insert(i, Ch(i, name)),
            (t, i) => t.FindById(i)?.Name,
            (t, i, name) => t.Update(i, Ch(i, name)),
            (t, i) => t.Delete(i));

        Assert.AreEqual(0, table.Count);
    }

    [TestMethod]
    public void UserHashTable_AllOperations()
    {
        UserHashTable table = TimeAllOperations("UserHashTable", Sizes,
            () => new UserHashTable(),
            (t, i, name) => t.Put(User(i, name)),
            (t, i) => t.FindById(i)?.Username,
            // UserHashTable has no Update: Put replaces an existing user
            (t, i, name) =>
            {
                if (t.FindById(i) == null) return false;
                t.Put(User(i, name));
                return true;
            },
            (t, i) => t.Delete(i));

        Assert.AreEqual(0, table.Count);
    }

    [TestMethod]
    public void ChannelHashTable_AllOperations()
    {
        ChannelHashTable table = TimeAllOperations("ChannelHashTable", Sizes,
            () => new ChannelHashTable(),
            (t, i, name) => t.Insert(Ch(i, name)),
            (t, i) => t.FindById(i)?.Name,
            (t, i, name) => t.Update(Ch(i, name)),
            (t, i) => t.Delete(i));

        Assert.AreEqual(0, table.Count);
    }

    [TestMethod]
    public void GenreHashTable_AllOperations()
    {
        GenreHashTable table = TimeAllOperations("GenreHashTable", Sizes,
            () => new GenreHashTable(),
            (t, i, name) => t.Insert(new Genre { GenreId = i, Name = name }),
            (t, i) => t.FindById(i)?.Name,
            (t, i, name) => t.Update(new Genre { GenreId = i, Name = name }),
            (t, i) => t.Delete(i));

        Assert.AreEqual(0, table.Count);
    }

    [TestMethod]
    public void SeriesHashTable_AllOperations()
    {
        SeriesHashTable table = TimeAllOperations("SeriesHashTable", Sizes,
            () => new SeriesHashTable(),
            (t, i, name) => t.Insert(new Series { SeriesId = i, SeriesName = name }),
            (t, i) => t.FindById(i)?.SeriesName,
            (t, i, name) => t.Update(new Series { SeriesId = i, SeriesName = name }),
            (t, i) => t.Delete(i));

        Assert.AreEqual(0, table.Count);
    }

    private const int ScheduleChannels = 20;
    private static readonly DateTime ScheduleStart = new(2026, 1, 1);

    // Broadcast i: 20 channels, one 50-minute broadcast per channel per hour, in time order.
    // The name is kept in the programme title so find and update can be checked.
    private static Schedule Broadcast(int i, string name)
    {
        int slot = (i - 1) / ScheduleChannels;
        DateTime startsAt = ScheduleStart.AddHours(slot);
        return new Schedule
        {
            ScheduleId = i,
            ChannelId = (i - 1) % ScheduleChannels + 1,
            ProgrammeId = 1,
            CreatedBy = 1,
            BroadcastDate = startsAt.Date,
            StartTime = startsAt.TimeOfDay,
            EndTime = startsAt.TimeOfDay.Add(TimeSpan.FromMinutes(50)),
            Programme = Prog(1, name)
        };
    }

    // Broadcasts arrive in time order, the worst case for a plain BST.
    // Find uses the tree's ID index; update is Put, which takes the broadcast out and puts it back (as the cache does).
    [TestMethod]
    public void ScheduleAvlTree_AllOperations()
    {
        ScheduleAvlTree table = TimeAllOperations("ScheduleAvlTree", Sizes,
            () => new ScheduleAvlTree(),
            (t, i, name) => Assert.IsTrue(t.InsertSchedule(Broadcast(i, name))),
            (t, i) => ((IIdTable<Schedule>)t).FindById(i)?.Programme?.Title,
            (t, i, name) =>
            {
                IIdTable<Schedule> ids = t;
                if (ids.FindById(i) == null) return false;
                ids.Put(Broadcast(i, name));
                return true;
            },
            (t, i) => t.DeleteSchedule(i));

        Assert.AreEqual(0, table.Count);
    }

    // The two scheduling algorithms: the clash check (FindOverlap) and one channel's day (GetDay).
    // Time per call should grow only slowly with n: O(log n) and O(log n + k).
    [TestMethod]
    public void ScheduleAvlTree_ClashCheckAndDayView()
    {
        const int calls = 10_000;
        foreach (int n in Sizes)
        {
            var tree = new ScheduleAvlTree();
            for (int i = 1; i <= n; i++) tree.InsertSchedule(Broadcast(i, "Item " + i));
            int slots = n / ScheduleChannels;

            int clashes = 0;
            int free = 0;
            Report("ScheduleAvlTree clash check (FindOverlap)", calls, Time(() =>
            {
                clashes = 0;
                free = 0;
                for (int c = 0; c < calls; c++)
                {
                    DateTime slotStart = ScheduleStart.AddHours(c % slots);
                    int channel = c % ScheduleChannels + 1;
                    // Overlaps the broadcast in this slot
                    if (tree.FindOverlap(channel, slotStart.AddMinutes(30), slotStart.AddMinutes(80), 0) != null) clashes++;
                    // Fits in the 10-minute gap after it
                    if (tree.FindOverlap(channel, slotStart.AddMinutes(50), slotStart.AddMinutes(60), 0) == null) free++;
                }
            }) / 2); // two checks per loop
            Assert.AreEqual(calls, clashes, "every overlapping broadcast should be found");
            Assert.AreEqual(calls, free, "a broadcast in the gap should not clash");

            int days = slots / 24;
            int listed = 0;
            Report("ScheduleAvlTree one channel's day (GetDay)", calls, Time(() =>
            {
                listed = 0;
                for (int c = 0; c < calls; c++)
                {
                    listed += tree.GetDay(ScheduleStart.AddDays(c % days), c % ScheduleChannels + 1).Count;
                }
            }));
            Assert.AreEqual(calls * 24, listed, "each full day should list 24 broadcasts");
        }
    }

    // IDs are inserted and deleted in order: the worst case for a plain BST (it becomes a linked list).
    // The AVL tree rebalances on every insert and delete, so each stays O(log n).
    [TestMethod]
    public void ProgrammeAvlTree_AllOperations()
    {
        ProgrammeAvlTree table = TimeAllOperations("AVL tree", Sizes,
            () => new ProgrammeAvlTree(),
            (t, i, title) => Assert.IsTrue(t.InsertProgramme(Prog(i, title))),
            (t, i) => t.SearchProgramme(i)?.Title,
            (t, i, title) => t.UpdateProgramme(i, Prog(i, title)),
            (t, i) => t.DeleteProgramme(i));

        Assert.AreEqual(0, table.Count);
    }

    // Listing every programme in ID order (in-order walk)
    [TestMethod]
    public void ProgrammeAvlTree_ListAll()
    {
        foreach (int n in Sizes)
        {
            var tree = new ProgrammeAvlTree();
            for (int i = 1; i <= n; i++) tree.InsertProgramme(Prog(i, "Programme " + i));

            Programme[] all = null!;
            Report("AVL tree list all (in-order)", n, Time(() => all = tree.GetAllProgrammes()));

            Assert.AreEqual(n, all.Length);
            Assert.AreEqual(1, all[0].ProgrammeId);
            Assert.AreEqual(n, all[^1].ProgrammeId);
        }
    }

    // What the hash table and AVL tree save over a plain list
    [TestMethod]
    public void ListLinearSearch_Baseline()
    {
        foreach (int n in new[] { 1_000, 10_000 })
        {
            var list = Enumerable.Range(1, n).Select(i => Ch(i)).ToList();
            int found = 0;
            Report("List linear search (baseline)", n, Time(() =>
            {
                found = 0;
                for (int i = 1; i <= n; i++) if (list.Find(c => c.ChannelId == i) != null) found++;
            }));
            Assert.AreEqual(n, found);
        }
    }

    // The whole read path: read lock + hash table + copies. Writes and removes go through the gate.
    // Plus the cost of each lock alone.
    [TestMethod]
    public async Task SnapshotCache_ReadsWritesDeletesAndLock()
    {
        const int n = 10_000;
        List<Channel> rows = Enumerable.Range(1, n).Select(i => Ch(i)).ToList();

        SnapshotCache<Channel> NewCache() => new(
            () => new ChannelHashTable(),
            () => Task.FromResult(rows.Select(Copy).ToList()),
            Copy);

        static Channel Copy(Channel c) =>
            new() { ChannelId = c.ChannelId, Name = c.Name, ChannelNum = c.ChannelNum, Timezone = c.Timezone };

        SnapshotCache<Channel> cache = NewCache();
        await cache.GetByIdAsync(1); // warm-up

        var watch = Stopwatch.StartNew();
        cache = NewCache();
        await cache.GetByIdAsync(1); // first read loads everything
        Report("Cache first load (fake SQL, 10k channels)", n, watch.Elapsed.TotalMilliseconds);

        int found = 0;
        watch.Restart();
        for (int i = 1; i <= n; i++) if (await cache.GetByIdAsync(i) != null) found++;
        Report("Cache GetByIdAsync (lock + 2 copies)", n, watch.Elapsed.TotalMilliseconds);
        Assert.AreEqual(n, found);

        watch.Restart();
        Channel[] all = await cache.GetAllAsync();
        Report("Cache GetAllAsync (one call, n items)", n, watch.Elapsed.TotalMilliseconds);
        Assert.AreEqual(n, all.Length);

        const int changes = 200;
        watch.Restart();
        for (int i = 1; i <= changes; i++)
        {
            int id = i;
            await cache.WriteAsync(() =>
            {
                cache.Put(Ch(id, "Updated " + id)); // replaces the existing channel
                return Task.CompletedTask;
            });
        }
        Report("Cache WriteAsync + Put (update)", changes, watch.Elapsed.TotalMilliseconds);
        Assert.AreEqual("Updated 1", (await cache.GetByIdAsync(1))!.Name);

        watch.Restart();
        for (int i = 1; i <= changes; i++)
        {
            int id = i;
            await cache.WriteAsync(() =>
            {
                cache.Remove(id);
                return Task.CompletedTask;
            });
        }
        Report("Cache WriteAsync + Remove (delete)", changes, watch.Elapsed.TotalMilliseconds);
        Assert.AreEqual(n - changes, (await cache.GetAllAsync()).Length);
        Assert.IsNull(await cache.GetByIdAsync(1));

        var writeLock = new WriteLock();
        const int locks = 1_000_000;
        Report("WriteLock.Read alone", locks, Time(() => { for (int i = 0; i < locks; i++) writeLock.Read(() => 0); }));
        Report("WriteLock.Write alone", locks, Time(() => { for (int i = 0; i < locks; i++) writeLock.Write(() => 0); }));
    }
}
