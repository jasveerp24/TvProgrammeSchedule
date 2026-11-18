using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Security;
using TvProgrammeSchedulingSystem.Services;
namespace TvProgrammeSchedulingSystem.Tests.Security
{
    [TestClass]
    public class UserLoginTests
    {
        
        private class FakeUserRepository : IUserRepository
        {
            private readonly Dictionary<string, User> users = new Dictionary<string, User>();

            public void Add(User user)
            {
                users[user.Username] = user;
            }

            public User? GetByUsername(string username)
            {
                users.TryGetValue(username, out User? user);
                return user;
            }
        }

        private AuthenticationService service;

        public UserLoginTests()
        {
    var database = new FakeUserRepository();

    database.Add(new User(1, "admin",
        PasswordHasher.HashPassword("admin123"), UserRole.Admin));

    database.Add(new User(2, "viewer",
        PasswordHasher.HashPassword("viewer123"), UserRole.Viewer));

    service = new AuthenticationService(database);
    }

        [TestMethod]
        public void Login_WrongPassword_Fails()
        {
            string username = "admin";
            string password = "wrongpassword";

            bool result = service.Login(username, password);

            Assert.IsFalse(result);
            Assert.IsNull(service.CurrentUser);
        }

        [TestMethod]
        public void Login_UnknownUser_Fails()
        {
            string username = "nobody";
            string password = "admin123";

            bool result = service.Login(username, password);

            Assert.IsFalse(result);
            Assert.IsNull(service.CurrentUser);
        }

        [TestMethod]
        public void Login_EmptyFields_Fails()
        {
            string username = "admin";
            string password = "";

            Assert.IsFalse(service.Login("", "admin123"));
            Assert.IsFalse(service.Login(username, password));
        }

        [TestMethod]
        public void Logout_ClearsUser()
        {
            string username = "viewer";
            string password = "viewer123";

            service.Login(username, password);

            service.Logout();

            Assert.IsNull(service.CurrentUser);
        }
                [TestMethod]
        public void loginWithEmptyUsernameFails()
        {
            bool result = service.Login("", "admin123");

            Assert.IsFalse(result);
            Assert.IsNull(service.CurrentUser);
        }

        [TestMethod]
        public void loginWithEmptyPasswordFails()
        {
            bool result = service.Login("admin", "");

            Assert.IsFalse(result);
            Assert.IsNull(service.CurrentUser);
        }

        [TestMethod]
        public void loginWithWhitespaceUsernameFails()
        {
            bool result = service.Login("   ", "admin123");

            Assert.IsFalse(result);
            Assert.IsNull(service.CurrentUser);
        }

        [TestMethod]
        public void loginAfterLogoutSucceeds()
        {
            service.Login("admin", "admin123");
            service.Logout();

            bool result = service.Login("admin", "admin123");

            Assert.IsTrue(result);
            Assert.IsNotNull(service.CurrentUser);
            Assert.AreEqual("admin", service.CurrentUser.Username);
        }
                [TestMethod]
        [Description("The service cannot be created without a user repository")]
        public void constructorRejectsMissingRepository()
        {
            // Act and Assert
            Assert.ThrowsExactly<ArgumentNullException>(() => new AuthenticationService(null!));
        }

        [TestMethod]
        [Description("Spaces typed around the username are ignored at login")]
        public void usernameWithSurroundingSpacesCanLogin()
        {
            // Act
            bool result = service.Login("  admin  ", "admin123");

            // Assert
            Assert.IsTrue(result);
            Assert.AreEqual("admin", service.CurrentUser!.Username);
        }

        [TestMethod]
        [Description("HasRole is false when nobody is logged in")]
        public void hasRoleIsFalseWhenSignedOut()
        {
            // Act and Assert
            Assert.IsFalse(service.HasRole(UserRole.Admin));
            Assert.IsFalse(service.HasRole(UserRole.Viewer));
        }

        [TestMethod]
        [Description("Permission checks deny access when there is no login session at all")]
        public void permissionsDenyAccessWithoutSession()
        {
            // Act and Assert
            Assert.IsFalse(Permissions.CanView(null!));
            Assert.IsFalse(Permissions.CanManageUsers(null!));
        }
    }
}
