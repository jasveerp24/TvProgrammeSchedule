using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.DataStructures;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class externalCatalogueMetadataTests
{
    [TestMethod]
    public void avlTreeRetainsExternalMetadataInCopies()
    {
        ProgrammeAvlTree programmeTree = new ProgrammeAvlTree();
        Programme importedProgramme = new Programme
        {
            ProgrammeId = 12,
            Title = "Imported episode",
            GenreId = 1,
            SeriesId = 4,
            SeasonNumber = 1,
            EpisodeNumber = 2,
            DurationMinutes = 48,
            ExternalSource = "tmdb",
            ExternalId = 321,
            OriginalReleaseDate = new DateTime(2020, 2, 3),
            Series = new Series
            {
                SeriesId = 4,
                SeriesName = "Imported series",
                StartDate = new DateTime(2026, 11, 1),
                EndDate = new DateTime(2027, 11, 1),
                ExternalSource = "tmdb",
                ExternalId = 123,
                OriginalFirstAirDate = new DateTime(2019, 1, 1)
            }
        };

        Assert.IsTrue(programmeTree.InsertProgramme(importedProgramme));
        importedProgramme.ExternalId = 999;

        Programme? stored = programmeTree.SearchProgramme(12);
        Assert.IsNotNull(stored);
        Assert.AreEqual("tmdb", stored.ExternalSource);
        Assert.AreEqual(321, stored.ExternalId);
        Assert.AreEqual(new DateTime(2020, 2, 3), stored.OriginalReleaseDate);
        Assert.AreEqual(123, stored.Series!.ExternalId);
        Assert.AreEqual(new DateTime(2019, 1, 1), stored.Series.OriginalFirstAirDate);
    }

    [TestMethod]
    public async Task manualProgrammeUpdatePreservesImportedIdentityAndReleaseDate()
    {
        DbContextOptions<TvScheduleContext> databaseOptions = createTestOptions();

        await using (TvScheduleContext database = new TvScheduleContext(databaseOptions))
        {
            Genre genre = new Genre { Name = "Drama" };
            database.Genres.Add(genre);
            await database.SaveChangesAsync();
            database.Programmes.Add(new Programme
            {
                Title = "Original title",
                GenreId = genre.GenreId,
                DurationMinutes = 60,
                ExternalSource = "tmdb",
                ExternalId = 222,
                OriginalReleaseDate = new DateTime(2021, 5, 6)
            });
            await database.SaveChangesAsync();
        }

        ProgrammeService programmeService = new ProgrammeService(databaseOptions);
        Programme initial = (await programmeService.GetAllAsync()).Single();
        bool changed = await programmeService.UpdateAsync(initial.ProgrammeId, new Programme
        {
            Title = "Updated title",
            GenreId = initial.GenreId,
            DurationMinutes = 75
        });

        Assert.IsTrue(changed);
        Programme? updated = await programmeService.GetByIdAsync(initial.ProgrammeId);
        Assert.IsNotNull(updated);
        Assert.AreEqual("Updated title", updated.Title);
        Assert.AreEqual(75, updated.DurationMinutes);
        Assert.AreEqual("tmdb", updated.ExternalSource);
        Assert.AreEqual(222, updated.ExternalId);
        Assert.AreEqual(new DateTime(2021, 5, 6), updated.OriginalReleaseDate);
    }

    [TestMethod]
    public async Task manualSeriesUpdateKeepsPremiereDateSeparateFromLicenceWindow()
    {
        DbContextOptions<TvScheduleContext> databaseOptions = createTestOptions();
        int seriesId;

        await using (TvScheduleContext database = new TvScheduleContext(databaseOptions))
        {
            Series series = new Series
            {
                SeriesName = "Original series",
                StartDate = new DateTime(2026, 11, 1),
                EndDate = new DateTime(2027, 11, 1),
                ExternalSource = "tmdb",
                ExternalId = 333,
                OriginalFirstAirDate = new DateTime(2018, 10, 1)
            };
            database.SeriesList.Add(series);
            await database.SaveChangesAsync();
            seriesId = series.SeriesId;
        }

        SeriesService seriesService = new SeriesService(databaseOptions);
        bool changed = await seriesService.UpdateAsync(seriesId, new Series
        {
            SeriesName = "Updated series",
            StartDate = new DateTime(2026, 12, 1),
            EndDate = new DateTime(2028, 1, 1)
        });

        Assert.IsTrue(changed);
        Series? stored = await seriesService.GetByIdAsync(seriesId);
        Assert.IsNotNull(stored);
        Assert.AreEqual("Updated series", stored.SeriesName);
        Assert.AreEqual(new DateTime(2026, 12, 1), stored.StartDate);
        Assert.AreEqual(new DateTime(2018, 10, 1), stored.OriginalFirstAirDate);
        Assert.AreEqual(333, stored.ExternalId);
    }

    private static DbContextOptions<TvScheduleContext> createTestOptions()
    {
        return new DbContextOptionsBuilder<TvScheduleContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
    }
}
