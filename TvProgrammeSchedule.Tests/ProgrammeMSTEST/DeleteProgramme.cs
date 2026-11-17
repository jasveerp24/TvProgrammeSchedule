using System;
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
        public void ProgrammeIsDeleted()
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
                bool deleted = programmeService
                    .DeleteAsync(programme.ProgrammeId)
                    .GetAwaiter().GetResult();

                // Check if the programme still exists.
                Programme? stored = programmeService
                    .GetByIdAsync(programme.ProgrammeId)
                    .GetAwaiter().GetResult();

                // The programme should be deleted.
                Assert.IsTrue(deleted);
                Assert.IsNull(stored);
            }
        }

        
        [TestMethod]
        public void ScheduledProgrammeCannotBeDeleted()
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
                Assert.ThrowsExactly<ArgumentException>(
                    () => programmeService
                        .DeleteAsync(programme.ProgrammeId)
                        .GetAwaiter().GetResult());
            }
        }
                [TestMethod]
        public void deleteNonExistingProgramme()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                ProgrammeService programmeService = new ProgrammeService(databaseOptions);

                bool deleted = programmeService.DeleteAsync(999).GetAwaiter().GetResult();

                Assert.IsFalse(deleted);
            }
        }
    }
}