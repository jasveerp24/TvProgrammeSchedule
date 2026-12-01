using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.DataStructures;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Tests;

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

    [TestMethod]
    public async Task ParallelInsertionsResizeSafelyAndKeepEveryEntry()
    {
        const int total = 5_000;
        var table = new IntHashTable<Genre>(2, CopyGenre);

        await Task.Run(() => Parallel.For(1, total + 1, id =>
            table.Insert(id, MakeGenre(id))));

        Assert.AreEqual(total, table.Count);
        Assert.IsTrue(table.Capacity > 2);
        Assert.AreEqual(total, table.ToArray().Length);

        for (int id = 1; id <= total; id++)
        {
            Assert.AreEqual($"Genre {id}", table.FindById(id)!.Name);
        }

        table.ValidateInvariants();
    }

    [TestMethod]
    public async Task ParallelDeletionsRemoveEachEntryExactlyOnce()
    {
        const int total = 2_000;
        var table = new IntHashTable<Genre>(4, CopyGenre);
        for (int id = 1; id <= total; id++)
        {
            table.Insert(id, MakeGenre(id));
        }

        int successfulDeletes = 0;
        await Task.Run(() => Parallel.For(1, total + 1, id =>
        {
            if (table.Delete(id))
            {
                System.Threading.Interlocked.Increment(ref successfulDeletes);
            }
        }));

        Assert.AreEqual(total, successfulDeletes);
        Assert.AreEqual(0, table.Count);
        Assert.AreEqual(0, table.ToArray().Length);
        Assert.IsFalse(table.Delete(1));
        table.ValidateInvariants();
    }

    [TestMethod]
    public async Task ManyConcurrentSearchesReturnConsistentValues()
    {
        const int total = 1_000;
        var table = new IntHashTable<Genre>(16, CopyGenre);
        for (int id = 1; id <= total; id++)
        {
            table.Insert(id, MakeGenre(id));
        }

        await Task.WhenAll(Enumerable.Range(0, 12).Select(worker => Task.Run(() =>
        {
            for (int pass = 0; pass < 20; pass++)
            {
                for (int offset = 1; offset <= total; offset++)
                {
                    int id = ((offset + worker + pass) % total) + 1;
                    Genre? found = table.FindById(id);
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
        var table = new IntHashTable<Genre>(2, CopyGenre);

        Task writer = Task.Run(() => Parallel.For(1, total + 1, id =>
        {
            table.Insert(id, MakeGenre(id));
            if (id % 3 == 0)
            {
                table.Update(id, new Genre
                {
                    GenreId = id,
                    Name = $"Updated {id}"
                });
            }
        }));

        Task[] readers = Enumerable.Range(0, 6).Select(_ => Task.Run(() =>
        {
            while (!writer.IsCompleted)
            {
                int currentCount = table.Count;
                int currentCapacity = table.Capacity;
                Assert.IsTrue(currentCount >= 0 && currentCount <= total);
                Assert.IsTrue(currentCapacity > 0);
                table.ValidateInvariants();
                _ = table.ToArray();
            }
        })).ToArray();

        await Task.WhenAll(readers.Append(writer));

        Assert.AreEqual(total, table.Count);
        for (int id = 1; id <= total; id++)
        {
            string expected = id % 3 == 0 ? $"Updated {id}" : $"Genre {id}";
            Assert.AreEqual(expected, table.FindById(id)!.Name);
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
