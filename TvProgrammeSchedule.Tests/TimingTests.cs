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
// Run: dotnet test --filter TestCategory=Timing --logger "console;verbosity=detailed"
// Each test also checks the results are correct, so a fast-but-wrong structure still fails.
[TestClass]
[DoNotParallelize] // other tests running at the same time would skew the times
[TestCategory("Timing")]
public class TimingTests
{
    private static readonly int[] Sizes = { 1_000, 10_000, 100_000 };

    private static Channel Ch(int id) =>
        new() { ChannelId = id, Name = "Channel " + id, ChannelNum = id, Timezone = "UTC+0" };

    private static Programme Prog(int id) =>
        new() { ProgrammeId = id, Title = "Programme " + id, GenreId = 1 };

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

    [TestMethod]
    public void IntHashTable_InsertAndFind()
    {
        foreach (int n in Sizes)
        {
            IntHashTable<Channel> table = null!;
            Report("IntHashTable insert", n, Time(() =>
            {
                table = new IntHashTable<Channel>();
                for (int i = 1; i <= n; i++) table.Insert(i, Ch(i));
            }));

            int found = 0;
            Report("IntHashTable find", n, Time(() =>
            {
                found = 0;
                for (int i = 1; i <= n; i++) if (table.FindById(i) != null) found++;
            }));

            Assert.AreEqual(n, table.Count);
            Assert.AreEqual(n, found);
        }
    }

    [TestMethod]
    public void UserHashTable_PutAndFind()
    {
        foreach (int n in Sizes)
        {
            UserHashTable table = null!;
            Report("UserHashTable put", n, Time(() =>
            {
                table = new UserHashTable();
                for (int i = 1; i <= n; i++)
                    table.Put(new UserRecord { UserId = i, Username = "u" + i, Password = "", Role = "Viewer", Active = true });
            }));

            int found = 0;
            Report("UserHashTable find", n, Time(() =>
            {
                found = 0;
                for (int i = 1; i <= n; i++) if (table.FindById(i) != null) found++;
            }));

            Assert.AreEqual(n, found);
        }
    }

    // ChannelHashTable checks the channel number is free by scanning every channel,
    // so each insert is O(n) and filling the table is O(n^2). Smaller sizes keep the run short.
    [TestMethod]
    public void ChannelHashTable_InsertShowsNumberCheckCost()
    {
        foreach (int n in new[] { 1_000, 5_000, 10_000 })
        {
            ChannelHashTable table = null!;
            Report("ChannelHashTable insert (with number check)", n, Time(() =>
            {
                table = new ChannelHashTable();
                for (int i = 1; i <= n; i++) table.Insert(Ch(i));
            }));

            int found = 0;
            Report("ChannelHashTable find", n, Time(() =>
            {
                found = 0;
                for (int i = 1; i <= n; i++) if (table.FindById(i) != null) found++;
            }));

            Assert.AreEqual(n, table.Count);
            Assert.AreEqual(n, found);
        }
    }

    // IDs inserted in order: the worst case for a plain BST (it becomes a linked list).
    // The AVL tree rebalances, so search stays O(log n).
    [TestMethod]
    public void ProgrammeAvlTree_InsertSearchAndList()
    {
        foreach (int n in Sizes)
        {
            ProgrammeAvlTree tree = null!;
            Report("AVL insert (sorted IDs)", n, Time(() =>
            {
                tree = new ProgrammeAvlTree();
                for (int i = 1; i <= n; i++) Assert.IsTrue(tree.InsertProgramme(Prog(i)));
            }));

            int found = 0;
            Report("AVL search", n, Time(() =>
            {
                found = 0;
                for (int i = 1; i <= n; i++) if (tree.SearchProgramme(i) != null) found++;
            }));

            Programme[] all = null!;
            Report("AVL list all (in-order)", n, Time(() => all = tree.GetAllProgrammes()));

            Assert.AreEqual(n, found);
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
            var list = Enumerable.Range(1, n).Select(Ch).ToList();
            int found = 0;
            Report("List linear search (baseline)", n, Time(() =>
            {
                found = 0;
                for (int i = 1; i <= n; i++) if (list.Find(c => c.ChannelId == i) != null) found++;
            }));
            Assert.AreEqual(n, found);
        }
    }

    // The whole read path: read lock + hash table + copies. Plus the cost of each lock alone.
    [TestMethod]
    public async Task SnapshotCache_ReadsWritesAndLock()
    {
        const int n = 10_000;
        List<Channel> rows = Enumerable.Range(1, n).Select(Ch).ToList();

        SnapshotCache<Channel> NewCache() => new(
            () => new ChannelHashTable(),
            () => Task.FromResult(rows.Select(Ch2).ToList()),
            Ch2);

        static Channel Ch2(Channel c) =>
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

        const int writes = 200;
        watch.Restart();
        for (int i = 1; i <= writes; i++)
        {
            int id = i;
            await cache.WriteAsync(() =>
            {
                cache.Put(Ch(id)); // replaces: the number check still scans every channel
                return Task.CompletedTask;
            });
        }
        Report("Cache WriteAsync + Put (gate + lock)", writes, watch.Elapsed.TotalMilliseconds);
        Assert.AreEqual(n, (await cache.GetAllAsync()).Length);

        var writeLock = new WriteLock();
        const int locks = 1_000_000;
        Report("WriteLock.Read alone", locks, Time(() => { for (int i = 0; i < locks; i++) writeLock.Read(() => 0); }));
        Report("WriteLock.Write alone", locks, Time(() => { for (int i = 0; i < locks; i++) writeLock.Write(() => 0); }));
    }
}
