
using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests
{
    [TestClass]
    public class channelManagementTests
    {
        private DbContextOptions<TvScheduleContext> options = null!;
        private ChannelService service = null!;

        [TestInitialize]
        public void setUp()
        {
            options = new DbContextOptionsBuilder<TvScheduleContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            service = new ChannelService(options);
        }

        // Method to add a channel.
        private Channel createChannel(string name, int number)
        {
            return service.AddAsync(name, number, "UTC+4")
                .GetAwaiter().GetResult();
        }

        // Create a broadcast to test channel deletion.
        private void createBroadcast(int channelId)
        {
            using (TvScheduleContext db = new TvScheduleContext(options))
            {
                Genre genre = new Genre();
                genre.Name = "Drama";
                db.Genres.Add(genre);
                db.SaveChanges();

                Programme programme = new Programme();
                programme.Title = "News";
                programme.GenreId = genre.GenreId;
                programme.BroadcastDate = DateTime.Today;
                db.Programmes.Add(programme);

                UserRecord user = new UserRecord();
                user.Username = "scheduler";
                user.Password = "hash";
                user.Role = "Scheduler";
                user.Active = true;
                user.CreationDate = DateTime.Now;
                db.Users.Add(user);

                db.SaveChanges();

                Schedule broadcast = new Schedule();
                broadcast.ChannelId = channelId;
                broadcast.ProgrammeId = programme.ProgrammeId;
                broadcast.CreatedBy = user.UserId;
                broadcast.BroadcastDate = DateTime.Today;
                broadcast.StartTime = new TimeSpan(20, 0, 0);
                broadcast.EndTime = new TimeSpan(21, 0, 0);

                db.Schedules.Add(broadcast);
                db.SaveChanges();
            }
        }

        [TestMethod]
        public void channelIsAdded()
        {
            Channel channel = createChannel("MBC1", 1);

            Channel? savedChannel = service.GetByIdAsync(channel.ChannelId)
                .GetAwaiter().GetResult();

            Assert.IsNotNull(savedChannel);
            Assert.AreEqual("MBC1", savedChannel.Name);
            Assert.AreEqual(1, savedChannel.ChannelNum);
            Assert.AreEqual("UTC+4", savedChannel.Timezone);
        }

        [TestMethod]
        public void channelIsUpdated()
        {
            Channel channel = createChannel("MBC1", 1);

            service.UpdateAsync(channel.ChannelId, "MBC Sports", 5, "UTC+0")
                .GetAwaiter().GetResult();

            Channel? savedChannel = service.GetByIdAsync(channel.ChannelId)
                .GetAwaiter().GetResult();

            Assert.IsNotNull(savedChannel);
            Assert.AreEqual("MBC Sports", savedChannel.Name);
            Assert.AreEqual(5, savedChannel.ChannelNum);
            Assert.AreEqual("UTC+0", savedChannel.Timezone);
        }

        [TestMethod]
        public void channelWithBroadcastsCannotBeDeleted()
        {
            Channel channel = createChannel("MBC1", 1);

            createBroadcast(channel.ChannelId);

            Assert.ThrowsExactly<ArgumentException>(() =>
                service.DeleteAsync(channel.ChannelId).GetAwaiter().GetResult());

            // The channel should still exist.
            Assert.IsNotNull(service.GetByIdAsync(channel.ChannelId)
                .GetAwaiter().GetResult());
        }

        [TestMethod]
        public void emptyTimezoneIsRejected()
        {
            ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() =>
                service.AddAsync("MBC1", 1, "").GetAwaiter().GetResult());

            Assert.AreEqual("Timezone cannot be empty.", error.Message);
        }

        [TestMethod]
        public void updateToTakenChannelNumberIsRejected()
        {
            createChannel("MBC1", 1);
            Channel secondChannel = createChannel("MBC2", 2);

            // Channel number 1 is already used by MBC1.
            ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() =>
                service.UpdateAsync(secondChannel.ChannelId, "MBC2", 1, "UTC+4")
                    .GetAwaiter().GetResult());

            Assert.AreEqual(
                "Another channel already uses that channel number.",
                error.Message);

            // The channel number should still be 2.
            Channel? savedChannel = service.GetByIdAsync(secondChannel.ChannelId)
                .GetAwaiter().GetResult();

            Assert.IsNotNull(savedChannel);
            Assert.AreEqual(2, savedChannel.ChannelNum);
        }
    }
}
