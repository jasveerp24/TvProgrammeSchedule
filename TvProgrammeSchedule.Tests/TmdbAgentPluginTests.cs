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
        public List<string> queries = new List<string>();

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath == "/3/authentication")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            }
            lastQuery = request.RequestUri.Query;
            queries.Add(lastQuery);
            string json = "{\"page\":1,\"total_pages\":1,\"total_results\":" + totalResults +
                ",\"results\":[{\"id\":1},{\"id\":2},{\"id\":3}]}";
            // A series search finds the series it asks for, unless it is the made-up 'Komiko'.
            string search = Uri.UnescapeDataString(lastQuery);
            if (request.RequestUri.AbsolutePath == "/3/search/tv")
            {
                string name = search.Substring(search.IndexOf("query=") + 6).Split('&')[0];
                json = "{\"page\":1,\"total_pages\":1,\"results\":[]}";
                if (!name.Contains("Komiko")) json = "{\"page\":1,\"total_pages\":1,\"results\":[{\"id\":9,\"name\":\"" + name + "\"}]}";
            }
            HttpResponseMessage response = new HttpResponseMessage(HttpStatusCode.OK);
            response.Content = new StringContent(json, Encoding.UTF8, "application/json");
            return Task.FromResult(response);
        }
    }

    private static TmdbAgentPlugin newPlugin()
    {
        return newPlugin(new FakeTmdbHandler());
    }

    private static TmdbAgentPlugin newPlugin(string description)
    {
        TmdbAgentPlugin plugin = newPlugin(new FakeTmdbHandler(), null, description);
        return plugin;
    }

    private static TmdbAgentPlugin newPlugin(FakeTmdbHandler handler, List<int>? movieGenreIds = null, string description = "")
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
            episodesPerSeries = 6,
            movieGenreIds = movieGenreIds ?? new List<int>(),
            description = description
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
    public async Task chosenSeasonsAreRecordedOnlyWithASeries()
    {
        TmdbAgentPlugin plugin = newPlugin();

        string noSeries = await plugin.proposeImportAsync(5, 0, seasonNumbers: new[] { 1 });
        string badSeason = await plugin.proposeImportAsync(0, 1, seasonNumbers: new[] { 0 });
        Assert.IsNull(plugin.proposal);
        string withSeries = await plugin.proposeImportAsync(0, 1, seasonNumbers: new[] { 3, 1, 3 });

        StringAssert.StartsWith(noSeries, "Rejected");
        StringAssert.StartsWith(badSeason, "Rejected");
        StringAssert.StartsWith(withSeries, "Proposal recorded");
        CollectionAssert.AreEqual(new List<int> { 1, 3 }, plugin.proposal!.seasonNumbers);
    }

    [TestMethod]
    public async Task seriesPicksHoldTheirOwnSeasonsAndExactEpisodes()
    {
        TmdbAgentPlugin plugin = newPlugin("Series: Demon Slayer, season 3 episode 10. Chainsaw Man, 3 episodes from season 1.");
        SeriesPick exact = new SeriesPick { title = "Demon Slayer", seasonNumbers = new List<int> { 3 }, episodeNumbers = new List<int> { 10 } };
        SeriesPick counted = new SeriesPick { title = "Chainsaw Man", seasonNumbers = new List<int> { 1 }, episodeCount = 3 };

        string wrongCount = await plugin.proposeImportAsync(0, 1, seriesPicks: new[] { exact, counted });
        string unknown = await plugin.proposeImportAsync(0, 1, seriesPicks: new[] { new SeriesPick { title = "Naruto", episodeCount = 2 } });
        string twoSeasons = await plugin.proposeImportAsync(0, 1, seriesPicks: new[]
            { new SeriesPick { title = "Demon Slayer", seasonNumbers = new List<int> { 2, 3 }, episodeNumbers = new List<int> { 10 } } });
        string tooMany = await plugin.proposeImportAsync(0, 1, seriesPicks: new[] { new SeriesPick { title = "Chainsaw Man", episodeCount = 7 } });
        TmdbAgentPlugin madeUp = newPlugin("Series: Komiko de Maurice, 2 episodes.");
        string missing = await madeUp.proposeImportAsync(0, 1, seriesPicks: new[] { new SeriesPick { title = "Komiko de Maurice", episodeCount = 2 } });
        StringAssert.Contains(missing, "TMDB has no series called 'Komiko de Maurice'");
        Assert.IsNull(plugin.proposal);
        string accepted = await plugin.proposeImportAsync(0, 2, seriesPicks: new[] { exact, counted });

        StringAssert.StartsWith(wrongCount, "Rejected");
        StringAssert.StartsWith(unknown, "Rejected");
        StringAssert.StartsWith(twoSeasons, "Rejected");
        StringAssert.StartsWith(tooMany, "Rejected");
        StringAssert.StartsWith(accepted, "Proposal recorded");
        // The exact episodes are the count; the picks replace any series match.
        Assert.AreEqual(1, plugin.proposal!.seriesPicks[0].episodeCount);
        Assert.AreEqual(3, plugin.proposal.seriesPicks[1].episodeCount);
        Assert.AreEqual("none", plugin.proposal.seriesMatchKind);
    }

    // Answers TMDB's title search and series details for "Loki".
    private sealed class LookupHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;
            string json = "{\"page\":1,\"total_pages\":1,\"results\":[]}";
            if (path == "/3/search/tv")
            {
                json = "{\"page\":1,\"total_pages\":1,\"results\":[{\"id\":84958,\"name\":\"Loki\",\"first_air_date\":\"2021-06-09\"}]}";
            }
            else if (path == "/3/tv/84958")
            {
                json = "{\"id\":84958,\"name\":\"Loki\",\"seasons\":[{\"season_number\":0,\"episode_count\":3}," +
                    "{\"season_number\":1,\"episode_count\":6,\"air_date\":\"2021-06-09\"}," +
                    "{\"season_number\":2,\"episode_count\":6,\"air_date\":\"2023-10-05\"}]}";
            }
            HttpResponseMessage response = new HttpResponseMessage(HttpStatusCode.OK);
            response.Content = new StringContent(json, Encoding.UTF8, "application/json");
            return Task.FromResult(response);
        }
    }

    [TestMethod]
    public async Task lookupGivesTheSeriesYearsAndSeasons()
    {
        HttpClient httpClient = new HttpClient(new LookupHandler());
        httpClient.BaseAddress = new Uri("https://api.themoviedb.org/3/");
        AgentFormFillPlugin plugin = new AgentFormFillPlugin(new AgentImportRequest(), new int[0], new int[0],
            new TmdbApiClient(httpClient, "test-token"));

        string found = await plugin.lookupTitleAsync("loki", "tv");

        StringAssert.Contains(found, "Series: Loki, first aired 2021.");
        StringAssert.Contains(found, "Season 1: 6 episodes, from 2021.");
        StringAssert.Contains(found, "Season 2: 6 episodes, from 2023.");
        // Specials (season 0) are not offered.
        Assert.IsFalse(found.Contains("Season 0"));
    }

    [TestMethod]
    public async Task actorsJoinedWithAndOrOrInTheDetailsAreAccepted()
    {
        TmdbAgentPlugin plugin = newPlugin("Actors: Ann Actor and Bob Actor, together.");

        string both = await plugin.countAvailableAsync("movie", 2018, 2024, 0, 0, "", default, "cast", "Ann Actor, Bob Actor");
        string invented = await plugin.countAvailableAsync("movie", 2018, 2024, 0, 0, "", default, "cast", "Ann Actor, Cat Actor");

        Assert.IsFalse(both.Contains("must occur"), both);
        StringAssert.StartsWith(invented, "Rejected: The match phrase must occur");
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

        string badRating = await plugin.countAvailableAsync("movie", 2018, 2024, 11, 0, "");
        string badVotes = await plugin.countAvailableAsync("movie", 2018, 2024, 7, -1, "");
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

        string result = await newPlugin(handler).countAvailableAsync("movie", 2018, 2024, 7, 0, "en");

        Assert.AreEqual("3 titles match; 2 are not yet in our database.", result);
        StringAssert.Contains(handler.lastQuery, "vote_average.gte=7");
        StringAssert.Contains(handler.lastQuery, "with_original_language=en");
    }

    [TestMethod]
    public async Task countEstimatesWhenMoreTitlesMatchThanWereChecked()
    {
        FakeTmdbHandler handler = new FakeTmdbHandler();
        handler.totalResults = 61;

        string result = await newPlugin(handler).countAvailableAsync("tv", 2018, 2024, 0, 0, "");

        StringAssert.Contains(result, "61 titles match. 3 of the first 3");
        StringAssert.Contains(result, "about 61 are new");
    }

    [TestMethod]
    public async Task countRejectsYearsOutsideTheForm()
    {
        TmdbAgentPlugin plugin = newPlugin();

        string wrongYears = await plugin.countAvailableAsync("movie", 2009, 2024, 0, 0, "");

        StringAssert.StartsWith(wrongYears, "Rejected");
    }

    [TestMethod]
    public async Task countSearchesEachLanguageAndAddsTheCounts()
    {
        FakeTmdbHandler handler = new FakeTmdbHandler();

        string result = await newPlugin(handler).countAvailableAsync("movie", 2018, 2024, 0, 0, "ja,ko");

        // TMDB documents one original language per search, so each is searched on its own.
        Assert.AreEqual(2, handler.queries.Count);
        StringAssert.Contains(handler.queries[0], "with_original_language=ja");
        StringAssert.Contains(handler.queries[1], "with_original_language=ko");
        Assert.AreEqual("6 titles match; 4 are not yet in our database.", result);
    }

    [TestMethod]
    public async Task countRejectsRepeatedOrInvalidLanguages()
    {
        TmdbAgentPlugin plugin = newPlugin();

        StringAssert.StartsWith(await plugin.countAvailableAsync("movie", 2018, 2024, 0, 0, "ja,ja"), "Rejected");
        StringAssert.StartsWith(await plugin.countAvailableAsync("movie", 2018, 2024, 0, 0, "japanese"), "Rejected");
        StringAssert.StartsWith(await plugin.countAvailableAsync("movie", 2018, 2024, 0, 0, "en,fr,de,es,it,ja"), "Rejected");
    }

    [TestMethod]
    public async Task countSearchesAnyOfTheFormsTickedGenres()
    {
        FakeTmdbHandler handler = new FakeTmdbHandler();

        await newPlugin(handler, new List<int> { 35, 18 }).countAvailableAsync("movie", 2018, 2024, 0, 0, "");

        // TMDB reads "|" (sent as %7C) as "any of".
        StringAssert.Contains(handler.lastQuery, "with_genres=35%7C18");
    }
}