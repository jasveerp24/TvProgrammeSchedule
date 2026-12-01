using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.DataStructures;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Tests;

// The hash tables have no lock of their own. In the app every table sits inside a
// SnapshotCache, so the concurrency tests below go through SnapshotCache the same way.
// GenreHashTable is used because it is built on IntHashTable.
[TestClass]
public class IntHashTableConcurrencyTests
{
    private static Genre MakeGenre(int id) => new()
    {
        GenreId = id,
        Name = $"Genre {id}",
        Description = $"Description {id}"
    };

    private static Genre CopyGenre(Genre genre) => new()
    {
        GenreId = genre.GenreId,
        Name = genre.Name,
        Description = genre.Description
    };

    // A cache over a GenreHashTable with the given number of buckets, loading these rows.
    // The table is returned too, so the tests can check its invariants afterwards.
    private static (SnapshotCache<Genre> Cache, GenreHashTable Table) NewCache(
        int capacity, List<Genre> rows)
    {
        GenreHashTable table = new GenreHashTable(capacity);
        SnapshotCache<Genre> cache = new SnapshotCache<Genre>(
            () => table,
            () => Task.FromResult(rows.Select(CopyGenre).ToList()),
            CopyGenre);

        return (cache, table);
    }

    private static List<Genre> Genres(int total) =>
        Enumerable.Range(1, total).Select(MakeGenre).ToList();

    [TestMethod]
    public async Task ParallelInsertionsResizeSafelyAndKeepEveryEntry()
    {
        const int total = 5_000;
        var (cache, table) = NewCache(2, new List<Genre>());
        await cache.GetAllAsync(); // load the empty table first

        await Parallel.ForEachAsync(Enumerable.Range(1, total), async (id, _) =>
            await cache.WriteAsync(() =>
            {
                cache.Put(MakeGenre(id));
                return Task.CompletedTask;
            }));

        Assert.AreEqual(total, (await cache.GetAllAsync()).Length);
        Assert.IsTrue(table.Capacity > 2, "The table should have resized many times.");

        for (int id = 1; id <= total; id++)
        {
            Assert.AreEqual($"Genre {id}", (await cache.GetByIdAsync(id))!.Name);
        }

        table.ValidateInvariants();
    }

