using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Security;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests
{
    // Tests that the Users page stays fast while a new user is being created.
    // Most tests pause a save half way, so they can do things "during" the save.
    [TestClass]
    public class UserPageResponsivenessTests
    {
        private const string testPassword = "Secret#123";

        // the Users page should load in less than this many milliseconds
        private const int pageLoadLimit = 200;

        // one real hash, made once, so adding the test users is quick
        private static string savedHash = PasswordHasher.HashPassword(testPassword);

        // Makes a new empty test database in memory that uses our pausing save
        private static DbContextOptions<TvScheduleContext> makeTestDatabase(PausingSave pause)
        {
            string databaseName = Guid.NewGuid().ToString();

            DbContextOptions<TvScheduleContext> options = new DbContextOptionsBuilder<TvScheduleContext>()
                .UseInMemoryDatabase(databaseName)
                .AddInterceptors(pause)
                .Options;

            return options;
        }

        // Makes a user with an id, a name and a role
        private static UserRecord makeUser(int id, string username, UserRole role)
        {
            UserRecord user = new UserRecord();

            user.UserId = id;
            user.Username = username;
            user.Password = savedHash;
            user.Role = role.ToString();
            user.Active = true;
            user.CreationDate = DateTime.Now;

            return user;
        }

        // Adds admin (id 1) and viewer (id 2) straight into the test database
        private static async Task addTwoUsers(DbContextOptions<TvScheduleContext> options)
        {
            using (TvScheduleContext database = new TvScheduleContext(options))
            {
                database.Users.Add(makeUser(1, "admin", UserRole.Admin));
                database.Users.Add(makeUser(2, "viewer", UserRole.Viewer));

                await database.SaveChangesAsync();
            }
        }

        // Starts adding "newuser" and waits until its save is paused half way
        private static async Task<Task<UserRecord>> startPausedAdd(UserService service, PausingSave pause)
        {
            pause.pauseNextSave = true;

            Task<UserRecord> adding = service.AddAsync("newuser", testPassword, UserRole.Viewer);

            await pause.saveStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));

            return adding;
        }

        [TestMethod]
        [Timeout(30000)]
        [Description("The Users page loads in under 200 ms while a new user is being saved")]
        public async Task usersPageLoadsUnder200msDuringUserCreation()
        {
            PausingSave pause = new PausingSave();
            DbContextOptions<TvScheduleContext> options = makeTestDatabase(pause);
            await addTwoUsers(options);
            UserService service = new UserService(options);

            // open the page once first, like a real user would
            await service.GetAllAsync();

            // start adding a user, its save is now paused
            Task<UserRecord> adding = await startPausedAdd(service, pause);

            // load the page 10 times during the save and remember the slowest time
            long slowest = 0;
            List<UserRecord> usersDuringSave = new List<UserRecord>();

            for (int i = 0; i < 10; i++)
            {
                Stopwatch timer = Stopwatch.StartNew();
                usersDuringSave = await service.GetAllAsync();
                timer.Stop();

                if (timer.ElapsedMilliseconds > slowest)
                {
                    slowest = timer.ElapsedMilliseconds;
                }
            }

            Console.WriteLine("Slowest page load during the save: " + slowest + " ms");

            // let the save finish
            pause.continueSave.TrySetResult(true);
            await adding.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.IsTrue(slowest < pageLoadLimit, "the page took " + slowest + " ms to load");

            // during the save the page shows the 2 users that were already saved
            Assert.AreEqual(2, usersDuringSave.Count);
        }

        [TestMethod]
        [DoNotParallelize] // other tests running at the same time would skew the times
        [Timeout(30000)]
        [Description("Reading a user and the sign-in lookup do not wait for a save")]
        public async Task otherReadsDoNotWaitDuringUserCreation()
        {
            PausingSave pause = new PausingSave();
            DbContextOptions<TvScheduleContext> options = makeTestDatabase(pause);
            await addTwoUsers(options);
            UserService service = new UserService(options);
            await service.GetAllAsync();

            Task<UserRecord> adding = await startPausedAdd(service, pause);

            // read a user and do the sign-in lookup while the save is paused
            Stopwatch timer = Stopwatch.StartNew();
            UserRecord? viewer = await service.GetByIdAsync(2);
            User? signingIn = await service.GetActiveUserByUsernameAsync("viewer");
            timer.Stop();

            pause.continueSave.TrySetResult(true);
            await adding.WaitAsync(TimeSpan.FromSeconds(10));

            // the normal lookup has no password
            Assert.IsNotNull(viewer);

            if (viewer != null)
            {
                Assert.AreEqual("", viewer.Password);
            }

            // the sign-in lookup gets the real hash
            Assert.IsNotNull(signingIn);

            if (signingIn != null)
            {
                Assert.IsTrue(PasswordHasher.VerifyPassword(testPassword, signingIn.PasswordHash));
            }

            Assert.IsTrue(timer.ElapsedMilliseconds < pageLoadLimit, "reading took " + timer.ElapsedMilliseconds + " ms");
        }

        [TestMethod]
        [Timeout(30000)]
        [Description("Another change waits for the save to finish")]
        public async Task otherChangesWaitUntilTheSaveFinishes()
        {
            PausingSave pause = new PausingSave();
            DbContextOptions<TvScheduleContext> options = makeTestDatabase(pause);
            await addTwoUsers(options);
            UserService service = new UserService(options);
            await service.GetAllAsync();

            Task<UserRecord> adding = await startPausedAdd(service, pause);

            // try to disable the viewer while the other save is paused
            Task<bool> disabling = service.SetActiveAsync(1, 2, false);

            // give it some time, it should still be waiting
            await Task.Delay(300);
            bool finishedTooEarly = disabling.IsCompleted;

            // let the first save finish, then the disable can run
            pause.continueSave.TrySetResult(true);
            await adding.WaitAsync(TimeSpan.FromSeconds(10));
            bool disabled = await disabling.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.IsFalse(finishedTooEarly, "the disable ran while the other save was not finished");
            Assert.IsTrue(disabled);
        }

        [TestMethod]
        [DoNotParallelize] // other tests running at the same time would skew the times
        [Timeout(30000)]
        [Description("Other changes do not wait while a new password is being hashed")]
        public async Task otherChangesDoNotWaitForPasswordHashing()
        {
            PausingSave pause = new PausingSave();
            DbContextOptions<TvScheduleContext> options = makeTestDatabase(pause);
            await addTwoUsers(options);
                        UserService service = new UserService(options);
            await service.GetAllAsync();

            // practice run, so the timed changes below are not slowed down by the first-time warm up
            await service.UpdateAsync(1, 2, "viewer", UserRole.Viewer);
            await service.SetActiveAsync(1, 2, true);
            
            // how long one password takes to hash on this computer
            Stopwatch hashTimer = Stopwatch.StartNew();
            PasswordHasher.HashPassword(testPassword);
            hashTimer.Stop();

            // start adding a user, its password is being hashed now
            Task<UserRecord> adding = service.AddAsync("newuser", testPassword, UserRole.Viewer);

            // meanwhile rename and disable the viewer
            Stopwatch otherTimer = Stopwatch.StartNew();
            bool renamed = await service.UpdateAsync(1, 2, "viewer2", UserRole.Viewer);
            bool disabled = await service.SetActiveAsync(1, 2, false);
            otherTimer.Stop();

            bool addStillRunning = adding.IsCompleted == false;
            await adding.WaitAsync(TimeSpan.FromSeconds(10));

            Console.WriteLine("Hashing one password: " + hashTimer.ElapsedMilliseconds + " ms");
            Console.WriteLine("Rename and disable: " + otherTimer.ElapsedMilliseconds + " ms");

            Assert.IsTrue(renamed);
            Assert.IsTrue(disabled);
            Assert.IsTrue(addStillRunning, "the new user was finished too fast to measure");
            Assert.IsTrue(otherTimer.ElapsedMilliseconds < hashTimer.ElapsedMilliseconds / 2,
                "the other changes waited for the hashing");
        }

        [TestMethod]
        [Timeout(30000)]
        [Description("A new user shows on the Users page straight away, without pressing Refresh")]
        public async Task cacheShowsNewUserAfterSaveWithoutRefresh()
        {
            PausingSave pause = new PausingSave();
            DbContextOptions<TvScheduleContext> options = makeTestDatabase(pause);
            await addTwoUsers(options);
            UserService service = new UserService(options);
            await service.GetAllAsync();

            UserRecord added = await service.AddAsync("newuser", testPassword, UserRole.Viewer);

            // load the page again without Refresh
            List<UserRecord> page = await service.GetAllAsync();

            // the page should have the same number of users as the database
            using (TvScheduleContext database = new TvScheduleContext(options))
            {
                int usersInDatabase = await database.Users.CountAsync();
                Assert.AreEqual(usersInDatabase, page.Count);
            }

            // the new user should be on the page, with no password
            bool foundNewUser = false;

            foreach (UserRecord user in page)
            {
                if (user.UserId == added.UserId)
                {
                    foundNewUser = true;
                    Assert.AreEqual("newuser", user.Username);
                    Assert.AreEqual("", user.Password);
                }
            }

            Assert.IsTrue(foundNewUser, "the new user is not on the page");
        }

        // This pauses the next database save half way.
        // While it is paused the service is "busy saving", so the tests can check what still works.
        private class PausingSave : SaveChangesInterceptor
        {
            public bool pauseNextSave = false;

            // becomes true when the save has started and is paused
            public TaskCompletionSource<bool> saveStarted =
                new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            // the test sets this to let the save carry on
            public TaskCompletionSource<bool> continueSave =
                new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
                DbContextEventData eventData,
                InterceptionResult<int> result,
                CancellationToken cancellationToken = default)
            {
                if (pauseNextSave)
                {
                    pauseNextSave = false;
                    saveStarted.TrySetResult(true);
                    await continueSave.Task.WaitAsync(cancellationToken);
                }

                return result;
            }
        }
    }
}