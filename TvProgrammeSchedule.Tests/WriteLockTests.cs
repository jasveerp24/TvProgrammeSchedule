using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.DataStructures;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class WriteLockTests
{
    // A broken lock fails the test instead of hanging the test run
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [TestMethod]
    public async Task ReadersShareTheLock()
    {
        var writeLock = new WriteLock();
        using var bothInside = new Barrier(2);

        // Each reader waits inside the lock for the other, which only works if both are in at once
        Task<bool>[] readers = Enumerable.Range(0, 2)
            .Select(_ => Task.Run(() => writeLock.Read(() => bothInside.SignalAndWait(Timeout))))
            .ToArray();

        bool[] met = await Task.WhenAll(readers).WaitAsync(Timeout);
        Assert.IsTrue(met.All(m => m));
    }

    [TestMethod]
    public async Task WritersRunOneAtATime()
    {
        var writeLock = new WriteLock();
        int inside = 0;
        int maxInside = 0;
        int counter = 0;

        Task[] writers = Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            for (int i = 0; i < 1000; i++)
            {
                writeLock.Write(() =>
                {
                    int now = Interlocked.Increment(ref inside);

                    if (now > maxInside)
                    {
                        maxInside = now;
                    }

                    // Not thread-safe on purpose: only correct if writers never overlap
                    counter++;
                    Interlocked.Decrement(ref inside);
                });
            }
        })).ToArray();

        await Task.WhenAll(writers).WaitAsync(Timeout);
        Assert.AreEqual(1, maxInside);
        Assert.AreEqual(8000, counter);
    }

    [TestMethod]
    public async Task ReadersAndWritersNeverOverlap()
    {
        var writeLock = new WriteLock();
        int readers = 0;
        int writers = 0;
        bool clash = false;
        DateTime stop = DateTime.UtcNow.AddMilliseconds(500);

        Task[] tasks = Enumerable.Range(0, 8).Select(n => Task.Run(() =>
        {
            while (DateTime.UtcNow < stop)
            {
                if (n % 4 == 0)
                {
                    writeLock.Write(() =>
                    {
                        if (Interlocked.Increment(ref writers) != 1 || Volatile.Read(ref readers) != 0)
                        {
                            clash = true;
                        }

                        Interlocked.Decrement(ref writers);
                    });
                }
                else
                {
                    writeLock.Read(() =>
                    {
                        Interlocked.Increment(ref readers);

                        if (Volatile.Read(ref writers) != 0)
                        {
                            clash = true;
                        }

                        Interlocked.Decrement(ref readers);
                        return 0;
                    });
                }
            }
        })).ToArray();

        await Task.WhenAll(tasks).WaitAsync(Timeout);
        Assert.IsFalse(clash);
    }

    [TestMethod]
    public async Task WaitingWriterBlocksNewReaders()
    {
        var writeLock = new WriteLock();
        using var readerInside = new ManualResetEventSlim();
        using var releaseReader = new ManualResetEventSlim();

        Task firstReader = Task.Run(() => writeLock.Read(() =>
        {
            readerInside.Set();
            return releaseReader.Wait(Timeout);
        }));
        Assert.IsTrue(readerInside.Wait(Timeout));

        bool writerRan = false;
        Task writer = Task.Run(() => writeLock.Write(() => { writerRan = true; }));
        Assert.IsTrue(SpinWait.SpinUntil(() => writeLock.WaitingWriters == 1, Timeout));

        // A reader arriving now must wait behind the waiting writer
        bool lateReaderSawWrite = false;
        Task lateReader = Task.Run(() => writeLock.Read(() => lateReaderSawWrite = writerRan));
        Assert.AreNotSame(lateReader, await Task.WhenAny(lateReader, Task.Delay(200)));

        releaseReader.Set();
        await Task.WhenAll(firstReader, writer, lateReader).WaitAsync(Timeout);
        Assert.IsTrue(lateReaderSawWrite);
    }

    [TestMethod]
    public void LockIsReleasedAfterAnException()
    {
        var writeLock = new WriteLock();

        Assert.ThrowsExactly<FormatException>(() => writeLock.Write(() => throw new FormatException()));
        Assert.ThrowsExactly<FormatException>(() => writeLock.Read<int>(() => throw new FormatException()));

        Assert.IsFalse(writeLock.IsHeldByCurrentThread);
        Assert.IsTrue(writeLock.Write(() => true));
        Assert.IsTrue(writeLock.Read(() => true));
    }

    [TestMethod]
    public void AsyncWorkIsRejected()
    {
        var writeLock = new WriteLock();

        Assert.ThrowsExactly<InvalidOperationException>(() => writeLock.Write(async () => await Task.Delay(1)));
        Assert.ThrowsExactly<InvalidOperationException>(() => writeLock.Read(() => Task.Delay(1)));
        Assert.ThrowsExactly<InvalidOperationException>(() => writeLock.Write(() => Task.FromResult(1)));

        Assert.IsFalse(writeLock.IsHeldByCurrentThread);
    }

    [TestMethod]
    public void TakingTheLockAgainFromInsideThrows()
    {
        var writeLock = new WriteLock();

        Assert.ThrowsExactly<LockRecursionException>(() => writeLock.Write(() => writeLock.Read(() => 1)));

        Assert.IsFalse(writeLock.IsHeldByCurrentThread);
    }
}
