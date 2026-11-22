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
        try { await service.UpdateAsync(channel.ChannelId, "Not saved", 2, "UTC+0"); }
        catch (DbUpdateException) { failed = true; }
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
            try { await service.SaveWithGenresAsync(0, "Rejected", 1, "UTC+0", ids, admin); }
            catch (ArgumentException) { failed = true; }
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
            try { await service.SaveWithGenresAsync(0, "Denied", 1, "UTC+0", Array.Empty<int>(), authentication); }
            catch (UnauthorizedAccessException) { failed = true; }
            Assert.IsTrue(failed);
        }
        var admin = Login(UserRole.Admin);
        admin.Logout();
        bool loggedOutFailed = false;
        try { await service.SaveWithGenresAsync(0, "Denied", 1, "UTC+0", Array.Empty<int>(), admin); }
        catch (UnauthorizedAccessException) { loggedOutFailed = true; }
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
        try { await service.RefreshAsync(); }
        catch (ArgumentException) { failed = true; }
        Assert.IsTrue(failed);
        Assert.AreEqual("News", (await service.GetByIdAsync(channel.ChannelId))!.Name);
        Assert.AreEqual(1, (await service.GetAllAsync()).Count);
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
        catch (DbUpdateException) { failed = true; }
        Assert.IsTrue(failed);
        Assert.AreEqual("News", (await channels.GetByIdAsync(channel.ChannelId))!.Name);
        Assert.AreEqual(1, (await channels.GetGenresAsync(channel.ChannelId)).Count);
    }
}
