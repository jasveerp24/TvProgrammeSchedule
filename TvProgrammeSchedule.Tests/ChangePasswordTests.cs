using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Security;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests
{
    // Tests for changing a user's password
    [TestClass]
    public class changePasswordTests
    {
        private const string davePassword = "DavePass#1";
        private const string newDavePassword = "NewDavePass#2";

        // Makes a new empty test database in memory
        private static DbContextOptions<TvScheduleContext> makeTestDatabase()
        {
            string databaseName = Guid.NewGuid().ToString();

            DbContextOptions<TvScheduleContext> options = new DbContextOptionsBuilder<TvScheduleContext>()
                .UseInMemoryDatabase(databaseName)
                .Options;

            return options;
        }

        // Gets the password stored in the database for a user
        private static async Task<string> getPasswordFromDatabase(DbContextOptions<TvScheduleContext> options, int userId)
        {
            using (TvScheduleContext database = new TvScheduleContext(options))
            {
                UserRecord? user = await database.Users.FindAsync(userId);

                if (user == null)
                {
                    return "";
                }

                return user.Password;
            }
        }

        [TestMethod]
        [Timeout(60000)]
        [Description("A wrong current password is refused and the stored password does not change")]
        public async Task wrongCurrentPasswordIsRefused()
        {
            DbContextOptions<TvScheduleContext> options = makeTestDatabase();
            UserService service = new UserService(options);
            UserRecord dave = await service.AddAsync("dave", davePassword, UserRole.Viewer);

            string hashBefore = await getPasswordFromDatabase(options, dave.UserId);

            // try to change the password with the wrong current password
            ArgumentException error = await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
                service.ChangePasswordAsync(dave.UserId, "wrong password", newDavePassword));

            Assert.AreEqual("The current password is incorrect.", error.Message);

            // the stored hash should be exactly the same as before
            string hashAfter = await getPasswordFromDatabase(options, dave.UserId);
            Assert.AreEqual(hashBefore, hashAfter, "the password was changed");

            // the old password should still work and the new one should not
            AuthenticationService signIn = new AuthenticationService(new UserRepository(options));
            Assert.IsTrue(signIn.Login("dave", davePassword));
            Assert.IsFalse(signIn.Login("dave", newDavePassword));
        }

        [TestMethod]
        [DoNotParallelize] // other tests running at the same time would skew the times
        [Timeout(60000)]
        [Description("Other user changes do not wait while a password change is being hashed")]
        public async Task otherChangesDoNotWaitForPasswordChange()
        {
            DbContextOptions<TvScheduleContext> options = makeTestDatabase();
            UserService service = new UserService(options);

            UserRecord admin = await service.AddAsync("admin", "AdminPass#1", UserRole.Admin);
            UserRecord dave = await service.AddAsync("dave", davePassword, UserRole.Viewer);
            UserRecord viewer = await service.AddAsync("viewer", "ViewerPass#1", UserRole.Viewer);

            // how long one password takes to hash on this PC
            Stopwatch hashTimer = Stopwatch.StartNew();
            PasswordHasher.HashPassword("TimingTest#1");
            hashTimer.Stop();

            // start changing dave's password but do not wait for it yet
            // (it checks the old password and hashes the new one, which is slow)
            Task changing = service.ChangePasswordAsync(dave.UserId, davePassword, newDavePassword);

            // meanwhile, rename and disable another user
            Stopwatch otherTimer = Stopwatch.StartNew();
            bool renamed = await service.UpdateAsync(admin.UserId, viewer.UserId, "viewer2", UserRole.Viewer);
            bool disabled = await service.SetActiveAsync(admin.UserId, viewer.UserId, false);
            otherTimer.Stop();

            bool changeStillRunning = changing.IsCompleted == false;
            await changing;

            Console.WriteLine("Hashing one password: " + hashTimer.ElapsedMilliseconds + " ms");
            Console.WriteLine("Rename and disable during the change: " + otherTimer.ElapsedMilliseconds + " ms");

            Assert.IsTrue(renamed);
            Assert.IsTrue(disabled);
            Assert.IsTrue(changeStillRunning, "the password change finished too fast to measure");

            // the other changes should take much less time than hashing
            Assert.IsTrue(otherTimer.ElapsedMilliseconds < hashTimer.ElapsedMilliseconds / 2,
                "the other changes waited for the password change");
        }
    }
}