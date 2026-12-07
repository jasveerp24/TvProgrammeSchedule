using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Security;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedulingSystem.Tests.Security
{
    // More tests for the 3-tries login timeout
    [TestClass]
    public class LoginLockoutEdgeTests
    {
        // A pretend user database, so these tests do not need SQL Server
        private class FakeUserRepository : IUserRepository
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

        [TestInitialize]
        public void setUp()
        {
            FakeUserRepository repository = new FakeUserRepository();
            repository.add(new User(1, "admin", PasswordHasher.HashPassword("admin123"), UserRole.Admin));

            service = new AuthenticationService(repository, () => now);
        }

        [TestMethod]
        [Description("Admin, admin and ADMIN all share the same failed count")]
        public void capitalLettersShareTheSameCount()
        {
            service.Login("Admin", "wrong");
            service.Login("ADMIN", "wrong");
            service.Login("admin", "wrong");

            // 3 wrong tries in total, so every spelling should be timed out
            Assert.IsTrue(service.GetLockoutRemaining("admin") > TimeSpan.Zero);
            Assert.IsTrue(service.GetLockoutRemaining("Admin") > TimeSpan.Zero);
            Assert.IsTrue(service.GetLockoutRemaining("ADMIN") > TimeSpan.Zero);
        }

        [TestMethod]
        [Description("Spaces around the username count as the same user")]
        public void spacesAroundTheUsernameCountAsTheSameUser()
        {
            service.Login(" admin ", "wrong");
            service.Login("admin   ", "wrong");
            service.Login("admin", "wrong");

            Assert.IsTrue(service.GetLockoutRemaining("admin") > TimeSpan.Zero);
            Assert.IsTrue(service.GetLockoutRemaining("  admin") > TimeSpan.Zero);
        }

        [TestMethod]
        [Description("After the timeout ends, 3 more wrong passwords lock the user again")]
        public void userIsLockedAgainAfterTheTimeoutEnds()
        {
            // first timeout
            for (int i = 0; i < 3; i++)
            {
                service.Login("admin", "wrong");
            }
            Assert.IsTrue(service.GetLockoutRemaining("admin") > TimeSpan.Zero);

            // wait until the timeout is over
            now = now.AddSeconds(31);
            Assert.AreEqual(TimeSpan.Zero, service.GetLockoutRemaining("admin"));

            // 2 wrong tries should not lock it yet, the count started again
            service.Login("admin", "wrong");
            service.Login("admin", "wrong");
            Assert.AreEqual(TimeSpan.Zero, service.GetLockoutRemaining("admin"));
            Assert.AreEqual(1, service.GetAttemptsLeft("admin"));

            // the 3rd wrong try locks it again
            service.Login("admin", "wrong");
            Assert.IsTrue(service.GetLockoutRemaining("admin") > TimeSpan.Zero);
        }

        [TestMethod]
        [Timeout(30000)]
        [Description("Many wrong logins at the same time do not crash and every user ends up locked")]
        public void manyWrongLoginsAtTheSameTimeLockEveryUser()
        {
            // 300 wrong logins from many threads: 100 different usernames, 3 tries each
            Parallel.For(0, 300, i =>
            {
                string username = "user" + (i % 100);
                service.Login(username, "wrong");
            });

            // every one of the 100 usernames should now be timed out
            for (int i = 0; i < 100; i++)
            {
                string username = "user" + i;
                Assert.IsTrue(service.GetLockoutRemaining(username) > TimeSpan.Zero, username + " is not locked");
            }
        }
    }
}