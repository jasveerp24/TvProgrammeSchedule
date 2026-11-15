using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests
{
    // =========================
    // LIST SERIES EPISODES
    // =========================
    [TestClass]
    public class SeriesEpisodeTests : ProgrammeTestBase
    {
        // Test 7: Check that episodes are displayed
        // in the correct season and episode order.
        [TestMethod]
        public void SeriesEpisodesAreListedInOrder()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                // Create a genre and a series.
                Genre genre = AddGenre(database, "Fantasy");
                Series series = AddSeries(database, "Harry Potter");

                // Add episodes in the wrong order on purpose.
                database.Programmes.Add(new Programme
                {
                    Title = "S2 E1",
                    GenreId = genre.GenreId,
                    SeriesId = series.SeriesId,
                    SeasonNumber = 2,
                    EpisodeNumber = 1,
                    BroadcastDate = DateTime.Today
                });

                database.Programmes.Add(new Programme
                {
                    Title = "S1 E2",
                    GenreId = genre.GenreId,
                    SeriesId = series.SeriesId,
                    SeasonNumber = 1,
                    EpisodeNumber = 2,
                    BroadcastDate = DateTime.Today
                });

                database.Programmes.Add(new Programme
                {
                    Title = "S1 E1",
                    GenreId = genre.GenreId,
                    SeriesId = series.SeriesId,
                    SeasonNumber = 1,
                    EpisodeNumber = 1,
                    BroadcastDate = DateTime.Today
                });

                // Save all three episodes.
                database.SaveChanges();

                ProgrammeService programmeService =
                    new ProgrammeService(databaseOptions);

                // Get all episodes belonging to this series.
                List<Programme> episodes = programmeService
                    .GetBySeriesAsync(series.SeriesId)
                    .GetAwaiter().GetResult();

                // Check that all three episodes were found.
                Assert.AreEqual(3, episodes.Count);

                // Check that the episodes are in the correct order.
                Assert.AreEqual("S1 E1", episodes[0].Title);
                Assert.AreEqual("S1 E2", episodes[1].Title);
                Assert.AreEqual("S2 E1", episodes[2].Title);
            }
        }
                [TestMethod]
        public void addEpisodeToNonExistingSeries()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                Genre genre = AddGenre(database, "Fantasy");
                ProgrammeService programmeService = new ProgrammeService(databaseOptions);
                Programme episode = new Programme
                {
                    Title = "Lost Episode",
                    GenreId = genre.GenreId,
                    SeriesId = 999,
                    SeasonNumber = 1,
                    EpisodeNumber = 1,
                    BroadcastDate = DateTime.Today
                };

                ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() =>
                    programmeService.AddAsync(episode).GetAwaiter().GetResult());

                Assert.AreEqual("Series not found.", error.Message);
            }
        }
    }
}