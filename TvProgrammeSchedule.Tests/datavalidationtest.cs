using System;
using System.Collections.Generic;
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
                DurationMinutes = 60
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
                    EndDate = new DateTime(2026, 10, 31)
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
                    GenreId = 1
                };

                ArgumentException error = await Assert.ThrowsExactlyAsync<ArgumentException>(
                    () => programmeService.AddAsync(programme));

                Assert.AreEqual("Title cannot be empty.", error.Message);
            }
        }

        // A programme must use a genre that exists.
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
                    DurationMinutes = 60
                };

                ArgumentException error = await Assert.ThrowsExactlyAsync<ArgumentException>(
                    () => programmeService.AddAsync(programme));

                Assert.AreEqual("Genre not found.", error.Message);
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
                    EpisodeNumber = 0
                };

                ArgumentException error = await Assert.ThrowsExactlyAsync<ArgumentException>(
                    () => programmeService.AddAsync(programme));

                Assert.AreEqual("Episode number must be 1 or more.", error.Message);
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

        // Test 10: A programme with no duration cannot be scheduled,
        // because its end time is worked out from the duration.
        [TestMethod]
        public async Task ProgrammeWithoutDurationCannotBeScheduled()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ScheduleService scheduleService = new ScheduleService(databaseOptions);

                Schedule broadcast = await CreateScheduleData(database);
                await SetDuration(database, 0);

                await Assert.ThrowsExactlyAsync<ArgumentException>(
                    () => scheduleService.AddAsync(broadcast));
            }
        }

        // Changes the test programme's running time.
        private async Task SetDuration(TvScheduleContext database, int minutes)
        {
            Programme programme = await database.Programmes.FirstAsync();
            programme.DurationMinutes = minutes;
            await database.SaveChangesAsync();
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

        // Makes the test programme an episode of a series
        // that the supplier provides between these two dates.
        private async Task<Series> MakeProgrammeAnEpisode(TvScheduleContext database, DateTime start, DateTime end)
        {
            Series series = new Series { SeriesName = "Supplied Series", StartDate = start, EndDate = end };
            database.SeriesList.Add(series);
            await database.SaveChangesAsync();

            Programme programme = await database.Programmes.FirstAsync();
            programme.SeriesId = series.SeriesId;
            programme.SeasonNumber = 1;
            programme.EpisodeNumber = 1;
            await database.SaveChangesAsync();

            return series;
        }

        // Test 14: An episode cannot be scheduled outside its series' start and end dates.
        [TestMethod]
        public async Task EpisodeOutsideSeriesDatesIsRejected()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ScheduleService scheduleService = new ScheduleService(databaseOptions);

                Schedule broadcast = await CreateScheduleData(database);

                // The series is only supplied from tomorrow, but the broadcast is today.
                await MakeProgrammeAnEpisode(database, DateTime.Today.AddDays(1), DateTime.Today.AddDays(30));

                await Assert.ThrowsExactlyAsync<ArgumentException>(
                    () => scheduleService.AddAsync(broadcast));
            }
        }

        // Test 15: An episode can be scheduled inside its series' start and end dates.
        [TestMethod]
        public async Task EpisodeInsideSeriesDatesIsAllowed()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ScheduleService scheduleService = new ScheduleService(databaseOptions);

                Schedule broadcast = await CreateScheduleData(database);

                await MakeProgrammeAnEpisode(database, DateTime.Today.AddDays(-1), DateTime.Today.AddDays(1));

                Schedule saved = await scheduleService.AddAsync(broadcast);

                Assert.IsTrue(saved.ScheduleId > 0);
            }
        }

        // Test 16: A series' dates cannot be changed so that a scheduled episode falls outside them.
        [TestMethod]
        public async Task SeriesDatesThatStrandScheduledEpisodeAreRejected()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ScheduleService scheduleService = new ScheduleService(databaseOptions);
                SeriesService seriesService = new SeriesService(databaseOptions);

                Schedule broadcast = await CreateScheduleData(database);
                Series series = await MakeProgrammeAnEpisode(database, DateTime.Today.AddDays(-1), DateTime.Today.AddDays(1));
                await scheduleService.AddAsync(broadcast);

                // Move the start date past today's broadcast.
                Series changes = new Series
                {
                    SeriesName = series.SeriesName,
                    StartDate = DateTime.Today.AddDays(1),
                    EndDate = DateTime.Today.AddDays(5)
                };

                await Assert.ThrowsExactlyAsync<ArgumentException>(
                    () => seriesService.UpdateAsync(series.SeriesId, changes));
            }
        }

        
                // Test 17: A film (no series) cannot have a season or episode number.
        [TestMethod]
        public async Task FilmWithEpisodeNumberIsRejected()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ProgrammeService programmeService = new ProgrammeService(databaseOptions);

                Programme film = new Programme
                {
                    Title = "The Film",
                    GenreId = 1,
                    DurationMinutes = 120,
                    EpisodeNumber = 1
                };

                ArgumentException error = await Assert.ThrowsExactlyAsync<ArgumentException>(
                    () => programmeService.AddAsync(film));

                Assert.AreEqual("Only a series episode can have a season or episode number.", error.Message);
            }
        }

        // Test 18: The same season and episode cannot be added twice to one series.
        [TestMethod]
        public async Task DuplicateEpisodeInSeriesIsRejected()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ProgrammeService programmeService = new ProgrammeService(databaseOptions);

                await CreateScheduleData(database);
                Series series = await MakeProgrammeAnEpisode(database, DateTime.Today, DateTime.Today.AddDays(30));
                Genre genre = await database.Genres.FirstAsync();

                // The test programme is already season 1, episode 1 of this series.
                               Programme sameEpisode = new Programme
                {
                    Title = "Copy",
                    GenreId = genre.GenreId,
                    SeriesId = series.SeriesId,
                    SeasonNumber = 1,
                    EpisodeNumber = 1,
                    DurationMinutes = 60
                };

                ArgumentException error = await Assert.ThrowsExactlyAsync<ArgumentException>(
                    () => programmeService.AddAsync(sameEpisode));

                Assert.AreEqual("This series already has that season and episode.", error.Message);
            }
        }

        // Test 19: Two genres cannot have the same name (capital letters do not matter).
        [TestMethod]
        public async Task DuplicateGenreNameIsRejected()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                GenreService genreService = new GenreService(databaseOptions);

                await genreService.AddAsync("Drama", null);

                await Assert.ThrowsExactlyAsync<ArgumentException>(
                    () => genreService.AddAsync("drama", null));
            }
        }

        // Test 20: Two channels cannot have the same name.
        [TestMethod]
        public async Task DuplicateChannelNameIsRejected()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ChannelService channelService = new ChannelService(databaseOptions);

                await channelService.AddAsync("MBC1", 1, "UTC+4");

                await Assert.ThrowsExactlyAsync<ArgumentException>(
                    () => channelService.AddAsync("MBC1", 2, "UTC+4"));
            }
        }

        // Test 21: A broadcast can run past midnight (23:00 to 01:00 the next day).
        [TestMethod]
        public async Task BroadcastPastMidnightIsAllowed()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ScheduleService scheduleService = new ScheduleService(databaseOptions);

                Schedule broadcast = await CreateScheduleData(database);
                await SetDuration(database, 120);
                broadcast.StartTime = new TimeSpan(23, 0, 0);

                Schedule saved = await scheduleService.AddAsync(broadcast);

                Assert.IsTrue(saved.ScheduleId > 0);
                Assert.AreEqual(DateTime.Today.AddDays(1).AddHours(1), saved.EndsAt);
            }
        }

        // Test 22: A broadcast running past midnight blocks the next morning's slot on that channel.
        [TestMethod]
        public async Task OverlapAcrossMidnightIsRejected()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ScheduleService scheduleService = new ScheduleService(databaseOptions);

                Schedule lateShow = await CreateScheduleData(database);
                await SetDuration(database, 120);
                lateShow.StartTime = new TimeSpan(23, 0, 0);
                await scheduleService.AddAsync(lateShow);

                // 00:30 tomorrow is still inside the late show.
                Schedule earlyShow = new Schedule
                {
                    ChannelId = lateShow.ChannelId,
                    ProgrammeId = lateShow.ProgrammeId,
                    BroadcastDate = DateTime.Today.AddDays(1),
                    StartTime = new TimeSpan(0, 30, 0),
                    EndTime = new TimeSpan(2, 0, 0),
                    CreatedBy = lateShow.CreatedBy
                };

                await Assert.ThrowsExactlyAsync<ArgumentException>(
                    () => scheduleService.AddAsync(earlyShow));

                // Straight after it, at 01:00, is fine.
                earlyShow.StartTime = new TimeSpan(1, 0, 0);
                Schedule saved = await scheduleService.AddAsync(earlyShow);
                Assert.IsTrue(saved.ScheduleId > 0);
            }
        }

        // Test 23: A day's schedule includes a broadcast that started the night before.
        [TestMethod]
        public async Task DayScheduleIncludesBroadcastFromNightBefore()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ScheduleService scheduleService = new ScheduleService(databaseOptions);

                Schedule lateShow = await CreateScheduleData(database);
                await SetDuration(database, 120);
                lateShow.StartTime = new TimeSpan(23, 0, 0);
                await scheduleService.AddAsync(lateShow);

                List<Schedule> tomorrow = await scheduleService.GetByDateAsync(DateTime.Today.AddDays(1));

                Assert.AreEqual(1, tomorrow.Count);
            }
        }

        // Test 24: Timezones are saved in one standard form, and ones not in the list are rejected.
        [TestMethod]
        public async Task TimezoneIsSavedInStandardForm()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ChannelService channelService = new ChannelService(databaseOptions);

                Channel india = await channelService.AddAsync("India One", 1, "utc+05:30");
                Channel london = await channelService.AddAsync("London One", 2, "GMT");
                Channel dubai = await channelService.AddAsync("Dubai One", 3, "+4");

                Assert.AreEqual("UTC+5:30", india.Timezone);
                Assert.AreEqual("UTC+0", london.Timezone);
                Assert.AreEqual("UTC+4", dubai.Timezone);

                await Assert.ThrowsExactlyAsync<ArgumentException>(
                    () => channelService.AddAsync("Bangkok One", 4, "UTC+7"));
            }
        }

        // Test 25: The end time comes from the programme's duration.
        // A 2h50 film at 20:00 ends at 22:50; at 23:00 it ends at 01:50 the next day.
        [TestMethod]
        public async Task EndTimeComesFromDuration()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ScheduleService scheduleService = new ScheduleService(databaseOptions);

                Schedule evening = await CreateScheduleData(database);
                await SetDuration(database, 170);
                Schedule saved = await scheduleService.AddAsync(evening);
                Assert.AreEqual(new TimeSpan(22, 50, 0), saved.EndTime);

                Schedule late = new Schedule
                {
                    ChannelId = evening.ChannelId,
                    ProgrammeId = evening.ProgrammeId,
                    BroadcastDate = DateTime.Today,
                    StartTime = new TimeSpan(23, 0, 0),
                    CreatedBy = evening.CreatedBy
                };
                saved = await scheduleService.AddAsync(late);
                Assert.AreEqual(DateTime.Today.AddDays(1).AddHours(1).AddMinutes(50), saved.EndsAt);
            }
        }

        // Test 26: Moving a broadcast to a new start time moves its end time with it.
        [TestMethod]
        public async Task ChangingStartTimeMovesEndTime()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ScheduleService scheduleService = new ScheduleService(databaseOptions);

                Schedule broadcast = await CreateScheduleData(database);
                Schedule saved = await scheduleService.AddAsync(broadcast);

                await scheduleService.UpdateTimesAsync(saved.ScheduleId, new TimeSpan(18, 30, 0));

                Schedule? moved = await scheduleService.GetByIdAsync(saved.ScheduleId);
                Assert.AreEqual(new TimeSpan(19, 30, 0), moved!.EndTime);
            }
        }

        // Test 27: A broadcast that ends exactly at midnight is not listed on the next day.
        [TestMethod]
        public async Task BroadcastEndingAtMidnightIsNotListedNextDay()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ScheduleService scheduleService = new ScheduleService(databaseOptions);

                Schedule broadcast = await CreateScheduleData(database);
                broadcast.StartTime = new TimeSpan(23, 0, 0);
                await scheduleService.AddAsync(broadcast);

                List<Schedule> tomorrow = await scheduleService.GetByDateAsync(DateTime.Today.AddDays(1));

                Assert.AreEqual(0, tomorrow.Count);
            }
        }

        // Test 28: A programme must have a duration.
        [TestMethod]
public async Task ProgrammeWithoutDurationIsRejected()
{
    using (TvScheduleContext database = CreateTestDatabase())
    {
        ProgrammeService programmeService = new ProgrammeService(databaseOptions);

        Programme film = new Programme { Title = "No Length", GenreId = 1 };

        ArgumentException error = await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => programmeService.AddAsync(film));

        Assert.AreEqual("Duration must be between 1 minute and 23 hours 59 minutes.", error.Message);
    }
}
    }
}
