using System;
using System.Collections.Generic;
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
public class TmdbAdvancedMatchTests
{
    private sealed class FakeHandler : HttpMessageHandler
    {
        internal List<string> requests = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            string path = request.RequestUri!.AbsolutePath;
            lock (requests) requests.Add(request.RequestUri.PathAndQuery);
            string body = "{}";
            if (path.EndsWith("/search/keyword") && request.RequestUri.Query.Contains("football"))
            {
                body = "{\"results\":[{\"id\":5,\"name\":\"football (soccer)\"},{\"id\":6,\"name\":\"american football\"},{\"id\":7,\"name\":\"footballer\"}]}";
            }
            else if (path.EndsWith("/search/keyword"))
            {
                body = "{\"results\":[{\"id\":91,\"name\":\"zombie\"}]}";
            }
            else if (path.EndsWith("/search/collection"))
            {
                body = "{\"results\":[{\"id\":42,\"name\":\"Example Collection\"}]}";
            }
            else if (path.EndsWith("/collection/42"))
            {
                body = "{\"id\":42,\"parts\":[{\"id\":1,\"title\":\"Example Movie\",\"release_date\":\"2023-01-01\",\"genre_ids\":[28]}]}";
            }
            else if (path.EndsWith("/network/213"))
            {
                body = "{\"id\":213,\"name\":\"Netflix\"}";
            }
            else if (path.EndsWith("/search/tv"))
            {
                body = "{\"page\":1,\"total_pages\":1,\"total_results\":1,\"results\":[" +
                    "{\"id\":7,\"name\":\"Naruto Shippuden\",\"first_air_date\":\"2007-02-15\",\"genre_ids\":[16],\"original_language\":\"ja\",\"vote_average\":8.6,\"vote_count\":900}]}";
            }
            else if (path.EndsWith("/discover/tv"))
            {
                body = "{\"page\":1,\"total_pages\":1,\"total_results\":0,\"results\":[]}";
            }
            else if (path.EndsWith("/genre/movie/list") || path.EndsWith("/genre/tv/list"))
            {
                body = "{\"genres\":[{\"id\":28,\"name\":\"Action\"}]}";
            }
            else if (path.EndsWith("/movie/1"))
            {
                body = "{\"id\":1,\"title\":\"Spider-Man\",\"release_date\":\"2023-01-01\",\"runtime\":120,\"genres\":[{\"id\":28,\"name\":\"Action\"}]}";
            }
            else if (path.EndsWith("/search/movie") || path.EndsWith("/discover/movie"))
            {
                body = "{\"page\":1,\"total_pages\":1,\"total_results\":3,\"results\":[" +
                    "{\"id\":1,\"title\":\"Spider-Man\",\"release_date\":\"2023-01-01\",\"genre_ids\":[28],\"original_language\":\"en\",\"vote_average\":8,\"vote_count\":500}," +
                    "{\"id\":2,\"title\":\"Unrelated\",\"release_date\":\"2023-01-01\",\"genre_ids\":[28],\"original_language\":\"en\",\"vote_average\":8,\"vote_count\":500}," +
                    "{\"id\":3,\"title\":\"Spider-Man Returns\",\"release_date\":\"2020-01-01\",\"genre_ids\":[28],\"original_language\":\"en\",\"vote_average\":8,\"vote_count\":500}]}";
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        }
    }

    private static TmdbApiClient makeClient(HttpClient client)
    {
        client.BaseAddress = new Uri("https://api.themoviedb.org/3/");
        return new TmdbApiClient(client, "test-token");
    }

    [TestMethod]
    public async Task titleSearchExcludesUnrelatedAndOutOfRangeResults()
    {
        using FakeHandler handler = new();
        using HttpClient http = new(handler);
        TmdbApiClient api = makeClient(http);
        var results = await api.discoverMoviesAsync(new DateOnly(2022, 1, 1), new DateOnly(2024, 12, 31), 1, 28,
            default, new TmdbDiscoveryFilters { matchKind = "title", matchText = "Spider-Man", minimumRating = 7, minimumVotes = 100, language = "en" });
        Assert.HasCount(1, results.results);
        Assert.AreEqual(1, results.results[0].id);
        Assert.IsTrue(handler.requests.Exists(value => value.Contains("/search/movie?")));
    }

    [TestMethod]
    public async Task keywordSearchUsesResolvedIdNotInventedId()
    {
        using FakeHandler handler = new();
        using HttpClient http = new(handler);
        TmdbApiClient api = makeClient(http);
        await api.discoverMoviesAsync(new DateOnly(2022, 1, 1), new DateOnly(2024, 12, 31), 1, 0,
            default, new TmdbDiscoveryFilters { matchKind = "keyword", matchText = "zombie" });
        Assert.IsTrue(handler.requests.Exists(value => value.Contains("with_keywords=91")));
    }

