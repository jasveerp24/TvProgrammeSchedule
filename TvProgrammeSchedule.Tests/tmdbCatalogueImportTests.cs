using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.Api;
using TvProgrammeSchedule.Core.Services;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class tmdbCatalogueImportTests
{
    private static readonly DateOnly minimumDate = new DateOnly(2015, 1, 1);
    private static readonly DateOnly maximumDate = new DateOnly(2026, 11, 22);

    [TestMethod]
    public async Task importCreatesGenresSeriesAndProgrammesWithoutChangingManualRecords()
    {
        DbContextOptions<TvScheduleContext> options = createTestOptions();
        int manualProgrammeId;

        await using (TvScheduleContext database = new TvScheduleContext(options))
        {
            Genre existingGenre = new Genre { Name = "Drama" };
            database.Genres.Add(existingGenre);
            database.Programmes.Add(new Programme
            {
                Title = "Manual record",
                DurationMinutes = 60,
                Genre = existingGenre
            });
            Channel existingChannel = new Channel
            {
                Name = "Test Channel", ChannelNum = 12, Timezone = "UTC+4"
            };
            database.Channels.Add(existingChannel);
            database.ChannelGenres.Add(new ChannelGenre
            {
                Channel = existingChannel, Genre = existingGenre
            });
            await database.SaveChangesAsync();
            manualProgrammeId = database.Programmes.Single().ProgrammeId;
        }

        tmdbCatalogueImportService service = new tmdbCatalogueImportService(options);
        tmdbImportResult result = await service.importAsync(createSamplePreview(), minimumDate, maximumDate);

        Assert.AreEqual(2, result.importedMovies);
        Assert.AreEqual(1, result.importedSeries);
        Assert.AreEqual(2, result.importedEpisodes);
        Assert.AreEqual(1, result.createdGenres);

        await using TvScheduleContext verification = new TvScheduleContext(options);
        Assert.AreEqual(5, await verification.Programmes.CountAsync());
        Assert.AreEqual(1, await verification.SeriesList.CountAsync());
        Assert.AreEqual(2, await verification.Genres.CountAsync());
        Assert.AreEqual(1, await verification.ChannelGenres.CountAsync());
        Assert.AreEqual(12, (await verification.ChannelGenres
            .Include(link => link.Channel).SingleAsync()).Channel.ChannelNum);

        Programme manualRecord = await verification.Programmes.SingleAsync(
            programme => programme.ProgrammeId == manualProgrammeId);
        Assert.AreEqual("Manual record", manualRecord.Title);
        Assert.IsNull(manualRecord.ExternalId);

        Series importedSeries = await verification.SeriesList.SingleAsync();
        Assert.AreEqual("tmdb", importedSeries.ExternalSource);
        Assert.AreEqual(600, importedSeries.ExternalId);
        Assert.AreEqual(new DateTime(2019, 8, 1), importedSeries.OriginalFirstAirDate);
        Assert.IsNull(importedSeries.StartDate);
        Assert.IsNull(importedSeries.EndDate);

        List<Programme> episodes = await verification.Programmes
            .Where(programme => programme.SeriesId == importedSeries.SeriesId)
            .OrderBy(programme => programme.EpisodeNumber)
            .ToListAsync();
        Assert.AreEqual(2, episodes.Count);
        Assert.AreEqual(1, episodes[0].SeasonNumber);
        Assert.AreEqual(1, episodes[0].EpisodeNumber);
        Assert.AreEqual(new DateTime(2021, 1, 5), episodes[0].OriginalReleaseDate);
        Assert.AreEqual(42, episodes[0].DurationMinutes);
        Assert.IsTrue(episodes.All(programme => programme.GenreId > 0));
    }

    [TestMethod]
    public async Task repeatingImportSkipsExistingExternalRecords()
    {
        DbContextOptions<TvScheduleContext> options = createTestOptions();
        tmdbCatalogueImportService service = new tmdbCatalogueImportService(options);
        tmdbDatasetPreview preview = createSamplePreview();

        await service.importAsync(preview, minimumDate, maximumDate);
        tmdbImportResult secondResult = await service.importAsync(preview, minimumDate, maximumDate);

        Assert.AreEqual(0, secondResult.importedMovies);
        Assert.AreEqual(0, secondResult.importedSeries);
        Assert.AreEqual(0, secondResult.importedEpisodes);
        Assert.AreEqual(0, secondResult.createdGenres);
        Assert.AreEqual(2, secondResult.skippedMovies);
        Assert.AreEqual(2, secondResult.skippedEpisodes);
        Assert.AreEqual(0, secondResult.reusedSeries);
        Assert.AreEqual(1, secondResult.skippedSeries);

        await using TvScheduleContext verification = new TvScheduleContext(options);
        Assert.AreEqual(4, await verification.Programmes.CountAsync());
        Assert.AreEqual(1, await verification.SeriesList.CountAsync());
    }

    [TestMethod]
    public async Task invalidRuntimeAndDateAreSkippedWithoutInventingMetadata()
    {
        DbContextOptions<TvScheduleContext> options = createTestOptions();
        tmdbDatasetPreview preview = new tmdbDatasetPreview();
        preview.movies.Add(new tmdbMovieDetails
        {
            id = 30, title = "No duration", runtime = null, releaseDate = "2020-01-01",
            genres = new List<tmdbGenre> { new tmdbGenre { id = 18, name = "Drama" } }
        });
        preview.movies.Add(new tmdbMovieDetails
        {
            id = 31, title = "Out of range", runtime = 95, releaseDate = "2014-12-31",
            genres = new List<tmdbGenre> { new tmdbGenre { id = 18, name = "Drama" } }
        });

        tmdbCatalogueImportService service = new tmdbCatalogueImportService(options);
        tmdbImportResult result = await service.importAsync(preview, minimumDate, maximumDate);

        Assert.AreEqual(0, result.importedMovies);
        Assert.AreEqual(2, result.skippedMovies);
        Assert.AreEqual(0, result.createdGenres);

        await using TvScheduleContext verification = new TvScheduleContext(options);
        Assert.AreEqual(0, await verification.Programmes.CountAsync());
        Assert.AreEqual(0, await verification.Genres.CountAsync());
    }

    [TestMethod]
    public async Task noNewEpisodesDoesNotCreateAnEmptySeriesOrUnusedGenre()
    {
        DbContextOptions<TvScheduleContext> options = createTestOptions();
        await using (TvScheduleContext database = new TvScheduleContext(options))
        {
            Genre drama = new Genre { Name = "Drama" };
            Series originalSeries = new Series
            {
                SeriesName = "Original", ExternalSource = "tmdb", ExternalId = 777
            };
            database.Programmes.Add(new Programme
            {
                Title = "Already imported episode", Genre = drama, Series = originalSeries,
                SeasonNumber = 1, EpisodeNumber = 1, DurationMinutes = 42,
                ExternalSource = "tmdb", ExternalId = 888
            });
            await database.SaveChangesAsync();
        }

        tmdbDatasetPreview preview = new tmdbDatasetPreview();
        preview.series.Add(new tmdbSeriesPreview
        {
            series = new tmdbSeriesDetails
            {
                id = 999, name = "Different series", firstAirDate = "2020-01-01",
                genres = new List<tmdbGenre> { new tmdbGenre { id = 99, name = "New Genre" } }
            },
            episodes = new List<tmdbEpisode>
            {
                new tmdbEpisode
                {
                    id = 888, name = "Repeated ID", runtime = 42,
                    airDate = "2021-01-01", seasonNumber = 1, episodeNumber = 1
                }
            }
        });

        tmdbCatalogueImportService service = new tmdbCatalogueImportService(options);
        tmdbImportResult result = await service.importAsync(preview, minimumDate, maximumDate);

        Assert.AreEqual(0, result.importedSeries);
        Assert.AreEqual(0, result.importedEpisodes);
        Assert.AreEqual(0, result.createdGenres);
        Assert.AreEqual(1, result.skippedSeries);
        Assert.AreEqual(1, result.skippedEpisodes);

        await using TvScheduleContext verification = new TvScheduleContext(options);
        Assert.AreEqual(1, await verification.SeriesList.CountAsync());
        Assert.AreEqual(1, await verification.Genres.CountAsync());
        Assert.AreEqual(1, await verification.Programmes.CountAsync());
    }

    [TestMethod]
    public async Task programmeCatalogueReloadIncludesImportedTmdbMetadata()
    {
        DbContextOptions<TvScheduleContext> options = createTestOptions();
        ProgrammeService programmeService = new ProgrammeService(options);

        Assert.AreEqual(0, (await programmeService.GetAllAsync()).Count);

        tmdbDatasetPreview preview = createSamplePreview();
        preview.movies[0].voteAverage = 8.25m;
        preview.movies[0].voteCount = 100;
        preview.series[0].series.voteAverage = 7.50m;
        preview.series[0].series.voteCount = 80;
        preview.series[0].episodes[0].voteAverage = 9.10m;
        preview.series[0].episodes[0].voteCount = 40;

        tmdbCatalogueImportService importService = new tmdbCatalogueImportService(options);
        await importService.importAsync(preview, minimumDate, maximumDate);

        // External imports become visible to a loaded snapshot after an explicit refresh.
        Assert.AreEqual(0, (await programmeService.GetAllAsync()).Count);

        await programmeService.RefreshAsync();
        List<Programme> programmes = await programmeService.GetAllAsync();
        Assert.AreEqual(4, programmes.Count);

        Programme movie = programmes.Single(programme =>
            programme.ExternalId == 400 && programme.SeriesId == null);
        Programme episode = programmes.Single(programme =>
            programme.ExternalId == 400 && programme.SeriesId != null);

        Assert.AreEqual("tmdb", movie.ExternalSource);
        Assert.AreEqual(new DateTime(2021, 6, 10), movie.OriginalReleaseDate);
        Assert.AreEqual(8.25m, movie.AudienceRating);
        Assert.AreEqual(100, movie.VoteCount);
        Assert.AreEqual("Action", movie.Genre!.Name);

        Programme? cachedEpisode = await programmeService.GetByIdAsync(episode.ProgrammeId);
        Assert.IsNotNull(cachedEpisode);
        Assert.AreEqual("tmdb", cachedEpisode.ExternalSource);
        Assert.AreEqual(400, cachedEpisode.ExternalId);
        Assert.AreEqual(new DateTime(2021, 1, 5), cachedEpisode.OriginalReleaseDate);
        Assert.AreEqual(9.10m, cachedEpisode.AudienceRating);
        Assert.AreEqual(40, cachedEpisode.VoteCount);
        Assert.AreEqual(600, cachedEpisode.Series!.ExternalId);
        Assert.AreEqual(new DateTime(2019, 8, 1), cachedEpisode.Series.OriginalFirstAirDate);
        Assert.AreEqual(7.50m, cachedEpisode.Series.AudienceRating);
        Assert.AreEqual(80, cachedEpisode.Series.VoteCount);
    }

    [TestMethod]
    public async Task artworkUsesBackdropStillAndSafeFallbackWithoutRejectingTitles()
    {
        DbContextOptions<TvScheduleContext> options = createTestOptions();
        tmdbDatasetPreview preview = createSamplePreview();
        preview.movies[0].backdropPath = "/movie-backdrop.jpg";
        preview.movies[0].posterPath = "/movie-poster.jpg";
        preview.movies[1].backdropPath = "https://invalid.example/image.jpg";
        preview.movies[1].posterPath = "/movie-two.png";
        preview.series[0].series.backdropPath = "/series.jpg";
        preview.series[0].episodes[0].stillPath = "/episode.jpg";
        preview.series[0].episodes[1].stillPath = "/../invalid.jpg";

        tmdbImportResult result = await new tmdbCatalogueImportService(options)
            .importAsync(preview, minimumDate, maximumDate);
        Assert.AreEqual(2, result.importedMovies);
        Assert.AreEqual(2, result.importedEpisodes);
        await using TvScheduleContext database = new TvScheduleContext(options);
        Series parent = await database.SeriesList.SingleAsync();
        Assert.AreEqual("/series.jpg", parent.imagePath);
        Assert.AreEqual("tmdb", parent.imageSource);
        Assert.AreEqual((await database.Genres.SingleAsync(item => item.Name == "Drama")).GenreId, parent.primaryGenreId.GetValueOrDefault());
        List<Programme> programmes = await database.Programmes.ToListAsync();
        Assert.AreEqual("/movie-backdrop.jpg", programmes.Single(item => item.ExternalId == 400 && item.SeriesId == null).imagePath);
        Assert.AreEqual("/movie-two.png", programmes.Single(item => item.ExternalId == 401).imagePath);
        Assert.AreEqual("/episode.jpg", programmes.Single(item => item.ExternalId == 400 && item.SeriesId != null).imagePath);
        Assert.AreEqual("/series.jpg", programmes.Single(item => item.ExternalId == 602).imagePath);
        Assert.IsTrue(programmes.All(item => item.imageSource == "tmdb" && item.customImageId == null));
    }

    [TestMethod]
    public async Task absentAndInvalidArtworkDoesNotPreventImport()
    {
        DbContextOptions<TvScheduleContext> options = createTestOptions();
        tmdbDatasetPreview preview = createSamplePreview();
        preview.movies[0].backdropPath = "/../invalid.jpg";
        preview.series[0].series.posterPath = "bad";
        tmdbImportResult result = await new tmdbCatalogueImportService(options)
            .importAsync(preview, minimumDate, maximumDate);
        Assert.AreEqual(2, result.importedMovies);
        Assert.AreEqual(2, result.importedEpisodes);
        await using TvScheduleContext database = new TvScheduleContext(options);
        Assert.IsTrue((await database.Programmes.ToListAsync()).All(item => item.imageSource == null && item.imagePath == null));
        Assert.IsNull((await database.SeriesList.SingleAsync()).imagePath);
    }

    [TestMethod]
    public async Task reusedSeriesGetsMissingPrimaryGenreWithoutReplacingAnAssignedGenre()
    {
        var options = createTestOptions();
        var service = new tmdbCatalogueImportService(options);
        var preview = createSamplePreview();
        await service.importAsync(preview, minimumDate, maximumDate);
        await using (var database = new TvScheduleContext(options))
        {
            Series parent = await database.SeriesList.SingleAsync();
            parent.primaryGenreId = null;
            await database.SaveChangesAsync();
        }
        preview.series[0].episodes.Add(new tmdbEpisode
        {
            id = 603, name = "Episode three", runtime = 42, airDate = "2021-01-19", seasonNumber = 1, episodeNumber = 3
        });
        Assert.AreEqual(1, (await service.importAsync(preview, minimumDate, maximumDate)).reusedSeries);
        int assignedGenre;
        await using (var database = new TvScheduleContext(options))
        {
            Series parent = await database.SeriesList.SingleAsync();
            Assert.IsTrue(parent.primaryGenreId > 0);
            Genre action = await database.Genres.SingleAsync(genre => genre.Name == "Action");
            parent.primaryGenreId = action.GenreId;
            assignedGenre = action.GenreId;
            await database.SaveChangesAsync();
        }
        preview.series[0].episodes.Add(new tmdbEpisode
        {
            id = 604, name = "Episode four", runtime = 42, airDate = "2021-01-26", seasonNumber = 1, episodeNumber = 4
        });
        await service.importAsync(preview, minimumDate, maximumDate);
        await using var verification = new TvScheduleContext(options);
        Assert.AreEqual(assignedGenre, (await verification.SeriesList.SingleAsync()).primaryGenreId);
    }

    private static tmdbDatasetPreview createSamplePreview()
    {
        tmdbGenre action = new tmdbGenre { id = 28, name = "Action" };
        tmdbGenre drama = new tmdbGenre { id = 18, name = "Drama" };

        return new tmdbDatasetPreview
        {
            movies = new List<tmdbMovieDetails>
            {
                new tmdbMovieDetails
                {
                    id = 400, title = "Example action film", runtime = 120,
                    releaseDate = "2021-06-10", genres = new List<tmdbGenre> { action }
                },
                new tmdbMovieDetails
                {
                    id = 401, title = "Example drama film", runtime = 100,
                    releaseDate = "2020-05-03", genres = new List<tmdbGenre> { drama }
                }
            },
            series = new List<tmdbSeriesPreview>
            {
                new tmdbSeriesPreview
                {
                    series = new tmdbSeriesDetails
                    {
                        id = 600, name = "Example TV series", firstAirDate = "2019-08-01",
                        genres = new List<tmdbGenre> { drama }
                    },
                    episodes = new List<tmdbEpisode>
                    {
                        new tmdbEpisode
                        {
                            id = 400, name = "Pilot", runtime = 42,
                            airDate = "2021-01-05", seasonNumber = 1, episodeNumber = 1
                        },
                        new tmdbEpisode
                        {
                            id = 602, name = "Episode two", runtime = 44,
                            airDate = "2021-01-12", seasonNumber = 1, episodeNumber = 2
                        }
                    }
                }
            }
        };
    }

    private static DbContextOptions<TvScheduleContext> createTestOptions()
    {
        return new DbContextOptionsBuilder<TvScheduleContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
    }
}
