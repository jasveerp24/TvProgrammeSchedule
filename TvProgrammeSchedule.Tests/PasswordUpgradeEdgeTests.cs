using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Security;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests
{
    // More tests for upgrading old plain-text passwords at start-up
    [TestClass]
    public class PasswordUpgradeEdgeTests
    {
        // Makes a new empty test database in memory
        private static DbContextOptions<TvScheduleContext> makeTestDatabase()
        {
            string databaseName = Guid.NewGuid().ToString();

            DbContextOptions<TvScheduleContext> options = new DbContextOptionsBuilder<TvScheduleContext>()
                .UseInMemoryDatabase(databaseName)
                .Options;

            return options;
        }

        // Makes a user with an id, a name and a password
        private static UserRecord makeUser(int id, string username, string password)
        {
            UserRecord user = new UserRecord();

            user.UserId = id;
            user.Username = username;
            user.Password = password;
            user.Role = "Viewer";
            user.Active = true;
            user.CreationDate = DateTime.Now;

            return user;
        }

        // Gets the password stored in the database for a user
        private static async Task<string?> getPasswordFromDatabase(DbContextOptions<TvScheduleContext> options, int userId)
        {
            using (TvScheduleContext database = new TvScheduleContext(options))
            {
                UserRecord? user = await database.Users.FindAsync(userId);

                if (user == null)
                {
                    return null;
                }

                return user.Password;
            }
        }

        [TestMethod]
        [Timeout(60000)]
        [Description("A user deleted while the upgrade is running is skipped without crashing")]
        public async Task userDeletedDuringUpgradeIsSkipped()
        {
            DbContextOptions<TvScheduleContext> options = makeTestDatabase();

            // add 40 users with plain-text passwords, so hashing lasts several hundred ms
            // and user 1 is always deleted before the upgrade saves anything
            const int userCount = 40;

            using (TvScheduleContext database = new TvScheduleContext(options))
            {
                for (int id = 1; id <= userCount; id++)
                {
                    database.Users.Add(makeUser(id, "plain" + id, "PlainPass" + id + "!"));
                }

                await database.SaveChangesAsync();
            }

            UserService service = new UserService(options);

            // start the upgrade but do not wait for it yet
            Task<int> upgrading = service.UpgradeLegacyPasswordsAsync();

            // the users are read straight away, then hashing 40 passwords takes much longer than this
            await Task.Delay(50);

            if (upgrading.IsCompleted)
            {
                Assert.Inconclusive("The upgrade finished before user 1 could be deleted.");
            }

            // delete user 1 while the upgrade is still hashing
            using (TvScheduleContext database = new TvScheduleContext(options))
            {
                UserRecord? user1 = await database.Users.FindAsync(1);

                if (user1 != null)
                {
                    database.Users.Remove(user1);
                    await database.SaveChangesAsync();
                }
            }

            // the upgrade should finish without an error and upgrade all the others
            int upgraded = await upgrading;
            Assert.AreEqual(userCount - 1, upgraded);

            // user 1 should still be deleted, and user 2 should now have a hash
            Assert.IsNull(await getPasswordFromDatabase(options, 1));

            string? user2Password = await getPasswordFromDatabase(options, 2);
            Assert.IsTrue(PasswordHasher.IsHash(user2Password), "user 2 was not upgraded");
        }

        [TestMethod]
        [Timeout(60000)]
        [Description("Empty passwords are skipped by the upgrade")]
        public async Task emptyPasswordsAreSkipped()
        {
            DbContextOptions<TvScheduleContext> options = makeTestDatabase();

            // one empty password, one made of spaces, and one real plain-text password
            using (TvScheduleContext database = new TvScheduleContext(options))
            {
                database.Users.Add(makeUser(1, "empty", ""));
                database.Users.Add(makeUser(2, "spaces", "   "));
                database.Users.Add(makeUser(3, "plain", "PlainPass3!"));

                await database.SaveChangesAsync();
            }

            UserService service = new UserService(options);
            int upgraded = await service.UpgradeLegacyPasswordsAsync();

            // only the real password should be upgraded
            Assert.AreEqual(1, upgraded);

            Assert.AreEqual("", await getPasswordFromDatabase(options, 1));
            Assert.AreEqual("   ", await getPasswordFromDatabase(options, 2));

            string? plainPassword = await getPasswordFromDatabase(options, 3);
            Assert.IsTrue(PasswordHasher.IsHash(plainPassword), "the real password was not upgraded");
        }
    }
}