    [TestMethod]
    public async Task aThemeWithNoExactKeywordUsesTheKeywordsThatContainIt()
    {
        using FakeHandler handler = new();
        using HttpClient http = new(handler);
        TmdbApiClient api = makeClient(http);

        await api.discoverMoviesAsync(new DateOnly(2022, 1, 1), new DateOnly(2024, 12, 31), 1, 0,
            default, new TmdbDiscoveryFilters { matchKind = "keyword", matchText = "football" });

        // 'footballer' is a different word, so only the two football keywords are used, as any of them.
        Assert.IsTrue(handler.requests.Exists(value => value.Contains("with_keywords=5%7C6") || value.Contains("with_keywords=5|6")));
    }

    [TestMethod]
    public async Task unresolvedKeywordNeverFallsBackToDiscover()
    {
        using FakeHandler handler = new();
        using HttpClient http = new(handler);
        TmdbApiClient api = makeClient(http);
        await Assert.ThrowsExactlyAsync<System.IO.InvalidDataException>(async () =>
        {
            await api.discoverMoviesAsync(new DateOnly(2022, 1, 1), new DateOnly(2024, 12, 31), 1, 0,
                default, new TmdbDiscoveryFilters { matchKind = "keyword", matchText = "space exploration" });
        });
        Assert.IsFalse(handler.requests.Exists(value => value.Contains("/discover/movie")));
    }

    [TestMethod]
    public async Task checkedMatchMustRemainInProposalAndRespectSampleCount()
    {
        using FakeHandler handler = new();
        using HttpClient http = new(handler);
        AgentImportRequest request = new()
        {
            contentType = "movie", yearFrom = 2022, yearTo = 2024, movieCount = 6, description = "Spider-Man"
        };
        TmdbAgentPlugin plugin = new(request, makeClient(http), new HashSet<int>(), new HashSet<int>());
        string count = await plugin.countAvailableAsync("movie", 2022, 2024, 0, 0, "", matchKind: "title", matchText: "Spider-Man");
        StringAssert.Contains(count, "1 new matching titles");
        StringAssert.StartsWith(await plugin.proposeImportAsync(6, 0, matchKind: "title", matchText: "Spider-Man"), "Rejected");
        StringAssert.StartsWith(await plugin.proposeImportAsync(1, 0), "Rejected");
        StringAssert.StartsWith(await plugin.proposeImportAsync(1, 0, matchKind: "title", matchText: "Spider-Man"), "Proposal recorded");
        Assert.AreEqual("title", plugin.proposal!.matchKind);
    }

    [TestMethod]
    public async Task movieGroupsEachNeedTheirOwnCheckedMatch()
    {
        using FakeHandler handler = new();
        using HttpClient http = new(handler);
        AgentImportRequest request = new()
        {
            contentType = "movie", yearFrom = 2022, yearTo = 2024, movieCount = 6,
            description = "Movies: all Example movies (Example Collection, 1). 2 zombie movies."
        };
        TmdbAgentPlugin plugin = new(request, makeClient(http), new HashSet<int>(), new HashSet<int>());
        MoviePick collection = new MoviePick { matchKind = "collection", matchText = "Example", movieCount = 1 };
        MoviePick zombies = new MoviePick { matchKind = "keyword", matchText = "zombie", movieCount = 2 };

        await plugin.countAvailableAsync("movie", 2022, 2024, 0, 0, "", matchKind: "collection", matchText: "Example");
        string notChecked = await plugin.proposeImportAsync(3, 0, moviePicks: new[] { collection, zombies });
        await plugin.countAvailableAsync("movie", 2022, 2024, 0, 0, "", matchKind: "keyword", matchText: "zombie");
        string wrongTotal = await plugin.proposeImportAsync(4, 0, moviePicks: new[] { collection, zombies });
        string alsoMatch = await plugin.proposeImportAsync(3, 0, matchKind: "keyword", matchText: "zombie", moviePicks: new[] { collection, zombies });
        Assert.IsNull(plugin.proposal);
        string accepted = await plugin.proposeImportAsync(3, 0, moviePicks: new[] { collection, zombies });

        StringAssert.StartsWith(notChecked, "Rejected");
        StringAssert.StartsWith(wrongTotal, "Rejected");
        StringAssert.StartsWith(alsoMatch, "Rejected");
        StringAssert.StartsWith(accepted, "Proposal recorded");
        Assert.HasCount(2, plugin.proposal!.moviePicks);
    }

    [TestMethod]
    public void incompatibleAdvancedFiltersAreRejected()
    {
        Assert.IsNotNull(TmdbMatchCriteria.validate("anime", "anime", "tv", 10762));
        Assert.IsNotNull(TmdbMatchCriteria.validate("collection", "Harry Potter", "tv", 0));
        Assert.IsNotNull(TmdbMatchCriteria.validate("network", "Netflix", "movie", 0));
        Assert.IsNotNull(TmdbMatchCriteria.validate("family", "family-friendly", "tv", 0));
        Assert.IsNull(TmdbMatchCriteria.validate("anime", "anime", "tv", 16));
    }
    [TestMethod]
    public async Task collectionUsesOnlyItsOwnMovieParts()
    {
        using FakeHandler handler = new();
        using HttpClient http = new(handler);
        var result = await makeClient(http).discoverMoviesAsync(new DateOnly(2022, 1, 1), new DateOnly(2024, 12, 31), 1, 0,
            default, new TmdbDiscoveryFilters { matchKind = "collection", matchText = "Example" });
        Assert.HasCount(1, result.results);
        Assert.AreEqual(1, result.results[0].id);
        Assert.IsFalse(handler.requests.Exists(value => value.Contains("/discover/movie")));
    }

