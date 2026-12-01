using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Security;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class ChannelPageLoadingTests
{
    [TestMethod]
    public async Task InitialLoadStartsChannelAndGenreLoadsConcurrently()
    {
        var channelsStarted = NewSignal();
        var genresStarted = NewSignal();
        var releaseLoads = NewSignal();

        var loader = new ChannelPageDataLoader(
            async () =>
            {
                channelsStarted.TrySetResult(true);
                await releaseLoads.Task;
                return new List<Channel> { ChannelRecord(1, "News", 1) };
            },
            async () =>
            {
                genresStarted.TrySetResult(true);
                await releaseLoads.Task;
                return new List<Genre> { new() { GenreId = 1, Name = "News" } };
            },
            () => Task.CompletedTask,
            () => Task.CompletedTask);

        Task<ChannelPageLoadResult> pending = loader.LoadAsync();
        await Task.WhenAll(channelsStarted.Task, genresStarted.Task)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.IsFalse(pending.IsCompleted,
            "Both load operations should be active before either is released.");

        releaseLoads.TrySetResult(true);
        ChannelPageLoadResult result = await pending;

        Assert.AreEqual(1, result.Channels.Count);
        Assert.AreEqual(1, result.Genres.Count);
        Assert.IsTrue(result.Elapsed >= TimeSpan.Zero);
        Console.WriteLine($"Concurrent Channels-page load: {result.Elapsed.TotalMilliseconds:F1} ms.");
    }

    [TestMethod]
    public async Task RefreshRunsBothRefreshesTogetherBeforeLoadingBothCollections()
    {
        var channelsRefreshStarted = NewSignal();
        var genresRefreshStarted = NewSignal();
        var releaseRefresh = NewSignal();
        var channelsLoadStarted = NewSignal();
        var genresLoadStarted = NewSignal();
        var releaseLoad = NewSignal();
        int refreshCount = 0;

        async Task RefreshChannelCache()
        {
            channelsRefreshStarted.TrySetResult(true);
            await releaseRefresh.Task;
            Interlocked.Increment(ref refreshCount);
        }

        async Task RefreshGenreCache()
        {
            genresRefreshStarted.TrySetResult(true);
            await releaseRefresh.Task;
            Interlocked.Increment(ref refreshCount);
        }

        var loader = new ChannelPageDataLoader(
            async () =>
            {
                Assert.AreEqual(2, Volatile.Read(ref refreshCount),
                    "Both caches must finish refreshing before either result is read.");
                channelsLoadStarted.TrySetResult(true);
                await releaseLoad.Task;
                return new List<Channel> { ChannelRecord(1, "Updated", 1) };
            },
            async () =>
            {
                Assert.AreEqual(2, Volatile.Read(ref refreshCount));
                genresLoadStarted.TrySetResult(true);
                await releaseLoad.Task;
                return new List<Genre> { new() { GenreId = 1, Name = "Updated" } };
            },
            RefreshChannelCache,
            RefreshGenreCache);

        Task<ChannelPageLoadResult> pending = loader.LoadAsync(refresh: true);
        await Task.WhenAll(channelsRefreshStarted.Task, genresRefreshStarted.Task)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.IsFalse(channelsLoadStarted.Task.IsCompleted);
        Assert.IsFalse(genresLoadStarted.Task.IsCompleted);

        releaseRefresh.TrySetResult(true);
        await Task.WhenAll(channelsLoadStarted.Task, genresLoadStarted.Task)
            .WaitAsync(TimeSpan.FromSeconds(5));

        releaseLoad.TrySetResult(true);
        ChannelPageLoadResult result = await pending;

        Assert.AreEqual(2, refreshCount);
        Assert.AreEqual("Updated", result.Channels.Single().Name);
        Assert.AreEqual("Updated", result.Genres.Single().Name);
    }

    [TestMethod]
    public async Task RefreshAfterConcurrentInitialLoadReturnsLatestData()
    {
        List<Channel> channels = new() { ChannelRecord(1, "Before", 1) };
        List<Genre> genres = new() { new Genre { GenreId = 1, Name = "Before" } };
        int channelRefreshes = 0;
        int genreRefreshes = 0;

        var loader = new ChannelPageDataLoader(
            () => Task.FromResult(channels.Select(CopyChannel).ToList()),
            () => Task.FromResult(genres.Select(CopyGenre).ToList()),
            () => { channelRefreshes++; return Task.CompletedTask; },
            () => { genreRefreshes++; return Task.CompletedTask; });

        ChannelPageLoadResult first = await loader.LoadAsync();
        Assert.AreEqual("Before", first.Channels.Single().Name);
        Assert.AreEqual("Before", first.Genres.Single().Name);

        channels = new List<Channel> { ChannelRecord(1, "After", 1), ChannelRecord(2, "Added", 2) };
        genres = new List<Genre>
        {
            new() { GenreId = 1, Name = "After" },
            new() { GenreId = 2, Name = "Added" }
        };

        ChannelPageLoadResult refreshed = await loader.LoadAsync(refresh: true);

        Assert.AreEqual(1, channelRefreshes);
        Assert.AreEqual(1, genreRefreshes);
        CollectionAssert.AreEqual(new[] { "After", "Added" },
            refreshed.Channels.Select(channel => channel.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "After", "Added" },
            refreshed.Genres.Select(genre => genre.Name).ToArray());
    }

    [TestMethod]
    public async Task ConcurrentLoadReportsBothFailuresWithoutReturningPartialData()
    {
        var loader = new ChannelPageDataLoader(
            () => Task.FromException<List<Channel>>(
                new InvalidOperationException("Channel query failed.")),
            () => Task.FromException<List<Genre>>(
                new ArgumentException("Genre query failed.")),
            () => Task.CompletedTask,
            () => Task.CompletedTask);

        AggregateException error = await Assert.ThrowsExceptionAsync<AggregateException>(
            () => loader.LoadAsync());

        Assert.AreEqual(2, error.Flatten().InnerExceptions.Count);
        StringAssert.Contains(error.ToString(), "Channel query failed.");
        StringAssert.Contains(error.ToString(), "Genre query failed.");
    }

    [TestMethod]
    public async Task SavingChannelWhileRefreshIsRequestedLeavesDatabaseAndCacheConsistent()
    {
        DbContextOptions<TvScheduleContext> options = new DbContextOptionsBuilder<TvScheduleContext>()
            .UseInMemoryDatabase("ChannelPageRefreshSave_" + Guid.NewGuid().ToString("N"))
            .Options;

        string password = "RefreshSave!234";
        string passwordHash = PasswordHasher.HashPassword(password);

        await using (var seed = new TvScheduleContext(options))
        {
            seed.Users.Add(new UserRecord
            {
                UserId = 1,
                Username = "Admin",
                Password = passwordHash,
                Role = UserRole.Admin.ToString(),
                Active = true,
                CreationDate = DateTime.UtcNow
            });
            await seed.SaveChangesAsync();
        }

        var channels = new ChannelService(options);
        await channels.GetAllAsync(); // Start from a loaded, empty snapshot.

        var authentication = new AuthenticationService(new UserRepository(options));
        Assert.IsTrue(authentication.Login("Admin", password));

        using var start = new ManualResetEventSlim(false);
        Task refreshTask = Task.Run(async () =>
        {
            start.Wait();
            await channels.RefreshAsync();
        });
        Task<Channel> saveTask = Task.Run(async () =>
        {
            start.Wait();
            return await channels.SaveWithGenresAsync(
                0, "Saved during refresh", 77, "UTC+4", Array.Empty<int>(), authentication);
        });

        start.Set();
        Channel saved = await saveTask;
        await refreshTask;

        List<Channel> cached = await channels.GetAllAsync();
        Assert.AreEqual(1, cached.Count);
        Assert.AreEqual(saved.ChannelId, cached.Single().ChannelId);
        Assert.AreEqual("Saved during refresh", cached.Single().Name);

        await using var verify = new TvScheduleContext(options);
        Channel persisted = await verify.Channels.AsNoTracking().SingleAsync();
        Assert.AreEqual(saved.ChannelId, persisted.ChannelId);
        Assert.AreEqual(persisted.Name, cached.Single().Name);
        Assert.AreEqual(persisted.ChannelNum, cached.Single().ChannelNum);
    }

    private static TaskCompletionSource<bool> NewSignal() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static Channel ChannelRecord(int id, string name, int number) => new()
    {
        ChannelId = id,
        Name = name,
        ChannelNum = number,
        Timezone = "UTC+4"
    };

    private static Channel CopyChannel(Channel value) => ChannelRecord(
        value.ChannelId, value.Name, value.ChannelNum);

    private static Genre CopyGenre(Genre value) => new()
    {
        GenreId = value.GenreId,
        Name = value.Name,
        Description = value.Description
    };
}
