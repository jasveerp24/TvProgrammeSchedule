using System;
using System.Threading;
using System.Threading.Tasks;

namespace TvProgrammeSchedulingSystem.DataStructures;

// One lock per data structure (AVL tree or hash table).
// Many readers can be inside at once, but a writer is always alone.
// A waiting writer goes before new readers.
// Reader-writer locking with ReaderWriterLockSlim is adapted.
// Adapted to wrap the lock in Read and Write methods that always release it in a finally block and refuse async work.
public sealed class WriteLock
{
    // NoRecursion: taking the lock again from inside throws instead of freezing
    private readonly ReaderWriterLockSlim gate = new ReaderWriterLockSlim(LockRecursionPolicy.NoRecursion);

    // True if this thread is inside the lock
    public bool IsHeldByCurrentThread => gate.IsReadLockHeld || gate.IsWriteLockHeld;

    // Used by the tests
    internal int WaitingWriters => gate.WaitingWriteCount;

    // Many readers at once
    public T Read<T>(Func<T> read)
    {
        CheckNotAsync<T>();

        gate.EnterReadLock();
        try
        {
            return read();
        }
        finally
        {
            gate.ExitReadLock();
        }
    }

    // One writer at a time, with no readers
    public T Write<T>(Func<T> write)
    {
        CheckNotAsync<T>();

        gate.EnterWriteLock();
        try
        {
            return write();
        }
        finally
        {
            gate.ExitWriteLock();
        }
    }

    // Same as above, for work with no return value
    public void Write(Action write)
    {
        Write(() =>
        {
            write();
            return true;
        });
    }

    // Async work returns a Task and would leave the lock at its first await
    private static void CheckNotAsync<T>()
    {
        if (typeof(T) == typeof(Task) || typeof(T).IsSubclassOf(typeof(Task)))
        {
            throw new InvalidOperationException(
                "WriteLock work must not be async. Do database or HTTP calls outside the lock.");
        }
    }
}
