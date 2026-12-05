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

// Checks that SeriesService's hash table (its SnapshotCache) always matches the database:
// after adds, edits and deletes, while Refresh is running, after SQL is changed by hand and after a failed refresh.
// Uses the in-memory database, so ScheduleDbLock is skipped (ScheduleDbLockTests covers it on SQL Server).
[TestClass]
public class SeriesServiceCacheTests
{
    private static readonly DateTime Monday = new DateTime(2027, 1, 11);

    private DbContextOptions<TvScheduleContext> options = null!;
    private readonly PausingSaveInterceptor pause = new PausingSaveInterceptor();

    [TestInitialize]
    public void CreateDatabase()
    {
        options = new DbContextOptionsBuilder<TvScheduleContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(pause)
            .Options;
    }

    private static Series NewSeries(string name)
    {
        return new Series { SeriesName = name, StartDate = new DateTime(2027, 1, 1), EndDate = new DateTime(2027, 12, 31) };
    }

    private static Series Changes(Series from, DateTime? start, DateTime? end)
    {
        return new Series { SeriesName = from.SeriesName, Description = from.Description, StartDate = start, EndDate = end };
    }

    // The cache must hold exactly what SQL holds: the same IDs, names and dates
    private async Task AssertCacheMatchesDatabase(SeriesService service)
    {
        await using TvScheduleContext db = new TvScheduleContext(options);
        List<string> inDatabase = (await db.SeriesList.AsNoTracking().ToListAsync())
            .OrderBy(s => s.SeriesId)
            .Select(s => s.SeriesId + " " + s.SeriesName + " " + s.StartDate + " " + s.EndDate)
            .ToList();

        List<string> inCache = (await service.GetAllAsync())
            .OrderBy(s => s.SeriesId)
            .Select(s => s.SeriesId + " " + s.SeriesName + " " + s.StartDate + " " + s.EndDate)
            .ToList();

        CollectionAssert.AreEqual(inDatabase, inCache);
    }

    // A series with one episode booked on Monday
    private async Task<Series> SeriesWithEpisodeOnMondayAsync(SeriesService service)
    {
        Series series = await service.AddAsync(NewSeries("Booked Show"));

        await using TvScheduleContext db = new TvScheduleContext(options);
        Genre genre = new Genre { Name = "Drama" };
        Channel channel = new Channel { Name = "Channel One", ChannelNum = 1, Timezone = "UTC+4" };
        UserRecord user = new UserRecord { Username = "scheduler", Password = "x", Role = "Scheduler", Active = true, CreationDate = DateTime.Now };
        db.AddRange(genre, channel, user);
        await db.SaveChangesAsync();

        Programme episode = new Programme { Title = "Episode 1", GenreId = genre.GenreId, SeriesId = series.SeriesId, DurationMinutes = 60 };
        db.Programmes.Add(episode);
        await db.SaveChangesAsync();

        db.Schedules.Add(new Schedule
        {
            ChannelId = channel.ChannelId, ProgrammeId = episode.ProgrammeId, BroadcastDate = Monday,
            StartTime = new TimeSpan(20, 0, 0), EndTime = new TimeSpan(21, 0, 0), CreatedBy = user.UserId
        });
        await db.SaveChangesAsync();
        return series;
    }

    [TestMethod]
    public async Task AddEditAndDeleteUpdateTheTableWithoutARefresh()
    {
        SeriesService service = new SeriesService(options);
        Assert.AreEqual(0, (await service.GetAllAsync()).Count); // loads the empty table

        Series saved = await service.AddAsync(NewSeries("Alpha"));
        Assert.AreEqual("Alpha", (await service.GetByIdAsync(saved.SeriesId))!.SeriesName);

        Assert.IsTrue(await service.UpdateAsync(saved.SeriesId, new Series { SeriesName = "Beta" }));
        Series edited = (await service.GetByIdAsync(saved.SeriesId))!;
        Assert.AreEqual("Beta", edited.SeriesName);
        Assert.IsNull(edited.StartDate);

        Assert.IsTrue(await service.DeleteAsync(saved.SeriesId));
        Assert.IsFalse(await service.DeleteAsync(saved.SeriesId));
        Assert.IsFalse(await service.UpdateAsync(saved.SeriesId, new Series { SeriesName = "Gone" }));
        Assert.IsNull(await service.GetByIdAsync(saved.SeriesId));
        await AssertCacheMatchesDatabase(service);
    }