    [TestMethod]
    public async Task ParallelDeletionsRemoveEachEntryExactlyOnce()
    {
        const int total = 2_000;
        var (cache, table) = NewCache(4, Genres(total));
        await cache.GetAllAsync();

        int successfulDeletes = 0;

        // Find, then delete, inside one WriteAsync: the same pattern the services use
        await Parallel.ForEachAsync(Enumerable.Range(1, total), async (id, _) =>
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
        Assert.AreEqual(0, table.Count);
        Assert.AreEqual(0, (await cache.GetAllAsync()).Length);
        Assert.IsNull(await cache.GetByIdAsync(1));
        table.ValidateInvariants();
    }

    [TestMethod]
    public async Task ManyConcurrentSearchesReturnConsistentValues()
    {
        const int total = 1_000;
        var (cache, table) = NewCache(16, Genres(total));
        await cache.GetAllAsync();

        await Task.WhenAll(Enumerable.Range(0, 12).Select(worker => Task.Run(async () =>
        {
            for (int pass = 0; pass < 20; pass++)
            {
                for (int offset = 1; offset <= total; offset++)
                {
                    int id = ((offset + worker + pass) % total) + 1;
                    Genre? found = await cache.GetByIdAsync(id);
                    Assert.IsNotNull(found);
                    Assert.AreEqual(id, found.GenreId);
                    Assert.AreEqual($"Genre {id}", found.Name);
                }
            }
        })));

        Assert.AreEqual(total, table.Count);
        table.ValidateInvariants();
    }

    [TestMethod]
    public async Task ConcurrentReadersAndWritersKeepCountAndInvariantsCorrect()
    {
        const int total = 2_500;
        var (cache, table) = NewCache(2, new List<Genre>());
        await cache.GetAllAsync();

        Task writer = Parallel.ForEachAsync(Enumerable.Range(1, total), async (id, _) =>
            await cache.WriteAsync(() =>
            {
                cache.Put(MakeGenre(id));
                if (id % 3 == 0)
                {
                    cache.Put(new Genre { GenreId = id, Name = $"Updated {id}" });
                }

                return Task.CompletedTask;
            }));

        Task[] readers = Enumerable.Range(0, 6).Select(_ => Task.Run(async () =>
        {
            while (!writer.IsCompleted)
            {
                // Readers only ever see a complete, consistent table
                Genre[] seen = await cache.GetAllAsync();
                Assert.IsTrue(seen.Length <= total);
                Assert.AreEqual(seen.Length, seen.Select(g => g.GenreId).Distinct().Count());
                foreach (Genre genre in seen)
                {
                    Assert.IsTrue(
                        genre.Name == $"Genre {genre.GenreId}" ||
                        genre.Name == $"Updated {genre.GenreId}");
                }

                // Checking the table's structure counts as touching it, so it goes through the gate too
                await cache.WriteAsync(() =>
                {
                    table.ValidateInvariants();
                    return Task.CompletedTask;
                });
            }
        })).ToArray();

        await Task.WhenAll(readers.Append(writer));

        Assert.AreEqual(total, table.Count);
        for (int id = 1; id <= total; id++)
        {
            string expected = $"Genre {id}";
            if (id % 3 == 0)
            {
                expected = $"Updated {id}";
            }

            Assert.AreEqual(expected, (await cache.GetByIdAsync(id))!.Name);
        }

        table.ValidateInvariants();
    }

    [TestMethod]
    public void CopyFunctionProtectsStoredValuesAndReturnedSnapshots()
    {
        var table = new IntHashTable<Genre>(4, CopyGenre);
        Genre original = MakeGenre(7);
        table.Insert(7, original);

        original.Name = "Changed original";
        Genre returned = table.FindById(7)!;
        returned.Name = "Changed result";
        Genre[] snapshot = table.ToArray();
        snapshot[0].Name = "Changed snapshot value";
        snapshot[0] = MakeGenre(99);

        Assert.AreEqual("Genre 7", table.FindById(7)!.Name);
        Assert.AreEqual(1, table.Count);
        Assert.AreEqual(7, table.ToArray()[0].GenreId);
        table.ValidateInvariants();
    }

    [TestMethod]
    public void AllKeyBasedOperationsRejectNonPositiveKeys()
    {
        var table = new IntHashTable<Genre>();
        Genre value = MakeGenre(1);

        Assert.ThrowsExactly<ArgumentException>(() => table.Insert(0, value));
        Assert.ThrowsExactly<ArgumentException>(() => table.FindById(-1));
        Assert.ThrowsExactly<ArgumentException>(() => table.Update(0, value));
        Assert.ThrowsExactly<ArgumentException>(() => table.Delete(-2));
        Assert.AreEqual(0, table.Count);
        table.ValidateInvariants();
    }

    [TestMethod]
    public void SeriesHashTableUsesIntHashTableAndReturnsDefensiveCopies()
    {
        var table = new SeriesHashTable(2);
        var source = new Series
        {
            SeriesId = 4,
            SeriesName = "  Example Series  ",
            Description = "Original description",
            Programmes =
            {
                new Programme
                {
                    ProgrammeId = 40,
                    Title = "Episode One",
                    GenreId = 2,
                    DurationMinutes = 30,
                    Genre = new Genre { GenreId = 2, Name = "Drama" }
                }
            }
        };

        table.Insert(source);
        source.SeriesName = "Changed source";
        source.Programmes[0].Title = "Changed source episode";

        Series found = table.FindById(4)!;
        Assert.AreEqual("Example Series", found.SeriesName);
        Assert.AreEqual("Episode One", found.Programmes[0].Title);

        found.SeriesName = "Changed result";
        found.Programmes[0].Genre!.Name = "Changed genre";
        Series[] snapshot = table.ToArray();
        snapshot[0].Programmes.Clear();

        Series stored = table.FindById(4)!;
        Assert.AreEqual("Example Series", stored.SeriesName);
        Assert.AreEqual("Episode One", stored.Programmes[0].Title);
        Assert.AreEqual("Drama", stored.Programmes[0].Genre!.Name);
        Assert.AreEqual(1, table.Count);

        table.ValidateInvariants();
    }
}
