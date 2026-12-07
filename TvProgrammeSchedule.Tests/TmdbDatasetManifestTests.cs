using System;
using System.Collections.Generic;
using System.IO;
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
public class TmdbDatasetManifestTests
{
    [TestMethod]
    public void manifestContainsExactSelectedIdsAndEpisodePositions()
    {
        using HttpClient httpClient = new HttpClient();
        TmdbDatasetManifestService service = new TmdbDatasetManifestService(new TmdbApiClient(httpClient, "test-token"));
        TmdbDatasetManifest manifest = service.createManifest(
            createPreview(), "channelguru-sample-v1", new DateOnly(2015, 1, 1), new DateOnly(2026, 11, 22));

        Assert.AreEqual("channelguru-sample-v1", manifest.datasetVersion);
        Assert.AreEqual(1, manifest.movieIds.Count);
        Assert.AreEqual(400, manifest.movieIds[0]);
        Assert.AreEqual(600, manifest.series[0].seriesId);
        Assert.AreEqual(400, manifest.series[0].episodes[0].episodeId);
        Assert.AreEqual(1, manifest.series[0].episodes[0].seasonNumber);
        Assert.AreEqual(2, manifest.series[0].episodes[0].episodeNumber);
    }

    [TestMethod]
    public void duplicateMovieIdsAreRejected()
    {
        TmdbDatasetManifest manifest = createManifest();
        manifest.movieIds.Add(400);

        Assert.ThrowsExactly<InvalidDataException>(() =>
            TmdbDatasetManifestService.validateManifest(manifest));
    }

    [TestMethod]
    public void duplicateEpisodePositionsAreRejected()
    {
        TmdbDatasetManifest manifest = createManifest();
        manifest.series[0].episodes.Add(new TmdbManifestEpisode
        {
            episodeId = 888, seasonNumber = 1, episodeNumber = 2
        });

        Assert.ThrowsExactly<InvalidDataException>(() =>
            TmdbDatasetManifestService.validateManifest(manifest));
    }

    [TestMethod]
    public void invalidManifestDateIsRejected()
    {
        TmdbDatasetManifest manifest = createManifest();
        manifest.minimumDate = "2009-12-31";

        Assert.ThrowsExactly<InvalidDataException>(() =>
            TmdbDatasetManifestService.validateManifest(manifest));
    }

