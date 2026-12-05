using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.Api;
using TvProgrammeSchedule.Core.Services;
using TvProgrammeSchedulingSystem.Security;

namespace TvProgrammeSchedule.Tests;

// Work plan step 10: counts the TMDB requests and time of a full 200 / 30 / 300 selection.
// It calls the real TMDB API, so it only runs when RUN_LIVE_TMDB=1 is set.
[TestClass]
public class tmdbLoadMeasurementTests
{
    // Counts every request (retries included) by its first path part, e.g. "movie" or "discover".
    private sealed class countingHandler : DelegatingHandler
    {
        public ConcurrentDictionary<string, int> counts { get; } = new();

        public countingHandler() : base(new HttpClientHandler { AllowAutoRedirect = false })
        {
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string[] parts = request.RequestUri!.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            string kind = "other";
            if (parts.Length > 1)
            {
                kind = parts[1];
            }
            if (kind == "tv" && parts.Length > 3)
            {
                kind = "tv season";
            }
            counts.AddOrUpdate(kind, 1, (key, value) => value + 1);
            return base.SendAsync(request, cancellationToken);
        }
    }

    [TestMethod]
    [Timeout(1800000)]
    public async Task measureFullSelectionLoad()
    {
        envFile.load(AppContext.BaseDirectory);
        if (Environment.GetEnvironmentVariable("RUN_LIVE_TMDB") != "1")
        {
            Assert.Inconclusive("Live test skipped. Set RUN_LIVE_TMDB=1 to run it.");
        }
        string? token = Environment.GetEnvironmentVariable("TMDB_READ_ACCESS_TOKEN");
        if (string.IsNullOrWhiteSpace(token))
        {
            Assert.Inconclusive("TMDB_READ_ACCESS_TOKEN is not set in .env.");
        }

        countingHandler handler = new countingHandler();
        using HttpClient httpClient = new HttpClient(handler);
        httpClient.BaseAddress = new Uri("https://api.themoviedb.org/3/");
        httpClient.Timeout = TimeSpan.FromSeconds(30);
        tmdbFullCatalogueSelectionService service =
            new tmdbFullCatalogueSelectionService(new TmdbApiClient(httpClient, token));

        Stopwatch timer = Stopwatch.StartNew();
        tmdbDatasetPreview preview = await service.buildFullPreviewAsync(new tmdbFullSelectionOptions());
        timer.Stop();

        int total = handler.counts.Values.Sum();
        Console.WriteLine($"Selected {preview.movies.Count} movies, {preview.series.Count} series, " +
            $"{preview.episodeCount} episodes.");
        Console.WriteLine($"TMDB requests: {total} in {timer.Elapsed.TotalSeconds:F1} s " +
            $"({total / timer.Elapsed.TotalSeconds:F1} requests per second).");
        foreach (string kind in handler.counts.Keys.OrderBy(key => key))
        {
            Console.WriteLine($"  {kind}: {handler.counts[kind]}");
        }
        Assert.AreEqual(200, preview.movies.Count);
    }
}
