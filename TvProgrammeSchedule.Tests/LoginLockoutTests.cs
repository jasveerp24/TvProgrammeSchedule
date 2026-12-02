using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Security;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedulingSystem.Tests.Security
{
    // Tests for the login timeout: 3 wrong passwords and the user has to wait 30 seconds
    [TestClass]
    public class loginLockoutTests
    
    {
        // A pretend user database, so these tests do not need SQL Server
        private class fakeUserRepository : IUserRepository
        {
            private Dictionary<string, User> users = new Dictionary<string, User>();

            public void add(User user)
            {
                users[user.Username] = user;
            }

            public User? GetByUsername(string username)
            {
                if (users.ContainsKey(username))
                {
                    return users[username];
                }

                return null;
            }
        }

        // The tests move this clock forward by hand, so they never wait 30 real seconds
        private DateTime now = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
        private AuthenticationService service = null!;

        // This runs before every test and makes two users
        [TestInitialize]
        public void setUp()
        {
            fakeUserRepository repository = new fakeUserRepository();
            repository.add(new User(1, "admin", PasswordHasher.HashPassword("admin123"), UserRole.Admin));
            repository.add(new User(2, "viewer", PasswordHasher.HashPassword("viewer123"), UserRole.Viewer));

            service = new AuthenticationService(repository, () => now);
        }

        // Tries to log in with a wrong password a number of times
        private void loginWrong(string username, int times)
        {
            for (int i = 0; i < times; i++)
            {
                bool loggedIn = service.Login(username, "wrong password");
                Assert.IsFalse(loggedIn);
            }
        }

        [TestMethod]
        [Description("3 wrong passwords and the user is timed out")]
        public void userIsTimedOutAfterThreeWrongPasswords()
        {
            loginWrong("admin", 3);

            Assert.IsTrue(service.GetLockoutRemaining("admin") > TimeSpan.Zero, "admin is not timed out");
        }

        [TestMethod]
        [Description("During the timeout even the right password does not work")]
        public void correctPasswordIsRefusedDuringTimeout()
        {
            loginWrong("admin", 3);

            bool loggedIn = service.Login("admin", "admin123");

            Assert.IsFalse(loggedIn, "the right password worked during the timeout");
            Assert.IsNull(service.CurrentUser);
        }

        [TestMethod]
        [Description("After 30 seconds the right password works again")]
        public void correctPasswordWorksAfterTimeoutEnds()
        {
            loginWrong("admin", 3);

            // move the clock forward 31 seconds
            now = now.AddSeconds(31);

            Assert.AreEqual(TimeSpan.Zero, service.GetLockoutRemaining("admin"));
            Assert.IsTrue(service.Login("admin", "admin123"));
        }

        [TestMethod]
        [Description("2 wrong passwords is not enough for a timeout")]
        public void twoWrongPasswordsDoNotTimeOut()
        {
            loginWrong("admin", 2);

            Assert.AreEqual(TimeSpan.Zero, service.GetLockoutRemaining("admin"));
            Assert.AreEqual(1, service.GetAttemptsLeft("admin"));
            Assert.IsTrue(service.Login("admin", "admin123"));
        }

        [TestMethod]
        [Description("Logging in correctly starts the count again")]
        public void successfulLoginResetsTheCount()
        {
            loginWrong("admin", 2);
            Assert.IsTrue(service.Login("admin", "admin123"));

            // 2 more wrong tries, this would be 4 if the count was not reset
            loginWrong("admin", 2);

            Assert.AreEqual(TimeSpan.Zero, service.GetLockoutRemaining("admin"), "the count was not reset");
        }

        [TestMethod]
        [Description("Timing out one user does not stop another user logging in")]
        public void timeoutOnlyAffectsThatUsername()
        {
            loginWrong("admin", 3);

            Assert.IsTrue(service.Login("viewer", "viewer123"), "viewer was blocked too");
        }

        [TestMethod]
        [Description("A username that does not exist is also timed out")]
        public void unknownUsernameIsAlsoTimedOut()
        {
            loginWrong("nobody", 3);

            Assert.IsTrue(service.GetLockoutRemaining("nobody") > TimeSpan.Zero, "nobody is not timed out");
        }

        [TestMethod]
        [Description("An empty password does not count as a wrong try")]
        public void emptyFieldsDoNotCountAsAttempts()
        {
            for (int i = 0; i < 5; i++)
            {
                Assert.IsFalse(service.Login("admin", ""));
            }

            // still 3 tries left, and the right password still works
            Assert.AreEqual(3, service.GetAttemptsLeft("admin"));
            Assert.IsTrue(service.Login("admin", "admin123"));
        }
    }
}