using System;
using System.Collections.Generic;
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
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Security;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests;

// Work plan step 12: a proposal becomes a manifest held in memory.
[TestClass]
public class CatalogueAgentManifestTests
{
    private sealed class OneUserRepository : IUserRepository
    {
        private readonly User account;

        public OneUserRepository(UserRole role)
        {
            account = new User(1, "agentadmin", PasswordHasher.HashPassword("Test-only password"), role);
        }

        public User? GetByUsername(string username)
        {
            if (username == account.Username)
            {
                return account;
            }
            return null;
        }
    }

    // A TMDB that knows the genres but has no titles, so every selection falls short.
    private sealed class EmptyTmdbHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;
            if (path == "/3/authentication")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            }
            string json = "{\"page\":1,\"total_pages\":1,\"total_results\":0,\"results\":[]}";
            if (path.StartsWith("/3/genre/"))
            {
                json = "{\"genres\":[{\"id\":35,\"name\":\"Comedy\"},{\"id\":18,\"name\":\"Drama\"}]}";
            }
            HttpResponseMessage response = new HttpResponseMessage(HttpStatusCode.OK);
            response.Content = new StringContent(json, Encoding.UTF8, "application/json");
            return Task.FromResult(response);
        }
    }

    private static CatalogueAgentService newAgent(TmdbApiClient apiClient)
    {
        AuthenticationService session = new AuthenticationService(new OneUserRepository(UserRole.Admin));
        Assert.IsTrue(session.Login("agentadmin", "Test-only password"));
        DbContextOptions<TvScheduleContext> options = new DbContextOptionsBuilder<TvScheduleContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new CatalogueAgentService(session, options, apiClient);
    }

    private static TmdbApiClient emptyTmdb()
    {
        HttpClient httpClient = new HttpClient(new EmptyTmdbHandler());
        httpClient.BaseAddress = new Uri("https://api.themoviedb.org/3/");
        return new TmdbApiClient(httpClient, "test-token");
    }

    private static AgentImportRequest formRequest()
    {
        return new AgentImportRequest
        {
            contentType = "both",
            yearFrom = 2018,
            yearTo = 2020,
            movieGenreIds = new List<int> { 35 },
            seriesGenreIds = new List<int> { 18 },
            movieCount = 10,
            seriesCount = 2,
            episodesPerSeries = 3
        };
    }

    [TestMethod]
    public void selectionUsesTheFormTheProposalAndComputedEpisodes()
    {
        AgentImportProposal proposal = new AgentImportProposal
        {
            movieCount = 8,
            seriesCount = 2,
            minimumRating = 7,
            language = "en"
        };
        HashSet<int> movies = new HashSet<int> { 5 };

        TmdbFullSelectionOptions options = CatalogueAgentService.createSelectionOptions(
            formRequest(), proposal, movies, new HashSet<int>());

        Assert.AreEqual(new DateOnly(2018, 1, 1), options.minimumDate);
        Assert.AreEqual(new DateOnly(2020, 12, 31), options.maximumDate);
        CollectionAssert.AreEqual(new List<int> { 35 }, options.movieGenreIds);
        Assert.AreEqual(8, options.movieTarget);
        Assert.AreEqual(6, options.episodeTarget);
        Assert.AreEqual(3, options.maximumEpisodesPerSeries);
        Assert.AreEqual("en", options.filters.language);
        Assert.IsTrue(options.existingMovieIds.Contains(5));
        TmdbFullCatalogueSelectionService.validateOptions(options);
    }

    [TestMethod]
    public void picksBringTheirOwnEpisodeCounts()
    {
        // Jujutsu Kaisen x2 and Chainsaw Man x3: uneven, but each within the form's 3 per series.
        AgentImportProposal proposal = new AgentImportProposal
        {
            movieCount = 0,
            seriesCount = 2,
            seriesPicks = new List<SeriesPick>
            {
                new SeriesPick { title = "Jujutsu Kaisen", seasonNumbers = new List<int> { 1 }, episodeCount = 2 },
                new SeriesPick { title = "Chainsaw Man", seasonNumbers = new List<int> { 1 }, episodeCount = 3 }
            }
        };

        TmdbFullSelectionOptions options = CatalogueAgentService.createSelectionOptions(
            formRequest(), proposal, new HashSet<int>(), new HashSet<int>());

        Assert.AreEqual(2, options.seriesTarget);
        Assert.AreEqual(5, options.episodeTarget);
        // Movie groups must add up to the number of movies.
        options.moviePicks = new List<MoviePick> { new MoviePick { matchKind = "cast", matchText = "Tom Holland", movieCount = 2 } };
        Assert.ThrowsExactly<ArgumentException>(() => TmdbFullCatalogueSelectionService.validateOptions(options));
        options.moviePicks.Clear();
        TmdbFullCatalogueSelectionService.validateOptions(options);
        options.episodeTarget = 6;
        Assert.ThrowsExactly<ArgumentException>(() => TmdbFullCatalogueSelectionService.validateOptions(options));
    }

    [TestMethod]
    public async Task shortSelectionIsReportedNotThrown()
    {
        CatalogueAgentService agent = newAgent(emptyTmdb());
        AgentImportProposal proposal = new AgentImportProposal { movieCount = 10, seriesCount = 2 };

        await agent.buildManifestAsync(formRequest(), proposal, null, CancellationToken.None);

        Assert.IsNull(proposal.manifest);
        StringAssert.Contains(proposal.selectionProblem, "Only 0/");
    }

    [TestMethod]
    public async Task proposalAboveTheFormIsRefused()
    {
        CatalogueAgentService agent = newAgent(emptyTmdb());
        AgentImportProposal proposal = new AgentImportProposal { movieCount = 11, seriesCount = 2 };

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => agent.buildManifestAsync(formRequest(), proposal, null, CancellationToken.None));
    }

    [TestMethod]
    public async Task approveWithoutASelectionIsRefused()
    {
        CatalogueAgentService agent = newAgent(emptyTmdb());

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => agent.installAsync(new AgentImportProposal(), null, CancellationToken.None));
    }

    // Run without AI against the real TMDB: the form's numbers, no Gemini.
    // It only runs when RUN_LIVE_TMDB=1 is set.
    [TestMethod]
    public async Task liveFormProposalBuildsAManifest()
    {
        EnvFile.load(AppContext.BaseDirectory);
        if (Environment.GetEnvironmentVariable("RUN_LIVE_TMDB") != "1")
        {
            Assert.Inconclusive("Live test skipped. Set RUN_LIVE_TMDB=1 to run it.");
        }
        HttpClient httpClient = new HttpClient();
        httpClient.BaseAddress = new Uri("https://api.themoviedb.org/3/");
        CatalogueAgentService agent = newAgent(new TmdbApiClient(httpClient,
            Environment.GetEnvironmentVariable("TMDB_READ_ACCESS_TOKEN")));
        AgentImportProposal proposal = new AgentImportProposal
        {
            movieCount = 10,
            seriesCount = 2,
            minimumRating = 7,
            minimumVotes = 100,
            language = "en"
        };

        await agent.buildManifestAsync(formRequest(), proposal, message => Console.WriteLine(message),
            CancellationToken.None);

        Assert.AreEqual(string.Empty, proposal.selectionProblem);
        Assert.IsNotNull(proposal.manifest);
        Console.WriteLine("Manifest " + proposal.manifest.datasetVersion + ": " +
            string.Join(", ", proposal.preview!.movies.Select(movie => movie.title)));
        Assert.AreEqual(10, proposal.manifest.movieIds.Count);
        Assert.AreEqual(2, proposal.manifest.series.Count);
        Assert.AreEqual(6, proposal.manifest.series.Sum(series => series.episodes.Count));
    }
}
