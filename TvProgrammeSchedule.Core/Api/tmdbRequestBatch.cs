namespace TvProgrammeSchedule.Core.Api;

internal static class tmdbRequestBatch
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
                       foreach (Task<TResult> done in pending.OrderBy(task => task.Id))
            {
                results.Add(await done.ConfigureAwait(false));
            }
            results.Reverse(results.Count - pending.Length, pending.Length);
        }
        return results.ToArray();
    }
}
