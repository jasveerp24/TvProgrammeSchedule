using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.Api;
using TvProgrammeSchedule.Core.Services;
using TvProgrammeSchedule.Core.DataStructures;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class tmdbAudienceRatingTests
{
    [TestMethod]
    public void normalizesScoresAndAllowsUnratedProgrammes()
    {
        Assert.AreEqual(8.13m, tmdbAudienceRating.normalize(8.125m, 5).rating);
        Assert.AreEqual(5, tmdbAudienceRating.normalize(8.125m, 5).votes);
        Assert.IsNull(tmdbAudienceRating.normalize(0, 0).rating);
        Assert.AreEqual(0, tmdbAudienceRating.normalize(0, 0).votes);
        Assert.IsNull(tmdbAudienceRating.normalize(10.01m, 1).rating);
        Assert.IsNull(tmdbAudienceRating.normalize(7, -1).votes);
        Assert.IsNull(tmdbAudienceRating.normalize(7, null).rating);
        Assert.AreEqual(0m, tmdbAudienceRating.normalize(0, 1).rating);
        Assert.AreEqual(10m, tmdbAudienceRating.normalize(10, 1).rating);
    }

    [TestMethod]
    public async Task importStoresRatingsForMoviesSeriesAndEpisodes()
    {
        var options = createOptions();
        var genre = new tmdbGenre { id = 18, name = "Drama" };
        var preview = new tmdbDatasetPreview();
        preview.movies.Add(new tmdbMovieDetails
        {
            id = 10, title = "Movie", runtime = 95, releaseDate = "2020-01-01",
            genres = new() { genre }, voteAverage = 8.125m, voteCount = 100
        });
        preview.series.Add(new tmdbSeriesPreview
        {
            series = new tmdbSeriesDetails
            {
                id = 20, name = "Series", firstAirDate = "2020-01-01", genres = new() { genre },
                voteAverage = 7.5m, voteCount = 10
            },
            episodes = new()
            {
                new tmdbEpisode
                {
                    id = 30, name = "Episode", runtime = 40, airDate = "2020-01-02",
                    seasonNumber = 1, episodeNumber = 1, voteAverage = 0, voteCount = 0
                }
            }
        });
        await new tmdbCatalogueImportService(options).importAsync(preview, new DateOnly(2015, 1, 1), new DateOnly(2026, 11, 22));
        await using var db = new TvScheduleContext(options);
        Programme movie = await db.Programmes.SingleAsync(item => item.ExternalId == 10);
        Programme episode = await db.Programmes.SingleAsync(item => item.ExternalId == 30);
        Series series = await db.SeriesList.SingleAsync();
        Assert.AreEqual(8.13m, movie.AudienceRating);
        Assert.AreEqual(100, movie.VoteCount);
        Assert.AreEqual(7.5m, series.AudienceRating);
        Assert.AreEqual(10, series.VoteCount);
        Assert.IsNull(episode.AudienceRating);
        Assert.AreEqual(0, episode.VoteCount);
    }

    [TestMethod]
    public void avlCopiesPreserveRatingsIncludingParentSeries()
    {
        ProgrammeAvlTree tree = new ProgrammeAvlTree();
        Programme programme = new Programme
        {
            ProgrammeId = 1, Title = "Episode", GenreId = 1, DurationMinutes = 40,
            SeriesId = 2, SeasonNumber = 1, EpisodeNumber = 1,
            AudienceRating = 8m, VoteCount = 100,
            Series = new Series { SeriesId = 2, SeriesName = "Series", AudienceRating = 7m, VoteCount = 20 }
        };
        Assert.IsTrue(tree.InsertProgramme(programme));
        programme.AudienceRating = 1;
        programme.Series.AudienceRating = 1;
        Programme copy = tree.SearchProgramme(1)!;
        Assert.AreEqual(8m, copy.AudienceRating);
        Assert.AreEqual(100, copy.VoteCount);
        Assert.AreEqual(7m, copy.Series!.AudienceRating);
        Assert.AreEqual(20, copy.Series.VoteCount);
        copy.AudienceRating = 2;
        Assert.AreEqual(8m, tree.GetAllProgrammes()[0].AudienceRating);
    }

    [TestMethod]
    public async Task refreshUpdatesOnlyRatingMetadataAndUsesOneSeasonRequest()
    {
        var options = createOptions();
        await seedAsync(options);
        using ratingHandler handler = new ratingHandler();
        using HttpClient client = new HttpClient(handler) { BaseAddress = new Uri("https://api.themoviedb.org/3/") };
        tmdbRatingRefreshService service = new tmdbRatingRefreshService(options, new TmdbApiClient(client, "test-token"));
        tmdbRatingRefreshResult result = await service.refreshAsync();
        Assert.AreEqual(1, result.moviesUpdated);
        Assert.AreEqual(1, result.seriesUpdated);
        Assert.AreEqual(2, result.episodesUpdated);
        Assert.AreEqual(1, handler.seasonRequests);
        await using var db = new TvScheduleContext(options);
        Programme movie = await db.Programmes.SingleAsync(item => item.ExternalId == 10);
        Assert.AreEqual(8.25m, movie.AudienceRating);
        Assert.AreEqual("Local edited title", movie.Title);
        Assert.AreEqual(95, movie.DurationMinutes);
        Assert.AreEqual(7m, (await db.SeriesList.SingleAsync()).AudienceRating);
        Assert.AreEqual(8.5m, (await db.Programmes.SingleAsync(item => item.ExternalId == 30)).AudienceRating);
        Programme unrated = await db.Programmes.SingleAsync(item => item.ExternalId == 31);
        Assert.IsNull(unrated.AudienceRating);
        Assert.AreEqual(0, unrated.VoteCount);
        Assert.IsNull((await db.Programmes.SingleAsync(item => item.ExternalId == null)).AudienceRating);
        Assert.AreEqual(4, await db.Programmes.CountAsync());
        tmdbRatingRefreshResult second = await service.refreshAsync();
        Assert.AreEqual(0, second.moviesUpdated + second.seriesUpdated + second.episodesUpdated);
    }

    [TestMethod]
    public async Task failedRetrievalDoesNotSavePartialRatings()
    {
        var options = createOptions();
        await seedAsync(options);
        using ratingHandler handler = new ratingHandler { failSeason = true };
        using HttpClient client = new HttpClient(handler) { BaseAddress = new Uri("https://api.themoviedb.org/3/") };
        var service = new tmdbRatingRefreshService(options, new TmdbApiClient(client, "test-token"));
        await Assert.ThrowsExactlyAsync<HttpRequestException>(() => service.refreshAsync());
        await using var db = new TvScheduleContext(options);
        Assert.IsTrue(await db.Programmes.AllAsync(item => item.AudienceRating == null));
        Assert.IsNull((await db.SeriesList.SingleAsync()).AudienceRating);
    }

    [TestMethod]
    public async Task manualEditDoesNotOverwriteImportedRating()
    {
        var options = createOptions();
        await seedAsync(options);
        int movieId;
        int genreId;
        await using (var db = new TvScheduleContext(options))
        {
            Programme movie = await db.Programmes.SingleAsync(item => item.ExternalId == 10);
            movie.AudienceRating = 8m;
            movie.VoteCount = 123;
            await db.SaveChangesAsync();
            movieId = movie.ProgrammeId;
            genreId = movie.GenreId;
        }
        ProgrammeService service = new ProgrammeService(options);
        await service.GetAllAsync();
        Assert.IsTrue(await service.UpdateAsync(movieId, new Programme { Title = "Edited", GenreId = genreId, DurationMinutes = 95 }));
        Programme? updated = await service.GetByIdAsync(movieId);
        Assert.IsNotNull(updated);
        Assert.AreEqual(8m, updated.AudienceRating);
        Assert.AreEqual(123, updated.VoteCount);
    }

    private static DbContextOptions<TvScheduleContext> createOptions()
    {
        return new DbContextOptionsBuilder<TvScheduleContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
    }

    private static async Task seedAsync(DbContextOptions<TvScheduleContext> options)
    {
        await using var db = new TvScheduleContext(options);
        Genre genre = new Genre { Name = "Drama" };
        Series series = new Series { SeriesName = "Series", ExternalSource = "tmdb", ExternalId = 20 };
        db.Programmes.AddRange(
            new Programme { Title = "Local edited title", DurationMinutes = 95, Genre = genre, ExternalSource = "tmdb", ExternalId = 10 },
            new Programme { Title = "Episode 1", DurationMinutes = 40, Genre = genre, Series = series, ExternalSource = "tmdb", ExternalId = 30, SeasonNumber = 1, EpisodeNumber = 1 },
            new Programme { Title = "Episode 2", DurationMinutes = 40, Genre = genre, Series = series, ExternalSource = "tmdb", ExternalId = 31, SeasonNumber = 1, EpisodeNumber = 2 },
            new Programme { Title = "Manual", DurationMinutes = 60, Genre = genre });
        await db.SaveChangesAsync();
    }

    private sealed class ratingHandler : HttpMessageHandler
    {
        public int seasonRequests { get; private set; }
        public bool failSeason { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath == "/3/authentication")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            }

            string path = request.RequestUri!.AbsolutePath;
            string json;
            if (path == "/3/movie/10")
            {
                json = "{\"id\":10,\"vote_average\":8.25,\"vote_count\":200}";
            }
            else if (path == "/3/tv/20")
            {
                json = "{\"id\":20,\"vote_average\":7,\"vote_count\":10}";
            }
            else if (path == "/3/tv/20/season/1")
            {
                seasonRequests++;
                if (failSeason)
                {
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
                }
                json = "{\"season_number\":1,\"episodes\":[{\"id\":30,\"season_number\":1,\"episode_number\":1,\"vote_average\":8.5,\"vote_count\":10},{\"id\":31,\"season_number\":1,\"episode_number\":2,\"vote_average\":0,\"vote_count\":0}]}";
            }
            else
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        }
    }
}
