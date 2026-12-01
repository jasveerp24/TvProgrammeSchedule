using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.DataStructures;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Tests
{
    // ChannelHashTable has no lock of its own. In the app it sits inside a SnapshotCache,
    // and ChannelService checks the channel number and adds the channel inside one
    // WriteAsync. This test does the same, so it proves the cache's gate makes
    // "check, then add" happen one at a time.
    [TestClass]
    public class ChannelHashTableConcurrencyTests
    {
        private const string DuplicateNumberMessage =
            "Another channel already uses that channel number.";

        private static Channel CopyChannel(Channel channel) => new()
        {
            ChannelId = channel.ChannelId,
            Name = channel.Name,
            ChannelNum = channel.ChannelNum,
            Timezone = channel.Timezone
        };

        [TestMethod]
        public async Task TenSimultaneousAddsWithSameChannelNumber_ExactlyOneSucceeds()
        {
            const int workerCount = 10;
            const int sharedChannelNumber = 42;

            SnapshotCache<Channel> cache = new SnapshotCache<Channel>(
                () => new ChannelHashTable(),
                () => Task.FromResult(new List<Channel>()),
                CopyChannel);
            await cache.GetAllAsync(); // load the empty table first

            using CountdownEvent ready = new CountdownEvent(workerCount);
            using ManualResetEventSlim start = new ManualResetEventSlim(false);
            ConcurrentQueue<Exception> unexpectedErrors = new ConcurrentQueue<Exception>();
            int successfulAdds = 0;
            int duplicateErrors = 0;

            Task[] workers = new Task[workerCount];
            for (int i = 0; i < workerCount; i++)
            {
                int channelId = i + 1;
                // LongRunning gives each worker its own thread, so all 10 can wait at the start gate together
                workers[i] = Task.Factory.StartNew(async () =>
                {
                    // Every worker waits here, then all 10 are released at once
                    ready.Signal();
                    start.Wait();

                    try
                    {
                        await cache.WriteAsync(async () =>
                        {
                            Channel[] existing = await cache.GetAllAsync();
                            if (existing.Any(c => c.ChannelNum == sharedChannelNumber))
                            {
                                throw new ArgumentException(DuplicateNumberMessage);
                            }

                            cache.Put(new Channel
                            {
                                ChannelId = channelId,
                                Name = "Channel " + channelId,
                                ChannelNum = sharedChannelNumber,
                                Timezone = "UTC+4"
                            });
                        });

                        Interlocked.Increment(ref successfulAdds);
                    }
                    catch (ArgumentException exception)
                    {
                        if (exception.Message == DuplicateNumberMessage)
                        {
                            Interlocked.Increment(ref duplicateErrors);
                        }
                        else
                        {
                            unexpectedErrors.Enqueue(exception);
                        }
                    }
                    catch (Exception exception)
                    {
                        unexpectedErrors.Enqueue(exception);
                    }
                }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
            }

            try
            {
                Assert.IsTrue(
                    ready.Wait(TimeSpan.FromSeconds(10)),
                    "All workers should reach the simultaneous start gate.");
            }
            finally
            {
                // Release all workers even if the readiness assertion fails.
                start.Set();
            }

            Task allWorkers = Task.WhenAll(workers);
            Assert.AreSame(
                allWorkers,
                await Task.WhenAny(allWorkers, Task.Delay(TimeSpan.FromSeconds(10))),
                "A channel-add worker did not finish: likely a deadlock.");
            await allWorkers;

            Assert.AreEqual(1, successfulAdds,
                "Exactly one channel with the shared channel number should be added.");
            Assert.AreEqual(workerCount - 1, duplicateErrors,
                "Every other attempt should receive the duplicate channel-number error.");
            Assert.AreEqual(0, unexpectedErrors.Count,
                "No worker should fail for an unexpected reason. " +
                string.Join(" | ", unexpectedErrors));

            Channel[] storedChannels = await cache.GetAllAsync();
            Assert.AreEqual(1, storedChannels.Length,
                "The table should contain exactly the one successful channel.");
            Assert.AreEqual(sharedChannelNumber, storedChannels[0].ChannelNum);
        }
    }
}
