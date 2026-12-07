using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.Api;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class TmdbTokenValidationTests
{
    private const string fakeToken = "test-token-not-a-real-credential";

    [TestMethod]
    public async Task fiftyConcurrentCallersShareOneValidationRequest()
    {
        TaskCompletionSource<bool> release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using ValidationHandler handler = new(async (request, number) =>
        {
            await release.Task;
            return response(HttpStatusCode.OK);
        });
        using HttpClient httpClient = createClient(handler);
        TmdbApiClient client = new(httpClient, fakeToken);
        TaskCompletionSource<bool> start = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> allStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int startedCount = 0;
        Task<TmdbTokenValidationResult>[] callers = Enumerable.Range(0, 50)
            .Select(_ => Task.Run(async () =>
            {
                await start.Task;
                Task<TmdbTokenValidationResult> validation = client.ValidateTokenAsync();
                if (Interlocked.Increment(ref startedCount) == 50)
                {
                    allStarted.TrySetResult(true);
                }
                return await validation;
            })).ToArray();
        start.TrySetResult(true);
        try
        {
            await allStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.AreEqual(1, handler.requestCount);
            Assert.IsTrue(callers.All(task => !task.IsCompleted));
        }
        finally
        {
            release.TrySetResult(true);
        }
        TmdbTokenValidationResult[] results = await Task.WhenAll(callers).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.IsTrue(results.All(result => result.isValid));
        Assert.IsTrue(results.All(result => ReferenceEquals(results[0], result)));
        Assert.AreEqual(1, handler.requestCount);
        Assert.AreSame(results[0], await client.ValidateTokenAsync());
        Assert.AreEqual(1, handler.requestCount);
    }

    [TestMethod]
    public async Task missingTokenRequiresNoHttpRequest()
    {
        using ValidationHandler handler = new((request, number) => Task.FromResult(response(HttpStatusCode.OK)));
        using HttpClient httpClient = createClient(handler);
        TmdbApiClient client = new(httpClient, "  ");
        TmdbTokenValidationResult result = await client.ValidateTokenAsync();
        Assert.AreEqual(TmdbTokenStatus.missing, result.status);
        StringAssert.Contains(result.message, "TMDB_READ_ACCESS_TOKEN");
        await Assert.ThrowsExactlyAsync<TmdbTokenValidationException>(() => client.getMovieDetailsAsync(10));
        Assert.AreEqual(0, handler.requestCount);
    }

    [TestMethod]
    public async Task invalidTokenIsCachedAndCannotReachCatalogueEndpoints()
    {
        using ValidationHandler handler = new((request, number) => Task.FromResult(response(HttpStatusCode.Unauthorized, fakeToken)));
        using HttpClient httpClient = createClient(handler);
        TmdbApiClient client = new(httpClient, fakeToken);
        TmdbTokenValidationResult first = await client.ValidateTokenAsync();
        Assert.AreEqual(TmdbTokenStatus.invalid, first.status);
        Assert.AreEqual<HttpStatusCode?>(HttpStatusCode.Unauthorized, first.httpStatus);
        Assert.AreSame(first, await client.ValidateTokenAsync());
        TmdbTokenValidationException error = await Assert.ThrowsExactlyAsync<TmdbTokenValidationException>(
            () => client.GetMovieAsync(10));
        Assert.IsFalse(first.message.Contains(fakeToken));
        Assert.IsFalse(error.ToString().Contains(fakeToken));
        Assert.AreEqual(1, handler.requestCount);
    }

    [TestMethod]
    public async Task temporaryNetworkFailureCanBeRetriedWithoutLeakingToken()
    {
        using ValidationHandler handler = new((request, number) =>
        {
            if (number == 1)
            {
                throw new HttpRequestException("Simulated sensitive transport error: " + fakeToken);
            }
            return Task.FromResult(response(HttpStatusCode.OK));
        });
        using HttpClient httpClient = createClient(handler);
        TmdbApiClient client = new(httpClient, fakeToken);
        TmdbTokenValidationResult first = await client.ValidateTokenAsync();
        Assert.AreEqual(TmdbTokenStatus.unavailable, first.status);
        Assert.IsFalse(first.message.Contains(fakeToken));
        Assert.IsTrue((await client.ValidateTokenAsync()).isValid);
        Assert.AreEqual(2, handler.requestCount);
    }

    [TestMethod]
    public async Task rateLimitIsNotMistakenForInvalidCredentials()
    {
        using ValidationHandler handler = new((request, number) =>
        {
            if (number <= 3)
            {
                HttpResponseMessage limited = response(HttpStatusCode.TooManyRequests);
                limited.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.Zero);
                return Task.FromResult(limited);
            }
            return Task.FromResult(response(HttpStatusCode.OK));
        });
        using HttpClient httpClient = createClient(handler);
        TmdbApiClient client = new(httpClient, fakeToken);
        Assert.AreEqual(TmdbTokenStatus.rateLimited, (await client.ValidateTokenAsync()).status);
        Assert.IsTrue((await client.ValidateTokenAsync()).isValid);
        Assert.AreEqual(4, handler.requestCount);
    }

    [TestMethod]
    public async Task cancellingOneCallerDoesNotCancelSharedValidation()
    {
        TaskCompletionSource<bool> release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using ValidationHandler handler = new(async (request, number) =>
        {
            await release.Task;
            return response(HttpStatusCode.OK);
        });
        using HttpClient httpClient = createClient(handler);
        using CancellationTokenSource cancellation = new();
        TmdbApiClient client = new(httpClient, fakeToken);
        Task<TmdbTokenValidationResult> cancelled = client.ValidateTokenAsync(cancellation.Token);
        Task<TmdbTokenValidationResult> remaining = client.ValidateTokenAsync();
        try
        {
            cancellation.Cancel();
            try
            {
                await cancelled.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.Fail("The cancelled caller should not receive a validation result.");
            }
            catch (OperationCanceledException)
            {
                // Expected: this is what the test checks.
            }
            Assert.IsFalse(remaining.IsCompleted);
        }
        finally
        {
            release.TrySetResult(true);
        }
        Assert.IsTrue((await remaining.WaitAsync(TimeSpan.FromSeconds(10))).isValid);
        Assert.AreEqual(1, handler.requestCount);
    }

    [TestMethod]
    public async Task bothCataloguePathsAutomaticallyShareSuccessfulValidation()
    {
        using ValidationHandler handler = new((request, number) =>
        {
            if (request.RequestUri!.AbsolutePath == "/3/authentication")
            {
                return Task.FromResult(response(HttpStatusCode.OK));
            }
            return Task.FromResult(response(HttpStatusCode.OK, "{\"id\":10,\"title\":\"Example\"}"));
        });
        using HttpClient httpClient = createClient(handler);
        TmdbApiClient client = new(httpClient, fakeToken);
        Assert.AreEqual(10, (await client.getMovieDetailsAsync(10)).id);
        using var document = await client.GetMovieAsync(10);
        Assert.AreEqual(10, document.RootElement.GetProperty("id").GetInt32());
        Assert.AreEqual(3, handler.requestCount);
        Assert.AreEqual(1, handler.validationCount);
        Assert.IsTrue(handler.allRequestsUsedBearer);
    }

    [TestMethod]
    public async Task malformedTokenIsRejectedWithoutSendingIt()
    {
        using ValidationHandler handler = new((request, number) => Task.FromResult(response(HttpStatusCode.OK)));
        using HttpClient httpClient = createClient(handler);
        TmdbApiClient client = new(httpClient, "invalid token\r\n");
        Assert.AreEqual(TmdbTokenStatus.invalid, (await client.ValidateTokenAsync()).status);
        Assert.AreEqual(0, handler.requestCount);
    }

    [TestMethod]
    public async Task dataRequestTransportErrorDoesNotExposeToken()
    {
        using ValidationHandler handler = new((request, number) =>
        {
            if (number == 1)
            {
                return Task.FromResult(response(HttpStatusCode.OK));
            }
            throw new HttpRequestException("Sensitive value: " + fakeToken);
        });
        using HttpClient httpClient = createClient(handler);
        TmdbApiClient client = new(httpClient, fakeToken);
        HttpRequestException error = await Assert.ThrowsExactlyAsync<HttpRequestException>(() => client.getMovieDetailsAsync(10));
        Assert.IsFalse(error.ToString().Contains(fakeToken));
        Assert.AreEqual(2, handler.requestCount);
    }

    private static HttpClient createClient(HttpMessageHandler handler)
    {
        return new HttpClient(handler) { BaseAddress = new Uri("https://api.themoviedb.org/3/"), Timeout = TimeSpan.FromSeconds(10) };
    }

    private static HttpResponseMessage response(HttpStatusCode status, string body = "{}")
    {
        return new HttpResponseMessage(status) { Content = new StringContent(body) };
    }

    private sealed class ValidationHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, int, Task<HttpResponseMessage>> send;
        private int requests;
        private int validations;
        private int missingBearer;
        public int requestCount => Volatile.Read(ref requests);
        public int validationCount => Volatile.Read(ref validations);
        public bool allRequestsUsedBearer => Volatile.Read(ref missingBearer) == 0;

        public ValidationHandler(Func<HttpRequestMessage, int, Task<HttpResponseMessage>> send)
        {
            this.send = send;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            int number = Interlocked.Increment(ref requests);
            if (request.RequestUri!.AbsolutePath == "/3/authentication")
            {
                Interlocked.Increment(ref validations);
            }
            var authorization = request.Headers.Authorization;
            if (authorization == null || authorization.Scheme != "Bearer" || authorization.Parameter != fakeToken)
            {
                Interlocked.Increment(ref missingBearer);
            }
            return send(request, number);
        }
    }
}