    [TestMethod]
    public async Task CallersGetCopiesNotTheCachedSeries()
    {
        SeriesService service = new SeriesService(options);
        Series saved = await service.AddAsync(NewSeries("Alpha"));

        (await service.GetByIdAsync(saved.SeriesId))!.SeriesName = "Changed by caller";
        saved.SeriesName = "Changed by caller";

        Assert.AreEqual("Alpha", (await service.GetByIdAsync(saved.SeriesId))!.SeriesName);
    }

    [TestMethod]
    public async Task InvalidDatesAreRefusedBeforeAnythingIsSaved()
    {
        SeriesService service = new SeriesService(options);

        ArgumentException error = await Assert.ThrowsExactlyAsync<ArgumentException>(() => service.AddAsync(
            new Series { SeriesName = "Backwards", StartDate = new DateTime(2027, 5, 1), EndDate = new DateTime(2027, 4, 30) }));
        Assert.AreEqual("End date cannot be before the start date.", error.Message);

        // Same day, start only and end only are all fine
        await service.AddAsync(new Series { SeriesName = "One day", StartDate = Monday, EndDate = Monday });
        await service.AddAsync(new Series { SeriesName = "Open end", StartDate = Monday });
        await service.AddAsync(new Series { SeriesName = "Open start", EndDate = Monday });

        Assert.AreEqual(3, (await service.GetAllAsync()).Count);
        await AssertCacheMatchesDatabase(service);
    }

