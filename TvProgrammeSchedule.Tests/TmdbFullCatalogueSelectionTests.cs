using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.Api;
using TvProgrammeSchedule.Core.Services;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class TmdbFullCatalogueSelectionTests
{
    [TestMethod]
    public async Task selectsBalancedMoviesAndSeriesAcrossDatePeriods()
    {
        using SelectionMessageHandler handler = new SelectionMessageHandler();
        using HttpClient httpClient = createClient(handler);
        TmdbFullCatalogueSelectionService service = new(new TmdbApiClient(httpClient, "test-token"));

        TmdbDatasetPreview preview = await service.buildFullPreviewAsync(createOptions());

        Assert.AreEqual(2, preview.movies.Count);
        Assert.AreEqual(2, preview.series.Count);
        Assert.AreEqual(4, preview.episodeCount);
        CollectionAssert.AreEquivalent(new[] { 101, 201 }, preview.movies.Select(item => item.id).ToArray());
        CollectionAssert.AreEquivalent(new[] { 501, 502 }, preview.series.Select(item => item.series.id).ToArray());
        Assert.IsTrue(preview.movies.Any(item => item.releaseDate!.StartsWith("2015")));
        Assert.IsTrue(preview.movies.Any(item => item.releaseDate!.StartsWith("2019")));
    }

    [TestMethod]
    public async Task fillsMissingGenreQuotaFromAnotherEligibleGenre()
    {
        using SelectionMessageHandler handler = new SelectionMessageHandler();
        handler.useGenreFallback = true;
        using HttpClient httpClient = createClient(handler);
        TmdbFullCatalogueSelectionService service = new(new TmdbApiClient(httpClient, "test-token"));

        TmdbDatasetPreview preview = await service.buildFullPreviewAsync(createOptions());

        Assert.AreEqual(2, preview.movies.Count);
        Assert.AreEqual(102, preview.movies[0].id);
        Assert.AreEqual(201, preview.movies[1].id);
    }

    [TestMethod]
    public async Task rejectsMovieWithMissingRuntimeInsteadOfSavingIncompleteSelection()
    {
        using SelectionMessageHandler handler = new SelectionMessageHandler();
        handler.missingMovieRuntime = true;
        using HttpClient httpClient = createClient(handler);
        TmdbFullCatalogueSelectionService service = new(new TmdbApiClient(httpClient, "test-token"));

        InvalidDataException exception = await Assert.ThrowsExactlyAsync<InvalidDataException>(async () =>
            await service.buildFullPreviewAsync(createOptions()));

        StringAssert.Contains(exception.Message, "2019-2022");
    }

    [TestMethod]
    public async Task rejectsSeriesWithoutRequiredNumberOfValidEpisodes()
    {
        using SelectionMessageHandler handler = new SelectionMessageHandler();
        handler.missingSecondEpisode = true;
        using HttpClient httpClient = createClient(handler);
        TmdbFullCatalogueSelectionService service = new(new TmdbApiClient(httpClient, "test-token"));

        InvalidDataException exception = await Assert.ThrowsExactlyAsync<InvalidDataException>(async () =>
            await service.buildFullPreviewAsync(createOptions()));

        StringAssert.Contains(exception.Message, "2 eligible episodes");
    }

    [TestMethod]
    public void rejectsEpisodeQuotaThatCannotBeSharedAcrossSeries()
    {
        TmdbFullSelectionOptions options = createOptions();
        options.episodeTarget = 3;

        Assert.ThrowsExactly<ArgumentException>(() =>
            TmdbFullCatalogueSelectionService.validateOptions(options));
    }

    [TestMethod]
    public async Task moviesOnlyTargetSkipsSeries()
    {
        using SelectionMessageHandler handler = new SelectionMessageHandler();
        using HttpClient httpClient = createClient(handler);
        TmdbFullCatalogueSelectionService service = new(new TmdbApiClient(httpClient, "test-token"));
        TmdbFullSelectionOptions options = createOptions();
        options.seriesTarget = 0;
        options.episodeTarget = 0;

        TmdbDatasetPreview preview = await service.buildFullPreviewAsync(options);

        Assert.AreEqual(2, preview.movies.Count);
        Assert.AreEqual(0, preview.series.Count);
        Assert.AreEqual(0, preview.episodeCount);
    }

    [TestMethod]
    public async Task seriesOnlyTargetSkipsMovies()
    {
        using SelectionMessageHandler handler = new SelectionMessageHandler();
        using HttpClient httpClient = createClient(handler);
        TmdbFullCatalogueSelectionService service = new(new TmdbApiClient(httpClient, "test-token"));
        TmdbFullSelectionOptions options = createOptions();
        options.movieTarget = 0;

        TmdbDatasetPreview preview = await service.buildFullPreviewAsync(options);

        Assert.AreEqual(0, preview.movies.Count);
        Assert.AreEqual(2, preview.series.Count);
        Assert.AreEqual(4, preview.episodeCount);
    }

    [TestMethod]
    public void rejectsTargetsWithNothingToImport()
    {
        TmdbFullSelectionOptions options = createOptions();
        options.movieTarget = 0;
        options.seriesTarget = 0;
        options.episodeTarget = 0;

        Assert.ThrowsExactly<ArgumentException>(() =>
            TmdbFullCatalogueSelectionService.validateOptions(options));
    }

    [TestMethod]
    public void rejectsEpisodesWhenNoSeriesAreSelected()
    {
        TmdbFullSelectionOptions options = createOptions();
        options.seriesTarget = 0;

        Assert.ThrowsExactly<ArgumentException>(() =>
            TmdbFullCatalogueSelectionService.validateOptions(options));
    }

    [TestMethod]
    public void dateLimitIsTheEndOfTheCurrentYear()
    {
        TmdbFullSelectionOptions options = createOptions();
        options.maximumDate = TmdbDateLimits.lastDate;

        Assert.AreEqual(new DateOnly(DateTime.Today.Year, 12, 31), TmdbDateLimits.lastDate);
        TmdbFullCatalogueSelectionService.validateOptions(options);

        options.maximumDate = TmdbDateLimits.lastDate.AddDays(1);
        Assert.ThrowsExactly<ArgumentException>(() =>
            TmdbFullCatalogueSelectionService.validateOptions(options));
    }

    [TestMethod]
    public async Task skipsTitlesAlreadyInTheDatabase()
    {
        using SelectionMessageHandler handler = new SelectionMessageHandler();
        using HttpClient httpClient = createClient(handler);
        TmdbFullCatalogueSelectionService service = new(new TmdbApiClient(httpClient, "test-token"));
        TmdbFullSelectionOptions options = createOptions();
        options.existingMovieIds.Add(101);

        // 101 is the only 2015-2018 movie, so skipping it leaves that period short.
        InvalidDataException exception = await Assert.ThrowsExactlyAsync<InvalidDataException>(async () =>
            await service.buildFullPreviewAsync(options));

        StringAssert.Contains(exception.Message, "2015-2018");
    }

    [TestMethod]
    public async Task usesTheChosenGenreAndTheDescriptionFilters()
    {
        using SelectionMessageHandler handler = new SelectionMessageHandler();
        handler.useGenreFallback = true;
        using HttpClient httpClient = createClient(handler);
        TmdbFullCatalogueSelectionService service = new(new TmdbApiClient(httpClient, "test-token"));
        TmdbFullSelectionOptions options = createOptions();
        options.movieGenreIds = new List<int> { 16 };
        options.filters = new TmdbDiscoveryFilters { minimumRating = 7, language = "en" };

        TmdbDatasetPreview preview = await service.buildFullPreviewAsync(options);

        CollectionAssert.AreEquivalent(new[] { 102, 201 }, preview.movies.Select(item => item.id).ToArray());
        Assert.IsFalse(handler.movieQueries.Contains("with_genres=28"));
        StringAssert.Contains(handler.movieQueries, "vote_average.gte=7");
        StringAssert.Contains(handler.movieQueries, "with_original_language=en");
    }

    [TestMethod]
    public async Task severalLanguagesAreSearchedOneAtATime()
    {
        using SelectionMessageHandler handler = new SelectionMessageHandler();
        using HttpClient httpClient = createClient(handler);
        TmdbFullCatalogueSelectionService service = new(new TmdbApiClient(httpClient, "test-token"));
        TmdbFullSelectionOptions options = createOptions();
        options.filters = new TmdbDiscoveryFilters { language = "ja,ko" };
        // Two movies per period, so both languages get a share of the quota.
        options.movieTarget = 4;

        // The fake TMDB has too few titles to fill the quota; only the searches matter here.
        await Assert.ThrowsExactlyAsync<InvalidDataException>(async () => await service.buildFullPreviewAsync(options));

        StringAssert.Contains(handler.movieQueries, "with_original_language=ja");
        StringAssert.Contains(handler.movieQueries, "with_original_language=ko");
        Assert.IsFalse(handler.movieQueries.Contains("with_original_language=ja%2Cko"));
    }

    [TestMethod]
    public async Task aChosenSeasonSkipsEveryOtherSeason()
    {
        using SelectionMessageHandler handler = new SelectionMessageHandler();
        using HttpClient httpClient = createClient(handler);
        TmdbFullCatalogueSelectionService service = new(new TmdbApiClient(httpClient, "test-token"));
        TmdbFullSelectionOptions options = createOptions();
        // The fake series only have season 1, so asking for seasons 2 and 3 finds no episodes.
        options.seasonNumbers = new List<int> { 2, 3 };

        await Assert.ThrowsExactlyAsync<InvalidDataException>(async () => await service.buildFullPreviewAsync(options));

        Assert.IsFalse(handler.paths.Contains("/season/1"));
    }

    [TestMethod]
    public async Task severalTickedGenresShareTheQuota()
    {
        using SelectionMessageHandler handler = new SelectionMessageHandler();
        using HttpClient httpClient = createClient(handler);
        TmdbFullCatalogueSelectionService service = new(new TmdbApiClient(httpClient, "test-token"));
        TmdbFullSelectionOptions options = createOptions();
        options.movieGenreIds = new List<int> { 28, 16 };

        TmdbDatasetPreview preview = await service.buildFullPreviewAsync(options);

        // One Action and one Animation title: both ticked genres are searched.
        CollectionAssert.AreEquivalent(new[] { 101, 201 }, preview.movies.Select(item => item.id).ToArray());
        StringAssert.Contains(handler.movieQueries, "with_genres=28");
        StringAssert.Contains(handler.movieQueries, "with_genres=16");
    }

    [TestMethod]
    public void existingManifestFormatSupportsTheFullFiveHundredProgrammeTarget()
    {
        using HttpClient httpClient = new HttpClient();
        TmdbDatasetManifestService service = new(new TmdbApiClient(httpClient, "test-token"));
        TmdbDatasetPreview preview = new();

        for (int movieIndex = 1; movieIndex <= 200; movieIndex++)
        {
            preview.movies.Add(new TmdbMovieDetails { id = movieIndex, title = $"Movie {movieIndex}" });
        }

        for (int seriesIndex = 1; seriesIndex <= 30; seriesIndex++)
        {
            TmdbSeriesPreview selectedSeries = new()
            {
                series = new TmdbSeriesDetails { id = seriesIndex + 1000, name = $"Series {seriesIndex}" }
            };

            for (int episodeIndex = 1; episodeIndex <= 10; episodeIndex++)
            {
                selectedSeries.episodes.Add(new TmdbEpisode
                {
                    id = seriesIndex * 100 + episodeIndex + 10000,
                    seasonNumber = 1,
                    episodeNumber = episodeIndex
                });
            }

            preview.series.Add(selectedSeries);
        }

        TmdbDatasetManifest manifest = service.createManifest(
            preview, "channelguru-v1", new DateOnly(2015, 1, 1), new DateOnly(2026, 11, 22));

        Assert.AreEqual(200, manifest.movieIds.Count);
        Assert.AreEqual(30, manifest.series.Count);
        Assert.AreEqual(300, manifest.series.Sum(item => item.episodes.Count));
        TmdbDatasetManifestService.validateManifest(manifest);
    }

    private static TmdbFullSelectionOptions createOptions()
    {
        return new TmdbFullSelectionOptions
        {
            movieTarget = 2,
            seriesTarget = 2,
            episodeTarget = 4,
            maximumEpisodesPerSeries = 2,
            firstPassPagesPerGenre = 1,
            maximumPagesPerGenre = 2,
            maximumSeasonsPerSeries = 1
        };
    }

    private static HttpClient createClient(SelectionMessageHandler handler)
    {
        HttpClient client = new HttpClient(handler);
        client.BaseAddress = new Uri("https://api.themoviedb.org/3/");
        return client;
    }

    private sealed class SelectionMessageHandler : HttpMessageHandler
    {
        public bool missingMovieRuntime { get; set; }
        public bool missingSecondEpisode { get; set; }
        public bool useGenreFallback { get; set; }
        public string movieQueries { get; private set; } = string.Empty;
        public string paths { get; private set; } = string.Empty;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath == "/3/authentication")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            }

            string path = request.RequestUri!.AbsolutePath;
            paths += path + " ";
            string query = request.RequestUri.Query;
            string json;

            if (path == "/3/genre/movie/list")
            {
                json = "{\"genres\":[{\"id\":28,\"name\":\"Action\"}," +
                    "{\"id\":16,\"name\":\"Animation\"}]}";
            }
            else if (path == "/3/genre/tv/list")
            {
                json = "{\"genres\":[{\"id\":18,\"name\":\"Drama\"}," +
                    "{\"id\":80,\"name\":\"Crime\"}]}";
            }
            else if (path == "/3/discover/movie")
            {
                movieQueries += query;
                if (query.Contains("primary_release_date.gte=2015-01-01") &&
                    query.Contains("with_genres=28") && !useGenreFallback)
                {
                    json = discovery(101, 28, "release_date", "2015-04-10");
                }
                else if (query.Contains("primary_release_date.gte=2015-01-01") &&
                    query.Contains("with_genres=16") && useGenreFallback)
                {
                    json = discovery(102, 16, "release_date", "2015-04-10");
                }
                else if (query.Contains("primary_release_date.gte=2019-01-01") &&
                    query.Contains("with_genres=16"))
                {
                    json = discovery(201, 16, "release_date", "2019-06-05");
                }
                else
                {
                    json = "{\"page\":1,\"total_pages\":1,\"results\":[]}";
                }
            }
            else if (path == "/3/discover/tv")
            {
                if (query.Contains("first_air_date.gte=2015-01-01") &&
                    query.Contains("with_genres=18"))
                {
                    json = discovery(501, 18, "first_air_date", "2015-05-01");
                }
                else if (query.Contains("first_air_date.gte=2019-01-01") &&
                    query.Contains("with_genres=80"))
                {
                    json = discovery(502, 80, "first_air_date", "2019-05-01");
                }
                else
                {
                    json = "{\"page\":1,\"total_pages\":1,\"results\":[]}";
                }
            }
            else if (path == "/3/movie/101")
            {
                json = movie(101, 28, "Action", "2015-04-10", true);
            }
            else if (path == "/3/movie/201")
            {
                json = movie(201, 16, "Animation", "2019-06-05", !missingMovieRuntime);
            }
            else if (path == "/3/movie/102")
            {
                json = movie(102, 16, "Animation", "2015-04-10", true);
            }
            else if (path == "/3/tv/501")
            {
                json = series(501, 18, "Drama", "2015-05-01");
            }
            else if (path == "/3/tv/502")
            {
                json = series(502, 80, "Crime", "2019-05-01");
            }
            else if (path == "/3/tv/501/season/1")
            {
                json = season(501, "2015-05-01", true);
            }
            else if (path == "/3/tv/502/season/1")
            {
                json = season(502, "2019-05-01", !missingSecondEpisode);
            }
            else
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            }

            HttpResponseMessage response = new(HttpStatusCode.OK);
            response.Content = new StringContent(json, Encoding.UTF8, "application/json");
            return Task.FromResult(response);
        }

        private static string discovery(int id, int genreId, string dateField, string date)
        {
            return "{\"page\":1,\"total_pages\":1,\"results\":[{" +
                $"\"id\":{id},\"genre_ids\":[{genreId}],\"{dateField}\":\"{date}\"" + "}]}";
        }

        private static string movie(int id, int genreId, string genre, string date, bool hasRuntime)
        {
            string runtime = "120";
            if (!hasRuntime)
            {
                runtime = "null";
            }

            return $"{{\"id\":{id},\"title\":\"Movie {id}\",\"runtime\":{runtime}," +
                $"\"release_date\":\"{date}\",\"genres\":[{{\"id\":{genreId},\"name\":\"{genre}\"}}]}}";
        }

        private static string series(int id, int genreId, string genre, string date)
        {
            return $"{{\"id\":{id},\"name\":\"Series {id}\",\"first_air_date\":\"{date}\"," +
                $"\"genres\":[{{\"id\":{genreId},\"name\":\"{genre}\"}}]," +
                "\"seasons\":[{\"season_number\":1,\"episode_count\":2}]}";
        }

        private static string season(int seriesId, string date, bool includeSecondEpisode)
        {
            string result = $"{{\"season_number\":1,\"episodes\":[{{\"id\":{seriesId * 10 + 1}," +
                $"\"season_number\":1,\"episode_number\":1,\"name\":\"Pilot\"," +
                $"\"runtime\":45,\"air_date\":\"{date}\"}}";

            if (includeSecondEpisode)
            {
                result += $",{{\"id\":{seriesId * 10 + 2},\"season_number\":1," +
                    $"\"episode_number\":2,\"name\":\"Episode Two\"," +
                    $"\"runtime\":46,\"air_date\":\"{date}\"}}";
            }

            return result + "]}";
        }
    }
}
