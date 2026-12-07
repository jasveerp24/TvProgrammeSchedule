using System;
using System.Net;
using System.Net.Http;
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

[TestClass]
public class TmdbAdminCatalogueTests
{
    private static readonly string passwordHash = PasswordHasher.HashPassword("catalogue-test-password");

    [TestMethod]
    public void rejectsNonAdminAndUnauthenticatedSessions()
    {
        using CountingHandler handler = new CountingHandler();
        using HttpClient http = createClient(handler);
        TmdbApiClient api = new TmdbApiClient(http, "test-token");
        var options = createOptions();
        foreach (UserRole role in new[] { UserRole.Viewer, UserRole.Scheduler })
        {
            AuthenticationService session = createSession(role);
            Assert.ThrowsExactly<UnauthorizedAccessException>(() =>
                new TmdbAdminCatalogueService(session, options, api));
        }
        AuthenticationService signedOut = createSession(UserRole.Admin);
        signedOut.Logout();
        Assert.ThrowsExactly<UnauthorizedAccessException>(() =>
            new TmdbAdminCatalogueService(signedOut, options, api));
        Assert.AreEqual(0, handler.requests);
    }

    [TestMethod]
    public async Task checksPermissionsAgainForEveryOperation()
    {
        using CountingHandler handler = new CountingHandler();
        using HttpClient http = createClient(handler);
        AuthenticationService session = createSession(UserRole.Admin);
        var options = createOptions();
        TmdbAdminCatalogueService service = new TmdbAdminCatalogueService(session, options, new TmdbApiClient(http, "test-token"));
        session.Logout();
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(async () => await service.getStatusAsync(createManifest()));
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(async () => await service.getHistoryAsync());
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(async () => await service.validateTokenAsync());
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(async () => await service.installAsync(createManifest()));
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(async () =>
            await service.installPreviewAsync(createManifest(), new TmdbDatasetPreview()));
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(async () => await service.refreshRatingsAsync());
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(async () => await service.refreshMissingArtworkAsync());
        Assert.AreEqual(0, handler.requests);
    }

    [TestMethod]
    public async Task statusRequiresNoTokenOrHttpRequests()
    {
        using CountingHandler handler = new CountingHandler();
        using HttpClient http = createClient(handler);
        TmdbAdminCatalogueService service = new TmdbAdminCatalogueService(createSession(UserRole.Admin), createOptions(), new TmdbApiClient(http, null));
        TmdbCatalogueStatus status = await service.getStatusAsync(createManifest());
        Assert.IsFalse(status.plan.alreadyInstalled);
        Assert.AreEqual(1, status.plan.missingMovies);
        Assert.AreEqual(0, status.installedVersions.Count);
        Assert.AreEqual(0, handler.requests);
    }

    [TestMethod]
    public async Task installsAndThenSkipsCompletedVersionWithoutApi()
    {
        using CountingHandler handler = new CountingHandler();
        using HttpClient http = createClient(handler);
        var options = createOptions();
        var session = createSession(UserRole.Admin);
        TmdbAdminCatalogueService service = new TmdbAdminCatalogueService(session, options, new TmdbApiClient(http, "test-token"));
        TmdbSeedResult installed = await service.installAsync(createManifest());
        Assert.AreEqual(1, installed.imported.importedMovies);
        Assert.AreEqual(2, handler.requests);
        TmdbAdminCatalogueService offline = new TmdbAdminCatalogueService(session, options, new TmdbApiClient(http, null));
        Assert.IsTrue((await offline.getStatusAsync(createManifest())).plan.alreadyInstalled);
        Assert.IsTrue((await offline.installAsync(createManifest())).alreadyInstalled);
        Assert.AreEqual(2, handler.requests);
        await using TvScheduleContext database = new TvScheduleContext(options);
        Assert.AreEqual(1, await database.Programmes.CountAsync());
        Assert.AreEqual(1, await database.seedHistoryRecords.CountAsync());
    }

