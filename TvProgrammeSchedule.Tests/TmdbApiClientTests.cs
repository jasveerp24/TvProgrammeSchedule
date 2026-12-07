using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.Api;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class TmdbApiClientTests
{
    [TestMethod]
    public async Task discoverMoviesAsyncUsesDateGenreAndPageFilters()
    {
        using FakeMessageHandler messageHandler = new FakeMessageHandler(
            "{\"page\":2,\"total_pages\":3,\"results\":[{\"id\":10,\"title\":\"Example\",\"release_date\":\"2020-01-01\",\"genre_ids\":[28]}]}");
        using HttpClient httpClient = new HttpClient(messageHandler);
        httpClient.BaseAddress = new Uri("https://api.themoviedb.org/3/");
        TmdbApiClient client = new TmdbApiClient(httpClient, "test-token");

        TmdbDiscoveryPage<TmdbMovieSummary> response = await client.discoverMoviesAsync(
            new DateOnly(2015, 1, 1), new DateOnly(2026, 11, 22), 2, 28);

        Assert.AreEqual(1, response.results.Count);
        Assert.AreEqual(10, response.results[0].id);
        StringAssert.Contains(messageHandler.requestedUrl!, "primary_release_date.gte=2015-01-01");
        StringAssert.Contains(messageHandler.requestedUrl!, "primary_release_date.lte=2026-11-22");
        StringAssert.Contains(messageHandler.requestedUrl!, "with_genres=28");
        StringAssert.Contains(messageHandler.requestedUrl!, "page=2");
    }

    [TestMethod]
    public async Task discoverMoviesAsyncAddsAgentFiltersAndAllowsAllGenres()
    {
        using FakeMessageHandler messageHandler = new FakeMessageHandler(
            "{\"page\":1,\"total_pages\":4,\"total_results\":61,\"results\":[]}");
        using HttpClient httpClient = new HttpClient(messageHandler);
        httpClient.BaseAddress = new Uri("https://api.themoviedb.org/3/");
        TmdbApiClient client = new TmdbApiClient(httpClient, "test-token");
        TmdbDiscoveryFilters filters = new TmdbDiscoveryFilters
        {
            minimumRating = 7.5,
            minimumVotes = 100,
            language = "en"
        };

        TmdbDiscoveryPage<TmdbMovieSummary> response = await client.discoverMoviesAsync(
            new DateOnly(2018, 1, 1), new DateOnly(2020, 12, 31), 1, 0, default, filters);

        Assert.AreEqual(61, response.totalResults);
        Assert.IsFalse(messageHandler.requestedUrl!.Contains("with_genres"));
        StringAssert.Contains(messageHandler.requestedUrl!, "vote_average.gte=7.5");
        StringAssert.Contains(messageHandler.requestedUrl!, "vote_count.gte=100");
        StringAssert.Contains(messageHandler.requestedUrl!, "with_original_language=en");
    }

    [TestMethod]
    public async Task discoverSeriesAsyncExcludesUnknownFirstAirDates()
    {
        using FakeMessageHandler messageHandler = new FakeMessageHandler(
            "{\"page\":1,\"total_pages\":1,\"results\":[]}");
        using HttpClient httpClient = new HttpClient(messageHandler);
        httpClient.BaseAddress = new Uri("https://api.themoviedb.org/3/");
        TmdbApiClient client = new TmdbApiClient(httpClient, "test-token");

        await client.discoverSeriesAsync(new DateOnly(2015, 1, 1), new DateOnly(2026, 11, 22), 1, 18);

        StringAssert.Contains(messageHandler.requestedUrl!, "first_air_date.gte=2015-01-01");
        StringAssert.Contains(messageHandler.requestedUrl!, "include_null_first_air_dates=false");
    }

    [TestMethod]
    public async Task getSeasonDetailsAsyncReadsEpisodeRuntimeAndNumbers()
    {
        using FakeMessageHandler messageHandler = new FakeMessageHandler(
            "{\"season_number\":1,\"episodes\":[{\"id\":40,\"name\":\"Pilot\",\"runtime\":52,\"air_date\":\"2020-02-01\",\"season_number\":1,\"episode_number\":1}]}");
        using HttpClient httpClient = new HttpClient(messageHandler);
        httpClient.BaseAddress = new Uri("https://api.themoviedb.org/3/");
        TmdbApiClient client = new TmdbApiClient(httpClient, "test-token");

        TmdbSeasonDetails result = await client.getSeasonDetailsAsync(100, 1);

        Assert.AreEqual(1, result.episodes.Count);
        Assert.AreEqual(52, result.episodes[0].runtime.GetValueOrDefault());
        Assert.AreEqual(1, result.episodes[0].episodeNumber);
    }

    private class FakeMessageHandler : HttpMessageHandler
    {
        private readonly string responseJson;
        public string? requestedUrl { get; private set; }

        public FakeMessageHandler(string responseJson)
        {
            this.responseJson = responseJson;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath == "/3/authentication")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            }

            requestedUrl = request.RequestUri?.ToString();
            HttpResponseMessage response = new HttpResponseMessage(HttpStatusCode.OK);
            response.Content = new StringContent(responseJson, Encoding.UTF8, "application/json");
            return Task.FromResult(response);
        }
    }
}
