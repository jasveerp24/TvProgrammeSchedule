using System.Diagnostics;

namespace TvProgrammeSchedulingSystem.DataStructures;

// The one place that holds a service's cache and its two locks.
// UserService, ChannelService, GenreService, SeriesService, ProgrammeService and ScheduleService each own one of these.
//
//   gate  (SemaphoreSlim) - one change or reload at a time. Held across the whole
//                           operation, including the database work.
//   tableLock (WriteLock) - many readers or one writer on the hash table.
//                           Held only for a moment, never across an await.
//
// Rules that keep it free of deadlocks:
//   1. Same order every time: gate first, then tableLock. Never the other way round.
//   2. tableLock never surrounds an await (WriteLock throws if given async work),
//      so database calls can never run inside it.
//   3. The gate is not re-entrant. Calling WriteAsync or RefreshAsync from inside
//      WriteAsync throws at once instead of waiting forever.
//   4. A read inside WriteAsync that finds the table empty loads it directly,
//      because that operation already holds the gate.
//   5. Copies go in and out, so callers never hold a reference into the shared table.
// Async-friendly mutual exclusion with SemaphoreSlim is adapted.
// Adapted to hold one gate across a whole change (including the awaited database work) and a separate reader-writer
// lock for the table.
public sealed class SnapshotCache<T> where T : class
{
    // The gate. Only one change or reload can hold it at a time. It is not re-entrant.
    private readonly SemaphoreSlim gate = new(1, 1);
    // The lock that protects the table itself. Many threads can read at once, but only one can write.
    private readonly WriteLock tableLock = new();

    // True while the current async flow is inside WriteAsync on this cache
    // AsyncLocal ambient flag adapted from Microsoft (2026d).
    // Adapted to detect a nested WriteAsync call in the same async flow, which would otherwise wait for itself
    // forever.
    private readonly AsyncLocal<bool> insideGate = new();

    // Creates a new, empty table of the right kind.
    private readonly Func<IIdTable<T>> newTable;

    // Reads every row from the database. Used to fill the table.
    private readonly Func<Task<List<T>>> loadAll;

    // Copies one item, so callers never share objects with the table.
    private readonly Func<T, T> copy;

    // null means "not loaded yet" or "thrown away after a failed change"
    private IIdTable<T>? table;

    // Creates a cache. Throws an exception when any of the three functions is missing.
    public SnapshotCache(
        Func<IIdTable<T>> newTable,
        Func<Task<List<T>>> loadAll,
        Func<T, T> copy)
    {
        this.newTable = newTable ?? throw new ArgumentNullException(nameof(newTable));
        this.loadAll = loadAll ?? throw new ArgumentNullException(nameof(loadAll));
        this.copy = copy ?? throw new ArgumentNullException(nameof(copy));
    }

    // Used by the tests
    internal bool IsLoaded => tableLock.Read(() => table != null);

    // Returns a copy of every item. Loads the table from the database first when it is not loaded yet.
    public async Task<T[]> GetAllAsync()
    {
        while (true)
        {
            T[]? items = tableLock.Read(() =>
            {
                if (table == null)
                {
                    return null;
                }

                return CopyAll(table.ToArray());
            });

            if (items != null)
            {
                return items;
            }

            await EnsureLoadedAsync();
        }
    }

    // Returns a copy of the item with this ID, or null when there is none. Loads the table first when needed.
    public async Task<T?> GetByIdAsync(int id)
    {
        if (id <= 0)
        {
            return null;
        }

        while (true)
        {
            bool loaded = false;

            T? item = tableLock.Read(() =>
            {
                if (table == null)
                {
                    return null;
                }

                loaded = true;
                T? found = table.FindById(id);
                if (found == null)
                {
                    return null;
                }

                return copy(found);
            });

            if (loaded)
            {
                return item;
            }

            await EnsureLoadedAsync();
        }
    }

