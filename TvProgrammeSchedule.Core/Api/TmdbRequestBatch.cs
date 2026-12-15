namespace TvProgrammeSchedule.Core.Api;

// Runs a list of TMDB requests in small groups, optionally four at a time.
internal static class TmdbRequestBatch
{
    // Keep result order independent of HTTP completion order.
    public static async Task<TResult[]> fetchAsync<TItem, TResult>(IEnumerable<TItem> items,
        Func<TItem, Task<TResult>> fetch, bool useConcurrency, CancellationToken cancellationToken)
    {
        int batchSize = 1;
        if (useConcurrency)
        {
            batchSize = 4;
        }

        List<TResult> results = new();
        foreach (TItem[] batch in items.Chunk(batchSize))
        {
            cancellationToken.ThrowIfCancellationRequested();
            Task<TResult>[] pending = batch.Select(fetch).ToArray();
            results.AddRange(await Task.WhenAll(pending).ConfigureAwait(false));
        }
        return results.ToArray();
    }
}
