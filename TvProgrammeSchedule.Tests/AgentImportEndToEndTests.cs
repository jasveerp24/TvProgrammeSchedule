using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.Api;
using TvProgrammeSchedule.Core.Services;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Security;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests;

// Work plan step 18: the whole import, from the form to SQL Server, with a fake TMDB and no Gemini.
// Each run makes its own database from TvProgrammeSchedulingSystem.sql on the server in
// TVSCHEDULE_TEST_SQLSERVER and drops it at the end, so no real data is touched.
[TestClass]
[DoNotParallelize]
public class AgentImportEndToEndTests
{
    private static string? databaseName;
    private static string? masterConnection;
    private static DbContextOptions<TvScheduleContext> options = null!;

    private sealed class OneUserRepository : IUserRepository
    {
        private readonly User account;

        public OneUserRepository(UserRole role)
        {
            account = new User(1, "e2eadmin", PasswordHasher.HashPassword("Test-only password"), role);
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

    // Plays TMDB: 100 comedies and 40 dramas from 2019, every series has one season of 12 episodes.
    private sealed class FakeTmdb : HttpMessageHandler
    {
        public int requests;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref requests);
            string path = request.RequestUri!.AbsolutePath;
            string query = request.RequestUri.Query;
            string[] parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
            string? json = null;

            if (path == "/3/authentication")
            {
                json = "{}";
            }
            else if (path == "/3/genre/movie/list")
            {
                json = "{\"genres\":[{\"id\":35,\"name\":\"Comedy\"}]}";
            }
            else if (path == "/3/genre/tv/list")
            {
                json = "{\"genres\":[{\"id\":18,\"name\":\"Drama\"}]}";
            }
            else if (path == "/3/discover/movie")
            {
                json = discovery(900000, pageOf(query), 5, 35, "release_date", "2019-06-01");
            }
            else if (path == "/3/discover/tv")
            {
                json = discovery(910000, pageOf(query), 2, 18, "first_air_date", "2019-03-01");
            }
            else if (parts.Length == 3 && parts[1] == "movie")
            {
                json = $"{{\"id\":{parts[2]},\"title\":\"E2E Movie {parts[2]}\",\"runtime\":100," +
                    "\"release_date\":\"2019-06-01\",\"backdrop_path\":\"/e2e-movie.jpg\",\"vote_average\":7.1,\"vote_count\":250," +
                    "\"genres\":[{\"id\":35,\"name\":\"Comedy\"}]}";
            }
            else if (parts.Length == 3 && parts[1] == "tv")
            {
                json = $"{{\"id\":{parts[2]},\"name\":\"E2E Series {parts[2]}\",\"first_air_date\":\"2019-03-01\"," +
                    "\"backdrop_path\":\"/e2e-series.jpg\",\"vote_average\":7.4,\"vote_count\":300,\"genres\":[{\"id\":18,\"name\":\"Drama\"}]," +
                    "\"seasons\":[{\"season_number\":1,\"episode_count\":12}]}";
            }
            else if (parts.Length == 5 && parts[1] == "tv" && parts[3] == "season")
            {
                int seriesId = int.Parse(parts[2]);
                List<string> episodes = new List<string>();
                for (int number = 1; number <= 12; number++)
                {
                    episodes.Add($"{{\"id\":{seriesId * 100 + number},\"season_number\":1,\"episode_number\":{number}," +
                        $"\"name\":\"Episode {number}\",\"runtime\":45,\"still_path\":\"/e2e-episode.jpg\",\"air_date\":\"2019-03-{number:00}\"}}");
                }
                json = "{\"season_number\":1,\"episodes\":[" + string.Join(",", episodes) + "]}";
            }

            if (json == null)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            }
            HttpResponseMessage response = new HttpResponseMessage(HttpStatusCode.OK);
            response.Content = new StringContent(json, Encoding.UTF8, "application/json");
            return Task.FromResult(response);
        }

        private static int pageOf(string query)
        {
            foreach (string pair in query.TrimStart('?').Split('&'))
            {
                if (pair.StartsWith("page=", StringComparison.Ordinal))
                {
                    return int.Parse(pair.Substring(5));
                }
            }
            return 1;
        }

