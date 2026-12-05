using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests
{
    // Tests ScheduleDbLock on a real SQL Server database, because the lock is a SQL Server feature.
    // A new empty database is made on LocalDB for these tests and deleted at the end,
    // so the real TvProgrammeSchedulingSystem database is never touched.
    // If LocalDB is not installed, the tests are skipped (Inconclusive).
    [TestClass]
    [DoNotParallelize] // the tests share one database
    public class ScheduleDbLockTests
    {
        private const string OverlapMessage =
            "This channel already has a programme scheduled in that time slot.";

        private const string BusyMessage =
            "Another user is changing the schedule. Please try again.";

        private static readonly string ConnectionString = TestConnectionString();

        // LocalDB by default; TVSCHEDULE_TEST_SQLSERVER (as in the end-to-end tests) points at another server.
        // Either way the tests make their own new database there and delete it at the end.
        private static string TestConnectionString()
        {
            string? server = Environment.GetEnvironmentVariable("TVSCHEDULE_TEST_SQLSERVER");

            if (string.IsNullOrWhiteSpace(server))
            {
                server = "Server=(localdb)\\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;";
            }

            SqlConnectionStringBuilder builder = new SqlConnectionStringBuilder(server);
            builder.InitialCatalog = "ChannelGuru_ScheduleLockTests_" + Guid.NewGuid().ToString("N");
            return builder.ConnectionString + ";";
        }

        private static readonly DateTime Day = new DateTime(2027, 1, 15);

        private static bool databaseReady;
        private static int channelId;
        private static int programmeId;
        private static int userId;
        private static int seriesId;
        private static int episodeId;

        private static DbContextOptions<TvScheduleContext> CreateOptions()
        {
            return new DbContextOptionsBuilder<TvScheduleContext>()
                .UseSqlServer(ConnectionString)
                .Options;
        }

        // Creates the test database once, with one channel, one 60 minute programme and one user.
        [ClassInitialize]
        public static async Task CreateDatabase(TestContext context)
        {
            try
            {
                await using TvScheduleContext db = new TvScheduleContext(CreateOptions());
                await db.Database.EnsureCreatedAsync();

                // The same unique slot rule as the real database script
                await db.Database.ExecuteSqlRawAsync(
                    "CREATE UNIQUE INDEX UQ_schedule_slot ON dbo.schedule (channel_id, broadcast_date, start_time)");

                Genre genre = new Genre { Name = "Drama" };
                db.Genres.Add(genre);
                await db.SaveChangesAsync();

                Programme programme = new Programme { Title = "Lock Test Show", GenreId = genre.GenreId, DurationMinutes = 60 };
                Channel channel = new Channel { Name = "Lock Test Channel", ChannelNum = 1, Timezone = "UTC+0" };
                UserRecord user = new UserRecord
                {
                    Username = "locktester",
                    Password = "not-a-real-hash",
                    Role = "Scheduler",
                    Active = true,
                    CreationDate = DateTime.Now
                };

                db.Programmes.Add(programme);
                db.Channels.Add(channel);
                db.Users.Add(user);
                await db.SaveChangesAsync();

                // A series with one episode, for the series date tests
                Series series = new Series { SeriesName = "Lock Test Series", StartDate = Day, EndDate = Day.AddDays(30) };
                db.SeriesList.Add(series);
                await db.SaveChangesAsync();
                Programme episode = new Programme { Title = "Lock Test Episode", GenreId = genre.GenreId, SeriesId = series.SeriesId, DurationMinutes = 60 };
                db.Programmes.Add(episode);
                await db.SaveChangesAsync();
                seriesId = series.SeriesId;
                episodeId = episode.ProgrammeId;

                channelId = channel.ChannelId;
                programmeId = programme.ProgrammeId;
                userId = user.UserId;
                databaseReady = true;
            }
            catch (SqlException)
            {
                databaseReady = false;
            }
        }

        [ClassCleanup]
        public static async Task DeleteDatabase()
        {
            if (!databaseReady)
            {
                return;
            }

            // Close pooled connections first, otherwise SQL Server will not drop the database
            SqlConnection.ClearAllPools();

            await using TvScheduleContext db = new TvScheduleContext(CreateOptions());
            await db.Database.EnsureDeletedAsync();
        }

        // Every test starts with an empty schedule.
        [TestInitialize]
        public async Task EmptyTheSchedule()
        {
            if (!databaseReady)
            {
                Assert.Inconclusive("LocalDB is not available, so the SQL Server lock cannot be tested.");
            }

            await using TvScheduleContext db = new TvScheduleContext(CreateOptions());
            await db.Database.ExecuteSqlRawAsync("DELETE FROM dbo.schedule");
        }

        private static Schedule NewBroadcast(TimeSpan startTime)
        {
            return new Schedule
            {
                ChannelId = channelId,
                ProgrammeId = programmeId,
                BroadcastDate = Day,
                StartTime = startTime,
                CreatedBy = userId
            };
        }

        private static async Task<int> CountBroadcastsAsync()
        {
            await using TvScheduleContext db = new TvScheduleContext(CreateOptions());
            return await db.Schedules.CountAsync();
        }

        // Runs every job at the same moment and returns the error message of each one (null = it worked).
        private static async Task<string?[]> RunTogetherAsync(List<Func<Task>> jobs)
        {
            Task<string?>[] tasks = new Task<string?>[jobs.Count];

            for (int i = 0; i < jobs.Count; i++)
            {
                Func<Task> job = jobs[i];
                tasks[i] = Task.Run(async () =>
                {
                    try
                    {
                        await job();
                        return (string?)null;
                    }
                    catch (ArgumentException error)
                    {
                        return error.Message;
                    }
                });
            }

            return await Task.WhenAll(tasks);
        }

        // Test 1: Ten users (ten separate services, like ten PCs) book overlapping
        // 60 minute slots at the same moment. Only one booking may be saved.
        [TestMethod]
        public async Task OverlappingAddsAtTheSameMomentSaveOnlyOne()
        {
            List<Func<Task>> jobs = new List<Func<Task>>();

            for (int i = 0; i < 10; i++)
            {
                // 20:00, 20:05 ... 20:45: every slot overlaps every other one
                TimeSpan start = new TimeSpan(20, i * 5, 0);
                ScheduleService service = new ScheduleService(CreateOptions());
                jobs.Add(() => service.AddAsync(NewBroadcast(start)));
            }

            string?[] results = await RunTogetherAsync(jobs);

            Assert.AreEqual(1, results.Count(message => message == null));
            Assert.AreEqual(9, results.Count(message => message == OverlapMessage));
            Assert.AreEqual(1, await CountBroadcastsAsync());
        }

        // Test 2: Two users move two different broadcasts into the same free time at the same moment.
        // Each move is fine on its own, but not both, so only one may be saved.
        [TestMethod]
        public async Task OverlappingMovesAtTheSameMomentSaveOnlyOne()
        {
            ScheduleService setup = new ScheduleService(CreateOptions());
            Schedule first = await setup.AddAsync(NewBroadcast(new TimeSpan(9, 0, 0)));
            Schedule second = await setup.AddAsync(NewBroadcast(new TimeSpan(12, 0, 0)));

            ScheduleService userA = new ScheduleService(CreateOptions());
            ScheduleService userB = new ScheduleService(CreateOptions());

            List<Func<Task>> jobs = new List<Func<Task>>
            {
                () => userA.UpdateTimesAsync(first.ScheduleId, new TimeSpan(19, 30, 0)),
                () => userB.UpdateTimesAsync(second.ScheduleId, new TimeSpan(19, 45, 0))
            };

            string?[] results = await RunTogetherAsync(jobs);

            Assert.AreEqual(1, results.Count(message => message == null));
            Assert.AreEqual(1, results.Count(message => message == OverlapMessage));
        }

        // Test 3: While another user holds the lock, a new booking waits 5 seconds,
        // then gives up with a friendly message and saves nothing.
        [TestMethod]
        public async Task AddGivesUpAfterFiveSecondsWhenTheLockIsBusy()
        {
            await using SqlConnection otherUser = await HoldLockAsync();

            ScheduleService service = new ScheduleService(CreateOptions());
            Stopwatch timer = Stopwatch.StartNew();

            ArgumentException error = await Assert.ThrowsExactlyAsync<ArgumentException>(
                () => service.AddAsync(NewBroadcast(new TimeSpan(20, 0, 0))));

            timer.Stop();

            Assert.AreEqual(BusyMessage, error.Message);
            Assert.IsTrue(timer.Elapsed >= TimeSpan.FromSeconds(4.5), "It should wait about 5 seconds.");
            Assert.IsTrue(timer.Elapsed < TimeSpan.FromSeconds(15), "It should not wait much longer than 5 seconds.");
            Assert.AreEqual(0, await CountBroadcastsAsync());
        }

        // Test 4: Delete does not use the lock (removing a broadcast cannot cause an overlap),
        // so it works straight away even while another user holds the lock.
        [TestMethod]
        public async Task DeleteDoesNotWaitForTheLock()
        {
            ScheduleService service = new ScheduleService(CreateOptions());
            Schedule saved = await service.AddAsync(NewBroadcast(new TimeSpan(20, 0, 0)));

            await using SqlConnection otherUser = await HoldLockAsync();
            Stopwatch timer = Stopwatch.StartNew();

            Assert.IsTrue(await service.DeleteAsync(saved.ScheduleId));

            Assert.IsTrue(timer.Elapsed < TimeSpan.FromSeconds(2), "Delete should not wait for the lock.");
            Assert.AreEqual(0, await CountBroadcastsAsync());
        }

        // Test 5: If another user deletes a broadcast while it is being moved,
        // the move gives a friendly message instead of a crash.
        [TestMethod]
        public async Task MovingABroadcastDeletedByAnotherUserGivesAFriendlyMessage()
        {
            ScheduleService setup = new ScheduleService(CreateOptions());
            Schedule saved = await setup.AddAsync(NewBroadcast(new TimeSpan(20, 0, 0)));

            DbContextOptions<TvScheduleContext> options = new DbContextOptionsBuilder<TvScheduleContext>()
                .UseSqlServer(ConnectionString)
                .AddInterceptors(new DeleteRowBeforeSave(saved.ScheduleId))
                .Options;

            ScheduleService service = new ScheduleService(options);

            ArgumentException error = await Assert.ThrowsExactlyAsync<ArgumentException>(
                () => service.UpdateTimesAsync(saved.ScheduleId, new TimeSpan(21, 0, 0)));

            Assert.AreEqual("This broadcast was removed by another user. Refresh and try again.", error.Message);
            Assert.AreEqual(0, await CountBroadcastsAsync());
        }

        // Test 6: If SQL rejects a duplicate slot (a row added without the lock, for example in SSMS,
        // just before our save), the user sees the normal overlap message.
        [TestMethod]
        public async Task DuplicateSlotFromSqlShowsTheOverlapMessage()
        {
            DbContextOptions<TvScheduleContext> options = new DbContextOptionsBuilder<TvScheduleContext>()
                .UseSqlServer(ConnectionString)
                .AddInterceptors(new AddSameSlotBeforeSave())
                .Options;

            ScheduleService service = new ScheduleService(options);

            ArgumentException error = await Assert.ThrowsExactlyAsync<ArgumentException>(
                () => service.AddAsync(NewBroadcast(new TimeSpan(20, 0, 0))));

            Assert.AreEqual(OverlapMessage, error.Message);
            Assert.AreEqual(1, await CountBroadcastsAsync()); // only the row added "in SSMS"
        }

        // Test 7: Normal use still works with the lock: add, move and delete one broadcast.
        [TestMethod]
        public async Task AddMoveAndDeleteWorkWithTheLock()
        {
            ScheduleService service = new ScheduleService(CreateOptions());

            Schedule saved = await service.AddAsync(NewBroadcast(new TimeSpan(20, 0, 0)));
            Assert.IsTrue(await service.UpdateTimesAsync(saved.ScheduleId, new TimeSpan(21, 0, 0)));

            Schedule? moved = await service.GetByIdAsync(saved.ScheduleId);
            Assert.AreEqual(new TimeSpan(22, 0, 0), moved!.EndTime);

            Assert.IsFalse(await service.UpdateTimesAsync(999999, new TimeSpan(10, 0, 0)));
            Assert.IsTrue(await service.DeleteAsync(saved.ScheduleId));
            Assert.IsFalse(await service.DeleteAsync(saved.ScheduleId));
        }

        // Puts the series back to Day .. Day + 30 before a series test
        private static async Task ResetSeriesDatesAsync()
        {
            await using TvScheduleContext db = new TvScheduleContext(CreateOptions());
            Series series = (await db.SeriesList.FindAsync(seriesId))!;
            series.StartDate = Day;
            series.EndDate = Day.AddDays(30);
            await db.SaveChangesAsync();
        }

        private static Series SeriesStartingOn(DateTime start)
        {
            return new Series { SeriesName = "Lock Test Series", StartDate = start, EndDate = Day.AddDays(30) };
        }

        // Test 8: One user books an episode on Day while another moves the series start to the next day.
        // Each is fine alone but not both, so exactly one may be saved, and no broadcast may end up
        // outside the series dates. Repeated so the two land in both orders.
        [TestMethod]
        public async Task SeriesDateChangeAndEpisodeBookingAtTheSameMomentSaveOnlyOne()
        {
            for (int round = 0; round < 5; round++)
            {
                await EmptyTheSchedule();
                await ResetSeriesDatesAsync();

                ScheduleService booker = new ScheduleService(CreateOptions());
                SeriesService editor = new SeriesService(CreateOptions());
                Schedule booking = NewBroadcast(new TimeSpan(20, 0, 0));
                booking.ProgrammeId = episodeId;

                string?[] results = await RunTogetherAsync(new List<Func<Task>>
                {
                    () => booker.AddAsync(booking),
                    () => editor.UpdateAsync(seriesId, SeriesStartingOn(Day.AddDays(1)))
                });

                Assert.AreEqual(1, results.Count(message => message == null), "Round " + round + ": " + string.Join(" | ", results));

                await using TvScheduleContext db = new TvScheduleContext(CreateOptions());
                Series stored = await db.SeriesList.AsNoTracking().SingleAsync(s => s.SeriesId == seriesId);
                List<DateTime> booked = await db.Schedules.Where(s => s.ProgrammeId == episodeId).Select(s => s.BroadcastDate).ToListAsync();
                Assert.IsTrue(booked.All(stored.CoversDate), "A broadcast ended up outside the series dates.");

                // The editor's cache matches SQL whichever one won
                Assert.AreEqual(stored.StartDate, (await editor.GetByIdAsync(seriesId))!.StartDate);
            }
        }

        // Test 9: A series date change waits for the schedule lock, then gives up with a friendly message
        // and changes nothing in SQL or the cache.
        [TestMethod]
        public async Task SeriesDateChangeGivesUpWhenTheLockIsBusy()
        {
            await ResetSeriesDatesAsync();
            SeriesService service = new SeriesService(CreateOptions());
            Assert.AreEqual(Day, (await service.GetByIdAsync(seriesId))!.StartDate);

            await using (SqlConnection otherUser = await HoldLockAsync())
            {
                ArgumentException error = await Assert.ThrowsExactlyAsync<ArgumentException>(
                    () => service.UpdateAsync(seriesId, SeriesStartingOn(Day.AddDays(2))));
                Assert.AreEqual(BusyMessage, error.Message);
            }

            await using TvScheduleContext db = new TvScheduleContext(CreateOptions());
            Assert.AreEqual(Day, (await db.SeriesList.AsNoTracking().SingleAsync(s => s.SeriesId == seriesId)).StartDate);
            Assert.AreEqual(Day, (await service.GetByIdAsync(seriesId))!.StartDate);

            // Once the lock is free the same change works and the cache follows SQL
            Assert.IsTrue(await service.UpdateAsync(seriesId, SeriesStartingOn(Day.AddDays(2))));
            Assert.AreEqual(Day.AddDays(2), (await service.GetByIdAsync(seriesId))!.StartDate);
            await ResetSeriesDatesAsync();
        }

        // Acts like another user in the middle of a schedule change: takes the lock and keeps it
        // until the returned connection is closed.
        private static async Task<SqlConnection> HoldLockAsync()
        {
            // No pooling, so closing the connection really ends the session and releases the lock
            SqlConnection connection = new SqlConnection(ConnectionString + "Pooling=False;");
            await connection.OpenAsync();

            // Session owner, so the lock is held without a transaction until the connection closes
            SqlCommand command = new SqlCommand(
                "EXEC sp_getapplock @Resource = 'ChannelGuru.ScheduleWrite', " +
                "@LockMode = 'Exclusive', @LockOwner = 'Session'",
                connection);
            await command.ExecuteNonQueryAsync();

            return connection;
        }

        // Deletes the broadcast from another connection just before the service saves,
        // like another user pressing Delete at that moment.
        private class DeleteRowBeforeSave : SaveChangesInterceptor
        {
            private readonly int scheduleId;

            public DeleteRowBeforeSave(int scheduleId)
            {
                this.scheduleId = scheduleId;
            }

            public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
                DbContextEventData eventData,
                InterceptionResult<int> result,
                CancellationToken cancellationToken = default)
            {
                await using SqlConnection other = new SqlConnection(ConnectionString);
                await other.OpenAsync(cancellationToken);

                SqlCommand delete = new SqlCommand("DELETE FROM dbo.schedule WHERE schedule_id = @id", other);
                delete.Parameters.AddWithValue("@id", scheduleId);
                await delete.ExecuteNonQueryAsync(cancellationToken);

                return result;
            }
        }

        // Inserts the same slot from another connection just before the service saves,
        // like someone typing an INSERT in SSMS at that moment.
        private class AddSameSlotBeforeSave : SaveChangesInterceptor
        {
            public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
                DbContextEventData eventData,
                InterceptionResult<int> result,
                CancellationToken cancellationToken = default)
            {
                await using SqlConnection other = new SqlConnection(ConnectionString);
                await other.OpenAsync(cancellationToken);

                SqlCommand insert = new SqlCommand(
                    "INSERT dbo.schedule (channel_id, program_id, broadcast_date, start_time, end_time, created_by) " +
                    "VALUES (@channel, @programme, @day, '20:00', '21:00', @user)",
                    other);
                insert.Parameters.AddWithValue("@channel", channelId);
                insert.Parameters.AddWithValue("@programme", programmeId);
                insert.Parameters.AddWithValue("@day", Day);
                insert.Parameters.AddWithValue("@user", userId);
                await insert.ExecuteNonQueryAsync(cancellationToken);

                return result;
            }
        }
    }
}
