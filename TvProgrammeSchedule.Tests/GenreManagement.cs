
using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests
{
    [TestClass]
    public class genreSeriesTests
    {
        private DbContextOptions<TvScheduleContext> options = null!;
        private GenreService genreService = null!;
        private SeriesService seriesService = null!;

        [TestInitialize]
        public void setUp()
        {
            options = new DbContextOptionsBuilder<TvScheduleContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            genreService = new GenreService(options);
            seriesService = new SeriesService(options);
        }

        private void addProgramme(string title, int genreId, int? seriesId)
        {
            using (TvScheduleContext db = new TvScheduleContext(options))
            {
                Programme programme = new Programme();
                programme.Title = title;
                programme.GenreId = genreId;
                programme.SeriesId = seriesId;
                programme.BroadcastDate = DateTime.Today;

                db.Programmes.Add(programme);
                db.SaveChanges();
            }
        }

        [TestMethod]
        public void genreUsedByProgrammesCannotBeDeleted()
        {
            Genre drama = genreService.AddAsync("Drama", null)
                .GetAwaiter().GetResult();

            addProgramme("Crime Story", drama.GenreId, null);

            Assert.ThrowsExactly<ArgumentException>(() =>
                genreService.DeleteAsync(drama.GenreId).GetAwaiter().GetResult());

            // The genre should still exist.
            Assert.IsNotNull(genreService.GetByIdAsync(drama.GenreId)
                .GetAwaiter().GetResult());
        }

        [TestMethod]
        public void seriesWithEpisodesCannotBeDeleted()
        {
            Genre fantasy = genreService.AddAsync("Fantasy", null)
                .GetAwaiter().GetResult();

            Series series = new Series();
            series.SeriesName = "Wizards";
            series.Status = true;

            Series wizards = seriesService.AddAsync(series)
                .GetAwaiter().GetResult();

            addProgramme("Wizards E1", fantasy.GenreId, wizards.SeriesId);

            Assert.ThrowsExactly<ArgumentException>(() =>
                seriesService.DeleteAsync(wizards.SeriesId).GetAwaiter().GetResult());

            // The series should still exist.
            Assert.IsNotNull(seriesService.GetByIdAsync(wizards.SeriesId)
                .GetAwaiter().GetResult());
        }

        [TestMethod]
        public void emptySeriesNameIsRejected()
        {
            Series series = new Series();
            series.SeriesName = "";
            series.Status = true;

            ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() =>
                seriesService.AddAsync(series).GetAwaiter().GetResult());

            Assert.AreEqual("Series name cannot be empty.", error.Message);
        }
    }
}