        private static string discovery(int firstId, int page, int totalPages, int genreId,
            string dateField, string date)
        {
            List<string> results = new List<string>();
            if (page <= totalPages)
            {
                for (int index = 1; index <= 20; index++)
                {
                    int id = firstId + (page - 1) * 20 + index;
                    results.Add($"{{\"id\":{id},\"genre_ids\":[{genreId}],\"{dateField}\":\"{date}\"}}");
                }
            }
            return $"{{\"page\":{page},\"total_pages\":{totalPages},\"total_results\":{totalPages * 20}," +
                "\"results\":[" + string.Join(",", results) + "]}";
        }
    }

    [ClassInitialize]
    public static async Task createDatabase(TestContext context)
    {
        string? server = Environment.GetEnvironmentVariable("TVSCHEDULE_TEST_SQLSERVER");
        if (string.IsNullOrWhiteSpace(server))
        {
            return;
        }
        SqlConnectionStringBuilder builder = new SqlConnectionStringBuilder(server);
        databaseName = "ChannelGuruAgentE2E_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        builder.InitialCatalog = "master";
        masterConnection = builder.ConnectionString;
        builder.InitialCatalog = databaseName;
        options = new DbContextOptionsBuilder<TvScheduleContext>().UseSqlServer(builder.ConnectionString).Options;

        // The real schema script, with the database name swapped, run batch by batch like sqlcmd.
        string script = File.ReadAllText(findSchemaScript()).Replace("TvProgrammeSchedulingSystem", databaseName);
        await using SqlConnection connection = new SqlConnection(masterConnection);
        await connection.OpenAsync();
        StringBuilder batch = new StringBuilder();
        foreach (string line in script.Split('\n'))
        {
            if (line.Trim().Equals("GO", StringComparison.OrdinalIgnoreCase))
            {
                await runBatchAsync(connection, batch.ToString());
                batch.Clear();
            }
            else
            {
                batch.AppendLine(line);
            }
        }
        await runBatchAsync(connection, batch.ToString());
    }

    [ClassCleanup]
    public static async Task dropDatabase()
    {
        if (databaseName == null || masterConnection == null)
        {
            return;
        }
        SqlConnection.ClearAllPools();
        await using SqlConnection connection = new SqlConnection(masterConnection);
        await connection.OpenAsync();
        await runBatchAsync(connection, $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
            $"DROP DATABASE [{databaseName}];");
    }

    private static async Task runBatchAsync(SqlConnection connection, string sql)
    {
        if (string.IsNullOrWhiteSpace(sql))
        {
            return;
        }
        await using SqlCommand command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static string findSchemaScript()
    {
        DirectoryInfo? folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder != null)
        {
            string candidate = Path.Combine(folder.FullName, "TvProgrammeSchedule.Core", "Data", "TvProgrammeSchedulingSystem.sql");
            if (File.Exists(candidate))
            {
                return candidate;
            }
            folder = folder.Parent;
        }
        throw new FileNotFoundException("TvProgrammeSchedulingSystem.sql was not found above the test folder.");
    }

    [TestInitialize]
    public void needsTestServer()
    {
        if (databaseName == null)
        {
            Assert.Inconclusive("Set TVSCHEDULE_TEST_SQLSERVER to a SQL Server test connection to run the end-to-end tests.");
        }
    }

    private static AuthenticationService signIn(UserRole role)
    {
        AuthenticationService session = new AuthenticationService(new OneUserRepository(role));
        Assert.IsTrue(session.Login("e2eadmin", "Test-only password"));
        return session;
    }

    private static TmdbApiClient fakeApi(FakeTmdb handler)
    {
        HttpClient httpClient = new HttpClient(handler);
        httpClient.BaseAddress = new Uri("https://api.themoviedb.org/3/");
        return new TmdbApiClient(httpClient, "e2e-test-token");
    }

    private static AgentImportRequest form()
    {
        return new AgentImportRequest
        {
            contentType = "both",
            yearFrom = 2019,
            yearTo = 2020,
            movieGenreIds = new List<int> { 35 },
            seriesGenreIds = new List<int> { 18 },
            movieCount = 10,
            seriesCount = 2,
            episodesPerSeries = 3,
            description = "highly rated"   // Run without AI ignores it
        };
    }

    // The Run without AI path in the form: the form's numbers, then Approve.
    private static async Task<(AgentImportProposal proposal, TmdbSeedResult result)> runWithoutAiAndApproveAsync()
    {
        CatalogueAgentService agent = new CatalogueAgentService(signIn(UserRole.Admin), options, fakeApi(new FakeTmdb()));
        AgentImportRequest request = form();
        AgentImportProposal proposal = new AgentImportProposal
        {
            movieCount = request.movieCount,
            seriesCount = request.seriesCount
        };
        await agent.buildManifestAsync(request, proposal, null, CancellationToken.None);
        Assert.AreEqual(string.Empty, proposal.selectionProblem);
        Assert.IsNotNull(proposal.manifest);
        TmdbSeedResult result = await agent.installAsync(proposal, null, CancellationToken.None);
        return (proposal, result);
    }

    private static async Task<int> countAsync(Func<TvScheduleContext, Task<int>> query)
    {
        await using TvScheduleContext database = new TvScheduleContext(options);
        return await query(database);
    }

    [TestMethod]
    public async Task setupSeedStillWorksAndAgentImportsSkipItsTitles()
    {
        // What TvProgrammeSchedule.Setup --seed does, without the console: plan, install, plan again.
        TmdbApiClient api = fakeApi(new FakeTmdb());
        TmdbFullCatalogueSelectionService selector = new TmdbFullCatalogueSelectionService(api);
        TmdbFullSelectionOptions selection = new TmdbFullSelectionOptions
        {
            minimumDate = new DateOnly(2019, 1, 1),
            maximumDate = new DateOnly(2020, 12, 31),
            movieGenreIds = new List<int> { 35 },
            seriesGenreIds = new List<int> { 18 },
            movieTarget = 5,
            seriesTarget = 1,
            episodeTarget = 3,
            maximumEpisodesPerSeries = 3
        };
        TmdbDatasetPreview preview = await selector.buildFullPreviewAsync(selection);
        TmdbDatasetManifestService manifests = new TmdbDatasetManifestService(api);
        TmdbDatasetManifest manifest = manifests.createManifest(preview, "setup-e2e",
            selection.minimumDate, selection.maximumDate);
        TmdbCatalogueSetupService setup = new TmdbCatalogueSetupService(options);

        Assert.IsFalse((await setup.getPlanAsync(manifest)).alreadyInstalled);
        TmdbSeedResult seeded = await setup.installAsync(manifest,
            (missing, token) => manifests.buildPreviewAsync(missing, token));
        Assert.AreEqual(5, seeded.imported.importedMovies);
        Assert.IsTrue((await setup.getPlanAsync(manifest)).alreadyInstalled);

        // An agent import afterwards adds only titles the Setup tool did not.
        (AgentImportProposal proposal, TmdbSeedResult result) = await runWithoutAiAndApproveAsync();
        Assert.AreEqual(10, result.imported.importedMovies);
        HashSet<int> seededIds = manifest.movieIds.ToHashSet();
        Assert.IsFalse(proposal.manifest!.movieIds.Any(id => seededIds.Contains(id)));
        Assert.AreEqual(0, await countAsync(database => database.Programmes.Where(item =>
            item.ExternalSource == "tmdb" && item.SeriesId == null &&
            (item.imageSource != "tmdb" || item.imagePath != "/e2e-movie.jpg")).CountAsync()));
        Assert.AreEqual(0, await countAsync(database => database.Programmes.Where(item =>
            item.ExternalSource == "tmdb" && item.SeriesId != null &&
            (item.imageSource != "tmdb" || item.imagePath != "/e2e-episode.jpg")).CountAsync()));
        Assert.AreEqual(0, await countAsync(database => database.SeriesList.Where(item =>
            item.ExternalSource == "tmdb" && (item.primaryGenreId == null ||
            item.imageSource != "tmdb" || item.imagePath != "/e2e-series.jpg")).CountAsync()));
    }

    [TestMethod]
    public async Task sameCriteriaTwiceAddsNewTitlesBothTimes()
    {
        (AgentImportProposal first, TmdbSeedResult firstResult) = await runWithoutAiAndApproveAsync();
        (AgentImportProposal second, TmdbSeedResult secondResult) = await runWithoutAiAndApproveAsync();

        // Fix A1: the second run skips everything the first one added.
        Assert.IsFalse(firstResult.alreadyInstalled);
        Assert.IsFalse(secondResult.alreadyInstalled);
        Assert.AreEqual(10, secondResult.imported.importedMovies);
        Assert.AreEqual(2, secondResult.imported.importedSeries);
        Assert.AreEqual(6, secondResult.imported.importedEpisodes);
        HashSet<int> firstMovies = first.manifest!.movieIds.ToHashSet();
        Assert.IsFalse(second.manifest!.movieIds.Any(id => firstMovies.Contains(id)));
        Assert.AreNotEqual(first.manifest.datasetVersion, second.manifest.datasetVersion);

        // Both imports are in the history, and every title is in the database once.
        TmdbAdminCatalogueService catalogue = new TmdbAdminCatalogueService(signIn(UserRole.Admin), options, fakeApi(new FakeTmdb()));
        TmdbCatalogueStatus history = await catalogue.getHistoryAsync();
        List<string> versions = history.installedVersions.Select(item => item.datasetVersion).ToList();
        CollectionAssert.Contains(versions, first.manifest.datasetVersion);
        CollectionAssert.Contains(versions, second.manifest.datasetVersion);
        int duplicates = await countAsync(database => database.Programmes
            .Where(programme => programme.ExternalSource == "tmdb" && programme.SeriesId == null && programme.ExternalId.HasValue)
            .GroupBy(programme => programme.ExternalId)
            .CountAsync(group => group.Count() > 1));
        Assert.AreEqual(0, duplicates);
    }

    [TestMethod]
    public async Task runWithoutAiNeedsNoGeminiKey()
    {
        string? savedKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        Environment.SetEnvironmentVariable("GEMINI_API_KEY", null);
        try
        {
            CatalogueAgentService agent = new CatalogueAgentService(signIn(UserRole.Admin), options, fakeApi(new FakeTmdb()));

            // The AI button gives our own message instead of calling Gemini...
            InvalidOperationException error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
                () => agent.runAsync(form(), CancellationToken.None));
            StringAssert.Contains(error.Message, "GEMINI_API_KEY");

            // ...and Run without AI still imports.
            (AgentImportProposal proposal, TmdbSeedResult result) = await runWithoutAiAndApproveAsync();
            Assert.AreEqual(10, result.imported.importedMovies);
        }
        finally
        {
            Environment.SetEnvironmentVariable("GEMINI_API_KEY", savedKey);
        }
    }

    [TestMethod]
    public async Task nonAdminCannotImportAndNothingIsWritten()
    {
        int importsBefore = await countAsync(database => database.seedHistoryRecords.CountAsync());
        AuthenticationService scheduler = signIn(UserRole.Scheduler);

        Assert.ThrowsExactly<UnauthorizedAccessException>(
            () => new CatalogueAgentService(scheduler, options, fakeApi(new FakeTmdb())));
        Assert.ThrowsExactly<UnauthorizedAccessException>(
            () => new TmdbAdminCatalogueService(scheduler, options, fakeApi(new FakeTmdb())));

        // An admin who is signed out mid-session is refused at Approve.
        AuthenticationService admin = signIn(UserRole.Admin);
        CatalogueAgentService agent = new CatalogueAgentService(admin, options, fakeApi(new FakeTmdb()));
        AgentImportProposal proposal = new AgentImportProposal { movieCount = 10, seriesCount = 2 };
        await agent.buildManifestAsync(form(), proposal, null, CancellationToken.None);
        admin.Logout();
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(
            () => agent.installAsync(proposal, null, CancellationToken.None));

        Assert.AreEqual(importsBefore, await countAsync(database => database.seedHistoryRecords.CountAsync()));
    }
}