    // Step 13 (fix A4): installing a downloaded preview makes no TMDB requests.
    [TestMethod]
    public async Task installsDownloadedPreviewWithoutDownloadingAgain()
    {
        using CountingHandler handler = new CountingHandler();
        using HttpClient http = createClient(handler);
        var options = createOptions();
        TmdbApiClient api = new TmdbApiClient(http, "test-token");
        TmdbDatasetPreview preview = await new TmdbDatasetManifestService(api).buildPreviewAsync(createManifest());
        int requestsAfterDownload = handler.requests;
        TmdbAdminCatalogueService service = new TmdbAdminCatalogueService(createSession(UserRole.Admin), options, api);

        TmdbSeedResult installed = await service.installPreviewAsync(createManifest(), preview);

        Assert.AreEqual(1, installed.imported.importedMovies);
        Assert.AreEqual(requestsAfterDownload, handler.requests);
        await using TvScheduleContext database = new TvScheduleContext(options);
        Assert.AreEqual(1, await database.Programmes.CountAsync());
        Assert.AreEqual(1, await database.seedHistoryRecords.CountAsync());
    }

    // Step 14: the Import History tab reads past imports without a manifest or TMDB.
    [TestMethod]
    public async Task historyListsPastImportsWithoutApi()
    {
        using CountingHandler handler = new CountingHandler();
        using HttpClient http = createClient(handler);
        var options = createOptions();
        TmdbAdminCatalogueService service = new TmdbAdminCatalogueService(createSession(UserRole.Admin), options, new TmdbApiClient(http, "test-token"));
        Assert.AreEqual(0, (await service.getHistoryAsync()).installedVersions.Count);
        await service.installAsync(createManifest());
        int requestsAfterInstall = handler.requests;

        TmdbCatalogueStatus history = await service.getHistoryAsync();

        Assert.AreEqual(1, history.installedVersions.Count);
        Assert.AreEqual(requestsAfterInstall, handler.requests);
    }

    [TestMethod]
    public async Task missingTokenDoesNotInstallCatalogue()
    {
        using CountingHandler handler = new CountingHandler();
        using HttpClient http = createClient(handler);
        var options = createOptions();
        TmdbAdminCatalogueService service = new TmdbAdminCatalogueService(createSession(UserRole.Admin), options, new TmdbApiClient(http, null));
        Assert.AreEqual(TmdbTokenStatus.missing, (await service.validateTokenAsync()).status);
        await Assert.ThrowsExactlyAsync<TmdbTokenValidationException>(async () => await service.installAsync(createManifest()));
        Assert.AreEqual(0, handler.requests);
        await using TvScheduleContext database = new TvScheduleContext(options);
        Assert.AreEqual(0, await database.Programmes.CountAsync());
        Assert.AreEqual(0, await database.seedHistoryRecords.CountAsync());
    }

    [TestMethod]
    public async Task ratingRefreshUsesExistingRecordsAndKeepsHistory()
    {
        using CountingHandler handler = new CountingHandler();
        using HttpClient http = createClient(handler);
        var options = createOptions();
        TmdbAdminCatalogueService service = new TmdbAdminCatalogueService(createSession(UserRole.Admin), options, new TmdbApiClient(http, "test-token"));
        await service.installAsync(createManifest());
        handler.ratingJson = "9.2";
        TmdbRatingRefreshResult result = await service.refreshRatingsAsync();
        Assert.AreEqual(1, result.moviesUpdated);
        await using TvScheduleContext database = new TvScheduleContext(options);
        Programme movie = await database.Programmes.SingleAsync();
        Assert.AreEqual(9.2m, movie.AudienceRating.GetValueOrDefault());
        Assert.AreEqual(1, await database.seedHistoryRecords.CountAsync());
        Assert.AreEqual(3, handler.requests);
    }

