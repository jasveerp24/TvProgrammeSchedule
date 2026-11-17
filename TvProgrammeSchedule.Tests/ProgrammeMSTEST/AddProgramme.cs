using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests
{
    [TestClass]
    public class AddProgrammeTests : ProgrammeTestBase
    {
        // Check that a programme can be added
        // with a genre and a series.
        [TestMethod]
        public async Task ProgrammeIsAddedWithGenreAndSeries()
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
                Programme added = await programmeService.AddAsync(newProgramme);

                // Find the programme using its ID.
                Programme? stored = await programmeService.GetByIdAsync(added.ProgrammeId);

                // Check that the programme was saved correctly.
                Assert.IsNotNull(stored);
                Assert.AreEqual("Test Show", stored.Title);
                Assert.AreEqual(genre.GenreId, stored.GenreId);
                Assert.AreEqual(series.SeriesId, stored.SeriesId);
            }
        }

        [TestMethod]
        public async Task addProgrammeWithMissingTitle()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                Genre genre = AddGenre(database, "Drama");
                ProgrammeService programmeService = new ProgrammeService(databaseOptions);
                Programme programme = new Programme { Title = "", GenreId = genre.GenreId, BroadcastDate = DateTime.Today };

                ArgumentException error = await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
                    programmeService.AddAsync(programme));

                Assert.AreEqual("Title cannot be empty.", error.Message);
                Assert.AreEqual(0, (await programmeService.GetAllAsync()).Count);
            }
        }
    }
}