    // Runs a read-only question on the table (for example a day or overlap search on the
    // schedule tree), under the read lock, loading the table first if needed.
    // The query must return copies and must never change the table.
    public async Task<TResult> QueryAsync<TResult>(Func<IIdTable<T>, TResult> query)
    {
        ArgumentNullException.ThrowIfNull(query);

        while (true)
        {
            bool loaded = false;
            TResult result = default!;

            tableLock.Read(() =>
            {
                if (table != null)
                {
                    loaded = true;
                    result = query(table);
                }

                return true;
            });

            if (loaded)
            {
                return result;
            }

            await EnsureLoadedAsync();
        }
    }

    // Runs one change while holding the gate. Save to SQL first, then call Put/Remove.
    // Releasing the gate in a finally block is adapted.
    // Adapted to also set and clear the insideGate flag around the work.
    public async Task<TResult> WriteAsync<TResult>(Func<Task<TResult>> work)
    {
        if (insideGate.Value)
        {
            throw new InvalidOperationException(
                "WriteAsync was called from inside WriteAsync on the same cache. " +
                "This would wait for itself forever.");
        }

        await gate.WaitAsync();
        insideGate.Value = true;

        try
        {
            return await work();
        }
        finally
        {
            insideGate.Value = false;
            gate.Release();
        }
    }

    // The same as WriteAsync, for work that returns nothing.
    public Task WriteAsync(Func<Task> work) =>
        WriteAsync(async () =>
        {
            await work();
            return true;
        });

    // Reloads everything from SQL. Picks up changes made outside this service.
    public Task RefreshAsync() => WriteAsync(LoadAsync);

    // Adds or replaces one item after SQL has saved it
    public void Put(T item)
    {
        ArgumentNullException.ThrowIfNull(item);
        ChangeTable(current => current.Put(copy(item)));
    }

    // Removes one item after SQL has deleted it (or found it missing)
    public void Remove(int id)
    {
        if (id > 0)
        {
            ChangeTable(current => current.Delete(id));
        }
    }

    // Discards an unreliable snapshot after SQL has saved.
    public void Invalidate()
    {
        if (!insideGate.Value)
        {
            throw new InvalidOperationException("Invalidate must be called inside WriteAsync.");
        }

        tableLock.Write(() =>
        {
            table = null;
        });
    }

    // Applies one change to the table under the write lock. If the change fails, the table is thrown away so the next
    // read reloads it.
    private void ChangeTable(Action<IIdTable<T>> change)
    {
        // Changing the table outside the gate could race with a reload
        if (!insideGate.Value)
        {
            throw new InvalidOperationException("Put and Remove must be called inside WriteAsync.");
        }

        tableLock.Write(() =>
        {
            if (table == null)
            {
                return;
            }

            try
            {
                change(table);
            }
            catch
            {
                // SQL has already saved, so throw the table away. The next read reloads it.
                table = null;
            }
        });
    }

    // Makes sure the table is loaded. If this flow already holds the gate it loads directly, otherwise it waits for
    // the gate and loads only if nobody else has.
    private async Task EnsureLoadedAsync()
    {
        // Rule 4: this flow already holds the gate, so waiting for it would deadlock
        if (insideGate.Value)
        {
            await LoadAsync();
            return;
        }

        await gate.WaitAsync();

        try
        {
            // Another caller may have loaded it while this one waited
            if (tableLock.Read(() => table == null))
            {
                await LoadAsync();
            }
        }
        finally
        {
            gate.Release();
        }
    }

    // Called only while the gate is held
    private async Task LoadAsync()
    {
        Debug.Assert(!tableLock.IsHeldByCurrentThread);

        List<T> rows = await loadAll();
        IIdTable<T> fresh = newTable();

        foreach (T row in rows)
        {
            fresh.Put(copy(row));
        }

        // Swap in the whole new table at once. A failed load leaves the old one in place.
        tableLock.Write(() =>
        {
            table = fresh;
        });
    }

    // Returns copies of all the items, so the caller never holds the table's own objects.
    private T[] CopyAll(T[] items)
    {
        var copies = new T[items.Length];

        for (int i = 0; i < items.Length; i++)
        {
            copies[i] = copy(items[i]);
        }

        return copies;
    }
}
