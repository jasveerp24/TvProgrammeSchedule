using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests
{
    [TestClass]
    public class DataValidationTests
    {
        // Stores the settings for our test database.
        private DbContextOptions<TvScheduleContext> databaseOptions = null!;

        // Creates a new empty database for testing.
        // This means we do not change the real database.
        private TvScheduleContext CreateTestDatabase()
        {
            databaseOptions = new DbContextOptionsBuilder<TvScheduleContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            return new TvScheduleContext(databaseOptions);
        }

        // Adds the information needed to create a broadcast.
        // We need a genre, programme, two channels and a user.
        private async Task<Schedule> CreateScheduleData(TvScheduleContext database)
        {
            // Create a genre.
            Genre genre = new Genre { Name = "Drama" };
            database.Genres.Add(genre);
            await database.SaveChangesAsync();

            // Create a programme that belongs to the genre.
            Programme programme = new Programme
            {
                Title = "Test Show",
                GenreId = genre.GenreId,
                BroadcastDate = DateTime.Today
            };

            // Create two channels.
            Channel firstChannel = new Channel
            {
                Name = "Channel One",
                ChannelNum = 1,
                Timezone = "UTC+4"
            };

            Channel secondChannel = new Channel
            {
                Name = "Channel Two",
                ChannelNum = 2,
                Timezone = "UTC+4"
            };

            // Create a user who will schedule the broadcast.
            UserRecord scheduler = new UserRecord
            {
                Username = "scheduler",
                Password = "hash",
                Role = "Scheduler",
                Active = true,
                CreationDate = DateTime.Now
            };

            // Save everything into the test database.
            database.Programmes.Add(programme);
            database.Channels.Add(firstChannel);
            database.Channels.Add(secondChannel);
            database.Users.Add(scheduler);
            await database.SaveChangesAsync();

            // Return a valid broadcast from 20:00 to 21:00.
            return new Schedule
            {
                ChannelId = firstChannel.ChannelId,
                ProgrammeId = programme.ProgrammeId,
                BroadcastDate = DateTime.Today,
                StartTime = new TimeSpan(20, 0, 0),
                EndTime = new TimeSpan(21, 0, 0),
                CreatedBy = scheduler.UserId
            };
        }

        

        // Test 1: A channel must have a name.
        [TestMethod]
        public async Task EmptyChannelNameIsRejected()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ChannelService channelService = new ChannelService(databaseOptions);

                await Assert.ThrowsExactlyAsync<ArgumentException>(
                    () => channelService.AddAsync("", 1, "UTC+4"));
            }
        }

        // Test 2: A channel number must be greater than zero.
        [TestMethod]
        public async Task ChannelNumberMustBePositive()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ChannelService channelService = new ChannelService(databaseOptions);

                await Assert.ThrowsExactlyAsync<ArgumentException>(
                    () => channelService.AddAsync("MBC1", 0, "UTC+4"));
            }
        }

        // Test 3: Two channels cannot have the same channel number.
        [TestMethod]
        public async Task DuplicateChannelNumberIsRejected()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ChannelService channelService = new ChannelService(databaseOptions);

                // Add the first channel.
                await channelService.AddAsync("MBC1", 1, "UTC+4");

                // Try to add another channel with the same number.
                await Assert.ThrowsExactlyAsync<ArgumentException>(
                    () => channelService.AddAsync("MBC2", 1, "UTC+4"));
            }
        }

        

        // Test 4: A genre must have a name.
        [TestMethod]
        public async Task EmptyGenreNameIsRejected()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                GenreService genreService = new GenreService(databaseOptions);

                await Assert.ThrowsExactlyAsync<ArgumentException>(
                    () => genreService.AddAsync("", null));
            }
        }

        // Test 5: The end date cannot be earlier than the start date.
        [TestMethod]
        public async Task SeriesEndingBeforeItStartsIsRejected()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                SeriesService seriesService = new SeriesService(databaseOptions);

                Series series = new Series
                {
                    SeriesName = "Bad Dates",
                    StartDate = new DateTime(2026, 11, 11),
                    EndDate = new DateTime(2026, 10, 31),
                    Status = true
                };

                await Assert.ThrowsExactlyAsync<ArgumentException>(
                    () => seriesService.AddAsync(series));
            }
        }

        // Test 6: A programme must have a title.
        [TestMethod]
        public async Task EmptyProgrammeTitleIsRejected()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ProgrammeService programmeService = new ProgrammeService(databaseOptions);

                Programme programme = new Programme
                {
                    Title = "",
                    GenreId = 1,
                    BroadcastDate = DateTime.Today
                };

                await Assert.ThrowsExactlyAsync<ArgumentException>(
                    () => programmeService.AddAsync(programme));
            }
        }

       
        // a programme must use a genre that exists.
        [TestMethod]
        public async Task UnknownGenreIsRejected()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ProgrammeService programmeService = new ProgrammeService(databaseOptions);

                Programme programme = new Programme
                {
                    Title = "Star Trek Show",
                    GenreId = 1234,
                    BroadcastDate = DateTime.Today
                };

                await Assert.ThrowsExactlyAsync<ArgumentException>(
                    () => programmeService.AddAsync(programme));
            }
        }

        // Test 8: The episode number must be greater than zero.
        [TestMethod]
        public async Task EpisodeNumberMustBePositive()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ProgrammeService programmeService = new ProgrammeService(databaseOptions);

                Programme programme = new Programme
                {
                    Title = "Test Show",
                    GenreId = 1,
                    EpisodeNumber = 0,
                    BroadcastDate = DateTime.Today
                };

                await Assert.ThrowsExactlyAsync<ArgumentException>(
                    () => programmeService.AddAsync(programme));
            }
        }

        

        // Test 9: A valid broadcast should be saved successfully.
        [TestMethod]
        public async Task ValidBroadcastIsSaved()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ScheduleService scheduleService = new ScheduleService(databaseOptions);

                Schedule broadcast = await CreateScheduleData(database);

                // Save the broadcast.
                Schedule saved = await scheduleService.AddAsync(broadcast);

                // Check that the broadcast has an ID.
                Assert.IsTrue(saved.ScheduleId > 0);
            }
        }

        // Test 10: The end time must be later than the start time.
        [TestMethod]
        public async Task EndTimeBeforeStartTimeIsRejected()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ScheduleService scheduleService = new ScheduleService(databaseOptions);

                Schedule broadcast = await CreateScheduleData(database);

                // Change the end time to 19:00.
                // This is earlier than the start time of 20:00.
                broadcast.EndTime = new TimeSpan(19, 0, 0);

                await Assert.ThrowsExactlyAsync<ArgumentException>(
                    () => scheduleService.AddAsync(broadcast));
            }
        }

        // Test 11: Two broadcasts cannot overlap on the same channel.
        [TestMethod]
        public async Task OverlappingBroadcastOnSameChannelIsRejected()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ScheduleService scheduleService = new ScheduleService(databaseOptions);

                // Save the first broadcast from 20:00 to 21:00.
                Schedule firstBroadcast = await CreateScheduleData(database);

                await scheduleService.AddAsync(firstBroadcast);

                // Create another broadcast from 20:30 to 21:30.
                // This overlaps with the first broadcast.
                Schedule overlappingBroadcast = new Schedule
                {
                    ChannelId = firstBroadcast.ChannelId,
                    ProgrammeId = firstBroadcast.ProgrammeId,
                    BroadcastDate = firstBroadcast.BroadcastDate,
                    StartTime = new TimeSpan(20, 30, 0),
                    EndTime = new TimeSpan(21, 30, 0),
                    CreatedBy = firstBroadcast.CreatedBy
                };

                await Assert.ThrowsExactlyAsync<ArgumentException>(
                    () => scheduleService.AddAsync(overlappingBroadcast));
            }
        }

        // Test 12: Two channels can show programmes at the same time.
        [TestMethod]
        public async Task SameTimeOnDifferentChannelIsAllowed()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ScheduleService scheduleService = new ScheduleService(databaseOptions);

                // Save the first broadcast on Channel One.
                Schedule firstBroadcast = await CreateScheduleData(database);

                await scheduleService.AddAsync(firstBroadcast);

                // Find Channel Two in the database.
                Channel secondChannel = await database.Channels
                    .FirstAsync(channel => channel.ChannelNum == 2);

                // Create another broadcast at the same time,
                // but on Channel Two.
                Schedule otherChannelBroadcast = new Schedule
                {
                    ChannelId = secondChannel.ChannelId,
                    ProgrammeId = firstBroadcast.ProgrammeId,
                    BroadcastDate = firstBroadcast.BroadcastDate,
                    StartTime = new TimeSpan(20, 0, 0),
                    EndTime = new TimeSpan(21, 0, 0),
                    CreatedBy = firstBroadcast.CreatedBy
                };

                // Save the second broadcast.
                Schedule saved = await scheduleService.AddAsync(otherChannelBroadcast);

                // Check that it was saved successfully.
                Assert.IsTrue(saved.ScheduleId > 0);
            }
        }

        // Test 13: A broadcast cannot use a channel that does not exist.
        [TestMethod]
        public async Task BroadcastOnUnknownChannelIsRejected()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ScheduleService scheduleService = new ScheduleService(databaseOptions);

                Schedule broadcast = await CreateScheduleData(database);

                // Change the channel ID to one that does not exist.
                broadcast.ChannelId = 9999;

                await Assert.ThrowsExactlyAsync<ArgumentException>(
                    () => scheduleService.AddAsync(broadcast));
            }
        }
    }
}