    [TestMethod]
    public async Task manifestFileRoundTripsWithoutOverwritingExistingVersion()
    {
        string path = Path.Combine(Path.GetTempPath(), $"cgManifest-{Guid.NewGuid():N}.json");
        TmdbDatasetManifest manifest = createManifest();

        try
        {
            await TmdbDatasetManifestService.saveManifestAsync(manifest, path);
            TmdbDatasetManifest reloaded = await TmdbDatasetManifestService.loadManifestAsync(path);

            Assert.AreEqual(manifest.datasetVersion, reloaded.datasetVersion);
            Assert.AreEqual(manifest.movieIds[0], reloaded.movieIds[0]);
            Assert.AreEqual(manifest.series[0].episodes[0].episodeId,
                reloaded.series[0].episodes[0].episodeId);

            await Assert.ThrowsExactlyAsync<IOException>(async () =>
                await TmdbDatasetManifestService.saveManifestAsync(manifest, path));
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    [TestMethod]
    public async Task fixedManifestHydratesOnlySpecifiedIds()
    {
        using ManifestMessageHandler handler = new ManifestMessageHandler(false);
        using HttpClient httpClient = new HttpClient(handler);
        httpClient.BaseAddress = new Uri("https://api.themoviedb.org/3/");
        TmdbDatasetManifestService service = new TmdbDatasetManifestService(new TmdbApiClient(httpClient, "test-token"));

        TmdbDatasetPreview result = await service.buildPreviewAsync(createManifest());

        Assert.AreEqual(1, result.movies.Count);
        Assert.AreEqual(400, result.movies[0].id);
        Assert.AreEqual(1, result.series.Count);
        Assert.AreEqual(400, result.series[0].episodes[0].id);
        Assert.AreEqual(3, handler.requestedPaths.Count);
        CollectionAssert.Contains(handler.requestedPaths, "/3/movie/400?language=en-US");
        CollectionAssert.Contains(handler.requestedPaths, "/3/tv/600?language=en-US");
        CollectionAssert.Contains(handler.requestedPaths, "/3/tv/600/season/1?language=en-US");
    }

    [TestMethod]
    public async Task seriesThatStartedBeforeTheRangeImportsItsEpisodesInTheRange()
    {
        using ManifestMessageHandler handler = new ManifestMessageHandler(false);
        using HttpClient httpClient = new HttpClient(handler);
        httpClient.BaseAddress = new Uri("https://api.themoviedb.org/3/");
        TmdbDatasetManifestService service = new TmdbDatasetManifestService(new TmdbApiClient(httpClient, "test-token"));
        TmdbDatasetManifest manifest = createManifest();
        // The series began in 2019; its chosen episode aired in 2021, inside the range.
        manifest.minimumDate = "2020-01-01";

        TmdbDatasetPreview result = await service.buildPreviewAsync(manifest);

        Assert.AreEqual(1, result.series.Count);
        Assert.AreEqual(400, result.series[0].episodes[0].id);
    }

    [TestMethod]
    public async Task missingEpisodeStopsReplayInsteadOfImportingPartialDataset()
    {
        using ManifestMessageHandler handler = new ManifestMessageHandler(true);
        using HttpClient httpClient = new HttpClient(handler);
        httpClient.BaseAddress = new Uri("https://api.themoviedb.org/3/");
        TmdbDatasetManifestService service = new TmdbDatasetManifestService(new TmdbApiClient(httpClient, "test-token"));

        await Assert.ThrowsExactlyAsync<InvalidDataException>(async () =>
            await service.buildPreviewAsync(createManifest()));
    }

    private static TmdbDatasetManifest createManifest()
    {
        return new TmdbDatasetManifest
        {
            datasetVersion = "channelguru-sample-v1",
            minimumDate = "2015-01-01",
            maximumDate = "2026-11-22",
            movieIds = new List<int> { 400 },
            series = new List<TmdbManifestSeries>
            {
                new TmdbManifestSeries
                {
                    seriesId = 600,
                    episodes = new List<TmdbManifestEpisode>
                    {
                        new TmdbManifestEpisode
                        {
                            episodeId = 400, seasonNumber = 1, episodeNumber = 2
                        }
                    }
                }
            }
        };
    }

    private static TmdbDatasetPreview createPreview()
    {
        return new TmdbDatasetPreview
        {
            movies = new List<TmdbMovieDetails>
            {
                new TmdbMovieDetails { id = 400, title = "Example film" }
            },
            series = new List<TmdbSeriesPreview>
            {
                new TmdbSeriesPreview
                {
                    series = new TmdbSeriesDetails { id = 600, name = "Example series" },
                    episodes = new List<TmdbEpisode>
                    {
                        new TmdbEpisode { id = 400, seasonNumber = 1, episodeNumber = 2 }
                    }
                }
            }
        };
    }

    private sealed class ManifestMessageHandler : HttpMessageHandler
    {
        private readonly bool omitEpisode;
        public List<string> requestedPaths { get; } = new();

        public ManifestMessageHandler(bool omitEpisode)
        {
            this.omitEpisode = omitEpisode;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath == "/3/authentication")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            }

            string path = request.RequestUri!.PathAndQuery;
            lock (requestedPaths)
            {
                requestedPaths.Add(path);
            }
            string json;

            if (path.StartsWith("/3/movie/400", StringComparison.Ordinal))
            {
                json = "{\"id\":400,\"title\":\"Example film\",\"runtime\":120," +
                    "\"release_date\":\"2021-06-10\",\"genres\":[{\"id\":28,\"name\":\"Action\"}]}";
            }
            else if (path.StartsWith("/3/tv/600/season/1", StringComparison.Ordinal))
            {
                if (omitEpisode)
                {
                    json = "{\"season_number\":1,\"episodes\":[]}";
                }
                else
                {
                    json = "{\"season_number\":1,\"episodes\":[{\"id\":400," +
                        "\"name\":\"Second episode\",\"runtime\":45,\"air_date\":\"2021-01-12\"," +
                        "\"season_number\":1,\"episode_number\":2}]}";
                }
            }
            else if (path.StartsWith("/3/tv/600", StringComparison.Ordinal))
            {
                json = "{\"id\":600,\"name\":\"Example series\",\"first_air_date\":\"2019-01-10\"," +
                    "\"genres\":[{\"id\":18,\"name\":\"Drama\"}]}";
            }
            else
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            }

            HttpResponseMessage response = new HttpResponseMessage(HttpStatusCode.OK);
            response.Content = new StringContent(json, Encoding.UTF8, "application/json");
            return Task.FromResult(response);
        }
    }
}
