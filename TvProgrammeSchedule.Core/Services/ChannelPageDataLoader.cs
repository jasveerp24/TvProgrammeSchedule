using System.Diagnostics;
using System.Runtime.ExceptionServices;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Services;


// Loads the two independent data sets required by the Channels page.
// Each service owns its own DbContext and cache, so channel and genre work
// can safely run in parallel without sharing an EF Core DbContext.

public sealed class ChannelPageDataLoader
{
    private readonly Func<Task<List<Channel>>> loadChannels;
    private readonly Func<Task<List<Genre>>> loadGenres;
    private readonly Func<Task> refreshChannels;
    private readonly Func<Task> refreshGenres;

    public ChannelPageDataLoader(
        Func<Task<List<Channel>>> loadChannels,
        Func<Task<List<Genre>>> loadGenres,
        Func<Task> refreshChannels,
        Func<Task> refreshGenres)
    {
        this.loadChannels = loadChannels ?? throw new ArgumentNullException(nameof(loadChannels));
        this.loadGenres = loadGenres ?? throw new ArgumentNullException(nameof(loadGenres));
        this.refreshChannels = refreshChannels ?? throw new ArgumentNullException(nameof(refreshChannels));
        this.refreshGenres = refreshGenres ?? throw new ArgumentNullException(nameof(refreshGenres));
    }

   
    // When refresh is requested, refreshes both snapshots together, then retrieves
    // both results together. No partial result is returned if either operation fails.
    
    public async Task<ChannelPageLoadResult> LoadAsync(bool refresh = false)
    {
        Stopwatch stopwatch = Stopwatch.StartNew();

        if (refresh)
        {
                        Task channelRefresh = Start(refreshChannels);
            await channelRefresh;
            Task genreRefresh = Start(refreshGenres);
            await AwaitTogetherAsync(
                channelRefresh,
                genreRefresh,
                "refreshing the Channels page data").ConfigureAwait(false);
        }

        Task<List<Channel>> channelsTask = Start(loadChannels);
        Task<List<Genre>> genresTask = Start(loadGenres);

        await AwaitTogetherAsync(
            channelsTask,
            genresTask,
            "loading the Channels page data").ConfigureAwait(false);

        stopwatch.Stop();
        return new ChannelPageLoadResult(
            channelsTask.GetAwaiter().GetResult(),
            genresTask.GetAwaiter().GetResult(),
            stopwatch.Elapsed);
    }

    private static Task Start(Func<Task> operation)
    {
        try
        {
            return operation();
        }
        catch (Exception error)
        {
            return Task.FromException(error);
        }
    }

    private static Task<T> Start<T>(Func<Task<T>> operation)
    {
        try
        {
            return operation();
        }
        catch (Exception error)
        {
            return Task.FromException<T>(error);
        }
    }

    private static async Task AwaitTogetherAsync(
        Task first,
        Task second,
        string operation)
    {
        Task combined = Task.WhenAll(first, second);

        try
        {
            await combined.ConfigureAwait(false);
        }
        catch
        {
            // Awaiting WhenAll normally rethrows one failure. Retain every failure
            // when both independent operations fail so callers can diagnose both.
            AggregateException? aggregate = combined.Exception?.Flatten();
            if (aggregate is { InnerExceptions.Count: > 1 })
            {
                throw new AggregateException(
                    $"Multiple errors occurred while {operation}.",
                    aggregate.InnerExceptions);
            }

            if (aggregate is { InnerExceptions.Count: 1 })
            {
                ExceptionDispatchInfo.Capture(aggregate.InnerExceptions[0]).Throw();
            }

            throw;
        }
    }
}

public sealed record ChannelPageLoadResult(
    List<Channel> Channels,
    List<Genre> Genres,
    TimeSpan Elapsed);