    [TestMethod]
    public async Task cancelledInstallLeavesNoRecordsOrHistory()
    {
        using CountingHandler handler = new CountingHandler();
        using HttpClient http = createClient(handler);
        var options = createOptions();
        TmdbAdminCatalogueService service = new TmdbAdminCatalogueService(createSession(UserRole.Admin), options, new TmdbApiClient(http, "test-token"));
        using CancellationTokenSource cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        bool cancelled = false;
        try
        {
            await service.installAsync(createManifest(), cancellationToken: cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }
        Assert.IsTrue(cancelled);
        Assert.AreEqual(0, handler.requests);
        await using TvScheduleContext database = new TvScheduleContext(options);
        Assert.AreEqual(0, await database.Programmes.CountAsync());
        Assert.AreEqual(0, await database.seedHistoryRecords.CountAsync());
    }

    [TestMethod]
    public async Task missingArtworkRefreshKeepsHistoryAndDoesNotFetchAgainWhenPresent()
    {
        using CountingHandler handler = new CountingHandler();
        using HttpClient http = createClient(handler);
        var options = createOptions();
        TmdbAdminCatalogueService service = new TmdbAdminCatalogueService(createSession(UserRole.Admin), options,
            new TmdbApiClient(http, "test-token"));
        await service.installAsync(createManifest());
        handler.includeArtwork = true;
        TmdbArtworkRefreshResult result = await service.refreshMissingArtworkAsync();
        Assert.AreEqual(1, result.moviesUpdated);
        int requestsAfterRefresh = handler.requests;
        Assert.AreEqual(0, (await service.refreshMissingArtworkAsync()).moviesUpdated);
        Assert.AreEqual(requestsAfterRefresh, handler.requests);
        await using TvScheduleContext database = new TvScheduleContext(options);
        Assert.AreEqual("/provider-backdrop.jpg", (await database.Programmes.SingleAsync()).imagePath);
        Assert.AreEqual(1, await database.seedHistoryRecords.CountAsync());
    }

    [TestMethod]
    public async Task approvedPreviewSavesArtworkWithoutAnotherRequest()
    {
        using CountingHandler handler = new CountingHandler();
        handler.includeArtwork = true;
        using HttpClient http = createClient(handler);
        var options = createOptions();
        TmdbApiClient api = new TmdbApiClient(http, "test-token");
        TmdbDatasetPreview preview = await new TmdbDatasetManifestService(api).buildPreviewAsync(createManifest());
        int requestCount = handler.requests;
        TmdbAdminCatalogueService service = new TmdbAdminCatalogueService(createSession(UserRole.Admin), options, api);
        await service.installPreviewAsync(createManifest(), preview);
        Assert.AreEqual(requestCount, handler.requests);
        await using TvScheduleContext database = new TvScheduleContext(options);
        Assert.AreEqual("/provider-backdrop.jpg", (await database.Programmes.SingleAsync()).imagePath);
    }

    [TestMethod]
    public async Task missingArtworkRefreshPreservesManualAndCustomArtwork()
    {
        using CountingHandler handler = new CountingHandler();
        using HttpClient http = createClient(handler);
        var options = createOptions();
        TmdbAdminCatalogueService service = new TmdbAdminCatalogueService(createSession(UserRole.Admin), options,
            new TmdbApiClient(http, "test-token"));
        await service.installAsync(createManifest());
        await using (TvScheduleContext database = new TvScheduleContext(options))
        {
            Programme movie = await database.Programmes.SingleAsync();
            CustomArtwork artwork = new CustomArtwork
            {
                imageData = new byte[] { 255, 216, 255, 217 }, contentType = "image/jpeg", createdAtUtc = DateTime.UtcNow
            };
            database.customArtworkRecords.Add(artwork);
            await database.SaveChangesAsync();
            movie.imageSource = "custom";
            movie.customImageId = artwork.imageId;
            database.Programmes.Add(new Programme
            {
                Title = "Manual", DurationMinutes = 60, GenreId = movie.GenreId
            });
            await database.SaveChangesAsync();
        }
        handler.includeArtwork = true;
        int requestsBefore = handler.requests;
        Assert.AreEqual(0, (await service.refreshMissingArtworkAsync()).moviesUpdated);
        Assert.AreEqual(requestsBefore, handler.requests);
        await using TvScheduleContext verification = new TvScheduleContext(options);
        Assert.AreEqual("custom", (await verification.Programmes.SingleAsync(item => item.ExternalId == 123)).imageSource);
        Assert.IsNull((await verification.Programmes.SingleAsync(item => item.Title == "Manual")).imagePath);
    }

    [TestMethod]
    public async Task refreshMissingGenreEvenWhenSeriesArtworkAlreadyExists()
    {
        using CountingHandler handler = new CountingHandler();
        using HttpClient http = createClient(handler);
        var options = createOptions();
        var service = new TmdbAdminCatalogueService(createSession(UserRole.Admin), options, new TmdbApiClient(http, "test-token"));
        await using (var database = new TvScheduleContext(options))
        {
            database.SeriesList.Add(new Series { SeriesName = "Existing", ExternalId = 600, ExternalSource = "tmdb", imageSource = "default", imagePath = "general" });
            await database.SaveChangesAsync();
        }
        var result = await service.refreshMissingArtworkAsync();
        Assert.AreEqual(1, result.seriesGenresUpdated);
        Assert.AreEqual(0, result.seriesUpdated);
        int requestCount = handler.requests;
        Assert.AreEqual(0, (await service.refreshMissingArtworkAsync()).seriesGenresUpdated);
        Assert.AreEqual(requestCount, handler.requests);
        await using var verification = new TvScheduleContext(options);
        Series series = await verification.SeriesList.SingleAsync();
        Assert.AreEqual("general", series.imagePath);
        Assert.AreEqual((await verification.Genres.SingleAsync()).GenreId, series.primaryGenreId);
    }

    private static DbContextOptions<TvScheduleContext> createOptions()
    {
        return new DbContextOptionsBuilder<TvScheduleContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
    }

    private static HttpClient createClient(CountingHandler handler)
    {
        return new HttpClient(handler, false) { BaseAddress = new Uri("https://api.themoviedb.org/3/") };
    }

    private static AuthenticationService createSession(UserRole role)
    {
        AuthenticationService session = new AuthenticationService(new TestRepository(new User(1, "test-user", passwordHash, role)));
        Assert.IsTrue(session.Login("test-user", "catalogue-test-password"));
        return session;
    }

    private static TmdbDatasetManifest createManifest()
    {
        return new TmdbDatasetManifest
        {
            datasetVersion = "channelguru-v1", minimumDate = "2015-01-01", maximumDate = "2026-11-22",
            movieIds = new System.Collections.Generic.List<int> { 123 }
        };
    }

    private sealed class TestRepository : IUserRepository
    {
        private readonly User user;
        public TestRepository(User user) { this.user = user; }
        public User? GetByUsername(string username)
        {
            if (username == user.Username) return user;
            return null;
        }
    }

    private sealed class CountingHandler : HttpMessageHandler
    {
        public int requests;
        public string ratingJson = "8.1";
        public bool includeArtwork;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref requests);
            string json = """{"id":123,"title":"Example","overview":"Test","runtime":90,"release_date":"2020-01-01","adult":false,"genres":[{"id":18,"name":"Drama"}],"vote_average":8.1,"vote_count":12}""".Replace("8.1", ratingJson, StringComparison.Ordinal);
            if (includeArtwork)
            {
                json = json.Insert(1, "\"backdrop_path\":\"/provider-backdrop.jpg\",");
            }
            if (request.RequestUri!.AbsolutePath.EndsWith("/tv/600", StringComparison.Ordinal))
            {
                json = """{"id":600,"name":"Example series","backdrop_path":"/series.jpg","genres":[{"id":18,"name":"Drama"}]}""";
            }
            if (request.RequestUri!.AbsolutePath.EndsWith("/authentication", StringComparison.Ordinal))
            {
                json = """{"success":true}""";
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        }
    }
}
