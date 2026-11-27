// Tests for deleting, disabling and editing user accounts
using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests
{
    [TestClass]
    public class userManagementTests
    {
        private const string testPassword = "Secret#123";

        private DbContextOptions<TvScheduleContext> databaseOptions = null!;
        private UserService userService = null!;
        private UserRecord admin = null!;

        [TestInitialize]
        public async Task setUp()
        {
            // A new in-memory database for every test, so the real database is never touched
            databaseOptions = new DbContextOptionsBuilder<TvScheduleContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            // Initialise the service under test and the signed-in admin
            userService = new UserService(databaseOptions);
            admin = await userService.AddAsync("admin", testPassword, UserRole.Admin);
        }

        // A broadcast needs a genre, a programme and a channel as well as the user who created it
        private async Task addBroadcastCreatedBy(int userId)
        {
            using (TvScheduleContext database = new TvScheduleContext(databaseOptions))
            {
                Genre genre = new Genre { Name = "Drama" };
                database.Genres.Add(genre);
                await database.SaveChangesAsync();

                Programme programme = new Programme { Title = "News", GenreId = genre.GenreId };
                Channel channel = new Channel { Name = "MBC1", ChannelNum = 1, Timezone = "UTC+4" };
                database.Programmes.Add(programme);
                database.Channels.Add(channel);
                await database.SaveChangesAsync();

                Schedule broadcast = new Schedule
                {
                    ChannelId = channel.ChannelId,
                    ProgrammeId = programme.ProgrammeId,
                    CreatedBy = userId,
                    BroadcastDate = DateTime.Today,
                    StartTime = new TimeSpan(20, 0, 0),
                    EndTime = new TimeSpan(21, 0, 0)
                };
                database.Schedules.Add(broadcast);
                await database.SaveChangesAsync();
            }
        }

        [TestMethod]
        [Description("An admin cannot delete their own account while signed in")]
        public async Task adminCannotDeleteOwnAccount()
        {
            // Act
            ArgumentException error = await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
                userService.DeleteAsync(admin.UserId, admin.UserId));

            // Assert
            Assert.AreEqual("You cannot delete your own account while signed in.", error.Message);
            Assert.IsNotNull(await userService.GetByIdAsync(admin.UserId));
        }

        [TestMethod]
        [Description("A user who created broadcasts cannot be deleted")]
        public async Task userWithBroadcastsCannotBeDeleted()
        {
            // Arrange
            UserRecord tommy = await userService.AddAsync("tommy", testPassword, UserRole.Scheduler);
            await addBroadcastCreatedBy(tommy.UserId);

            // Act
            await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
                userService.DeleteAsync(admin.UserId, tommy.UserId));

            // Assert
            Assert.IsNotNull(await userService.GetByIdAsync(tommy.UserId));
        }

        [TestMethod]
        [Description("Deleting a user that does not exist returns false instead of crashing")]
        public async Task deleteNonExistingUserReturnsFalse()
        {
            // Act
            bool deleted = await userService.DeleteAsync(admin.UserId, 999);

            // Assert
            Assert.IsFalse(deleted);
        }

        [TestMethod]
        [Description("A disabled account cannot log in")]
        public async Task disabledUserCannotLogin()
        {
            // Arrange
            UserRecord tommy = await userService.AddAsync("tommy", testPassword, UserRole.Viewer);
            AuthenticationService authentication = new AuthenticationService(new UserRepository(databaseOptions));

            // Act
            await userService.SetActiveAsync(admin.UserId, tommy.UserId, false);

            // Assert
            Assert.IsNull(await userService.GetActiveUserByUsernameAsync("tommy"));
            Assert.IsFalse(authentication.Login("tommy", testPassword));
        }

        [TestMethod]
        [Description("An admin cannot change their own username while signed in")]
        public async Task adminCannotChangeOwnUsername()
        {
            // Act
            ArgumentException error = await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
                userService.UpdateAsync(admin.UserId, admin.UserId, "newname", UserRole.Admin));

            // Assert
            Assert.AreEqual("You cannot change your own username or role while signed in.", error.Message);
        }

        [TestMethod]
        [Description("Usernames longer than 50 characters are rejected")]
        public async Task usernameLongerThan50IsRejected()
        {
            // Arrange
            string longUsername = new string('a', 51);

            // Act
            ArgumentException error = await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
                userService.AddAsync(longUsername, testPassword, UserRole.Viewer));

            // Assert
            Assert.AreEqual("Username cannot be longer than 50 characters.", error.Message);
        }

        [TestMethod]
        [Description("A role outside Viewer, Scheduler and Admin is rejected before saving")]
        public async Task invalidRoleIsRejected()
        {
            ArgumentException error = await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
                userService.AddAsync("ghost", testPassword, (UserRole)99));

            Assert.AreEqual("The selected role is invalid.", error.Message);
        }

        [TestMethod]
        [Description("A null password gives a clear message instead of crashing")]
        public async Task nullPasswordIsRejected()
        {
            ArgumentException error = await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
                userService.AddAsync("ghost", null!, UserRole.Viewer));

            Assert.AreEqual("Password cannot be null or whitespace.", error.Message);
        }

        [TestMethod]
        [Description("The user hash table is kept up to date after add, edit, disable and delete")]
        public async Task userTableFollowsChanges()
        {
            // Loads the table
            Assert.AreEqual(1, (await userService.GetAllAsync()).Count);

            UserRecord tommy = await userService.AddAsync("tommy", testPassword, UserRole.Scheduler);
            Assert.AreEqual(2, (await userService.GetAllAsync()).Count);
            Assert.AreEqual(string.Empty, (await userService.GetByIdAsync(tommy.UserId))!.Password);

            await userService.UpdateAsync(admin.UserId, tommy.UserId, "thomas", UserRole.Viewer);
            UserRecord edited = (await userService.GetByIdAsync(tommy.UserId))!;
            Assert.AreEqual("thomas", edited.Username);
            Assert.AreEqual("Viewer", edited.Role);
            Assert.AreEqual(string.Empty, edited.Password);

            await userService.SetActiveAsync(admin.UserId, tommy.UserId, false);
            Assert.IsFalse((await userService.GetByIdAsync(tommy.UserId))!.Active);

            await userService.DeleteAsync(admin.UserId, tommy.UserId);
            Assert.IsNull(await userService.GetByIdAsync(tommy.UserId));
            Assert.AreEqual(1, (await userService.GetAllAsync()).Count);
        }
                [TestMethod]
        [Description("A weak password lists every rule it breaks in one message")]
        public async Task passwordListsEveryFailedRule()
        {
            ArgumentException error = await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
                userService.AddAsync("ghost", "abc", UserRole.Viewer));

            Assert.IsTrue(error.Message.StartsWith("Invalid password:"));
            Assert.IsTrue(error.Message.Contains("Password must be at least 8 characters long."));
            Assert.IsTrue(error.Message.Contains("Password must contain at least one uppercase letter."));
            Assert.IsTrue(error.Message.Contains("Password must contain at least one digit."));
            Assert.IsTrue(error.Message.Contains("Password must contain at least one special character."));
        }

        [TestMethod]
        [Description("Editing a user to a role outside Viewer, Scheduler and Admin is rejected")]
        public async Task invalidRoleIsRejectedOnUpdate()
        {
            UserRecord tommy = await userService.AddAsync("tommy", testPassword, UserRole.Viewer);

            ArgumentException error = await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
                userService.UpdateAsync(admin.UserId, tommy.UserId, "tommy", (UserRole)99));

            Assert.AreEqual("The selected role is invalid.", error.Message);
        }
    }
}