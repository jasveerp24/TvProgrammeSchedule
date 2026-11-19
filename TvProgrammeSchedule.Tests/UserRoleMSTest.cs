using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Security;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests
{
    [TestClass]
    public class UserRolePermissionTests
    {
        private const string testPassword = "Secret#123";

        // A fake repository used to store users during testing
        private class FakeUserRepository : IUserRepository
        {
            private Dictionary<string, User> users = new Dictionary<string, User>();

            // Adds a user to the dictionary
            public void AddUser(User user)
            {
                users[user.Username] = user;
            }

            // Finds a user using their username
            public User? GetByUsername(string username)
            {
                if (users.ContainsKey(username))
                {
                    return users[username];
                }

                return null;
            }
        }

        // Creates a user with a specific role and logs them in
        private AuthenticationService LoginAs(UserRole role)
        {
            FakeUserRepository repository = new FakeUserRepository();

            string username = role.ToString().ToLower();

            // Create a new user with a hashed password
            User user = new User(
                1,
                username,
                PasswordHasher.HashPassword(testPassword),
                role
            );

            repository.AddUser(user);

            // Create the authentication service
            AuthenticationService authentication =
                new AuthenticationService(repository);

            // Log in the user
            authentication.Login(username, testPassword);

            return authentication;
        }

        // Creates a temporary in-memory database for testing
        private UserService CreateUserService()
        {
            DbContextOptions<TvScheduleContext> options =
                new DbContextOptionsBuilder<TvScheduleContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            return new UserService(options);
        }

        // Test 1: A viewer can only view information
        [TestMethod]
        public void ViewerCanOnlyView()
        {
            AuthenticationService viewer = LoginAs(UserRole.Viewer);

            Assert.IsTrue(Permissions.CanView(viewer));

            Assert.IsFalse(Permissions.CanManageSchedule(viewer));
            Assert.IsFalse(Permissions.CanManageProgrammes(viewer));
            Assert.IsFalse(Permissions.CanManageChannels(viewer));
            Assert.IsFalse(Permissions.CanManageUsers(viewer));
        }

        // Test 2: A scheduler can manage schedules and programmes
        [TestMethod]
        public void SchedulerCanManageScheduleAndProgrammes()
        {
            AuthenticationService scheduler = LoginAs(UserRole.Scheduler);

            Assert.IsTrue(Permissions.CanView(scheduler));
            Assert.IsTrue(Permissions.CanManageSchedule(scheduler));
            Assert.IsTrue(Permissions.CanManageProgrammes(scheduler));

            Assert.IsFalse(Permissions.CanManageChannels(scheduler));
            Assert.IsFalse(Permissions.CanManageUsers(scheduler));
        }

        // Test 3: An admin has permission to access everything
        [TestMethod]
        public void AdminHasFullAccess()
        {
            AuthenticationService admin = LoginAs(UserRole.Admin);

            Assert.IsTrue(Permissions.CanView(admin));
            Assert.IsTrue(Permissions.CanManageSchedule(admin));
            Assert.IsTrue(Permissions.CanManageProgrammes(admin));
            Assert.IsTrue(Permissions.CanManageChannels(admin));
            Assert.IsTrue(Permissions.CanManageUsers(admin));
        }

        // Test 4: A user who is not logged in cannot access anything
        [TestMethod]
        public void SignedOutUserHasNoAccess()
        {
            FakeUserRepository repository = new FakeUserRepository();

            AuthenticationService user =
                new AuthenticationService(repository);

            Assert.IsFalse(Permissions.CanView(user));
            Assert.IsFalse(Permissions.CanManageSchedule(user));
            Assert.IsFalse(Permissions.CanManageUsers(user));
        }

        // Test 5: Logging out removes the user's permissions
        [TestMethod]
        public void LogoutRemovesAccess()
        {
            AuthenticationService admin = LoginAs(UserRole.Admin);

            // Log out the admin
            admin.Logout();

            Assert.IsFalse(Permissions.CanView(admin));
            Assert.IsFalse(Permissions.CanManageUsers(admin));
        }

        // Test 6: A viewer is not allowed to manage users
        [TestMethod]
        public void ViewerIsBlockedFromManagingUsers()
        {
            AuthenticationService viewer = LoginAs(UserRole.Viewer);

            // Check that an error is thrown when access is denied
            Assert.ThrowsExactly<UnauthorizedAccessException>(() =>
            {
                Permissions.Require(Permissions.CanManageUsers(viewer));
            });
        }

        // Test 7: An admin is allowed to manage users
        [TestMethod]
        public void AdminIsAllowedToManageUsers()
        {
            AuthenticationService admin = LoginAs(UserRole.Admin);

            // This should not throw an exception
            Permissions.Require(Permissions.CanManageUsers(admin));
        }

        // Test 8: An admin can change another user's role
        [TestMethod]
        public void AdminCanChangeAnotherUsersRole()
        {
            UserService userService = CreateUserService();

            // Create an admin account
            UserRecord admin = userService
                .AddAsync("admin", testPassword, UserRole.Admin)
                .GetAwaiter().GetResult();

            // Create another user with the Scheduler role
            UserRecord tommy = userService
                .AddAsync("tommy", testPassword, UserRole.Scheduler)
                .GetAwaiter().GetResult();

            // Change Tommy's role from Scheduler to Viewer
            userService
                .UpdateAsync(admin.UserId, tommy.UserId, "tommy", UserRole.Viewer)
                .GetAwaiter().GetResult();

            // Get Tommy's updated information
            UserRecord? updatedUser = userService
                .GetByIdAsync(tommy.UserId)
                .GetAwaiter().GetResult();

            // Check that the role was changed successfully
            Assert.IsNotNull(updatedUser);
            Assert.AreEqual("Viewer", updatedUser.Role);
        }

        // Test 9: An admin cannot change their own role
        [TestMethod]
        public void AdminCannotChangeOwnRole()
        {
            UserService userService = CreateUserService();

            // Create an admin account
            UserRecord admin = userService
                .AddAsync("admin", testPassword, UserRole.Admin)
                .GetAwaiter().GetResult();

            // Check that an exception is thrown when the admin
            // tries to change their own role
            Assert.ThrowsExactly<ArgumentException>(() =>
            {
                userService
                    .UpdateAsync(admin.UserId, admin.UserId, "admin", UserRole.Viewer)
                    .GetAwaiter().GetResult();
            });
        }

        // Test 10: An admin cannot deactivate their own account
        [TestMethod]
        public void AdminCannotDisableOwnAccount()
        {
            UserService userService = CreateUserService();

            // Create an admin account
            UserRecord admin = userService
                .AddAsync("admin", testPassword, UserRole.Admin)
                .GetAwaiter().GetResult();

            // Check that an exception is thrown when the admin
            // tries to deactivate their own account
            Assert.ThrowsExactly<ArgumentException>(() =>
            {
                userService
                    .SetActiveAsync(admin.UserId, admin.UserId, false)
                    .GetAwaiter().GetResult();
            });
        }
    }
}