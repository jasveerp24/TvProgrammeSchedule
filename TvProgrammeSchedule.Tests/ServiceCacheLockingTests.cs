using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Security;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class ServiceCacheLockingTests
{
    private const string Password = "CacheTest!234";

    [TestMethod]
    public async Task GenreReadsContinueDuringSaveAndReturnCopies()
    {
        var pause = new PausingSaveInterceptor();
        Fixture fixture = await CreateFixtureAsync(pause);

        var service = new GenreService(
            fixture.Options, fixture.Admin);

        Genre genre = await service.AddAsync("Before", "Original");
        await service.RefreshAsync();

        await CheckReadsDuringSaveAsync(
            pause,
            async () =>
            {
                Assert.IsTrue(await service.UpdateAsync(
                    genre.GenreId, "After", "Updated"));
            },
            async () =>
            {
                Genre? record = await service.GetByIdAsync(
                    genre.GenreId);

                Assert.IsNotNull(record);
                Assert.AreEqual("Before", record!.Name);

                Assert.AreEqual(
                    "Before",
                    (await service.GetAllAsync()).Single().Name);

                record.Name = "Caller copy";

                Assert.AreEqual(
                    "Before",
                    (await service.GetByIdAsync(genre.GenreId))!.Name);
            });

        await using var db =
            new TvScheduleContext(fixture.Options);

        Genre saved = await db.Genres
            .AsNoTracking()
            .SingleAsync();

        Genre? cached = await service.GetByIdAsync(genre.GenreId);

        Assert.IsNotNull(cached);
        Assert.AreEqual("After", saved.Name);
        Assert.AreEqual(saved.Name, cached!.Name);
        Assert.AreEqual(saved.Description, cached.Description);
    }

    [TestMethod]
    public async Task ChannelReadsContinueDuringSaveAndReturnCopies()
    {
        var pause = new PausingSaveInterceptor();
        Fixture fixture = await CreateFixtureAsync(pause);

        var service = new ChannelService(
            fixture.Options, fixture.Admin);

        Channel channel = await service.AddAsync(
            "Before", 1, "UTC+4");

        await service.RefreshAsync();

        await CheckReadsDuringSaveAsync(
            pause,
            async () =>
            {
                Assert.IsTrue(await service.UpdateAsync(
                    channel.ChannelId, "After", 2, "UTC+4"));
            },
            async () =>
            {
                Channel? record = await service.GetByIdAsync(
                    channel.ChannelId);

                Assert.IsNotNull(record);
                Assert.AreEqual("Before", record!.Name);

                Assert.AreEqual(
                    "Before",
                    (await service.GetAllAsync()).Single().Name);

                record.Name = "Caller copy";

                Assert.AreEqual(
                    "Before",
                    (await service.GetByIdAsync(
                        channel.ChannelId))!.Name);
            });

        await using var db =
            new TvScheduleContext(fixture.Options);

        Channel saved = await db.Channels
            .AsNoTracking()
            .SingleAsync();

        Channel? cached = await service.GetByIdAsync(
            channel.ChannelId);

        Assert.IsNotNull(cached);
        Assert.AreEqual("After", saved.Name);
        Assert.AreEqual(saved.Name, cached!.Name);
        Assert.AreEqual(saved.ChannelNum, cached.ChannelNum);
        Assert.AreEqual(saved.Timezone, cached.Timezone);
    }

    [TestMethod]
    public async Task UserReadsContinueDuringSaveAndNeverExposePasswords()
    {
        var pause = new PausingSaveInterceptor();
        Fixture fixture = await CreateFixtureAsync(pause);

        var service = new UserService(
            fixture.Options, fixture.Admin);

        await service.RefreshAsync();

        await CheckReadsDuringSaveAsync(
            pause,
            async () =>
            {
                Assert.IsTrue(await service.UpdateAsync(
                    1, 2, "After", UserRole.Viewer));
            },
            async () =>
            {
                UserRecord? record = await service.GetByIdAsync(2);

                Assert.IsNotNull(record);
                Assert.AreEqual("Viewer", record!.Username);
                Assert.AreEqual("", record.Password);

                Assert.IsTrue(
                    (await service.GetAllAsync())
                    .All(user => user.Password == ""));

                record.Username = "Caller copy";

                Assert.AreEqual(
                    "Viewer",
                    (await service.GetByIdAsync(2))!.Username);
            });

        await using var db =
            new TvScheduleContext(fixture.Options);

        UserRecord saved = await db.Users
            .AsNoTracking()
            .SingleAsync(user => user.UserId == 2);

        UserRecord? cached = await service.GetByIdAsync(2);

        Assert.IsNotNull(cached);
        Assert.AreEqual("After", saved.Username);
        Assert.AreEqual(saved.Username, cached!.Username);
        Assert.AreEqual("", cached.Password);
    }

    [TestMethod]
    public async Task MissingSessionAndViewerCannotPerformPrivilegedWrites()
    {
        Fixture fixture = await CreateFixtureAsync();

        var anonymousUsers = new UserService(fixture.Options);

        var users = new UserService(
            fixture.Options, fixture.Viewer);

        var channels = new ChannelService(
            fixture.Options, fixture.Viewer);

        var genres = new GenreService(
            fixture.Options, fixture.Viewer);

        await Denied(() => anonymousUsers.AddAsync(
            "New", Password, UserRole.Admin));

        await Denied(() =>
            new ChannelService(fixture.Options)
                .AddAsync("New", 1, "UTC+4"));

        await Denied(() =>
            new GenreService(fixture.Options)
                .AddAsync("New", null));

        await Denied(() =>
            users.AddAsync("New", Password, UserRole.Admin));

        await Denied(() =>
            users.UpdateAsync(2, 1, "Other", UserRole.Viewer));

        await Denied(() => users.SetActiveAsync(2, 1, false));
        await Denied(() => users.DeleteAsync(2, 1));

        await Denied(() =>
            channels.AddAsync("New", 1, "UTC+4"));

        await Denied(() =>
            channels.UpdateAsync(99, "New", 1, "UTC+4"));

        await Denied(() => channels.DeleteAsync(99));

        await Denied(() => channels.SaveWithGenresAsync(
            0, "New", 1, "UTC+4",
            Array.Empty<int>(), fixture.Viewer));

        await Denied(() => genres.AddAsync("New", null));
        await Denied(() => genres.UpdateAsync(99, "New", null));
        await Denied(() => genres.DeleteAsync(99));

        await Denied(() => users.ChangePasswordAsync(
            1, Password, "OtherTest!234"));
    }

    [TestMethod]
    public async Task ActingUserArgumentCannotBypassOwnAccountProtection()
    {
        Fixture fixture = await CreateFixtureAsync();

        var users = new UserService(
            fixture.Options, fixture.Admin);

        await Denied(() => users.UpdateAsync(
            2, 1, "Renamed", UserRole.Admin));

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => users.UpdateAsync(
                0, 1, "Renamed", UserRole.Admin));

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => users.DeleteAsync(0, 1));

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => users.SetActiveAsync(0, 1, false));
    }

    [TestMethod]
    public async Task DisabledAdministratorCannotWriteUsingAnOldSession()
    {
        Fixture fixture = await CreateFixtureAsync();

        await using (var db =
            new TvScheduleContext(fixture.Options))
        {
            (await db.Users.FindAsync(1))!.Active = false;
            await db.SaveChangesAsync();
        }

        await Denied(() =>
            new GenreService(fixture.Options, fixture.Admin)
                .AddAsync("New", null));

        await Denied(() =>
            new ChannelService(fixture.Options, fixture.Admin)
                .AddAsync("New", 1, "UTC+4"));

        await Denied(() =>
            new UserService(fixture.Options, fixture.Admin)
                .AddAsync("New", Password, UserRole.Viewer));
    }

    [TestMethod]
    public async Task SchedulerCanManageGenresButNotChannelsOrUsers()
    {
        Fixture fixture = await CreateFixtureAsync();

        var users = new UserService(
            fixture.Options, fixture.Admin);

        await users.AddAsync(
            "Scheduler", Password, UserRole.Scheduler);

        var session = new AuthenticationService(
            new UserRepository(fixture.Options));

        Assert.IsTrue(session.Login("Scheduler", Password));

        Genre genre = await new GenreService(
            fixture.Options, session)
            .AddAsync("Drama", null);

        Assert.AreEqual("Drama", genre.Name);

        await Denied(() =>
            new ChannelService(fixture.Options, session)
                .AddAsync("New", 1, "UTC+4"));

        await Denied(() =>
            new UserService(fixture.Options, session)
                .AddAsync("New", Password, UserRole.Viewer));
    }

    [TestMethod]
    public async Task NamesAndDescriptionsRespectDatabaseLengths()
    {
        Fixture fixture = await CreateFixtureAsync();

        var genres = new GenreService(
            fixture.Options, fixture.Admin);

        var channels = new ChannelService(
            fixture.Options, fixture.Admin);

        Genre genre = await genres.AddAsync(
            new string('G', 100),
            new string('D', 255));

        Channel channel = await channels.AddAsync(
            new string('C', 100), 1, "utc+04:00");

        Assert.AreEqual("UTC+4", channel.Timezone);

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => genres.AddAsync(
                new string('G', 101), null));

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => genres.UpdateAsync(
                genre.GenreId, "Valid", new string('D', 256)));

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => channels.AddAsync(
                new string('C', 101), 2, "UTC+4"));

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => channels.UpdateAsync(
                channel.ChannelId,
                new string('C', 101),
                2,
                "UTC+4"));

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => channels.SaveWithGenresAsync(
                0,
                new string('C', 101),
                3,
                "UTC+4",
                Array.Empty<int>(),
                fixture.Admin));
    }

    [TestMethod]
    public void PasswordIsConfiguredAsAConcurrencyToken()
    {
        var options =
            new DbContextOptionsBuilder<TvScheduleContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

        using var db = new TvScheduleContext(options);

        var property = db.Model
            .FindEntityType(typeof(UserRecord))!
            .FindProperty(nameof(UserRecord.Password))!;

        Assert.IsTrue(property.IsConcurrencyToken);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ConcurrentDeletionProducesARefreshMessage(
        bool channelCase)
    {
        var pause = new PausingSaveInterceptor();
        Fixture fixture = await CreateFixtureAsync(pause);

        var channels = new ChannelService(
            fixture.Options, fixture.Admin);

        var genres = new GenreService(
            fixture.Options, fixture.Admin);

        int id = channelCase
            ? (await channels.AddAsync(
                "Before", 1, "UTC+4")).ChannelId
            : (await genres.AddAsync(
                "Before", null)).GenreId;

        pause.PauseNextSave = true;

        Task pending = Task.Run(async () =>
        {
            if (channelCase)
            {
                await channels.UpdateAsync(
                    id, "After", 2, "UTC+4");
            }
            else
            {
                await genres.UpdateAsync(
                    id, "After", null);
            }
        });

        try
        {
            await pause.SaveStarted.Task.WaitAsync(
                TimeSpan.FromSeconds(10));

            await using var db =
                new TvScheduleContext(fixture.Options);

            if (channelCase)
            {
                db.Channels.Remove(
                    (await db.Channels.FindAsync(id))!);
            }
            else
            {
                db.Genres.Remove(
                    (await db.Genres.FindAsync(id))!);
            }

            await db.SaveChangesAsync();
        }
        finally
        {
            pause.ContinueSave.TrySetResult(true);
        }

        ArgumentException error =
            await Assert.ThrowsExactlyAsync<ArgumentException>(
                () => pending);

        Assert.IsTrue(
            error.InnerException is DbUpdateConcurrencyException);

        Assert.IsTrue(error.Message.Contains("Refresh"));
    }

    [TestMethod]
    public async Task TwoPasswordChangesCannotOverwriteEachOther()
    {
        var pause = new PausingSaveInterceptor();
        Fixture fixture = await CreateFixtureAsync(pause);

        var first = new UserService(
            fixture.Options, fixture.Viewer);

        var second = new UserService(
            fixture.Options, fixture.Viewer);

        pause.PauseNextSave = true;

        Task pending = Task.Run(() =>
            first.ChangePasswordAsync(
                2, Password, "FirstTest!234"));

        try
        {
            await pause.SaveStarted.Task.WaitAsync(
                TimeSpan.FromSeconds(10));

            await second.ChangePasswordAsync(
                2, Password, "SecondTest!234");
        }
        finally
        {
            pause.ContinueSave.TrySetResult(true);
        }

        ArgumentException error =
            await Assert.ThrowsExactlyAsync<ArgumentException>(
                () => pending);

        Assert.IsTrue(
            error.InnerException is DbUpdateConcurrencyException);

        await using var db =
            new TvScheduleContext(fixture.Options);

        UserRecord user = (await db.Users.FindAsync(2))!;

        Assert.IsTrue(PasswordHasher.VerifyPassword(
            "SecondTest!234", user.Password));

        Assert.IsFalse(PasswordHasher.VerifyPassword(
            "FirstTest!234", user.Password));
    }

    [TestMethod]
    public async Task AssignmentsArePreservedByBasicUpdateAndCleanedOnGenreDeletion()
    {
        Fixture fixture = await CreateFixtureAsync();

        var genres = new GenreService(
            fixture.Options, fixture.Admin);

        var channels = new ChannelService(
            fixture.Options, fixture.Admin);

        Genre genre = await genres.AddAsync("Drama", null);

        Channel channel = await channels.SaveWithGenresAsync(
            0,
            "One",
            1,
            "UTC+4",
            new[] { genre.GenreId },
            fixture.Admin);

        await channels.UpdateAsync(
            channel.ChannelId, "Renamed", 1, "UTC+4");

        Assert.AreEqual(
            genre.GenreId,
            (await channels.GetGenresAsync(
                channel.ChannelId)).Single().GenreId);

        Assert.IsTrue(await genres.DeleteAsync(genre.GenreId));

        Assert.AreEqual(
            0,
            (await channels.GetGenresAsync(
                channel.ChannelId)).Count);

        Assert.IsNotNull(
            await channels.GetByIdAsync(channel.ChannelId));
    }

    private static async Task Denied(Func<Task> action)
    {
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(
            action);
    }

    private static async Task CheckReadsDuringSaveAsync(
        PausingSaveInterceptor pause,
        Func<Task> save,
        Func<Task> read)
    {
        pause.PauseNextSave = true;
        Task saving = Task.Run(save);

        try
        {
            await pause.SaveStarted.Task.WaitAsync(
                TimeSpan.FromSeconds(10));

            Task[] readers = Enumerable.Range(0, 8)
                .Select(_ => Task.Run(read))
                .ToArray();

            await Task.WhenAll(readers).WaitAsync(
                TimeSpan.FromSeconds(10));
        }
        finally
        {
            pause.ContinueSave.TrySetResult(true);

            await saving.WaitAsync(
                TimeSpan.FromSeconds(10));
        }
    }

    private static async Task<Fixture> CreateFixtureAsync(
        PausingSaveInterceptor? pause = null)
    {
        var builder =
            new DbContextOptionsBuilder<TvScheduleContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString());

        if (pause != null)
            builder.AddInterceptors(pause);

        var options = builder.Options;
        string hash = PasswordHasher.HashPassword(Password);

        await using (var db = new TvScheduleContext(options))
        {
            db.Users.AddRange(
                new UserRecord
                {
                    UserId = 1,
                    Username = "Admin",
                    Password = hash,
                    Role = UserRole.Admin.ToString(),
                    Active = true,
                    CreationDate = DateTime.Now
                },
                new UserRecord
                {
                    UserId = 2,
                    Username = "Viewer",
                    Password = hash,
                    Role = UserRole.Viewer.ToString(),
                    Active = true,
                    CreationDate = DateTime.Now
                });

            await db.SaveChangesAsync();
        }

        var admin = new AuthenticationService(
            new UserRepository(options));

        var viewer = new AuthenticationService(
            new UserRepository(options));

        Assert.IsTrue(admin.Login("Admin", Password));
        Assert.IsTrue(viewer.Login("Viewer", Password));

        return new Fixture(options, admin, viewer);
    }

    private sealed class Fixture
    {
        public DbContextOptions<TvScheduleContext> Options { get; }
        public AuthenticationService Admin { get; }
        public AuthenticationService Viewer { get; }

        public Fixture(
            DbContextOptions<TvScheduleContext> options,
            AuthenticationService admin,
            AuthenticationService viewer)
        {
            Options = options;
            Admin = admin;
            Viewer = viewer;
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
