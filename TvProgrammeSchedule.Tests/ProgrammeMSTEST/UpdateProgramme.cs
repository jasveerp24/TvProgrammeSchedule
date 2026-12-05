using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests
{
    // =========================
    // UPDATE PROGRAMME TESTS
    // =========================
    [TestClass]
    public class UpdateProgrammeTests : ProgrammeTestBase
    {
        // TC_APP_010
        // Test 2: Check that an existing programme can be updated.
        [TestMethod]
        public void ProgrammeIsUpdated()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                // Create a genre and a programme.
                Genre genre = AddGenre(database, "Drama");

                Programme programme = AddProgramme(
                    database, "Test Show", genre.GenreId);

                ProgrammeService programmeService =
                    new ProgrammeService(databaseOptions);

                // Create the new information for the programme.
                Programme changes = new Programme
                {
                    Title = "Test Show 2",
                    GenreId = genre.GenreId,
                    DurationMinutes = 60
                };

                // Update the programme.
                bool updated = programmeService
                    .UpdateAsync(programme.ProgrammeId, changes)
                    .GetAwaiter().GetResult();

                // Get the updated programme from the database.
                Programme? stored = programmeService
                    .GetByIdAsync(programme.ProgrammeId)
                    .GetAwaiter().GetResult();

                // Check that the update was successful.
                Assert.IsTrue(updated);
                Assert.IsNotNull(stored);
                Assert.AreEqual("Test Show 2", stored.Title);
                Assert.AreEqual(60, stored.DurationMinutes);
            }
        }

        // Test 3: Updating a programme that does not exist
        // should return false.
        [TestMethod]
        public void UpdatingMissingProgrammeReturnsFalse()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                Genre genre = AddGenre(database, "Drama");

                ProgrammeService programmeService =
                    new ProgrammeService(databaseOptions);

                // Create new information for a programme.
                Programme changes = new Programme
                {
                    Title = "Nobody",
                    GenreId = genre.GenreId,
                    DurationMinutes = 60
                };

                // Try to update a programme with an ID that does not exist.
                bool updated = programmeService
                    .UpdateAsync(9999, changes)
                    .GetAwaiter().GetResult();

                // The update should fail and return false.
                Assert.IsFalse(updated);
            }
        }

        // Changing the duration moves the end time of existing broadcasts.
        [TestMethod]
        public void ChangingDurationRecalculatesBroadcastEndTimes()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                Genre genre = AddGenre(database, "Drama");
                Programme programme = AddProgramme(database, "Test Show", genre.GenreId);
                programme.DurationMinutes = 60;
                database.SaveChanges();
                ScheduleProgramme(database, programme); // 20:00 to 21:00

                ProgrammeService programmeService = new ProgrammeService(databaseOptions);
                Programme changes = new Programme { Title = "Test Show", GenreId = genre.GenreId, DurationMinutes = 90 };

                bool updated = programmeService
                    .UpdateAsync(programme.ProgrammeId, changes)
                    .GetAwaiter().GetResult();

                using TvScheduleContext check = new TvScheduleContext(databaseOptions);
                Assert.IsTrue(updated);
                Assert.AreEqual(new TimeSpan(21, 30, 0), check.Schedules.Single().EndTime);
            }
        }

        // A longer duration that would overlap the next broadcast is refused, and nothing is saved.
        [TestMethod]
        public void ChangingDurationThatCausesOverlapIsRejected()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                Genre genre = AddGenre(database, "Drama");
                Programme programme = AddProgramme(database, "Test Show", genre.GenreId);
                programme.DurationMinutes = 60;
                Programme next = AddProgramme(database, "News", genre.GenreId);
                next.DurationMinutes = 60;
                database.SaveChanges();
                ScheduleProgramme(database, programme); // 20:00 to 21:00

                Schedule first = database.Schedules.Single();
                database.Schedules.Add(new Schedule
                {
                    ChannelId = first.ChannelId,
                    ProgrammeId = next.ProgrammeId,
                    CreatedBy = first.CreatedBy,
                    BroadcastDate = first.BroadcastDate,
                    StartTime = new TimeSpan(21, 0, 0),
                    EndTime = new TimeSpan(22, 0, 0)
                });
                database.SaveChanges();

                ProgrammeService programmeService = new ProgrammeService(databaseOptions);
                Programme changes = new Programme { Title = "Test Show", GenreId = genre.GenreId, DurationMinutes = 90 };

                Assert.ThrowsExactly<ArgumentException>(() => programmeService
                    .UpdateAsync(programme.ProgrammeId, changes)
                    .GetAwaiter().GetResult());

                using TvScheduleContext check = new TvScheduleContext(databaseOptions);
                Assert.AreEqual(60, check.Programmes.Single(p => p.ProgrammeId == programme.ProgrammeId).DurationMinutes);
                Assert.AreEqual(new TimeSpan(21, 0, 0),
                    check.Schedules.Single(s => s.ProgrammeId == programme.ProgrammeId).EndTime);
            }
        }

        // A programme already in the schedule cannot join a series whose dates do not cover its broadcast.
        [TestMethod]
        public void JoiningASeriesThatDoesNotCoverTheBroadcastIsRejected()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                Genre genre = AddGenre(database, "Drama");
                Programme programme = AddProgramme(database, "Test Show", genre.GenreId);
                programme.DurationMinutes = 60;
                database.SaveChanges();
                ScheduleProgramme(database, programme);
                DateTime broadcastDate = database.Schedules.Single().BroadcastDate;

                Series ended = AddSeries(database, "Ended Series");
                ended.EndDate = broadcastDate.AddDays(-1);
                Series running = AddSeries(database, "Running Series");
                running.StartDate = broadcastDate;
                database.SaveChanges();

                ProgrammeService programmeService = new ProgrammeService(databaseOptions);

                Assert.ThrowsExactly<ArgumentException>(() => programmeService
                    .UpdateAsync(programme.ProgrammeId, new Programme
                    {
                        Title = "Test Show", GenreId = genre.GenreId, DurationMinutes = 60, SeriesId = ended.SeriesId
                    })
                    .GetAwaiter().GetResult());

                using (TvScheduleContext check = new TvScheduleContext(databaseOptions))
                {
                    Assert.IsNull(check.Programmes.Single(p => p.ProgrammeId == programme.ProgrammeId).SeriesId);
                }

                // A series that covers the broadcast date is fine
                Assert.IsTrue(programmeService
                    .UpdateAsync(programme.ProgrammeId, new Programme
                    {
                        Title = "Test Show", GenreId = genre.GenreId, DurationMinutes = 60, SeriesId = running.SeriesId
                    })
                    .GetAwaiter().GetResult());
            }
        }
    }
}