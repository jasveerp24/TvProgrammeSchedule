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

namespace TvProgrammeSchedule.Tests;

// Movies and series found by actors or actresses, with a fake TMDB (no network call).
[TestClass]
public class CastMatchTests
{
    // Person 1 is Ann Actor, person 2 is Bob Actor. Series 10 has both, 11 only Ann, 12 is Bob on a talk show.
    private sealed class CastHandler : HttpMessageHandler
    {
        public List<string> queries = new List<string>();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;
            string query = Uri.UnescapeDataString(request.RequestUri.Query);
            queries.Add(path + query);
            string json = "{\"page\":1,\"total_pages\":1,\"total_results\":0,\"results\":[]}";
            if (path == "/3/search/person" && query.Contains("Ann Actor"))
                json = "{\"page\":1,\"results\":[{\"id\":1,\"name\":\"Ann Actor\"}]}";
            else if (path == "/3/search/person" && query.Contains("query=Ann&"))
                json = "{\"page\":1,\"results\":[{\"id\":1,\"name\":\"Ann Actor\"},{\"id\":3,\"name\":\"Ann Other\"}]}";
            else if (path == "/3/search/person" && query.Contains("Bob Actor"))
                json = "{\"page\":1,\"results\":[{\"id\":2,\"name\":\"Bob Actor\"}]}";
            else if (path == "/3/search/tv" && query.Contains("Haikyu"))
                json = "{\"page\":1,\"total_pages\":1,\"results\":[{\"id\":60863,\"name\":\"Haikyu!!\",\"first_air_date\":\"2014-04-06\",\"genre_ids\":[16]}]}";
            else if (path == "/3/search/tv" && query.Contains("One Piece"))
                json = "{\"page\":1,\"total_pages\":1,\"results\":[{\"id\":37854,\"name\":\"One Piece\",\"first_air_date\":\"1999-10-20\",\"genre_ids\":[10759,35,16],\"vote_average\":8.7,\"vote_count\":5600}]}";
            else if (path == "/3/person/1/tv_credits")
                json = "{\"cast\":[" + show(10, 18) + "," + show(11, 18) + "]}";
            else if (path == "/3/person/2/tv_credits")
                json = "{\"cast\":[" + show(10, 18) + "," + show(12, 10767) + "]}";
            HttpResponseMessage response = new HttpResponseMessage(HttpStatusCode.OK);
            response.Content = new StringContent(json, Encoding.UTF8, "application/json");
            return Task.FromResult(response);
        }

