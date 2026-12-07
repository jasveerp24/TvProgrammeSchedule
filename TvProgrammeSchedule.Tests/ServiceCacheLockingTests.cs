using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;
using TvProgrammeSchedulingSystem.Security;
using TvProgrammeSchedule.Core.Security;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class ServiceCacheLockingTests
{
    [TestMethod]
    public async Task GenreReadsContinueDuringSaveAndCacheMatchesDatabase()
    {
        var pause = new PausingSaveInterceptor();
        var options = CreateOptions(pause);

        await using (var db = new TvScheduleContext(options))
        {
            db.Genres.Add(new Genre
            {
                GenreId = 1,
                Name = "Before",
                Description = "Original"
            });

            await db.SaveChangesAsync();
        }

        var service = new GenreService(options);
        await service.RefreshAsync();

        await CheckReadsDuringSaveAsync(
            pause,
            async () =>
            {
                Assert.IsTrue(
                    await service.UpdateAsync(1, "After", "Updated"));
            },
            async () =>
            {
                Genre? record = await service.GetByIdAsync(1);
                Assert.IsNotNull(record);
                Assert.AreEqual("Before", record!.Name);

                var all = await service.GetAllAsync();
                Assert.AreEqual("Before", all.Single().Name);

                record.Name = "Caller changed its copy";

                Genre? again = await service.GetByIdAsync(1);
                Assert.IsNotNull(again);
                Assert.AreEqual("Before", again!.Name);
            });

        await using var verify = new TvScheduleContext(options);

        Genre saved = await verify.Genres
            .AsNoTracking()
            .SingleAsync();

        Genre? cached = await service.GetByIdAsync(1);

        Assert.IsNotNull(cached);
        Assert.AreEqual("After", saved.Name);
        Assert.AreEqual(saved.Name, cached!.Name);
        Assert.AreEqual(saved.Description, cached.Description);
    }

    [TestMethod]
    public async Task ChannelReadsContinueDuringSaveAndCacheMatchesDatabase()
    {
        var pause = new PausingSaveInterceptor();
        var options = CreateOptions(pause);

        await using (var db = new TvScheduleContext(options))
        {
            db.Channels.Add(new Channel
            {
                ChannelId = 1,
                Name = "Before",
                ChannelNum = 1,
                Timezone = "UTC+4"
            });

            await db.SaveChangesAsync();
        }

        var service = new ChannelService(options);
        await service.RefreshAsync();

        await CheckReadsDuringSaveAsync(
            pause,
            async () =>
            {
                Assert.IsTrue(
                    await service.UpdateAsync(
                        1, "After", 2, "UTC+4"));
            },
            async () =>
            {
                Channel? record = await service.GetByIdAsync(1);
                Assert.IsNotNull(record);
                Assert.AreEqual("Before", record!.Name);

                var all = await service.GetAllAsync();
                Assert.AreEqual("Before", all.Single().Name);

                record.Name = "Caller changed its copy";

                Channel? again = await service.GetByIdAsync(1);
                Assert.IsNotNull(again);
                Assert.AreEqual("Before", again!.Name);
            });

        await using var verify = new TvScheduleContext(options);

        Channel saved = await verify.Channels
            .AsNoTracking()
            .SingleAsync();

        Channel? cached = await service.GetByIdAsync(1);

        Assert.IsNotNull(cached);
        Assert.AreEqual("After", saved.Name);
        Assert.AreEqual(saved.Name, cached!.Name);
        Assert.AreEqual(saved.ChannelNum, cached.ChannelNum);
        Assert.AreEqual(saved.Timezone, cached.Timezone);
    }

    [TestMethod]
    public async Task UserReadsContinueDuringSaveAndCacheMatchesDatabase()
    {
        UserRole role = Enum.GetValues<UserRole>()[0];
        string passwordHash =
            PasswordHasher.HashPassword("CacheTest!234");

        var pause = new PausingSaveInterceptor();
        var options = CreateOptions(pause);

        await using (var db = new TvScheduleContext(options))
        {
            db.Users.Add(new UserRecord
            {
                UserId = 1,
                Username = "Admin",
                Password = passwordHash,
                Role = role.ToString(),
                Active = true,
                CreationDate = DateTime.Now
            });

            db.Users.Add(new UserRecord
            {
                UserId = 2,
                Username = "Before",
                Password = passwordHash,
                Role = role.ToString(),
                Active = true,
                CreationDate = DateTime.Now
            });

            await db.SaveChangesAsync();
        }

        var service = new UserService(options);
        await service.RefreshAsync();

        await CheckReadsDuringSaveAsync(
            pause,
            async () =>
            {
                Assert.IsTrue(
                    await service.UpdateAsync(
                        1, 2, "After", role));
            },
            async () =>
            {
                UserRecord? record = await service.GetByIdAsync(2);
                Assert.IsNotNull(record);
                Assert.AreEqual("Before", record!.Username);
                Assert.AreEqual(string.Empty, record.Password);

                var all = await service.GetAllAsync();

                Assert.IsTrue(
                    all.All(user => user.Password == string.Empty));

                record.Username = "Caller changed its copy";

                UserRecord? again = await service.GetByIdAsync(2);
                Assert.IsNotNull(again);
                Assert.AreEqual("Before", again!.Username);
            });

        await using var verify = new TvScheduleContext(options);

        UserRecord saved = await verify.Users
            .AsNoTracking()
            .SingleAsync(user => user.UserId == 2);

        UserRecord? cached = await service.GetByIdAsync(2);

        Assert.IsNotNull(cached);
        Assert.AreEqual("After", saved.Username);
        Assert.AreEqual(saved.Username, cached!.Username);
        Assert.AreEqual(saved.Role, cached.Role);
        Assert.AreEqual(saved.Active, cached.Active);
        Assert.AreEqual(string.Empty, cached.Password);
    }

    [TestMethod]
    public async Task NamesAndDescriptionsRespectDatabaseLengths()
    {
        var options = CreateOptions(new PausingSaveInterceptor());
        var genres = new GenreService(options);
        var channels = new ChannelService(options);

        // Exactly at the column limits is allowed
        Genre genre = await genres.AddAsync(new string('G', 100), new string('D', 255));
        Channel channel = await channels.AddAsync(new string('C', 100), 1, "UTC+4");

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => genres.AddAsync(new string('G', 101), null));
        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => genres.UpdateAsync(genre.GenreId, "Valid", new string('D', 256)));
        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => channels.AddAsync(new string('C', 101), 2, "UTC+4"));
        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => channels.UpdateAsync(channel.ChannelId, new string('C', 101), 2, "UTC+4"));

        await using (var db = new TvScheduleContext(options))
        {
            db.Users.Add(new UserRecord
            {
                UserId = 1,
                Username = "Admin",
                Password = PasswordHasher.HashPassword("CacheTest!234"),
                Role = UserRole.Admin.ToString(),
                Active = true,
                CreationDate = DateTime.Now
            });
            await db.SaveChangesAsync();
        }

        var admin = new AuthenticationService(new UserRepository(options));
        Assert.IsTrue(admin.Login("Admin", "CacheTest!234"));

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => channels.SaveWithGenresAsync(
                0, new string('C', 101), 3, "UTC+4", Array.Empty<int>(), admin));
    }

    [TestMethod]
    public void PasswordIsConfiguredAsAConcurrencyToken()
    {
        using var db = new TvScheduleContext(CreateOptions(new PausingSaveInterceptor()));

        var property = db.Model
            .FindEntityType(typeof(UserRecord))!
            .FindProperty(nameof(UserRecord.Password))!;

        Assert.IsTrue(property.IsConcurrencyToken);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ConcurrentDeletionProducesARefreshMessage(bool channelCase)
    {
        var pause = new PausingSaveInterceptor();
        var options = CreateOptions(pause);
        var channels = new ChannelService(options);
        var genres = new GenreService(options);

        int id;
        if (channelCase)
        {
            id = (await channels.AddAsync("Before", 1, "UTC+4")).ChannelId;
        }
        else
        {
            id = (await genres.AddAsync("Before", null)).GenreId;
        }

        pause.PauseNextSave = true;

        Task pending = Task.Run(async () =>
        {
            if (channelCase) await channels.UpdateAsync(id, "After", 2, "UTC+4");
            else await genres.UpdateAsync(id, "After", null);
        });

        try
        {
            await pause.SaveStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));

            // Another app deletes the row while the update is mid-save
            await using var db = new TvScheduleContext(options);

            if (channelCase) db.Channels.Remove((await db.Channels.FindAsync(id))!);
            else db.Genres.Remove((await db.Genres.FindAsync(id))!);

            await db.SaveChangesAsync();
        }
        finally
        {
            pause.ContinueSave.TrySetResult(true);
        }

        ArgumentException error =
            await Assert.ThrowsExactlyAsync<ArgumentException>(() => pending);

        Assert.IsInstanceOfType<DbUpdateConcurrencyException>(error.InnerException);
        Assert.IsTrue(error.Message.Contains("Refresh"));
    }

    [TestMethod]
    public async Task TwoPasswordChangesCannotOverwriteEachOther()
    {
        const string original = "CacheTest!234";
        var pause = new PausingSaveInterceptor();
        var options = CreateOptions(pause);

        await using (var db = new TvScheduleContext(options))
        {
            db.Users.Add(new UserRecord
            {
                UserId = 2,
                Username = "Viewer",
                Password = PasswordHasher.HashPassword(original),
                Role = UserRole.Viewer.ToString(),
                Active = true,
                CreationDate = DateTime.Now
            });
            await db.SaveChangesAsync();
        }

        // Two instances = two app windows, so their cache gates do not block each other
        var first = new UserService(options);
        var second = new UserService(options);

        pause.PauseNextSave = true;

        Task pending = Task.Run(
            () => first.ChangePasswordAsync(2, original, "FirstTest!234"));

        try
        {
            await pause.SaveStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await second.ChangePasswordAsync(2, original, "SecondTest!234");
        }
        finally
        {
            pause.ContinueSave.TrySetResult(true);
        }

        ArgumentException error =
            await Assert.ThrowsExactlyAsync<ArgumentException>(() => pending);

        Assert.IsInstanceOfType<DbUpdateConcurrencyException>(error.InnerException);

        await using var verify = new TvScheduleContext(options);
        UserRecord user = (await verify.Users.FindAsync(2))!;

        Assert.IsTrue(PasswordHasher.VerifyPassword("SecondTest!234", user.Password));
        Assert.IsFalse(PasswordHasher.VerifyPassword("FirstTest!234", user.Password));
    }

    private static DbContextOptions<TvScheduleContext> CreateOptions(
        PausingSaveInterceptor pause)
    {
        return new DbContextOptionsBuilder<TvScheduleContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(pause)
            .Options;
    }

    private static async Task CheckReadsDuringSaveAsync(
        PausingSaveInterceptor pause,
        Func<Task> save,
        Func<Task> checkReads)
    {
        pause.PauseNextSave = true;
        Task saving = Task.Run(save);

        try
        {
            await pause.SaveStarted.Task.WaitAsync(
                TimeSpan.FromSeconds(10));

            Task[] reads = Enumerable.Range(0, 8)
                .Select(_ => Task.Run(checkReads))
                .ToArray();

            // Reads must finish before the paused save is released.
            await Task.WhenAll(reads).WaitAsync(
                TimeSpan.FromSeconds(10));
        }
        finally
        {
            pause.ContinueSave.TrySetResult(true);

            await saving.WaitAsync(
                TimeSpan.FromSeconds(10));
        }
    }

    private sealed class PausingSaveInterceptor
        : SaveChangesInterceptor
    {
        public bool PauseNextSave { get; set; }

        public TaskCompletionSource<bool> SaveStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<bool> ContinueSave { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult<int>>
            SavingChangesAsync(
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
