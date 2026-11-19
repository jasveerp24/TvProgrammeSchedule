using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Security;
using System;
using TvProgrammeSchedulingSystem.Services;




    
    namespace TvProgrammeSchedule.Tests
{
    [TestClass]
    public class userRegistrationTests
    {
        private DbContextOptions<TvScheduleContext> databaseOptions = null!;

        // Creates an empty in-memory database so the real database is never touched
        private TvScheduleContext createTestDatabase()
        {
            databaseOptions = new DbContextOptionsBuilder<TvScheduleContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            return new TvScheduleContext(databaseOptions);
        }

        [TestMethod]
        public void validUserIsSaved()
        {
            using (TvScheduleContext testDatabase = createTestDatabase())
            {
                UserService userService = new UserService(databaseOptions);

                // AddAsync is asynchronous, so wait for it to finish
                UserRecord savedUser = userService.AddAsync("newuser", "Abc#1234", UserRole.Viewer)
                    .GetAwaiter()
                    .GetResult();

                Assert.IsNotNull(savedUser);
                Assert.AreEqual("newuser", savedUser.Username);
                Assert.AreEqual("Viewer", savedUser.Role);
                Assert.IsTrue(savedUser.Active);

                UserRecord? storedUser = testDatabase.Users.Find(savedUser.UserId);
                Assert.IsNotNull(storedUser);
            }
        }
        [TestMethod]
        public void validUserIsActiveByDefault()
        {
            using (TvScheduleContext database = createTestDatabase())
            {
                UserService userService = new UserService(databaseOptions);

                UserRecord user = userService.AddAsync(
                "activeuser",
            "Abc#1234",
            UserRole.Viewer
            ).GetAwaiter().GetResult();


                Assert.IsTrue(user.Active);
            }
        }

        [TestMethod]
         public void duplicateUsernameIsRejected()
{
    // Arrange
         using (TvScheduleContext database = createTestDatabase())
    {
        UserService userService = new UserService(databaseOptions);

        // Act
        userService.AddAsync(
            "newuser",
            "Abc#1234",
            UserRole.Viewer
        ).GetAwaiter().GetResult();

        // Assert
        Assert.ThrowsExactly<ArgumentException>(() =>
            userService.AddAsync(
                "newuser",
                "Password#456",
                UserRole.Viewer
            ).GetAwaiter().GetResult()
        );
    }
}
     [TestMethod]
     public void emptyUsernameIsRejected()
{
    // Arrange
    using (TvScheduleContext database = createTestDatabase())
    {
        UserService userService = new UserService(databaseOptions);

        // Act and Assert
        Assert.ThrowsExactly<ArgumentException>(() =>
            userService.AddAsync(
                "",
                "Abc#1234",
                UserRole.Viewer
            ).GetAwaiter().GetResult()
        );
    }
}

[TestMethod]
public void emptyPasswordIsRejected()
{
    // Arrange
    using (TvScheduleContext database = createTestDatabase())
    {
        UserService userService = new UserService(databaseOptions);

        // Act and Assert
        Assert.ThrowsExactly<ArgumentException>(() =>
            userService.AddAsync(
                "newuser",
                "",
                UserRole.Viewer
            ).GetAwaiter().GetResult()
        );
    }
}
[TestMethod]
public void validUserHasCorrectRole()
{
    // Arrange
    using (TvScheduleContext database = createTestDatabase())
    {
        UserService userService = new UserService(databaseOptions);

        // Act
        UserRecord user = userService.AddAsync(
            "viewer1",
            "Abc#1234",
            UserRole.Viewer
        ).GetAwaiter().GetResult();

        // Assert
         Assert.AreEqual("Viewer", user.Role);
    }
}
[TestMethod]
public void validUserPasswordIsHashed()
{
    // Arrange
    using (TvScheduleContext database = createTestDatabase())
    {
        UserService userService = new UserService(databaseOptions);

        // Act
        userService.AddAsync(
            "secureuser",
            "Abc#1234",
            UserRole.Viewer
        ).GetAwaiter().GetResult();

        // AddAsync hides the password, so read the stored value from the database
        UserRecord? storedUser = database.Users
            .FirstOrDefaultAsync(user => user.Username == "secureuser")
            .GetAwaiter()
            .GetResult();

        // Assert
        Assert.IsNotNull(storedUser);
        Assert.AreNotEqual("Abc#1234", storedUser.Password);
        Assert.IsTrue(PasswordHasher.VerifyPassword("Abc#1234", storedUser.Password));
    }
}
[TestMethod]
public void shortPasswordIsRejected()
{
    using (TvScheduleContext database = createTestDatabase())
    {
        UserService userService = new UserService(databaseOptions);

        // Passwords must be at least 8 characters, with upper and lower case letters, a digit and a special character
        Assert.ThrowsExactly<ArgumentException>(
            () => userService.AddAsync("shortuser", "abc", UserRole.Viewer).GetAwaiter().GetResult());

        // The rejected user must not be saved
        bool userWasSaved = database.Users
            .AnyAsync(user => user.Username == "shortuser")
            .GetAwaiter()
            .GetResult();

        Assert.IsFalse(userWasSaved);
    }
}

[TestMethod]
public void weakPasswordIsRejected()
{
    using (TvScheduleContext database = createTestDatabase())
    {
        UserService userService = new UserService(databaseOptions);

        // Long enough, but each one is missing an uppercase letter, a digit or a special character
        Assert.ThrowsExactly<ArgumentException>(
            () => userService.AddAsync("weakuser", "abcd#1234", UserRole.Viewer).GetAwaiter().GetResult());
        Assert.ThrowsExactly<ArgumentException>(
            () => userService.AddAsync("weakuser", "Abcd#efgh", UserRole.Viewer).GetAwaiter().GetResult());
        Assert.ThrowsExactly<ArgumentException>(
            () => userService.AddAsync("weakuser", "Abcd12345", UserRole.Viewer).GetAwaiter().GetResult());
    }
}

[TestMethod]
public void differentUsersCanRegister()
{
    using (TvScheduleContext database = createTestDatabase())
    {
        UserService userService = new UserService(databaseOptions);

        UserRecord firstUser = userService.AddAsync("firstuser", "Abc#1234", UserRole.Viewer)
            .GetAwaiter()
            .GetResult();

        UserRecord secondUser = userService.AddAsync("seconduser", "Abc#1234", UserRole.Scheduler)
            .GetAwaiter()
            .GetResult();

        int numberOfUsers = database.Users
            .CountAsync()
            .GetAwaiter()
            .GetResult();

        Assert.AreEqual(2, numberOfUsers);
        Assert.AreNotEqual(firstUser.UserId, secondUser.UserId);
    }
}

[TestMethod]
public void invalidPasswordIsRejected()
{
    using (TvScheduleContext database = createTestDatabase())
    {
        UserService userService = new UserService(databaseOptions);

        // Six spaces passes the length check but is not a real password
        Assert.ThrowsExactly<ArgumentException>(
            () => userService.AddAsync("spaceuser", "      ", UserRole.Viewer).GetAwaiter().GetResult());
    }
}
    }
}