        private static string show(int id, int genre)
        {
            return "{\"id\":" + id + ",\"name\":\"Show " + id + "\",\"first_air_date\":\"2018-01-01\",\"genre_ids\":[" + genre + "]}";
        }
    }

    private static readonly DateOnly first = new DateOnly(2010, 1, 1);
    private static readonly DateOnly last = new DateOnly(2026, 12, 31);

    private static TmdbApiClient newClient(CastHandler handler)
    {
        HttpClient http = new HttpClient(handler) { BaseAddress = new Uri("https://api.themoviedb.org/3/") };
        return new TmdbApiClient(http, "test-token");
    }

    [TestMethod]
    public async Task aMisspelledActorIsNamedWithTheClosestSpelling()
    {
        TmdbApiClient client = newClient(new CastHandler());

        InvalidDataException error = await Assert.ThrowsExactlyAsync<InvalidDataException>(async () =>
            await client.discoverMoviesAsync(first, last, 1, 0, CancellationToken.None,
                new TmdbDiscoveryFilters { matchKind = "cast", matchText = "Ann Actr" }));

        StringAssert.Contains(error.Message, "'Ann Actr'");
        StringAssert.Contains(error.Message, "Did you mean 'Ann Actor'?");
        Assert.AreEqual(1, TmdbApiClient.editDistance("annactr", "annactor"));
    }

    [TestMethod]
    public async Task moviesAskTmdbForAllOrAnyOfTheActors()
    {
        CastHandler handler = new CastHandler();
        TmdbApiClient client = newClient(handler);

        await client.discoverMoviesAsync(first, last, 1, 0, CancellationToken.None,
            new TmdbDiscoveryFilters { matchKind = "cast", matchText = "Ann Actor, Bob Actor" });
        await client.discoverMoviesAsync(first, last, 1, 0, CancellationToken.None,
            new TmdbDiscoveryFilters { matchKind = "cast", matchText = "Ann Actor | Bob Actor" });

        List<string> discover = handler.queries.Where(item => item.StartsWith("/3/discover/movie")).ToList();
        StringAssert.Contains(discover[0], "with_cast=1,2");
        StringAssert.Contains(discover[1], "with_cast=1|2");
    }

    [TestMethod]
    public async Task seriesComeFromTheActorsTvCredits()
    {
        TmdbApiClient client = newClient(new CastHandler());

        TmdbDiscoveryPage<TmdbSeriesSummary> both = await client.discoverSeriesAsync(first, last, 1, 0, CancellationToken.None,
            new TmdbDiscoveryFilters { matchKind = "cast", matchText = "Ann Actor, Bob Actor" });
        TmdbDiscoveryPage<TmdbSeriesSummary> either = await client.discoverSeriesAsync(first, last, 1, 0, CancellationToken.None,
            new TmdbDiscoveryFilters { matchKind = "cast", matchText = "Ann Actor | Bob Actor" });

        CollectionAssert.AreEqual(new[] { 10 }, both.results.Select(item => item.id).ToArray());
        // The talk show appearance (12) is left out.
        CollectionAssert.AreEquivalent(new[] { 10, 11 }, either.results.Select(item => item.id).ToArray());
    }

    [TestMethod]
    public async Task aNamedSeriesIsKeptWhateverYearItStarted()
    {
        TmdbApiClient client = newClient(new CastHandler());

        // Haikyu!! began in 2014; asking for 2016 (when season 3 aired) still finds it.
        TmdbDiscoveryPage<TmdbSeriesSummary> found = await client.discoverSeriesAsync(
            new DateOnly(2016, 1, 1), new DateOnly(2016, 12, 31), 1, 0, CancellationToken.None,
            new TmdbDiscoveryFilters { matchKind = "title", matchText = "Haikyu!!" });

        CollectionAssert.AreEqual(new[] { 60863 }, found.results.Select(item => item.id).ToArray());
    }

    [TestMethod]
    public async Task aNamedSeriesMatchesOnAnyOfItsGenres()
    {
        TmdbApiClient client = newClient(new CastHandler());

        // One Piece is Action & Adventure first and Animation third; Animation is ticked.
        TmdbDiscoveryPage<TmdbSeriesSummary> found = await client.discoverSeriesAsync(
            first, last, 1, new[] { 16 }, CancellationToken.None,
            new TmdbDiscoveryFilters { matchKind = "title", matchText = "One Piece", minimumRating = 8, minimumVotes = 100 });

        CollectionAssert.AreEqual(new[] { 37854 }, found.results.Select(item => item.id).ToArray());
    }

    [TestMethod]
    public void onlyANamedTitleMayMatchOnASecondGenre()
    {
        List<int> onePiece = new List<int> { 10759, 35, 16 };

        Assert.IsTrue(TmdbMatchCriteria.genreFits(onePiece, new[] { 16 }, true));
        Assert.IsFalse(TmdbMatchCriteria.genreFits(onePiece, new[] { 16 }, false));
        Assert.IsTrue(TmdbMatchCriteria.genreFits(onePiece, Array.Empty<int>(), false));
    }

    [TestMethod]
    public void mixedSeparatorsAndTooManyNamesAreRejected()
    {
        Assert.IsNotNull(TmdbMatchCriteria.validate("cast", "Ann Actor, Bob Actor | Cat", "movie", 0));
        Assert.IsNotNull(TmdbMatchCriteria.validate("cast", "A1, B2, C3, D4, E5, F6", "movie", 0));
        Assert.IsNull(TmdbMatchCriteria.validate("cast", "Ann Actor | Bob Actor", "tv", 0));
    }

    [TestMethod]
    public async Task anUnknownActorIsReported()
    {
        TmdbApiClient client = newClient(new CastHandler());

        await Assert.ThrowsExactlyAsync<System.IO.InvalidDataException>(async () =>
            await client.discoverMoviesAsync(first, last, 1, 0, CancellationToken.None,
                new TmdbDiscoveryFilters { matchKind = "cast", matchText = "Nobody Known" }));
    }
}
