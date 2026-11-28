using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.Api;
using TvProgrammeSchedule.Core.Services;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class tmdbCatalogueSetupTests
{
    [TestMethod]
    public async Task installsOnlyMissingRecordsAndPreservesExistingEdits()
    {
        DbContextOptions<TvScheduleContext> options = createOptions();
        await using (TvScheduleContext database = new TvScheduleContext(options))
        {
            Genre genre = new Genre { Name = "Drama" };
            Series parent = new Series { SeriesName = "Edited series", ExternalSource = "tmdb", ExternalId = 600 };
            database.Programmes.AddRange(
                new Programme { Title = "Edited movie", DurationMinutes = 81, Genre = genre, ExternalSource = "tmdb", ExternalId = 400 },
                new Programme { Title = "Existing episode", DurationMinutes = 42, Genre = genre, Series = parent,
                    SeasonNumber = 1, EpisodeNumber = 1, ExternalSource = "tmdb", ExternalId = 400 },
                new Programme { Title = "Manual movie", DurationMinutes = 60, Genre = genre });
            await database.SaveChangesAsync();
        }

        tmdbCatalogueSetupService service = new tmdbCatalogueSetupService(options);
        tmdbDatasetManifest manifest = createManifest();
        tmdbSeedPlan plan = await service.getPlanAsync(manifest);
        Assert.IsFalse(plan.alreadyInstalled);
        Assert.AreEqual(1, plan.missingMovies);
        Assert.AreEqual(0, plan.missingSeries);
        Assert.AreEqual(1, plan.missingEpisodes);

        tmdbSeedResult result = await service.installAsync(manifest, (missing, cancellationToken) =>
        {
            CollectionAssert.AreEqual(new[] { 401 }, missing.movieIds);
            Assert.AreEqual(602, missing.series.Single().episodes.Single().episodeId);
            return createPreviewAsync(missing, cancellationToken);
        });
        Assert.AreEqual(1, result.imported.importedMovies);
        Assert.AreEqual(0, result.imported.importedSeries);
        Assert.AreEqual(1, result.imported.importedEpisodes);

        await using TvScheduleContext verification = new TvScheduleContext(options);
        Assert.AreEqual(5, await verification.Programmes.CountAsync());
        Assert.AreEqual("Edited movie", (await verification.Programmes.SingleAsync(programme =>
            programme.ExternalId == 400 && programme.SeriesId == null)).Title);
        Assert.AreEqual("Edited series", (await verification.SeriesList.SingleAsync()).SeriesName);
        seedHistory history = await verification.seedHistoryRecords.SingleAsync();
        Assert.AreEqual(2, history.movieCount);
        Assert.AreEqual(1, history.seriesCount);
        Assert.AreEqual(2, history.episodeCount);
        Assert.AreEqual(1, history.addedMovies);
        Assert.AreEqual(0, history.addedSeries);
        Assert.AreEqual(1, history.addedEpisodes);
        Assert.AreEqual(64, history.manifestHash.Length);
    }

    [TestMethod]
    public async Task completedVersionSkipsApiEvenWhenManifestOrderChanges()
    {
        DbContextOptions<TvScheduleContext> options = createOptions();
        tmdbCatalogueSetupService service = new tmdbCatalogueSetupService(options);
        tmdbDatasetManifest manifest = createManifest();
        await service.installAsync(manifest, createPreviewAsync);
        manifest.movieIds.Reverse();
        manifest.series[0].episodes.Reverse();
        tmdbSeedResult second = await service.installAsync(manifest, rejectRetrieval);
        Assert.IsTrue(second.alreadyInstalled);
        Assert.IsTrue((await service.getPlanAsync(manifest)).alreadyInstalled);
        await using TvScheduleContext database = new TvScheduleContext(options);
        Assert.AreEqual(4, await database.Programmes.CountAsync());
        Assert.AreEqual(1, await database.seedHistoryRecords.CountAsync());
    }

    [TestMethod]
    public async Task changedIdsCannotReuseAnInstalledVersion()
    {
        DbContextOptions<TvScheduleContext> options = createOptions();
        tmdbCatalogueSetupService service = new tmdbCatalogueSetupService(options);
        tmdbDatasetManifest manifest = createManifest();
        await service.installAsync(manifest, createPreviewAsync);
        manifest.movieIds[0] = 900;
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () =>
            await service.installAsync(manifest, rejectRetrieval));
        await using TvScheduleContext database = new TvScheduleContext(options);
        Assert.AreEqual(1, await database.seedHistoryRecords.CountAsync());
        Assert.AreEqual(4, await database.Programmes.CountAsync());
    }

    [TestMethod]
    public async Task newVersionAddsOnlyNewIdentities()
    {
        DbContextOptions<TvScheduleContext> options = createOptions();
        tmdbCatalogueSetupService service = new tmdbCatalogueSetupService(options);
        tmdbDatasetManifest manifest = createManifest();
        await service.installAsync(manifest, createPreviewAsync);
        manifest.datasetVersion = "channelguru-v2";
        manifest.movieIds.Add(500);
        manifest.series[0].episodes.Add(new tmdbManifestEpisode { episodeId = 603, seasonNumber = 1, episodeNumber = 3 });
        tmdbSeedResult result = await service.installAsync(manifest, createPreviewAsync);
        Assert.AreEqual(1, result.imported.importedMovies);
        Assert.AreEqual(0, result.imported.importedSeries);
        Assert.AreEqual(1, result.imported.importedEpisodes);
        await using TvScheduleContext database = new TvScheduleContext(options);
        Assert.AreEqual(6, await database.Programmes.CountAsync());
        Assert.AreEqual(2, await database.seedHistoryRecords.CountAsync());
    }

    [TestMethod]
    public async Task fullyExistingCatalogueCanBeRegisteredWithoutApi()
    {
        DbContextOptions<TvScheduleContext> options = createOptions();
        tmdbDatasetManifest manifest = createManifest();
        tmdbCatalogueImportService legacy = new tmdbCatalogueImportService(options);
        await legacy.importAsync(await createPreviewAsync(manifest, CancellationToken.None),
            new DateOnly(2015, 1, 1), new DateOnly(2026, 11, 22));
        tmdbCatalogueSetupService service = new tmdbCatalogueSetupService(options);
        tmdbSeedPlan plan = await service.getPlanAsync(manifest);
        Assert.IsFalse(plan.alreadyInstalled);
        Assert.AreEqual(0, plan.missingMovies);
        Assert.AreEqual(0, plan.missingEpisodes);
        tmdbSeedResult result = await service.installAsync(manifest, rejectRetrieval);
        Assert.IsFalse(result.alreadyInstalled);
        await using TvScheduleContext database = new TvScheduleContext(options);
        Assert.AreEqual(4, await database.Programmes.CountAsync());
        Assert.AreEqual(0, (await database.seedHistoryRecords.SingleAsync()).addedMovies);
    }

    [TestMethod]
    public async Task mismatchedOrInvalidPreviewDoesNotRecordCompletion()
    {
        DbContextOptions<TvScheduleContext> options = createOptions();
        tmdbCatalogueSetupService service = new tmdbCatalogueSetupService(options);
        tmdbDatasetManifest manifest = createManifest();
        await Assert.ThrowsExactlyAsync<InvalidDataException>(async () =>
            await service.installAsync(manifest, async (missing, cancellationToken) =>
            {
                tmdbDatasetPreview preview = await createPreviewAsync(missing, cancellationToken);
                preview.movies.RemoveAt(0);
                return preview;
            }));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(async () =>
            await service.installAsync(manifest, async (missing, cancellationToken) =>
            {
                tmdbDatasetPreview preview = await createPreviewAsync(missing, cancellationToken);
                preview.movies[0].runtime = null;
                return preview;
            }));
        await using TvScheduleContext database = new TvScheduleContext(options);
        Assert.AreEqual(0, await database.seedHistoryRecords.CountAsync());
        Assert.AreEqual(0, await database.Programmes.CountAsync());
    }

    [TestMethod]
    public async Task occupiedEpisodePositionPreventsImportBeforeApi()
    {
        DbContextOptions<TvScheduleContext> options = createOptions();
        await using (TvScheduleContext database = new TvScheduleContext(options))
        {
            database.Programmes.Add(new Programme
            {
                Title = "Manually entered episode", DurationMinutes = 45, Genre = new Genre { Name = "Drama" },
                Series = new Series { SeriesName = "Existing series", ExternalSource = "tmdb", ExternalId = 600 },
                SeasonNumber = 1, EpisodeNumber = 1
            });
            await database.SaveChangesAsync();
        }
        tmdbCatalogueSetupService service = new tmdbCatalogueSetupService(options);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () =>
            await service.installAsync(createManifest(), rejectRetrieval));
        await using TvScheduleContext verification = new TvScheduleContext(options);
        Assert.AreEqual(1, await verification.Programmes.CountAsync());
        Assert.AreEqual(0, await verification.seedHistoryRecords.CountAsync());
    }

    [TestMethod]
    public async Task completedVersionDoesNotRestoreDeliberatelyDeletedRecords()
    {
        DbContextOptions<TvScheduleContext> options = createOptions();
        tmdbCatalogueSetupService service = new tmdbCatalogueSetupService(options);
        tmdbDatasetManifest manifest = createManifest();
        await service.installAsync(manifest, createPreviewAsync);
        await using (TvScheduleContext database = new TvScheduleContext(options))
        {
            Programme movie = await database.Programmes.SingleAsync(programme =>
                programme.ExternalId == 400 && programme.SeriesId == null);
            database.Programmes.Remove(movie);
            await database.SaveChangesAsync();
        }
        Assert.IsTrue((await service.installAsync(manifest, rejectRetrieval)).alreadyInstalled);
        await using TvScheduleContext verification = new TvScheduleContext(options);
        Assert.AreEqual(3, await verification.Programmes.CountAsync());
        Assert.AreEqual(1, await verification.seedHistoryRecords.CountAsync());
    }

    private static Task<tmdbDatasetPreview> rejectRetrieval(tmdbDatasetManifest manifest, CancellationToken cancellationToken)
    {
        throw new AssertFailedException("This operation should not contact TMDB.");
    }

    private static DbContextOptions<TvScheduleContext> createOptions()
    {
        return new DbContextOptionsBuilder<TvScheduleContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
    }

    private static tmdbDatasetManifest createManifest()
    {
        return new tmdbDatasetManifest
        {
            datasetVersion = "channelguru-v1",
            minimumDate = "2015-01-01",
            maximumDate = "2026-11-22",
            movieIds = new List<int> { 400, 401 },
            series = new List<tmdbManifestSeries>
            {
                new tmdbManifestSeries
                {
                    seriesId = 600,
                    episodes = new List<tmdbManifestEpisode>
                    {
                        new tmdbManifestEpisode { episodeId = 400, seasonNumber = 1, episodeNumber = 1 },
                        new tmdbManifestEpisode { episodeId = 602, seasonNumber = 1, episodeNumber = 2 }
                    }
                }
            }
        };
    }

    private static Task<tmdbDatasetPreview> createPreviewAsync(tmdbDatasetManifest manifest, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        tmdbDatasetPreview preview = new tmdbDatasetPreview();
        foreach (int movieId in manifest.movieIds)
        {
            preview.movies.Add(new tmdbMovieDetails
            {
                id = movieId, title = $"Movie {movieId}", runtime = 90, releaseDate = "2020-01-01",
                genres = new List<tmdbGenre> { new tmdbGenre { id = 18, name = "Drama" } }
            });
        }
        foreach (tmdbManifestSeries series in manifest.series)
        {
            tmdbSeriesPreview selected = new tmdbSeriesPreview
            {
                series = new tmdbSeriesDetails
                {
                    id = series.seriesId, name = "Example series", firstAirDate = "2019-01-01",
                    genres = new List<tmdbGenre> { new tmdbGenre { id = 18, name = "Drama" } }
                }
            };
            foreach (tmdbManifestEpisode episode in series.episodes)
            {
                selected.episodes.Add(new tmdbEpisode
                {
                    id = episode.episodeId, name = "Example episode", runtime = 42, airDate = "2021-01-01",
                    seasonNumber = episode.seasonNumber, episodeNumber = episode.episodeNumber
                });
            }
            preview.series.Add(selected);
        }
        return Task.FromResult(preview);
    }
}
