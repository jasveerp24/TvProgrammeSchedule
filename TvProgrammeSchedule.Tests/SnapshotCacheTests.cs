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

// Tests the shared cache on its own, with a fake loader instead of a database
[TestClass]
public class SnapshotCacheTests
{
    // A deadlock fails the test instead of hanging the test run
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private int loadCount;
    private List<UserRecord> rows = new();
    private Exception? loadError;

    private SnapshotCache<UserRecord> NewCache() =>
        new(
            () => new UserHashTable(),
            () =>
            {
                loadCount++;
                if (loadError != null) throw loadError;
                return Task.FromResult(rows.Select(Copy).ToList());
            },
            Copy);

    private static UserRecord Copy(UserRecord user) => new()
    {
        UserId = user.UserId,
        Username = user.Username,
        Password = user.Password,
        Role = user.Role,
        Active = user.Active,
        CreationDate = user.CreationDate
    };

    private static UserRecord User(int id, string name) =>
        new() { UserId = id, Username = name, Password = "", Role = "Viewer", Active = true };

    private static async Task<T> WithinTimeout<T>(Task<T> task)
    {
        Task finished = await Task.WhenAny(task, Task.Delay(Timeout));
        Assert.AreSame(task, finished, "The operation did not finish: likely a deadlock.");
        return await task;
    }

    [TestMethod]
    public async Task LoadsOnceThenServesReadsFromMemory()
    {
        rows = new() { User(1, "amy"), User(2, "ben") };
        var cache = NewCache();

        await cache.GetAllAsync();
        await cache.GetAllAsync();
        await cache.GetByIdAsync(1);

        Assert.AreEqual(1, loadCount);
    }

    [TestMethod]
    public async Task ReturnedItemsAreCopiesSoCallersCannotChangeTheCache()
    {
        rows = new() { User(1, "amy") };
        var cache = NewCache();

        UserRecord first = (await cache.GetByIdAsync(1))!;
        first.Username = "changed by the caller";

        Assert.AreEqual("amy", (await cache.GetByIdAsync(1))!.Username);
    }

    [TestMethod]
    public async Task WriteInsideWriteThrowsInsteadOfDeadlocking()
    {
        var cache = NewCache();

        Task<bool> nested = cache.WriteAsync(() => cache.WriteAsync(() => Task.FromResult(true)));

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => WithinTimeout(nested));
    }

    [TestMethod]
    public async Task RefreshInsideWriteThrowsInsteadOfDeadlocking()
    {
        var cache = NewCache();

        Task<bool> nested = cache.WriteAsync(async () =>
        {
            await cache.RefreshAsync();
            return true;
        });

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => WithinTimeout(nested));
    }

    [TestMethod]
    public async Task ReadInsideWriteOnEmptyCacheLoadsWithoutDeadlock()
    {
        rows = new() { User(1, "amy") };
        var cache = NewCache();

        // The cache is not loaded yet, so this read must load it while the gate is already held
        int count = await WithinTimeout(cache.WriteAsync(async () => (await cache.GetAllAsync()).Length));

        Assert.AreEqual(1, count);
    }

    [TestMethod]
    public async Task ReadsContinueWhileAWriteIsWaitingOnTheDatabase()
    {
        rows = new() { User(1, "amy") };
        var cache = NewCache();
        await cache.GetAllAsync();

        var databaseWork = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var writeStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        Task<bool> write = cache.WriteAsync(async () =>
        {
            writeStarted.SetResult(true);
            return await databaseWork.Task;   // the gate is held here
        });
        await writeStarted.Task;

        // Readers only need the short table lock, not the gate
        UserRecord[] users = await WithinTimeout(cache.GetAllAsync());
        Assert.AreEqual(1, users.Length);

        databaseWork.SetResult(true);
        await write;
    }

    [TestMethod]
    public async Task WritesRunOneAtATime()
    {
        var cache = NewCache();
        int inside = 0;
        int mostInsideAtOnce = 0;

        Task<bool>[] writes = Enumerable.Range(0, 20).Select(_ => cache.WriteAsync(async () =>
        {
            int now = Interlocked.Increment(ref inside);
            mostInsideAtOnce = Math.Max(mostInsideAtOnce, now);
            await Task.Delay(5);
            Interlocked.Decrement(ref inside);
            return true;
        })).ToArray();

        await WithinTimeout(Task.WhenAll(writes));

        Assert.AreEqual(1, mostInsideAtOnce);
    }

    [TestMethod]
    public async Task PutAndRemoveOutsideWriteAreRejected()
    {
        var cache = NewCache();
        await cache.GetAllAsync();

        Assert.ThrowsExactly<InvalidOperationException>(() => cache.Put(User(1, "amy")));
        Assert.ThrowsExactly<InvalidOperationException>(() => cache.Remove(1));
    }

    [TestMethod]
    public async Task PutAndRemoveInsideWriteUpdateTheTable()
    {
        var cache = NewCache();
        await cache.GetAllAsync();

        await cache.WriteAsync(() => { cache.Put(User(5, "eve")); return Task.CompletedTask; });
        Assert.AreEqual("eve", (await cache.GetByIdAsync(5))!.Username);

        await cache.WriteAsync(() => { cache.Remove(5); return Task.CompletedTask; });
        Assert.IsNull(await cache.GetByIdAsync(5));
        Assert.AreEqual(1, loadCount);
    }

    [TestMethod]
    public async Task FailedTableChangeThrowsTableAwayAndNextReadReloads()
    {
        rows = new() { User(1, "amy") };
        var cache = NewCache();
        await cache.GetAllAsync();

        // UserHashTable rejects ID 0, so this change fails inside the table
        await cache.WriteAsync(() => { cache.Put(User(0, "bad")); return Task.CompletedTask; });
        Assert.IsFalse(cache.IsLoaded);

        Assert.AreEqual(1, (await cache.GetAllAsync()).Length);
        Assert.AreEqual(2, loadCount);
    }

    [TestMethod]
    public async Task FailedRefreshKeepsThePreviousTable()
    {
        rows = new() { User(1, "amy") };
        var cache = NewCache();
        await cache.GetAllAsync();

        loadError = new InvalidOperationException("database offline");
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => cache.RefreshAsync());

        Assert.AreEqual("amy", (await cache.GetByIdAsync(1))!.Username);
    }

    [TestMethod]
    public async Task QueryLoadsOnceThenAnswersFromMemory()
    {
        rows = new() { User(1, "amy"), User(2, "ben") };
        var cache = NewCache();

        int first = await cache.QueryAsync(table => table.ToArray().Length);
        int second = await cache.QueryAsync(table => table.ToArray().Length);

        Assert.AreEqual(2, first);
        Assert.AreEqual(2, second);
        Assert.AreEqual(1, loadCount);
    }

    [TestMethod]
    public async Task QueryInsideWriteOnEmptyCacheLoadsWithoutDeadlock()
    {
        rows = new() { User(1, "amy") };
        var cache = NewCache();

        // Rule 4: the write already holds the gate, so the query loads the table directly
        string? name = await WithinTimeout(cache.WriteAsync(() =>
            cache.QueryAsync(table => table.FindById(1)!.Username)));

        Assert.AreEqual("amy", name);
    }
}
