using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedule.Core.DataStructures;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;
using TvProgrammeSchedulingSystem.Security;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class HashTableIntegrationAndChannelGenresTests
{
    private static DbContextOptions<TvScheduleContext> Options(SaveChangesInterceptor? interceptor = null)
    {
        var builder = new DbContextOptionsBuilder<TvScheduleContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString());
        if (interceptor != null) builder.AddInterceptors(interceptor);
        return builder.Options;
    }

    private sealed class AccountRepository : IUserRepository
    {
        private readonly UserRole role;
        public AccountRepository(UserRole role) { this.role = role; }
        public User? GetByUsername(string username) =>
            new User(1, username, PasswordHasher.HashPassword("DemoPassword1!"), role);
    }

    private static AuthenticationService Login(UserRole role)
    {
        var authentication = new AuthenticationService(new AccountRepository(role));
        Assert.IsTrue(authentication.Login("admin", "DemoPassword1!"));
        return authentication;
    }

    [TestMethod]
    public async Task ChannelSnapshotIsReusedUntilExplicitRefreshAndReturnsCopies()
    {
        var options = Options();
        var service = new ChannelService(options);
        Channel channel = await service.AddAsync("News", 10, "UTC+4");
        Assert.AreEqual("News", (await service.GetByIdAsync(channel.ChannelId))!.Name);
        using (var db = new TvScheduleContext(options))
        {
            (await db.Channels.FindAsync(channel.ChannelId))!.Name = "External edit";
            await db.SaveChangesAsync();
        }
        Channel snapshot = (await service.GetByIdAsync(channel.ChannelId))!;
        Assert.AreEqual("News", snapshot.Name); // No repeated full SQL reload.
        snapshot.Name = "Caller mutation";
        Assert.AreEqual("News", (await service.GetByIdAsync(channel.ChannelId))!.Name);
        await service.RefreshAsync();
        Assert.AreEqual("External edit", (await service.GetByIdAsync(channel.ChannelId))!.Name);
    }

    [TestMethod]
    public async Task ChannelWritesMaintainAlreadyLoadedTable()
    {
        var service = new ChannelService(Options());
        await service.GetAllAsync();
        var channel = await service.AddAsync("News", 10, "UTC+0");
        Assert.AreEqual(1, (await service.GetAllAsync()).Count);
        Assert.IsTrue(await service.UpdateAsync(channel.ChannelId, "Updated", 11, "UTC+4"));
        Assert.AreEqual("Updated", (await service.GetByIdAsync(channel.ChannelId))!.Name);
        Assert.IsTrue(await service.DeleteAsync(channel.ChannelId));
        Assert.IsNull(await service.GetByIdAsync(channel.ChannelId));
    }

    [TestMethod]
    public async Task GenreWritesAndRefreshMaintainTable()
    {
        var options = Options();
        var service = new GenreService(options);
        await service.GetAllAsync();
        var genre = await service.AddAsync("Drama", "Original");
        Assert.IsTrue(await service.UpdateAsync(genre.GenreId, "Comedy", "Updated"));
        Assert.AreEqual("Comedy", (await service.GetByIdAsync(genre.GenreId))!.Name);
        using (var db = new TvScheduleContext(options))
        {
            (await db.Genres.FindAsync(genre.GenreId))!.Name = "External";
            await db.SaveChangesAsync();
        }
        Assert.AreEqual("Comedy", (await service.GetByIdAsync(genre.GenreId))!.Name);
        await service.RefreshAsync();
        Assert.AreEqual("External", (await service.GetByIdAsync(genre.GenreId))!.Name);
        Assert.IsTrue(await service.DeleteAsync(genre.GenreId));
        Assert.IsNull(await service.GetByIdAsync(genre.GenreId));
    }

    [TestMethod]
    public async Task UserCacheNeverExposesPasswordsAndTracksUpdateDisableAndDelete()
    {
        var options = Options();
        var service = new UserService(options);
        await service.GetAllAsync();
        var user = await service.AddAsync("viewer", "DemoPassword1!", UserRole.Viewer);
        Assert.AreEqual("", user.Password);
        UserRecord publicUser = (await service.GetByIdAsync(user.UserId))!;
        Assert.AreEqual("", publicUser.Password);
        publicUser.Username = "Tampered";
        Assert.AreEqual("viewer", (await service.GetByIdAsync(user.UserId))!.Username);
        Assert.IsTrue(await service.UpdateAsync(999, user.UserId, "scheduler", UserRole.Scheduler));
        Assert.AreEqual("Scheduler", (await service.GetByIdAsync(user.UserId))!.Role);
        Assert.IsTrue(await service.SetActiveAsync(999, user.UserId, false));
        Assert.IsFalse((await service.GetByIdAsync(user.UserId))!.Active);
        using (var db = new TvScheduleContext(options))
            Assert.IsTrue(PasswordHasher.IsHash((await db.Users.FindAsync(user.UserId))!.Password));
        Assert.IsTrue(await service.DeleteAsync(999, user.UserId));
        Assert.IsNull(await service.GetByIdAsync(user.UserId));
    }

    [TestMethod]
    public async Task UserExternalEditsRequireRefresh()
    {
        var options = Options();
        var service = new UserService(options);
        var user = await service.AddAsync("viewer", "DemoPassword1!", UserRole.Viewer);
        await service.GetAllAsync();
        using (var db = new TvScheduleContext(options))
        {
            (await db.Users.FindAsync(user.UserId))!.Username = "External";
            await db.SaveChangesAsync();
        }
        Assert.AreEqual("viewer", (await service.GetByIdAsync(user.UserId))!.Username);
        await service.RefreshAsync();
        Assert.AreEqual("External", (await service.GetByIdAsync(user.UserId))!.Username);
    }

    private sealed class RejectSave : SaveChangesInterceptor
    {
        public bool Reject;
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (Reject) throw new DbUpdateException("Simulated database write failure.");
            return ValueTask.FromResult(result);
        }
    }

    [TestMethod]
    public async Task FailedSaveDoesNotPublishChannelChanges()
    {
        var failure = new RejectSave();
        var service = new ChannelService(Options(failure));
        var channel = await service.AddAsync("News", 1, "UTC+0");
        await service.GetAllAsync();
        failure.Reject = true;
        bool failed = false;
        try
        {
            await service.UpdateAsync(channel.ChannelId, "Not saved", 2, "UTC+0");
        }
        catch (DbUpdateException)
        {
            failed = true;
        }
        Assert.IsTrue(failed);
        Assert.AreEqual("News", (await service.GetByIdAsync(channel.ChannelId))!.Name);
    }

    [TestMethod]
    public async Task ChannelCanHaveSeveralGenresAndGenreSeveralChannels()
    {
        var options = Options();
        var genres = new GenreService(options);
        var action = await genres.AddAsync("Action", null);
        var drama = await genres.AddAsync("Drama", null);
        var channels = new ChannelService(options);
        var admin = Login(UserRole.Admin);
        var a = await channels.SaveWithGenresAsync(0, "One", 1, "UTC+0",
            new[] { action.GenreId, drama.GenreId }, admin);
        var b = await channels.SaveWithGenresAsync(0, "Two", 2, "UTC+0",
            new[] { drama.GenreId }, admin);
        Assert.AreEqual(2, (await channels.GetGenresAsync(a.ChannelId)).Count);
        Assert.AreEqual(2, (await genres.GetChannelsAsync(drama.GenreId)).Count);
        await channels.SaveWithGenresAsync(a.ChannelId, "Renamed", 1, "UTC+0",
            new[] { action.GenreId }, admin);
        Assert.AreEqual(1, (await channels.GetGenresAsync(a.ChannelId)).Count);
        Assert.AreEqual(b.ChannelId, (await genres.GetChannelsAsync(drama.GenreId))[0].ChannelId);
        await channels.SaveWithGenresAsync(a.ChannelId, "Renamed", 1, "UTC+0", Array.Empty<int>(), admin);
        Assert.AreEqual(0, (await channels.GetGenresAsync(a.ChannelId)).Count);
        using var db = new TvScheduleContext(options);
        Assert.AreEqual(2, await db.Genres.CountAsync()); // Removing links never deletes genres.
    }

    [TestMethod]
    public async Task InvalidOrDuplicateGenreSelectionDoesNotSaveChannel()
    {
        var options = Options();
        var service = new ChannelService(options);
        var admin = Login(UserRole.Admin);
        foreach (var ids in new[] { new[] { 999 }, new[] { 1, 1 }, new[] { -1 } })
        {
            bool failed = false;
            try
            {
                await service.SaveWithGenresAsync(0, "Rejected", 1, "UTC+0", ids, admin);
            }
            catch (ArgumentException)
            {
                failed = true;
            }
            Assert.IsTrue(failed);
        }
        using var db = new TvScheduleContext(options);
        Assert.AreEqual(0, await db.Channels.CountAsync());
        Assert.AreEqual(0, await db.ChannelGenres.CountAsync());
    }

    [TestMethod]
    public async Task GenreAssignmentRequiresAuthenticatedAdmin()
    {
        var service = new ChannelService(Options());
        foreach (var role in new[] { UserRole.Viewer, UserRole.Scheduler })
        {
            var authentication = Login(role);
            bool failed = false;
            try
            {
                await service.SaveWithGenresAsync(0, "Denied", 1, "UTC+0", Array.Empty<int>(), authentication);
            }
            catch (UnauthorizedAccessException)
            {
                failed = true;
            }
            Assert.IsTrue(failed);
        }
        var admin = Login(UserRole.Admin);
        admin.Logout();
        bool loggedOutFailed = false;
        try
        {
            await service.SaveWithGenresAsync(0, "Denied", 1, "UTC+0", Array.Empty<int>(), admin);
        }
        catch (UnauthorizedAccessException)
        {
            loggedOutFailed = true;
        }
        Assert.IsTrue(loggedOutFailed);
    }

    [TestMethod]
    public async Task DeletingCatalogueRecordRemovesOnlyItsAssignments()
    {
        var options = Options();
        var genres = new GenreService(options);
        var genre = await genres.AddAsync("Drama", null);
        var channels = new ChannelService(options);
        var channel = await channels.SaveWithGenresAsync(0, "One", 1, "UTC+0",
            new[] { genre.GenreId }, Login(UserRole.Admin));
        Assert.IsTrue(await channels.DeleteAsync(channel.ChannelId));
        using (var db = new TvScheduleContext(options))
        {
            Assert.AreEqual(0, await db.ChannelGenres.CountAsync());
            Assert.AreEqual(1, await db.Genres.CountAsync());
        }
        channel = await channels.SaveWithGenresAsync(0, "Two", 2, "UTC+0",
            new[] { genre.GenreId }, Login(UserRole.Admin));
        Assert.IsTrue(await genres.DeleteAsync(genre.GenreId));
        using var verify = new TvScheduleContext(options);
        Assert.AreEqual(0, await verify.ChannelGenres.CountAsync());
        Assert.IsNotNull(await verify.Channels.FindAsync(channel.ChannelId));
    }

    [TestMethod]
    public void UserHashTableDeletionAndGrowthKeepCollidingRecords()
    {
        var table = new UserHashTable(4);
        for (int id = 1; id <= 100; id++) table.Put(id, new UserRecord { UserId = id });
        Assert.IsTrue(table.Delete(5));
        Assert.IsNull(table.FindById(5));
        Assert.IsNotNull(table.FindById(9));
        Assert.AreEqual(99, table.Count);
        Assert.AreEqual(99, table.ToArray().Length);
        Assert.IsFalse(table.Delete(500));
    }

    [TestMethod]
    public async Task ConcurrentReadsAndWritesOnOneServiceKeepSnapshotConsistent()
    {
        var service = new GenreService(Options());
        await service.GetAllAsync();
        await Task.WhenAll(Enumerable.Range(1, 20).Select(i => service.AddAsync("Genre " + i, null)));
        Assert.AreEqual(20, (await service.GetAllAsync()).Count);
    }

    [TestMethod]
    public async Task FailedRefreshKeepsLastCompleteSnapshot()
    {
        var options = Options();
        var service = new ChannelService(options);
        var channel = await service.AddAsync("News", 1, "UTC+0");
        await service.GetAllAsync();
        // InMemory permits invalid catalogue data; use it to simulate an invalid reload.
        using (var db = new TvScheduleContext(options))
        {
            db.Channels.Add(new Channel { Name = "Invalid", ChannelNum = 0, Timezone = "UTC+0" });
            await db.SaveChangesAsync();
        }
        bool failed = false;
        try
        {
            await service.RefreshAsync();
        }
        catch (ArgumentException)
        {
            failed = true;
        }
        Assert.IsTrue(failed);
        Assert.AreEqual("News", (await service.GetByIdAsync(channel.ChannelId))!.Name);
        Assert.AreEqual(1, (await service.GetAllAsync()).Count);
    }

    // What a Refresh button does: rows added or deleted outside this service appear only after RefreshAsync.
    [TestMethod]
    public async Task RefreshPicksUpRowsAddedAndDeletedOutsideTheService()
    {
        var options = Options();
        var channels = new ChannelService(options);
        var genres = new GenreService(options);
        var users = new UserService(options);
        var oldChannel = await channels.AddAsync("Old", 1, "UTC+0");
        var oldGenre = await genres.AddAsync("Old", null);
        var oldUser = await users.AddAsync("old", "DemoPassword1!", UserRole.Viewer);
        await channels.GetAllAsync();
        await genres.GetAllAsync();
        await users.GetAllAsync();

        using (var db = new TvScheduleContext(options))
        {
            db.Channels.Remove((await db.Channels.FindAsync(oldChannel.ChannelId))!);
            db.Genres.Remove((await db.Genres.FindAsync(oldGenre.GenreId))!);
            db.Users.Remove((await db.Users.FindAsync(oldUser.UserId))!);
            db.Channels.Add(new Channel { Name = "New", ChannelNum = 2, Timezone = "UTC+0" });
            db.Genres.Add(new Genre { Name = "New" });
            db.Users.Add(new UserRecord { Username = "new", Password = "hash", Role = "Viewer", Active = true, CreationDate = DateTime.Now });
            await db.SaveChangesAsync();
        }

        // Still the loaded snapshot
        Assert.AreEqual("Old", (await channels.GetAllAsync()).Single().Name);
        Assert.AreEqual("Old", (await genres.GetAllAsync()).Single().Name);
        Assert.AreEqual("old", (await users.GetAllAsync()).Single().Username);

        await channels.RefreshAsync();
        await genres.RefreshAsync();
        await users.RefreshAsync();

        Assert.AreEqual("New", (await channels.GetAllAsync()).Single().Name);
        Assert.AreEqual("New", (await genres.GetAllAsync()).Single().Name);
        UserRecord newUser = (await users.GetAllAsync()).Single();
        Assert.AreEqual("new", newUser.Username);
        Assert.AreEqual("", newUser.Password); // a rebuilt table still hides password hashes
        Assert.IsNull(await channels.GetByIdAsync(oldChannel.ChannelId));
        Assert.IsNull(await genres.GetByIdAsync(oldGenre.GenreId));
        Assert.IsNull(await users.GetByIdAsync(oldUser.UserId));
    }

    // Refresh and saves overlapping on one service must not lose a saved record from the table.
    [TestMethod]
    public async Task RefreshDuringWritesKeepsTableMatchingDatabase()
    {
        var options = Options();
        var channels = new ChannelService(options);
        var genres = new GenreService(options);
        var users = new UserService(options);
        await channels.GetAllAsync();
        await genres.GetAllAsync();
        await users.GetAllAsync();

        var work = Enumerable.Range(1, 10).SelectMany(i => new Task[]
        {
            channels.AddAsync("Channel " + i, i, "UTC+0"),
            channels.RefreshAsync(),
            genres.AddAsync("Genre " + i, null),
            genres.RefreshAsync()
        }).ToList();
        work.AddRange(Enumerable.Range(1, 3).SelectMany(i => new Task[]
        {
            users.AddAsync("user" + i, "DemoPassword1!", UserRole.Viewer),
            users.RefreshAsync()
        }));
        await Task.WhenAll(work);

        using var db = new TvScheduleContext(options);
        CollectionAssert.AreEquivalent(
            await db.Channels.Select(c => c.ChannelId).ToListAsync(),
            (await channels.GetAllAsync()).Select(c => c.ChannelId).ToList());
        CollectionAssert.AreEquivalent(
            await db.Genres.Select(g => g.GenreId).ToListAsync(),
            (await genres.GetAllAsync()).Select(g => g.GenreId).ToList());
        CollectionAssert.AreEquivalent(
            await db.Users.Select(u => u.UserId).ToListAsync(),
            (await users.GetAllAsync()).Select(u => u.UserId).ToList());
    }

    // Names are trimmed before saving, so the table and SQL hold the same text and a refresh changes nothing.
    [TestMethod]
    public async Task SavedNamesMatchBetweenTableAndDatabase()
    {
        var options = Options();
        var genres = new GenreService(options);
        var channels = new ChannelService(options);
        await genres.GetAllAsync();
        await channels.GetAllAsync();
        var genre = await genres.AddAsync("  Drama  ", "  Serious stories  ");
        var channel = await channels.AddAsync("  News  ", 1, "UTC+0");

        Assert.AreEqual("Drama", (await genres.GetByIdAsync(genre.GenreId))!.Name);
        Assert.AreEqual("News", (await channels.GetByIdAsync(channel.ChannelId))!.Name);
        using (var db = new TvScheduleContext(options))
        {
            Genre stored = (await db.Genres.FindAsync(genre.GenreId))!;
            Assert.AreEqual("Drama", stored.Name);
            Assert.AreEqual("Serious stories", stored.Description);
            Assert.AreEqual("News", (await db.Channels.FindAsync(channel.ChannelId))!.Name);
        }

        Assert.IsTrue(await genres.UpdateAsync(genre.GenreId, " Comedy ", null));
        Assert.IsTrue(await channels.UpdateAsync(channel.ChannelId, " Sport ", 1, "UTC+0"));
        await genres.RefreshAsync();
        await channels.RefreshAsync();
        Assert.AreEqual("Comedy", (await genres.GetByIdAsync(genre.GenreId))!.Name);
        Assert.AreEqual("Sport", (await channels.GetByIdAsync(channel.ChannelId))!.Name);
    }

    [TestMethod]
    public async Task FailedCombinedSaveDoesNotPublishMetadataOrAssignmentChanges()
    {
        var failure = new RejectSave();
        var options = Options(failure);
        var genres = new GenreService(options);
        var genre = await genres.AddAsync("Drama", null);
        var channels = new ChannelService(options);
        var admin = Login(UserRole.Admin);
        var channel = await channels.SaveWithGenresAsync(0, "News", 1, "UTC+0",
            new[] { genre.GenreId }, admin);
        await channels.GetAllAsync();
        failure.Reject = true;
        bool failed = false;
        try
        {
            await channels.SaveWithGenresAsync(channel.ChannelId, "Unsaved", 1, "UTC+0",
                Array.Empty<int>(), admin);
        }
        catch (DbUpdateException)
        {
            failed = true;
        }
        Assert.IsTrue(failed);
        Assert.AreEqual("News", (await channels.GetByIdAsync(channel.ChannelId))!.Name);
        Assert.AreEqual(1, (await channels.GetGenresAsync(channel.ChannelId)).Count);
    }
}
