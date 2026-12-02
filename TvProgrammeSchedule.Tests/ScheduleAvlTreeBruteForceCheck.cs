using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.DataStructures;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Tests
{
    // Compares the tree's queries with a simple check of every broadcast, on random data
    // with random lengths (some running past midnight).
    [TestClass]
    public class ScheduleAvlTreeBruteForceCheck
    {
        [TestMethod]
        public void QueriesMatchCheckingEveryBroadcast()
        {
            Random random = new Random(7);
            DateTime monday = new DateTime(2027, 1, 11);
            ScheduleAvlTree tree = new ScheduleAvlTree();
            List<Schedule> all = new List<Schedule>();

            // Fill the tree with broadcasts that never overlap (like the real database)
            for (int id = 1; id <= 4000; id++)
            {
                int channel = random.Next(1, 4);
                DateTime start = monday.AddMinutes(random.Next(0, 4 * 1440));
                int minutes = random.Next(5, 300);
                Schedule s = new Schedule
                {
                    ScheduleId = id, ChannelId = channel, ProgrammeId = 1, CreatedBy = 1,
                    BroadcastDate = start.Date,
                    StartTime = start.TimeOfDay,
                    EndTime = TimeSpan.FromMinutes((start.TimeOfDay.TotalMinutes + minutes) % 1440)
                };

                bool clash = all.Any(o => o.ChannelId == channel && o.StartsAt < s.EndsAt && o.EndsAt > s.StartsAt);
                if (!clash)
                {
                    Assert.IsTrue(tree.InsertSchedule(s));
                    all.Add(s);
                }
            }

            Assert.IsTrue(tree.ValidateInvariants());

            for (int q = 0; q < 3000; q++)
            {
                int channel = random.Next(1, 4);
                DateTime start = monday.AddMinutes(random.Next(-200, 4 * 1440 + 200));
                DateTime end = start.AddMinutes(random.Next(1, 600));
                int ignore = 0;
                if (random.Next(2) == 0)
                {
                    ignore = all[random.Next(all.Count)].ScheduleId;
                }

                bool expected = all.Any(o => o.ChannelId == channel && o.ScheduleId != ignore &&
                                             o.StartsAt < end && o.EndsAt > start);
                Schedule? found = tree.FindOverlap(channel, start, end, ignore);
                Assert.AreEqual(expected, found != null, "FindOverlap query " + q);
                if (found != null)
                {
                    Assert.IsTrue(found.ScheduleId != ignore && found.StartsAt < end && found.EndsAt > start);
                }

                // GetRange and GetDay, for one channel and for all channels
                int? which = channel;
                if (random.Next(2) == 0)
                {
                    which = null;
                }

                DateTime to = start.AddMinutes(random.Next(0, 3000));
                List<int> rangeExpected = all
                    .Where(o => (which == null || o.ChannelId == which) && o.StartsAt >= start && o.StartsAt < to)
                    .OrderBy(o => o.ChannelId).ThenBy(o => o.StartsAt).Select(o => o.ScheduleId).ToList();
                CollectionAssert.AreEqual(rangeExpected, tree.GetRange(which, start, to).Select(o => o.ScheduleId).ToList());

                DateTime day = start.Date;
                List<int> dayExpected = all
                    .Where(o => (which == null || o.ChannelId == which) && o.StartsAt < day.AddDays(1) && o.EndsAt > day)
                    .OrderBy(o => o.ChannelId).ThenBy(o => o.StartsAt).Select(o => o.ScheduleId).ToList();
                CollectionAssert.AreEqual(dayExpected, tree.GetDay(day, which).Select(o => o.ScheduleId).ToList());
            }
        }
    }
}
