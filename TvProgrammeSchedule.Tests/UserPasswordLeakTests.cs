using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Security;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests
{
    // Tests that the user service never gives out passwords.
    // Users we get back should always have an empty password.
    // Only the database keeps the real password hash, so signing in still works.
    [TestClass]
    public class UserPasswordLeakTests
    {
        private const string adminPassword = "AdminPass#1";
        private const string davePassword = "DavePass#1";
        private const string newDavePassword = "NewDavePass#2";

        // Makes a new empty test database in memory, so the real database is not touched
        private static DbContextOptions<TvScheduleContext> makeTestDatabase()
        {
            string databaseName = Guid.NewGuid().ToString();

            DbContextOptions<TvScheduleContext> options = new DbContextOptionsBuilder<TvScheduleContext>()
                .UseInMemoryDatabase(databaseName)
                .Options;

            return options;
        }

        // Gets the password stored in the database for a user (not from the service)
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

        // Checks that no user in the list has a password
        private static void checkNoPasswords(List<UserRecord> users)
        {
            foreach (UserRecord user in users)
            {
                Assert.AreEqual("", user.Password, user.Username + " has a password");
            }
        }

        // Checks that one user has no password
        private static void checkNoPassword(UserRecord? user)
        {
            Assert.IsNotNull(user, "the user was not found");

            if (user != null)
            {
                Assert.AreEqual("", user.Password, user.Username + " has a password");
            }
        }

        [TestMethod]
        [Timeout(60000)]
        [Description("Users from the service never have a password, after any change")]
        public async Task userRetrievalNeverReturnsPasswords()
        {
            UserService service = new UserService(makeTestDatabase());

            // add two users, the users we get back should have no password
            UserRecord admin = await service.AddAsync("admin", adminPassword, UserRole.Admin);
            UserRecord dave = await service.AddAsync("dave", davePassword, UserRole.Viewer);

            checkNoPassword(admin);
            checkNoPassword(dave);

            // get all users and get one user
            checkNoPasswords(await service.GetAllAsync());
            checkNoPassword(await service.GetByIdAsync(dave.UserId));

            // after changing the name and role
            await service.UpdateAsync(admin.UserId, dave.UserId, "david", UserRole.Scheduler);
            checkNoPassword(await service.GetByIdAsync(dave.UserId));

            // after disabling and enabling
            await service.SetActiveAsync(admin.UserId, dave.UserId, false);
            await service.SetActiveAsync(admin.UserId, dave.UserId, true);
            checkNoPasswords(await service.GetAllAsync());

            // after changing the password
            await service.ChangePasswordAsync(dave.UserId, davePassword, newDavePassword);
            checkNoPasswords(await service.GetAllAsync());

            // after reloading everything from the database
            await service.RefreshAsync();
            checkNoPasswords(await service.GetAllAsync());
            checkNoPassword(await service.GetByIdAsync(dave.UserId));
        }

        [TestMethod]
        [Timeout(60000)]
        [Description("Changing a user we got back does not change the users stored in the service")]
        public async Task returnedUsersAreCopiesOfTheCache()
        {
            UserService service = new UserService(makeTestDatabase());
            UserRecord dave = await service.AddAsync("dave", davePassword, UserRole.Viewer);

            // get dave and change him, and also try to put a password in
            UserRecord? firstCopy = await service.GetByIdAsync(dave.UserId);
            Assert.IsNotNull(firstCopy);

            if (firstCopy != null)
            {
                firstCopy.Username = "changed";
                firstCopy.Password = "planted password";
            }

            // also change a user in the list we got back
            List<UserRecord> list = await service.GetAllAsync();
            list[0].Username = "changed in the list";

            // get dave again, he should not have our changes
            UserRecord? secondCopy = await service.GetByIdAsync(dave.UserId);
            Assert.IsNotNull(secondCopy);

            if (secondCopy != null)
            {
                Assert.AreNotSame(firstCopy, secondCopy, "the service gave out its own object, not a copy");
                Assert.AreEqual("dave", secondCopy.Username);
                Assert.AreEqual("", secondCopy.Password);
            }
        }

        [TestMethod]
        [Timeout(60000)]
        [Description("The database keeps a hash, not the real password, and signing in still works")]
        public async Task databaseKeepsTheHashAndSignInStillWorks()
        {
            DbContextOptions<TvScheduleContext> options = makeTestDatabase();
            UserService service = new UserService(options);
            UserRecord dave = await service.AddAsync("dave", davePassword, UserRole.Viewer);

            // the database should have a hash, not "DavePass#1"
            string stored = await getPasswordFromDatabase(options, dave.UserId);
            Assert.AreNotEqual(davePassword, stored, "the password was saved as plain text");
            Assert.IsTrue(PasswordHasher.IsHash(stored), "the saved password is not a hash");

            // signing in should work with the right password only
            AuthenticationService signIn = new AuthenticationService(new UserRepository(options));
            Assert.IsFalse(signIn.Login("dave", "wrong password"));
            Assert.IsTrue(signIn.Login("dave", davePassword));

            // change the password
            await service.ChangePasswordAsync(dave.UserId, davePassword, newDavePassword);

            // now the old password should fail and the new one should work
            AuthenticationService signInAgain = new AuthenticationService(new UserRepository(options));
            Assert.IsFalse(signInAgain.Login("dave", davePassword), "the old password still works");
            Assert.IsTrue(signInAgain.Login("dave", newDavePassword));
        }

        [TestMethod]
        [Timeout(60000)]
        [Description("Only the sign-in lookup gets the hash, and only for active users")]
        public async Task onlySignInLookupSeesTheHash()
        {
            UserService service = new UserService(makeTestDatabase());
            UserRecord admin = await service.AddAsync("admin", adminPassword, UserRole.Admin);
            UserRecord dave = await service.AddAsync("dave", davePassword, UserRole.Viewer);

            // the sign-in lookup needs the hash to check the password
            User? signingIn = await service.GetActiveUserByUsernameAsync("dave");
            Assert.IsNotNull(signingIn);

            if (signingIn != null)
            {
                Assert.IsTrue(PasswordHasher.VerifyPassword(davePassword, signingIn.PasswordHash));
            }

            // the normal lookup should still have no password
            checkNoPassword(await service.GetByIdAsync(dave.UserId));

            // a disabled user should get nothing back from the sign-in lookup
            await service.SetActiveAsync(admin.UserId, dave.UserId, false);
            User? disabledUser = await service.GetActiveUserByUsernameAsync("dave");
            Assert.IsNull(disabledUser, "a disabled user's hash was given out");
        }
    }
}
