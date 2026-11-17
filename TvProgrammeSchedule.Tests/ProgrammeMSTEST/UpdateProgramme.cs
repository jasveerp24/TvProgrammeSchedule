using System;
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
                    AgeRating = "15",
                    GenreId = genre.GenreId,
                    BroadcastDate = DateTime.Today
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
                Assert.AreEqual("15", stored.AgeRating);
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
                    BroadcastDate = DateTime.Today
                };

                // Try to update a programme with an ID that does not exist.
                bool updated = programmeService
                    .UpdateAsync(9999, changes)
                    .GetAwaiter().GetResult();

                // The update should fail and return false.
                Assert.IsFalse(updated);
            }
        }
                
        
            
    }
}