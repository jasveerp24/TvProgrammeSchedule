using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.Api;
using TvProgrammeSchedule.Core.Services;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class TmdbRequestConcurrencyTests
{
    private const string fakeToken = "test-token-not-a-real-credential";

    [TestMethod]
    public async Task atMostFourRequestsAreActiveIncludingLegacyCalls()
    {
        TaskCompletionSource<bool> fourStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using RequestHandler handler = new(async (path, number, token) =>
        {
            if (number == 4)
            {
                fourStarted.TrySetResult(true);
            }
            await release.Task.WaitAsync(token);
            return response(HttpStatusCode.OK, "{\"id\":10}");
        });
        using HttpClient http = createHttp(handler);
        TmdbApiClient client = new(http, fakeToken);
        Assert.IsTrue((await client.ValidateTokenAsync()).isValid);
        Task[] requests = Enumerable.Range(1, 12).Select(async id =>
        {
            if (id % 2 == 0)
            {
                using JsonDocument document = await client.GetMovieAsync(id);
            }
            else
            {
                await client.getMovieDetailsAsync(id);
            }
        }).ToArray();
        try
        {
            await fourStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.AreEqual(4, handler.dataRequests);
            Assert.AreEqual(4, handler.maximumActive);
        }
        finally
        {
            release.TrySetResult(true);
        }
        await Task.WhenAll(requests).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual(12, handler.dataRequests);
        Assert.AreEqual(4, handler.maximumActive);
        Assert.AreEqual(0, handler.active);
        Assert.AreEqual(1, handler.validations);
    }

    [TestMethod]
    public async Task rateLimitWaitsForRetryAfterThenSucceeds()
    {
        using RequestHandler handler = new((path, number, token) =>
        {
            if (number == 1)
            {
                return Task.FromResult(rateLimited(TimeSpan.FromSeconds(1)));
            }
            return Task.FromResult(response(HttpStatusCode.OK, "{\"id\":10}"));
        });
        using HttpClient http = createHttp(handler);
        TmdbApiClient client = new(http, fakeToken);
        await client.ValidateTokenAsync();
        Stopwatch timer = Stopwatch.StartNew();
        Assert.AreEqual(10, (await client.getMovieDetailsAsync(10)).id);
        Assert.IsTrue(timer.Elapsed >= TimeSpan.FromMilliseconds(900));
        Assert.AreEqual(2, handler.dataRequests);
        Assert.AreEqual(0, handler.active);
    }

    [TestMethod]
    public async Task missingRetryAfterUsesFallbackAndPausesOtherRequests()
    {
        Stopwatch timer = new();
        long nextRequestMilliseconds = 0;
        using RequestHandler handler = new((path, number, token) =>
        {
            if (number == 1)
            {
                timer.Start();
                return Task.FromResult(response(HttpStatusCode.TooManyRequests));
            }
            if (number == 2)
            {
                Interlocked.Exchange(ref nextRequestMilliseconds, timer.ElapsedMilliseconds);
            }
            return Task.FromResult(response(HttpStatusCode.OK, "{\"id\":10}"));
        });
        using HttpClient http = createHttp(handler);
        TmdbApiClient client = new(http, fakeToken);
        await client.ValidateTokenAsync();
        Task<TmdbMovieDetails> first = client.getMovieDetailsAsync(10);
        Task<TmdbMovieDetails> second = client.getMovieDetailsAsync(11);
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual(3, handler.dataRequests);
        Assert.IsTrue(Interlocked.Read(ref nextRequestMilliseconds) >= 900);
    }

    [TestMethod]
    public async Task rateLimitRetriesAreBoundedAndSlotsRemainUsable()
    {
        using RequestHandler handler = new((path, number, token) =>
        {
            if (number <= 3)
            {
                return Task.FromResult(rateLimited(TimeSpan.Zero));
            }
            return Task.FromResult(response(HttpStatusCode.OK, "{\"id\":10}"));
        });
        using HttpClient http = createHttp(handler);
        TmdbApiClient client = new(http, fakeToken);
        HttpRequestException error = await Assert.ThrowsExactlyAsync<HttpRequestException>(
            () => client.getMovieDetailsAsync(10));
        Assert.AreEqual<HttpStatusCode?>(HttpStatusCode.TooManyRequests, error.StatusCode);
        Assert.AreEqual(3, handler.dataRequests);
        Assert.AreEqual(10, (await client.getMovieDetailsAsync(10)).id);
        Assert.AreEqual(4, handler.dataRequests);
    }

    [TestMethod]
    public async Task excessiveRetryAfterFailsWithoutIgnoringProviderDelay()
    {
        using RequestHandler handler = new((path, number, token) =>
            Task.FromResult(rateLimited(TimeSpan.FromMinutes(5))));
        using HttpClient http = createHttp(handler);
        TmdbApiClient client = new(http, fakeToken);
        await Assert.ThrowsExactlyAsync<HttpRequestException>(() => client.getMovieDetailsAsync(10));
        await Assert.ThrowsExactlyAsync<HttpRequestException>(() => client.getMovieDetailsAsync(11));
        Assert.AreEqual(1, handler.dataRequests);
    }

    [TestMethod]
    public async Task unauthorizedResponseStopsQueuedAndInFlightRequests()
    {
        TaskCompletionSource<bool> fourStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> reject = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using RequestHandler handler = new(async (path, number, token) =>
        {
            if (number == 4)
            {
                fourStarted.TrySetResult(true);
            }
            if (number == 1)
            {
                await reject.Task.WaitAsync(token);
                return response(HttpStatusCode.Unauthorized, fakeToken);
            }
            await Task.Delay(Timeout.Infinite, token);
            return response(HttpStatusCode.OK);
        });
        using HttpClient http = createHttp(handler);
        TmdbApiClient client = new(http, fakeToken);
        Assert.IsTrue((await client.ValidateTokenAsync()).isValid);
        Task<TmdbMovieDetails>[] pending = Enumerable.Range(1, 12)
            .Select(id => client.getMovieDetailsAsync(id)).ToArray();
        try
        {
            await fourStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.AreEqual(4, handler.dataRequests);
        }
        finally
        {
            reject.TrySetResult(true);
        }
        foreach (Task<TmdbMovieDetails> task in pending)
        {
            TmdbTokenValidationException error = await Assert.ThrowsExactlyAsync<TmdbTokenValidationException>(
                () => task.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.AreEqual<HttpStatusCode?>(HttpStatusCode.Unauthorized, error.StatusCode);
            Assert.IsFalse(error.ToString().Contains(fakeToken));
        }
        Assert.AreEqual(4, handler.dataRequests);
        Assert.AreEqual(0, handler.active);
        Assert.AreEqual(TmdbTokenStatus.invalid, (await client.ValidateTokenAsync()).status);
        await Assert.ThrowsExactlyAsync<TmdbTokenValidationException>(() => client.GetMovieAsync(50));
        Assert.AreEqual(4, handler.dataRequests);
    }

    [TestMethod]
    public async Task transportFailuresReleaseAllSlotsAndHideCredentials()
    {
        using RequestHandler handler = new(async (path, number, token) =>
        {
            await Task.Delay(20, token);
            if (number <= 4)
            {
                throw new HttpRequestException("Simulated offline error " + fakeToken);
            }
            return response(HttpStatusCode.OK, "{\"id\":10}");
        });
        using HttpClient http = createHttp(handler);
        TmdbApiClient client = new(http, fakeToken);
        await client.ValidateTokenAsync();
        Task<TmdbMovieDetails>[] failed = Enumerable.Range(1, 4).Select(id => client.getMovieDetailsAsync(id)).ToArray();
        foreach (Task<TmdbMovieDetails> task in failed)
        {
            HttpRequestException error = await Assert.ThrowsExactlyAsync<HttpRequestException>(() => task);
            Assert.IsFalse(error.ToString().Contains(fakeToken));
        }
        Task<TmdbMovieDetails>[] success = Enumerable.Range(1, 4).Select(id => client.getMovieDetailsAsync(id)).ToArray();
        await Task.WhenAll(success).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual(8, handler.dataRequests);
        Assert.AreEqual(0, handler.active);
    }

    [TestMethod]
    public async Task cancelledQueuedRequestDoesNotReleaseAnUnownedSlot()
    {
        TaskCompletionSource<bool> fourStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using RequestHandler handler = new(async (path, number, token) =>
        {
            if (number == 4)
            {
                fourStarted.TrySetResult(true);
            }
            await release.Task.WaitAsync(token);
            return response(HttpStatusCode.OK, "{\"id\":10}");
        });
        using HttpClient http = createHttp(handler);
        using CancellationTokenSource cancellation = new();
        TmdbApiClient client = new(http, fakeToken);
        await client.ValidateTokenAsync();
        Task<TmdbMovieDetails>[] active = Enumerable.Range(1, 4).Select(id => client.getMovieDetailsAsync(id)).ToArray();
        try
        {
            await fourStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Task<TmdbMovieDetails> queued = client.getMovieDetailsAsync(5, cancellation.Token);
            cancellation.Cancel();
            try
            {
                await queued.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.Fail("Queued request should be cancelled.");
            }
            catch (OperationCanceledException)
            {
                // Expected: this is what the test checks.
            }
            Task<TmdbMovieDetails> next = client.getMovieDetailsAsync(6);
            Assert.AreEqual(4, handler.dataRequests);
            release.TrySetResult(true);
            await next.WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally
        {
            release.TrySetResult(true);
        }
        await Task.WhenAll(active).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual(5, handler.dataRequests);
        Assert.AreEqual(4, handler.maximumActive);
    }

    [TestMethod]
    public async Task sequentialAndConcurrentManifestReplayReturnEquivalentOrderedMetadata()
    {
        TmdbDatasetManifest manifest = new()
        {
            datasetVersion = "test-v1", minimumDate = "2015-01-01", maximumDate = "2026-11-22",
            movieIds = Enumerable.Range(1, 8).ToList(),
            series = Enumerable.Range(100, 4).Select(id => new TmdbManifestSeries
            {
                seriesId = id,
                episodes = new List<TmdbManifestEpisode>
                {
                    new() { episodeId = id * 10, seasonNumber = 1, episodeNumber = 1 },
                    new() { episodeId = id * 10 + 1, seasonNumber = 1, episodeNumber = 2 }
                }
            }).ToList()
        };
        using RequestHandler sequentialHandler = new(fixtureResponseAsync);
        using RequestHandler concurrentHandler = new(fixtureResponseAsync);
        using HttpClient sequentialHttp = createHttp(sequentialHandler);
        using HttpClient concurrentHttp = createHttp(concurrentHandler);
        TmdbDatasetManifestService sequential = new(new TmdbApiClient(sequentialHttp, fakeToken), false);
        TmdbDatasetManifestService concurrent = new(new TmdbApiClient(concurrentHttp, fakeToken), true);
        TmdbDatasetPreview first = await sequential.buildPreviewAsync(manifest);
        TmdbDatasetPreview second = await concurrent.buildPreviewAsync(manifest);
        Assert.AreEqual(JsonSerializer.Serialize(first), JsonSerializer.Serialize(second));
        Assert.AreEqual(1, sequentialHandler.maximumActive);
        Assert.IsTrue(concurrentHandler.maximumActive > 1 && concurrentHandler.maximumActive <= 4);
        Assert.AreEqual(16, concurrentHandler.dataRequests);
        Assert.AreEqual(sequentialHandler.dataRequests, concurrentHandler.dataRequests);
        Assert.AreEqual(1, concurrentHandler.validations);
    }

    private static async Task<HttpResponseMessage> fixtureResponseAsync(string path, int number, CancellationToken token)
    {
        string[] parts = path.Split('/');
        int id = int.Parse(parts[3]);
        await Task.Delay(15 + (4 - id % 4) * 10, token);
        if (parts[2] == "movie")
        {
            return response(HttpStatusCode.OK, JsonSerializer.Serialize(new
            {
                id, title = "Movie " + id, runtime = 90, release_date = "2020-01-01",
                genres = new[] { new { id = 28, name = "Action" } }, vote_average = 8.25m, vote_count = 100
            }));
        }
        if (parts.Length == 4)
        {
            return response(HttpStatusCode.OK, JsonSerializer.Serialize(new
            {
                id, name = "Series " + id, first_air_date = "2020-01-01",
                genres = new[] { new { id = 18, name = "Drama" } }, vote_average = 7.5m, vote_count = 20
            }));
        }
        return response(HttpStatusCode.OK, JsonSerializer.Serialize(new
        {
            season_number = 1,
            episodes = Enumerable.Range(0, 2).Select(index => new
            {
                id = id * 10 + index, name = "Episode " + index, runtime = 45,
                air_date = "2020-01-02", season_number = 1, episode_number = index + 1,
                vote_average = 7.75m, vote_count = 50
            }).ToArray()
        }));
    }

    private static HttpClient createHttp(HttpMessageHandler handler)
    {
        return new HttpClient(handler) { BaseAddress = new Uri("https://api.themoviedb.org/3/"), Timeout = TimeSpan.FromSeconds(15) };
    }

    private static HttpResponseMessage response(HttpStatusCode status, string json = "{}")
    {
        return new HttpResponseMessage(status) { Content = new StringContent(json) };
    }

    private static HttpResponseMessage rateLimited(TimeSpan delay)
    {
        HttpResponseMessage result = response(HttpStatusCode.TooManyRequests);
        result.Headers.RetryAfter = new RetryConditionHeaderValue(delay);
        return result;
    }

    private sealed class RequestHandler : HttpMessageHandler
    {
        private readonly Func<string, int, CancellationToken, Task<HttpResponseMessage>> send;
        private int requestCount;
        private int validationCount;
        private int activeCount;
        private int maximum;
        public int dataRequests => Volatile.Read(ref requestCount);
        public int validations => Volatile.Read(ref validationCount);
        public int active => Volatile.Read(ref activeCount);
        public int maximumActive => Volatile.Read(ref maximum);

        public RequestHandler(Func<string, int, CancellationToken, Task<HttpResponseMessage>> send)
        {
            this.send = send;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath == "/3/authentication")
            {
                Interlocked.Increment(ref validationCount);
                return response(HttpStatusCode.OK);
            }
            int activeNow = Interlocked.Increment(ref activeCount);
            int previousMaximum;
            do
            {
                previousMaximum = Volatile.Read(ref maximum);
                if (activeNow <= previousMaximum)
                {
                    break;
                }
            } while (Interlocked.CompareExchange(ref maximum, activeNow, previousMaximum) != previousMaximum);
            try
            {
                int number = Interlocked.Increment(ref requestCount);
                return await send(request.RequestUri.AbsolutePath, number, cancellationToken);
            }
            finally
            {
                Interlocked.Decrement(ref activeCount);
            }
        }
    }
}
