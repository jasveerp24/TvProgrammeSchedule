using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests
{
    [TestClass]
    public class DeleteProgrammeTests : ProgrammeTestBase
    {
        // Check that an existing programme can be deleted.
        [TestMethod]
        public async Task ProgrammeIsDeleted()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                // Create a genre and a programme.
                Genre genre = AddGenre(database, "Drama");

                Programme programme = AddProgramme(
                    database, "Test Show", genre.GenreId);

                ProgrammeService programmeService =
                    new ProgrammeService(databaseOptions);

                // Delete the programme.
                bool deleted = await programmeService.DeleteAsync(programme.ProgrammeId);

                // Check if the programme still exists.
                Programme? stored = await programmeService.GetByIdAsync(programme.ProgrammeId);

                // The programme should be deleted.
                Assert.IsTrue(deleted);
                Assert.IsNull(stored);
            }
        }

        [TestMethod]
        public async Task ScheduledProgrammeCannotBeDeleted()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                // Create a genre and a programme.
                Genre genre = AddGenre(database, "Drama");

                Programme programme = AddProgramme(
                    database, "Test Show", genre.GenreId);

                // Add the programme to the schedule.
                ScheduleProgramme(database, programme);

                ProgrammeService programmeService =
                    new ProgrammeService(databaseOptions);

                // Try to delete the scheduled programme.
                // The system should return an error.
                await Assert.ThrowsExactlyAsync<ArgumentException>(
                    () => programmeService.DeleteAsync(programme.ProgrammeId));
            }
        }

        [TestMethod]
        public async Task deleteNonExistingProgramme()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ProgrammeService programmeService = new ProgrammeService(databaseOptions);

                bool deleted = await programmeService.DeleteAsync(999);

                Assert.IsFalse(deleted);
            }
        }
    }
}