    [TestMethod]
    public async Task networkAndCertificationUseActualDiscoverFilters()
    {
        using FakeHandler handler = new();
        using HttpClient http = new(handler);
        TmdbApiClient api = makeClient(http);
        DateOnly first = new(2022, 1, 1);
        DateOnly last = new(2024, 12, 31);
        await api.discoverSeriesAsync(first, last, 1, 0, default, new TmdbDiscoveryFilters { matchKind = "network", matchText = "Netflix" });
        await api.discoverMoviesAsync(first, last, 1, 0, default, new TmdbDiscoveryFilters { matchKind = "family", matchText = "family-friendly" });
        Assert.IsTrue(handler.requests.Exists(value => value.Contains("/network/213")));
        Assert.IsTrue(handler.requests.Exists(value => value.Contains("with_networks=213")));
        Assert.IsTrue(handler.requests.Exists(value => value.Contains("certification.gte=G") && value.Contains("certification.lte=PG")));
    }

    [TestMethod]
    public async Task targetedSelectionUsesWholeYearRangeInsteadOfFixedBands()
    {
        using FakeHandler handler = new();
        using HttpClient http = new(handler);
        TmdbFullCatalogueSelectionService selector = new(makeClient(http));
        var preview = await selector.buildFullPreviewAsync(new TmdbFullSelectionOptions
        {
            minimumDate = new DateOnly(2022, 1, 1), maximumDate = new DateOnly(2024, 12, 31),
            movieTarget = 1, seriesTarget = 0, episodeTarget = 0,
            filters = new TmdbDiscoveryFilters { matchKind = "title", matchText = "Spider-Man" }
        });
        Assert.HasCount(1, preview.movies);
        Assert.AreEqual(1, preview.movies[0].id);
    }

    [TestMethod]
    public async Task moviesAndSeriesCanEachHaveTheirOwnMatch()
    {
        using FakeHandler handler = new();
        using HttpClient http = new(handler);
        AgentImportRequest request = new()
        {
            contentType = "both", yearFrom = 2010, yearTo = 2024, movieCount = 3, seriesCount = 1, episodesPerSeries = 5,
            description = "Series: Naruto, 5 episodes. Movies: all Example movies (Example Collection)."
        };
        TmdbAgentPlugin plugin = new(request, makeClient(http), new HashSet<int>(), new HashSet<int>());

        StringAssert.Contains(await plugin.countAvailableAsync("movie", 2010, 2024, 0, 0, "", matchKind: "collection", matchText: "Example"), "1 new matching");
        StringAssert.Contains(await plugin.countAvailableAsync("tv", 2010, 2024, 0, 0, "", matchKind: "title", matchText: "Naruto"), "1 new matching");

        // Sharing the movie collection with the series was never checked, so it is refused.
        StringAssert.StartsWith(await plugin.proposeImportAsync(1, 1, matchKind: "collection", matchText: "Example"), "Rejected");
        string separate = await plugin.proposeImportAsync(1, 1, matchKind: "collection", matchText: "Example",
            seriesMatchKind: "title", seriesMatchText: "Naruto");

        StringAssert.StartsWith(separate, "Proposal recorded");
        var options = CatalogueAgentService.createSelectionOptions(request, plugin.proposal!, new HashSet<int>(), new HashSet<int>());
        Assert.AreEqual("collection", options.filters.matchKind);
        Assert.AreEqual("title", options.seriesFilterSet.matchKind);
        Assert.AreEqual("Naruto", options.seriesFilterSet.matchText);
    }

    [TestMethod]
    public async Task severalTitlesCanBeNamedInOneMatch()
    {
        using FakeHandler handler = new();
        using HttpClient http = new(handler);
        TmdbApiClient client = makeClient(http);

        var found = await client.discoverMoviesAsync(new DateOnly(2022, 1, 1), new DateOnly(2024, 12, 31), 1, 0, CancellationToken.None,
            new TmdbDiscoveryFilters { matchKind = "title", matchText = "Spider-Man | Unrelated" });

        CollectionAssert.AreEquivalent(new[] { 1, 2 }, found.results.Select(item => item.id).ToArray());
        Assert.AreEqual(2, handler.requests.Count(item => item.Contains("search/movie")));
    }

    [TestMethod]
    public void proposedMatchIsCarriedIntoSelectionOptions()
    {
        AgentImportRequest request = new() { yearFrom = 2022, yearTo = 2024, movieCount = 6 };
        AgentImportProposal proposal = new() { movieCount = 1, matchKind = "title", matchText = "Spider-Man" };
        var options = CatalogueAgentService.createSelectionOptions(request, proposal, new HashSet<int>(), new HashSet<int>());
        Assert.AreEqual("title", options.filters.matchKind);
        Assert.AreEqual("Spider-Man", options.filters.matchText);
        Assert.AreEqual(1, options.movieTarget);
    }

}
