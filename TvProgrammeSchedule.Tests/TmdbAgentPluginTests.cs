using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.SemanticKernel;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.Api;
using TvProgrammeSchedule.Core.Services;

namespace TvProgrammeSchedule.Tests;

// Work plan steps 5 and 11: the tools, tested with a fake TMDB (no network call).
[TestClass]
public class TmdbAgentPluginTests
{
    // Answers every discover request with the same page of titles 1, 2 and 3.
    private sealed class FakeTmdbHandler : HttpMessageHandler
    {
        public int totalResults = 3;
        public string lastQuery = string.Empty;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath == "/3/authentication")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            }
            lastQuery = request.RequestUri.Query;
            string json = "{\"page\":1,\"total_pages\":1,\"total_results\":" + totalResults +
                ",\"results\":[{\"id\":1},{\"id\":2},{\"id\":3}]}";
            HttpResponseMessage response = new HttpResponseMessage(HttpStatusCode.OK);
            response.Content = new StringContent(json, Encoding.UTF8, "application/json");
            return Task.FromResult(response);
        }
    }

    private static TmdbAgentPlugin newPlugin()
    {
        return newPlugin(new FakeTmdbHandler());
    }

    private static TmdbAgentPlugin newPlugin(FakeTmdbHandler handler)
    {
        HttpClient httpClient = new HttpClient(handler);
        httpClient.BaseAddress = new Uri("https://api.themoviedb.org/3/");
        TmdbApiClient apiClient = new TmdbApiClient(httpClient, "test-token");
        AgentImportRequest request = new AgentImportRequest
        {
            contentType = "both",
            yearFrom = 2018,
            yearTo = 2024,
            movieCount = 30,
            seriesCount = 5,
            episodesPerSeries = 6
        };
        // Title 2 is already in the database.
        return new TmdbAgentPlugin(request, apiClient, new HashSet<int> { 2 }, new HashSet<int>());
    }

    [TestMethod]
    public void pluginRegistersBothToolsByName()
    {
        KernelPlugin tools = KernelPluginFactory.CreateFromObject(newPlugin(), "catalogue");

        Assert.AreEqual(2, tools.FunctionCount);
        Assert.IsTrue(tools.Contains("count_available"));
        Assert.IsTrue(tools.Contains("propose_import"));
    }

    [TestMethod]
    public async Task proposalWithinTheFormIsRecorded()
    {
        TmdbAgentPlugin plugin = newPlugin();

        string result = await plugin.proposeImportAsync(26, 5, 7, 0, "en", "family friendly");

        StringAssert.StartsWith(result, "Proposal recorded");
        Assert.IsNotNull(plugin.proposal);
        Assert.AreEqual(26, plugin.proposal.movieCount);
        Assert.AreEqual(7, plugin.proposal.minimumRating);
        Assert.AreEqual("en", plugin.proposal.language);
        Assert.AreEqual("family friendly", plugin.proposal.notApplied);
    }

    [TestMethod]
    public async Task countAboveTheFormIsRejected()
    {
        TmdbAgentPlugin plugin = newPlugin();

        string result = await plugin.proposeImportAsync(31, 5);

        StringAssert.StartsWith(result, "Rejected");
        Assert.IsNull(plugin.proposal);
    }

    [TestMethod]
    public async Task invalidFiltersAreRejected()
    {
        TmdbAgentPlugin plugin = newPlugin();

        string badRating = await plugin.countAvailableAsync("movie", 2018, 2024, 0, 11, 0, "");
        string badVotes = await plugin.countAvailableAsync("movie", 2018, 2024, 0, 7, -1, "");
        string badLanguage = await plugin.proposeImportAsync(10, 2, 7, 0, "English");

        StringAssert.StartsWith(badRating, "Rejected");
        StringAssert.StartsWith(badVotes, "Rejected");
        StringAssert.StartsWith(badLanguage, "Rejected");
        Assert.IsNull(plugin.proposal);
    }

    [TestMethod]
    public async Task countSkipsTitlesAlreadyInTheDatabase()
    {
        FakeTmdbHandler handler = new FakeTmdbHandler();

        string result = await newPlugin(handler).countAvailableAsync("movie", 2018, 2024, 0, 7, 0, "en");

        Assert.AreEqual("3 titles match; 2 are not yet in our database.", result);
        StringAssert.Contains(handler.lastQuery, "vote_average.gte=7");
        StringAssert.Contains(handler.lastQuery, "with_original_language=en");
    }

    [TestMethod]
    public async Task countEstimatesWhenMoreTitlesMatchThanWereChecked()
    {
        FakeTmdbHandler handler = new FakeTmdbHandler();
        handler.totalResults = 61;

        string result = await newPlugin(handler).countAvailableAsync("tv", 2018, 2024, 0, 0, 0, "");

        StringAssert.Contains(result, "61 titles match. 3 of the first 3");
        StringAssert.Contains(result, "about 61 are new");
    }

    [TestMethod]
    public async Task countRejectsAGenreOrYearsOutsideTheForm()
    {
        TmdbAgentPlugin plugin = newPlugin();

        string wrongGenre = await plugin.countAvailableAsync("movie", 2018, 2024, 35, 0, 0, "");
        string wrongYears = await plugin.countAvailableAsync("movie", 2010, 2024, 0, 0, 0, "");

        StringAssert.StartsWith(wrongGenre, "Rejected");
        StringAssert.StartsWith(wrongYears, "Rejected");
    }
}