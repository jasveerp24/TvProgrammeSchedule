using System;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Tests
{
    // Shared setup and helper methods used by all programme test classes.
    // This class has no [TestClass] attribute, so it does not run tests itself.
    public abstract class ProgrammeTestBase
    {
        // Stores the settings for our test database.
        protected DbContextOptions<TvScheduleContext> databaseOptions = null!;

        // Creates a new empty database for testing.
        // This makes sure we do not change the real database.
        protected TvScheduleContext CreateTestDatabase()
        {
            databaseOptions = new DbContextOptionsBuilder<TvScheduleContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            return new TvScheduleContext(databaseOptions);
        }

        // Creates a genre and saves it in the test database.
        protected Genre AddGenre(TvScheduleContext database, string name)
        {
            Genre genre = new Genre { Name = name };

            database.Genres.Add(genre);
            database.SaveChanges();

            return genre;
        }

        // Creates a series and saves it in the test database.
        protected Series AddSeries(TvScheduleContext database, string name)
        {
            Series series = new Series
            {
                SeriesName = name,
                Status = true
            };

            database.SeriesList.Add(series);
            database.SaveChanges();

            return series;
        }

        // Creates a programme and saves it in the test database.
        protected Programme AddProgramme(
            TvScheduleContext database,
            string title,
            int genreId)
        {
            Programme programme = new Programme
            {
                Title = title,
                GenreId = genreId,
                BroadcastDate = DateTime.Today
            };

            database.Programmes.Add(programme);
            database.SaveChanges();

            return programme;
        }

        // Adds a programme to the schedule.
        // A schedule needs a channel and a user who creates it.
        protected void ScheduleProgramme(
            TvScheduleContext database,
            Programme programme)
        {
            // Create a channel.
            Channel channel = new Channel
            {
                Name = "MBC1",
                ChannelNum = 1,
                Timezone = "UTC+4"
            };

            // Create a user who schedules the programme.
            UserRecord scheduler = new UserRecord
            {
                Username = "scheduler",
                Password = "hash",
                Role = "Scheduler",
                Active = true,
                CreationDate = DateTime.Now
            };

            // Save the channel and user.
            database.Channels.Add(channel);
            database.Users.Add(scheduler);
            database.SaveChanges();

            // Create a broadcast from 20:00 to 21:00.
            Schedule schedule = new Schedule
            {
                ChannelId = channel.ChannelId,
                ProgrammeId = programme.ProgrammeId,
                CreatedBy = scheduler.UserId,
                BroadcastDate = DateTime.Today,
                StartTime = new TimeSpan(20, 0, 0),
                EndTime = new TimeSpan(21, 0, 0)
            };

            database.Schedules.Add(schedule);
            database.SaveChanges();
        }
    }
}