    [TestMethod]
    public async Task DateChangeThatStrandsABookedEpisodeIsRefusedAndChangesNothing()
    {
        SeriesService service = new SeriesService(options);
        Series series = await SeriesWithEpisodeOnMondayAsync(service);

        ArgumentException error = await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => service.UpdateAsync(series.SeriesId, Changes(series, Monday.AddDays(1), null)));
        StringAssert.StartsWith(error.Message, "Some episodes of this series are scheduled outside");

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => service.UpdateAsync(series.SeriesId, Changes(series, null, Monday.AddDays(-1))));

        Assert.AreEqual(series.StartDate, (await service.GetByIdAsync(series.SeriesId))!.StartDate);
        await AssertCacheMatchesDatabase(service);

        // Dates that still cover Monday (including Monday as the first and last day) are fine
        Assert.IsTrue(await service.UpdateAsync(series.SeriesId, Changes(series, Monday, Monday)));
        Assert.AreEqual(Monday, (await service.GetByIdAsync(series.SeriesId))!.EndDate);
        await AssertCacheMatchesDatabase(service);
    }

    [TestMethod]
    public async Task SeriesWithEpisodesCannotBeDeleted()
    {
        SeriesService service = new SeriesService(options);
        Series series = await SeriesWithEpisodeOnMondayAsync(service);

        await Assert.ThrowsExactlyAsync<ArgumentException>(() => service.DeleteAsync(series.SeriesId));

        Assert.IsNotNull(await service.GetByIdAsync(series.SeriesId));
        await AssertCacheMatchesDatabase(service);
    }

    [TestMethod]
    public async Task ManualDatabaseChangesShowAfterRefresh()
    {
        SeriesService service = new SeriesService(options);
        await service.GetAllAsync(); // load the table first, as the Series page does
        Series kept = await service.AddAsync(NewSeries("Kept"));
        Series removed = await service.AddAsync(NewSeries("Removed in SSMS"));

        // Someone changes SQL directly, like SSMS or the TMDB import
        await using (TvScheduleContext db = new TvScheduleContext(options))
        {
            db.SeriesList.Add(NewSeries("Added in SSMS"));
            db.SeriesList.Remove((await db.SeriesList.FindAsync(removed.SeriesId))!);
            (await db.SeriesList.FindAsync(kept.SeriesId))!.SeriesName = "Renamed in SSMS";
            await db.SaveChangesAsync();
        }

        // The table has not seen it yet
        Assert.AreEqual("Kept", (await service.GetByIdAsync(kept.SeriesId))!.SeriesName);

        await service.RefreshAsync();

        Assert.AreEqual("Renamed in SSMS", (await service.GetByIdAsync(kept.SeriesId))!.SeriesName);
        Assert.IsNull(await service.GetByIdAsync(removed.SeriesId));
        await AssertCacheMatchesDatabase(service);
    }

    [TestMethod]
    public async Task FailedRefreshKeepsThePreviousSeries()
    {
        SeriesService service = new SeriesService(options);
        await service.GetAllAsync(); // load the table first, as the Series page does
        await service.AddAsync(NewSeries("Good"));

        // A row the hash table cannot hold (blank name) makes the reload fail
        await using (TvScheduleContext db = new TvScheduleContext(options))
        {
            db.SeriesList.Add(new Series { SeriesName = " " });
            await db.SaveChangesAsync();
        }

        await Assert.ThrowsExactlyAsync<ArgumentException>(() => service.RefreshAsync());

        List<Series> all = await service.GetAllAsync();
        Assert.AreEqual(1, all.Count);
        Assert.AreEqual("Good", all[0].SeriesName);
    }

    [TestMethod]
    public async Task ReadsDuringASaveSeeTheOldSeriesThenTheNewOne()
    {
        SeriesService service = new SeriesService(options);
        await service.GetAllAsync(); // load the table first, as the Series page does
        Series saved = await service.AddAsync(NewSeries("Before"));

        pause.PauseNextSave = true;
        Task editing = Task.Run(() => service.UpdateAsync(saved.SeriesId, new Series { SeriesName = "After" }));

        try
        {
            await pause.SaveStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));

            // The edit holds the gate while SQL saves, but readers only need the read lock
            Task[] reads = Enumerable.Range(0, 8).Select(_ => Task.Run(async () =>
            {
                Assert.AreEqual("Before", (await service.GetByIdAsync(saved.SeriesId))!.SeriesName);
            })).ToArray();

            await Task.WhenAll(reads).WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally
        {
            pause.ContinueSave.TrySetResult(true);
            await editing.WaitAsync(TimeSpan.FromSeconds(10));
        }

        Assert.AreEqual("After", (await service.GetByIdAsync(saved.SeriesId))!.SeriesName);
        await AssertCacheMatchesDatabase(service);
    }

    [TestMethod]
    public async Task RefreshStartedDuringASaveWaitsAndThenSeesIt()
    {
        SeriesService service = new SeriesService(options);
        await service.GetAllAsync();

        pause.PauseNextSave = true;
        Task<Series> adding = Task.Run(() => service.AddAsync(NewSeries("Added during refresh")));
        await pause.SaveStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Task refreshing = Task.Run(() => service.RefreshAsync());
        await Task.Delay(100);
        Assert.IsFalse(refreshing.IsCompleted, "Refresh must wait for the save to finish.");

        pause.ContinueSave.TrySetResult(true);
        await Task.WhenAll(adding, refreshing).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.IsNotNull(await service.GetByIdAsync(adding.Result.SeriesId));
        await AssertCacheMatchesDatabase(service);
    }

    [TestMethod]
    public async Task AddsEditsAndDeletesWhileRefreshRunsKeepTheTableMatchingTheDatabase()
    {
        SeriesService service = new SeriesService(options);
        List<Series> existing = new List<Series>();
        for (int i = 0; i < 20; i++)
        {
            existing.Add(await service.AddAsync(NewSeries("Series " + i)));
        }

        using CancellationTokenSource stop = new CancellationTokenSource();
        Task refresher = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                await service.RefreshAsync();
            }
        });

        // Add 20 new ones, rename the even ones and delete the odd ones, all at once
        Task adds = Parallel.ForEachAsync(Enumerable.Range(0, 20), async (i, _) =>
            await service.AddAsync(NewSeries("New " + i)));
        Task changes = Parallel.ForEachAsync(existing, async (series, _) =>
        {
            if (series.SeriesId % 2 == 0)
            {
                Assert.IsTrue(await service.UpdateAsync(series.SeriesId, new Series { SeriesName = series.SeriesName + " edited" }));
            }
            else
            {
                Assert.IsTrue(await service.DeleteAsync(series.SeriesId));
            }
        });

        await Task.WhenAll(adds, changes);
        stop.Cancel();
        await refresher;

        List<Series> all = await service.GetAllAsync();
        Assert.AreEqual(20 + existing.Count(s => s.SeriesId % 2 == 0), all.Count);
        Assert.IsTrue(all.Where(s => s.SeriesName.StartsWith("Series ")).All(s => s.SeriesName.EndsWith(" edited")));
        await AssertCacheMatchesDatabase(service);
    }

    // Holds one save at the point just before SQL writes, so the test can act while it waits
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
