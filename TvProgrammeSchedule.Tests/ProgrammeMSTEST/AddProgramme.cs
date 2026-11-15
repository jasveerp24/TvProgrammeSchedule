using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests
{
    // =========================
    // ADD PROGRAMME TEST
    // =========================
    [TestClass]
    public class AddProgrammeTests : ProgrammeTestBase
    {
        // TC_APP_007
        // Test 1: Check that a programme can be added
        // with a genre and a series.
        [TestMethod]
        public void ProgrammeIsAddedWithGenreAndSeries()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                // Create a genre and a series.
                Genre genre = AddGenre(database, "Fantasy");
                Series series = AddSeries(database, "Harry Potter");

                ProgrammeService programmeService =
                    new ProgrammeService(databaseOptions);

                // Create a new programme.
                Programme newProgramme = new Programme
                {
                    Title = "Test Show",
                    AgeRating = "PG",
                    GenreId = genre.GenreId,
                    SeriesId = series.SeriesId,
                    SeasonNumber = 1,
                    EpisodeNumber = 1,
                    BroadcastDate = new DateTime(2026, 10, 10)
                };

                // Add the programme to the database.
                Programme added = programmeService.AddAsync(newProgramme)
                    .GetAwaiter().GetResult();

                // Find the programme using its ID.
                Programme? stored = programmeService
                    .GetByIdAsync(added.ProgrammeId)
                    .GetAwaiter().GetResult();

                // Check that the programme was saved correctly.
                Assert.IsNotNull(stored);
                Assert.AreEqual("Test Show", stored.Title);
                Assert.AreEqual(genre.GenreId, stored.GenreId);
                Assert.AreEqual(series.SeriesId, stored.SeriesId);
            }
        }
                [TestMethod]
        public void addProgrammeWithMissingTitle()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                Genre genre = AddGenre(database, "Drama");
                ProgrammeService programmeService = new ProgrammeService(databaseOptions);
                Programme programme = new Programme { Title = "", GenreId = genre.GenreId, BroadcastDate = DateTime.Today };

                ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() =>
                    programmeService.AddAsync(programme).GetAwaiter().GetResult());

                Assert.AreEqual("Title cannot be empty.", error.Message);
                Assert.AreEqual(0, programmeService.GetAllAsync().GetAwaiter().GetResult().Count);
            }
        }
    }
}