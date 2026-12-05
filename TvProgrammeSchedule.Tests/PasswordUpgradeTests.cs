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
    // Tests for upgrading old plain-text passwords to hashes when the app starts
    [TestClass]
    public class passwordUpgradeTests
    {
        private const string tommyPassword = "TommyPass#1";
        private const string adminPassword = "AdminPass#1";

        // Makes a new empty test database in memory
        private static DbContextOptions<TvScheduleContext> makeTestDatabase()
        {
            string databaseName = Guid.NewGuid().ToString();

            DbContextOptions<TvScheduleContext> options = new DbContextOptionsBuilder<TvScheduleContext>()
                .UseInMemoryDatabase(databaseName)
                .Options;

            return options;
        }

        // Makes a user with an id, a name, a password and a role
        private static UserRecord makeUser(int id, string username, string password, UserRole role)
        {
            UserRecord user = new UserRecord();

            user.UserId = id;
            user.Username = username;
            user.Password = password;
            user.Role = role.ToString();
            user.Active = true;
            user.CreationDate = DateTime.Now;

            return user;
        }

        // Adds Admin (id 1) with a proper hash, and Tommy (id 6) with an old plain-text password
        // Gives back Admin's hash so the test can check it did not change
        private static async Task<string> addAdminAndTommy(DbContextOptions<TvScheduleContext> options)
        {
            string adminHash = PasswordHasher.HashPassword(adminPassword);

            using (TvScheduleContext database = new TvScheduleContext(options))
            {
                database.Users.Add(makeUser(1, "Admin", adminHash, UserRole.Admin));
                database.Users.Add(makeUser(6, "Tommy", tommyPassword, UserRole.Admin));

                await database.SaveChangesAsync();
            }

            return adminHash;
        }

        // Adds users 1 to howMany, all with plain-text passwords
        private static async Task addPlainTextUsers(DbContextOptions<TvScheduleContext> options, int howMany)
        {
            using (TvScheduleContext database = new TvScheduleContext(options))
            {
                for (int id = 1; id <= howMany; id++)
                {
                    database.Users.Add(makeUser(id, "plain" + id, "PlainPass" + id + "!", UserRole.Viewer));
                }

                await database.SaveChangesAsync();
            }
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
        [Timeout(30000)]
        [Description("Tommy's plain-text password is hashed and Admin's hash is not touched")]
        public async Task tommysPlainPasswordIsUpgradedAndHashedUsersAreSkipped()
        {
            DbContextOptions<TvScheduleContext> options = makeTestDatabase();
            string adminHash = await addAdminAndTommy(options);
            UserService service = new UserService(options);

            int upgraded = await service.UpgradeLegacyPasswordsAsync();

            // only Tommy needed upgrading
            Assert.AreEqual(1, upgraded);

            // Tommy now has a hash that matches his old password
            string tommyStored = await getPasswordFromDatabase(options, 6);
            Assert.AreNotEqual(tommyPassword, tommyStored, "Tommy's password is still plain text");
            Assert.IsTrue(PasswordHasher.IsHash(tommyStored));
            Assert.IsTrue(PasswordHasher.VerifyPassword(tommyPassword, tommyStored));

            // Admin's hash should be exactly the same as before
            string adminStored = await getPasswordFromDatabase(options, 1);
            Assert.AreEqual(adminHash, adminStored, "Admin's hash was changed");
        }

        [TestMethod]
        [Timeout(30000)]
        [Description("After the upgrade Tommy can still log in with his old password")]
        public async Task tommyCanSignInAfterUpgrade()
        {
            DbContextOptions<TvScheduleContext> options = makeTestDatabase();
            await addAdminAndTommy(options);

            UserService service = new UserService(options);
            await service.UpgradeLegacyPasswordsAsync();

            AuthenticationService signIn = new AuthenticationService(new UserRepository(options));

            // a wrong password should not work
            Assert.IsFalse(signIn.Login("Tommy", "wrong password"));

            // Tommy's old password should work
            Assert.IsTrue(signIn.Login("Tommy", tommyPassword));

            if (signIn.CurrentUser != null)
            {
                Assert.AreEqual("Tommy", signIn.CurrentUser.Username);
            }

            // Admin should still be able to log in too
            signIn.Logout();
            Assert.IsTrue(signIn.Login("Admin", adminPassword));
        }

        [TestMethod]
        [Timeout(30000)]
        [Description("Running the upgrade a second time does not hash anything again")]
        public async Task secondRunDoesNotRehashUpgradedPasswords()
        {
            DbContextOptions<TvScheduleContext> options = makeTestDatabase();
            await addAdminAndTommy(options);
            UserService service = new UserService(options);

            // first run
            Assert.AreEqual(1, await service.UpgradeLegacyPasswordsAsync());

            string adminAfterFirst = await getPasswordFromDatabase(options, 1);
            string tommyAfterFirst = await getPasswordFromDatabase(options, 6);

            // second run should do nothing
            Assert.AreEqual(0, await service.UpgradeLegacyPasswordsAsync());

            // every hash has a random part, so if it was hashed again the text would be different
            Assert.AreEqual(adminAfterFirst, await getPasswordFromDatabase(options, 1));
            Assert.AreEqual(tommyAfterFirst, await getPasswordFromDatabase(options, 6));
        }

        [TestMethod]
        [DoNotParallelize] // other tests running at the same time would skew the times
        [Timeout(120000)]
        [Description("32 passwords are hashed at the same time, at least twice as fast on 4 or more cores")]
        public async Task upgradeHashesPasswordsInParallel()
        {
            // this test only makes sense on a computer with at least 4 cores
            if (Environment.ProcessorCount < 4)
            {
                Assert.Inconclusive("This computer has only " + Environment.ProcessorCount + " cores, 4 are needed.");
            }

            // 32 passwords, so hashing is most of the work and the database reads and save are small next to it
            const int userCount = 32;

            DbContextOptions<TvScheduleContext> options = makeTestDatabase();
            await addPlainTextUsers(options, userCount);
            UserService service = new UserService(options);

            // warm up first, so the one-off start-up cost of the database and the hasher is not timed
            await service.GetAllAsync();
            PasswordHasher.HashPassword("WarmUp#1");

            // time hashing the passwords one at a time
            Stopwatch oneAtATime = Stopwatch.StartNew();

            for (int i = 1; i <= userCount; i++)
            {
                PasswordHasher.HashPassword("PlainPass" + i + "!");
            }

            oneAtATime.Stop();

            // time the upgrade, which hashes them in parallel
            Stopwatch upgradeTimer = Stopwatch.StartNew();
            int upgraded = await service.UpgradeLegacyPasswordsAsync();
            upgradeTimer.Stop();

            Console.WriteLine("Cores: " + Environment.ProcessorCount);
            Console.WriteLine("One at a time: " + oneAtATime.ElapsedMilliseconds + " ms");
            Console.WriteLine("Upgrade: " + upgradeTimer.ElapsedMilliseconds + " ms");

            Assert.AreEqual(userCount, upgraded);

            // all of them should now be hashes
            for (int id = 1; id <= userCount; id++)
            {
                string stored = await getPasswordFromDatabase(options, id);
                Assert.IsTrue(PasswordHasher.IsHash(stored), "user " + id + " was not upgraded");
            }

            // the upgrade should be at least twice as fast
            Assert.IsTrue(upgradeTimer.ElapsedMilliseconds * 2 <= oneAtATime.ElapsedMilliseconds,
                "the upgrade was not at least twice as fast");
        }

        [TestMethod]
        [Timeout(60000)]
        [Description("A password changed while the upgrade is running is not overwritten")]
        public async Task passwordChangedDuringUpgradeIsNotOverwritten()
        {
            DbContextOptions<TvScheduleContext> options = makeTestDatabase();
            await addPlainTextUsers(options, 8);
            UserService service = new UserService(options);

            string newHash = PasswordHasher.HashPassword("ChangedPass#9");

            // start the upgrade but do not wait for it yet
            Task<int> upgrading = service.UpgradeLegacyPasswordsAsync();

            // the users are read straight away, then hashing 8 passwords takes much longer than this
            await Task.Delay(50);

            if (upgrading.IsCompleted)
            {
                Assert.Inconclusive("The upgrade finished before the password could be changed.");
            }

            // someone changes user 1's password while the upgrade is still hashing
            using (TvScheduleContext database = new TvScheduleContext(options))
            {
                UserRecord? user1 = await database.Users.FindAsync(1);

                if (user1 != null)
                {
                    user1.Password = newHash;
                    await database.SaveChangesAsync();
                }
            }

            int upgraded = await upgrading;

            // user 1 should keep the new password, the other 7 are upgraded
            Assert.AreEqual(newHash, await getPasswordFromDatabase(options, 1), "the new password was overwritten");
            Assert.AreEqual(7, upgraded);
        }
    }
}