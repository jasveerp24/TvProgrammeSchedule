using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests
{
    [TestClass]
    public class ProgrammeFilteringTests
    {
        private DbContextOptions<TvScheduleContext> databaseOptions = null!;

        // Creates a temporary database for testing
        private TvScheduleContext CreateTestDatabase()
        {
            databaseOptions = new DbContextOptionsBuilder<TvScheduleContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            return new TvScheduleContext(databaseOptions);
        }

        // Adds a genre to the database
        private Genre AddGenre(TvScheduleContext database, string genreName)
        {
            Genre genre = new Genre();

            genre.Name = genreName;

            database.Genres.Add(genre);
            database.SaveChanges();

            return genre;
        }

        // Adds a series to the database
        private Series AddSeries(TvScheduleContext database, string seriesName)
        {
            Series series = new Series();

            series.SeriesName = seriesName;
            series.Status = true;

            database.SeriesList.Add(series);
            database.SaveChanges();

            return series;
        }

        // Adds a normal programme to the database
        private void AddProgramme(TvScheduleContext database, string title, int genreId)
        {
            Programme programme = new Programme();

            programme.Title = title;
            programme.GenreId = genreId;
            programme.BroadcastDate = DateTime.Today;

            database.Programmes.Add(programme);
            database.SaveChanges();
        }

        // Adds an episode belonging to a particular series
        private void AddEpisode(TvScheduleContext database, string title, int genreId, int seriesId)
        {
            Programme episode = new Programme();

            episode.Title = title;
            episode.GenreId = genreId;
            episode.SeriesId = seriesId;
            episode.BroadcastDate = DateTime.Today;

            database.Programmes.Add(episode);
            database.SaveChanges();
        }

        // Test 1: Checks that filtering by genre only returns programmes from that genre
        // TC_APP_009
        [TestMethod]
        public void GenreFilterShowsOnlyThatGenre()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                // Create two genres
                Genre drama = AddGenre(database, "Drama");
                Genre comedy = AddGenre(database, "Comedy");

                // Add programmes to each genre
                AddProgramme(database, "Crime Story", drama.GenreId);
                AddProgramme(database, "Hospital Life", drama.GenreId);
                AddProgramme(database, "Funny Friends", comedy.GenreId);

                // Create the programme service
                ProgrammeService programmeService = new ProgrammeService(databaseOptions);

                // Get programmes belonging to the Drama genre
                List<Programme> results = programmeService
                    .GetByGenreAsync(drama.GenreId)
                    .GetAwaiter().GetResult();

                // Check that only two programmes were returned
                Assert.AreEqual(2, results.Count);

                // Check that every returned programme belongs to Drama
                foreach (Programme programme in results)
                {
                    Assert.AreEqual(drama.GenreId, programme.GenreId);
                }
            }
        }

        // Test 2: Checks that an empty list is returned when a genre has no programmes
        [TestMethod]
        public void GenreWithNoProgrammesReturnsEmptyList()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                // Create two genres
                Genre drama = AddGenre(database, "Drama");
                Genre horror = AddGenre(database, "Horror");

                // Only add a programme to Drama
                AddProgramme(database, "Crime Story", drama.GenreId);

                // Create the programme service
                ProgrammeService programmeService = new ProgrammeService(databaseOptions);

                // Try to get programmes belonging to Horror
                List<Programme> results = programmeService
                    .GetByGenreAsync(horror.GenreId)
                    .GetAwaiter().GetResult();

                // Check that no programmes were returned
                Assert.AreEqual(0, results.Count);
            }
        }

        // Test 3: Checks that filtering by series only returns episodes from that series
        [TestMethod]
        public void SeriesFilterShowsOnlyThatSeries()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                // Create a genre
                Genre fantasy = AddGenre(database, "Fantasy");

                // Create two different series
                Series wizards = AddSeries(database, "Wizards");
                Series dragons = AddSeries(database, "Dragons");

                // Add episodes to the Wizards series
                AddEpisode(database, "Wizards E1", fantasy.GenreId, wizards.SeriesId);
                AddEpisode(database, "Wizards E2", fantasy.GenreId, wizards.SeriesId);

                // Add an episode to the Dragons series
                AddEpisode(database, "Dragons E1", fantasy.GenreId, dragons.SeriesId);

                // Create the programme service
                ProgrammeService programmeService = new ProgrammeService(databaseOptions);

                // Get episodes belonging to the Wizards series
                List<Programme> results = programmeService
                    .GetBySeriesAsync(wizards.SeriesId)
                    .GetAwaiter().GetResult();

                // Check that two episodes were returned
                Assert.AreEqual(2, results.Count);

                // Check that every episode belongs to Wizards
                foreach (Programme episode in results)
                {
                    Assert.AreEqual(wizards.SeriesId, episode.SeriesId);
                }
            }
        }
                [TestMethod]
        public void filterProgrammeWithNoMatchingResults()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                Genre fantasy = AddGenre(database, "Fantasy");
                Series wizards = AddSeries(database, "Wizards");
                Series emptySeries = AddSeries(database, "Coming Soon");

                AddEpisode(database, "Wizards E1", fantasy.GenreId, wizards.SeriesId);

                ProgrammeService programmeService = new ProgrammeService(databaseOptions);
                List<Programme> results = programmeService.GetBySeriesAsync(emptySeries.SeriesId).GetAwaiter().GetResult();

                Assert.AreEqual(0, results.Count);
            }
        }
    }
}