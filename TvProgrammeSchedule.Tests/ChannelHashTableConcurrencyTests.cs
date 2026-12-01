using System;
using System.Collections.Concurrent;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.DataStructures;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Tests
{
    [TestClass]
    public class ChannelHashTableConcurrencyTests
    {
        private const string DuplicateNumberMessage =
            "Another channel uses this channel number.";

        [TestMethod]
        public void TenSimultaneousAddsWithSameChannelNumber_ExactlyOneSucceeds()
        {
            const int workerCount = 10;
            const int sharedChannelNumber = 42;

            ChannelHashTable channels = new ChannelHashTable();
            using CountdownEvent ready = new CountdownEvent(workerCount);
            using ManualResetEventSlim start = new ManualResetEventSlim(false);
            ConcurrentQueue<Exception> unexpectedErrors = new ConcurrentQueue<Exception>();

            int successfulAdds = 0;
            int duplicateErrors = 0;
            Thread[] workers = new Thread[workerCount];

            for (int i = 0; i < workerCount; i++)
            {
                int channelId = i + 1;
                workers[i] = new Thread(() =>
                {
                    ready.Signal();
                    start.Wait();

                    try
                    {
                        channels.Insert(new Channel
                        {
                            ChannelId = channelId,
                            Name = "Channel " + channelId,
                            ChannelNum = sharedChannelNumber,
                            Timezone = "UTC+4"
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
                })
                {
                    IsBackground = true
                };
            }

            foreach (Thread worker in workers)
            {
                worker.Start();
            }

            try
            {
                Assert.IsTrue(
                    ready.Wait(TimeSpan.FromSeconds(10)),
                    "All worker threads should reach the simultaneous start gate.");
            }
            finally
            {
                // Release all workers even if the readiness assertion fails.
                start.Set();
            }

            foreach (Thread worker in workers)
            {
                Assert.IsTrue(
                    worker.Join(TimeSpan.FromSeconds(10)),
                    "A channel-add worker did not finish.");
            }

            Assert.AreEqual(1, successfulAdds,
                "Exactly one channel with the shared channel number should be added.");
            Assert.AreEqual(workerCount - 1, duplicateErrors,
                "Every other attempt should receive the duplicate channel-number error.");
            Assert.AreEqual(0, unexpectedErrors.Count,
                "No worker should fail for an unexpected reason. " +
                string.Join(" | ", unexpectedErrors));

            Assert.AreEqual(1, channels.Count,
                "The table should contain exactly the one successful channel.");
            Channel[] storedChannels = channels.ToArray();
            Assert.AreEqual(1, storedChannels.Length);
            Assert.AreEqual(sharedChannelNumber, storedChannels[0].ChannelNum);
        }
    }
}
