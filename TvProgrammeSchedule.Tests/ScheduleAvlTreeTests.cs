using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.DataStructures;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Tests
{
    // Unit tests for ScheduleAvlTree. No database is needed: the tree is plain in-memory code.
    [TestClass]
    public class ScheduleAvlTreeTests
    {
        private static readonly DateTime Monday = new DateTime(2027, 1, 11);
        private static readonly DateTime Tuesday = Monday.AddDays(1);

        // Makes a broadcast. Times are "HH:mm"; an end before the start means it ends the next day.
        private static Schedule Make(int id, int channelId, DateTime date, string start, string end)
        {
            return new Schedule
            {
                ScheduleId = id,
                ChannelId = channelId,
                ProgrammeId = 1,
                BroadcastDate = date,
                StartTime = TimeSpan.Parse(start),
                EndTime = TimeSpan.Parse(end),
                CreatedBy = 1
            };
        }

        private static DateTime At(DateTime date, string time)
        {
            return date.Add(TimeSpan.Parse(time));
        }

        // The start times of a list of broadcasts, for easy comparison, for example "1 Mon 06:00".
        private static string[] Starts(IEnumerable<Schedule> schedules)
        {
            return schedules
                .Select(s => s.ChannelId + " " + s.StartsAt.ToString("ddd HH:mm"))
                .ToArray();
        }

        // The six broadcasts used in the walkthrough: channel 1 on Monday, 30 minutes each.
        private static ScheduleAvlTree MakeSixNodeTree()
        {
            ScheduleAvlTree tree = new ScheduleAvlTree();
            tree.InsertSchedule(Make(1, 1, Monday, "06:00", "06:30"));
            tree.InsertSchedule(Make(2, 1, Monday, "07:00", "07:30"));
            tree.InsertSchedule(Make(3, 1, Monday, "08:00", "08:30"));
            tree.InsertSchedule(Make(4, 1, Monday, "09:00", "09:30"));
            tree.InsertSchedule(Make(5, 1, Monday, "10:00", "10:30"));
            tree.InsertSchedule(Make(6, 1, Monday, "08:30", "09:00"));
            return tree;
        }

        // ---------- Insert, rotations and balance ----------

        // Right-Right case: 06, 07, 08 would be a chain of 3; a left rotation makes it height 2.
        [TestMethod]
        public void LeftRotationBalancesAscendingInserts()
        {
            ScheduleAvlTree tree = new ScheduleAvlTree();
            tree.InsertSchedule(Make(1, 1, Monday, "06:00", "06:30"));
            tree.InsertSchedule(Make(2, 1, Monday, "07:00", "07:30"));
            tree.InsertSchedule(Make(3, 1, Monday, "08:00", "08:30"));

            Assert.AreEqual(2, tree.Height);
            Assert.IsTrue(tree.ValidateInvariants());
        }

        // Left-Left case: 08, 07, 06 needs a right rotation.
        [TestMethod]
        public void RightRotationBalancesDescendingInserts()
        {
            ScheduleAvlTree tree = new ScheduleAvlTree();
            tree.InsertSchedule(Make(1, 1, Monday, "08:00", "08:30"));
            tree.InsertSchedule(Make(2, 1, Monday, "07:00", "07:30"));
            tree.InsertSchedule(Make(3, 1, Monday, "06:00", "06:30"));

            Assert.AreEqual(2, tree.Height);
            Assert.IsTrue(tree.ValidateInvariants());
        }

        // Left-Right case: 10, 08, 09 zig-zags, so it needs a left then a right rotation.
        [TestMethod]
        public void LeftRightRotationBalancesZigZag()
        {
            ScheduleAvlTree tree = new ScheduleAvlTree();
            tree.InsertSchedule(Make(1, 1, Monday, "10:00", "10:30"));
            tree.InsertSchedule(Make(2, 1, Monday, "08:00", "08:30"));
            tree.InsertSchedule(Make(3, 1, Monday, "09:00", "09:30"));

            Assert.AreEqual(2, tree.Height);
            Assert.IsTrue(tree.ValidateInvariants());
            CollectionAssert.AreEqual(
                new[] { "1 Mon 08:00", "1 Mon 09:00", "1 Mon 10:00" },
                Starts(tree.GetAllSchedules()));
        }

        // Right-Left case: the 08:30 insert in the walkthrough needs a right then a left rotation.
        [TestMethod]
        public void RightLeftRotationBalancesZigZag()
        {
            ScheduleAvlTree tree = MakeSixNodeTree();

            Assert.AreEqual(6, tree.Count);
            Assert.AreEqual(3, tree.Height);
            Assert.IsTrue(tree.ValidateInvariants());
            CollectionAssert.AreEqual(
                new[] { "1 Mon 06:00", "1 Mon 07:00", "1 Mon 08:00", "1 Mon 08:30", "1 Mon 09:00", "1 Mon 10:00" },
                Starts(tree.GetAllSchedules()));
        }

        // A plain binary tree would be 1,000 levels deep; the AVL tree stays near log2(1000) = 10.
        [TestMethod]
        public void ThousandBroadcastsInTimeOrderStayBalanced()
        {
            ScheduleAvlTree tree = new ScheduleAvlTree();
            for (int i = 1; i <= 1000; i++)
            {
                DateTime start = At(Monday, "00:00").AddMinutes(i * 10);
                Schedule broadcast = Make(i, 1, start.Date, start.ToString("HH:mm"), start.AddMinutes(5).ToString("HH:mm"));
                Assert.IsTrue(tree.InsertSchedule(broadcast));
            }

            Assert.AreEqual(1000, tree.Count);
            Assert.IsTrue(tree.Height <= 14, "Height was " + tree.Height);
            Assert.IsTrue(tree.ValidateInvariants());
        }

        // ---------- Duplicates and invalid input ----------

        [TestMethod]
        public void DuplicatesAreRejected()
        {
            ScheduleAvlTree tree = new ScheduleAvlTree();
            Assert.IsTrue(tree.InsertSchedule(Make(1, 1, Monday, "20:00", "21:00")));

            // Same ID again
            Assert.IsFalse(tree.InsertSchedule(Make(1, 1, Monday, "22:00", "23:00")));

            // Different ID, same channel and same start (like UQ_schedule_slot in SQL)
            Assert.IsFalse(tree.InsertSchedule(Make(2, 1, Monday, "20:00", "20:30")));

            // Same start on another channel is fine
            Assert.IsTrue(tree.InsertSchedule(Make(3, 2, Monday, "20:00", "21:00")));

            Assert.AreEqual(2, tree.Count);
            Assert.IsTrue(tree.ValidateInvariants());
        }

        [TestMethod]
        public void InvalidBroadcastsAreRejected()
        {
            ScheduleAvlTree tree = new ScheduleAvlTree();

            Assert.IsFalse(tree.InsertSchedule(null));
            Assert.IsFalse(tree.InsertSchedule(Make(0, 1, Monday, "20:00", "21:00")));   // no ID
            Assert.IsFalse(tree.InsertSchedule(Make(1, 0, Monday, "20:00", "21:00")));   // no channel
            Assert.IsFalse(tree.InsertSchedule(Make(1, 1, Monday, "20:00", "20:00")));   // end equals start

            Schedule noCreator = Make(1, 1, Monday, "20:00", "21:00");
            noCreator.CreatedBy = 0;
            Assert.IsFalse(tree.InsertSchedule(noCreator));

            Assert.AreEqual(0, tree.Count);
        }

        // ---------- Delete ----------

        [TestMethod]
        public void DeletingLeafOneChildAndTwoChildrenKeepsTheTreeCorrect()
        {
            ScheduleAvlTree tree = MakeSixNodeTree();

            Assert.IsTrue(tree.DeleteSchedule(5));      // 10:00, a leaf
            Assert.IsTrue(tree.ValidateInvariants());

            Assert.IsTrue(tree.DeleteSchedule(2));      // 07:00, one child
            Assert.IsTrue(tree.ValidateInvariants());

            Assert.IsTrue(tree.DeleteSchedule(3));      // 08:00, the root, two children
            Assert.IsTrue(tree.ValidateInvariants());

            Assert.AreEqual(3, tree.Count);
            CollectionAssert.AreEqual(
                new[] { "1 Mon 06:00", "1 Mon 08:30", "1 Mon 09:00" },
                Starts(tree.GetAllSchedules()));
        }

        // Deleting 06:00 and 07:00 leaves the right side two levels taller, so a rotation is needed.
        [TestMethod]
        public void DeletingRebalancesTheTree()
        {
            ScheduleAvlTree tree = MakeSixNodeTree();

            Assert.IsTrue(tree.DeleteSchedule(1));
            Assert.IsTrue(tree.DeleteSchedule(2));

            Assert.AreEqual(3, tree.Height);
            Assert.IsTrue(tree.ValidateInvariants());
        }

        [TestMethod]
        public void DeletingAMissingBroadcastReturnsFalse()
        {
            ScheduleAvlTree tree = MakeSixNodeTree();

            Assert.IsFalse(tree.DeleteSchedule(99));
            Assert.IsFalse(tree.DeleteSchedule(0));
            Assert.AreEqual(6, tree.Count);
        }

        // Random inserts and deletes, compared after every step with a simple sorted list.
        [TestMethod]
        public void RandomInsertsAndDeletesMatchASortedList()
        {
            Random random = new Random(2550);
            ScheduleAvlTree tree = new ScheduleAvlTree();
            List<Schedule> expected = new List<Schedule>();
            int nextId = 1;

            for (int step = 0; step < 3000; step++)
            {
                if (expected.Count > 0 && random.Next(3) == 0)
                {
                    Schedule victim = expected[random.Next(expected.Count)];
                    Assert.IsTrue(tree.DeleteSchedule(victim.ScheduleId));
                    expected.Remove(victim);
                }
                else
                {
                    // A random slot on one of 5 channels over 3 days; skip it if that slot is taken
                    int channel = random.Next(1, 6);
                    DateTime start = Monday.AddDays(random.Next(3)).AddMinutes(random.Next(0, 288) * 5);
                    Schedule broadcast = Make(nextId, channel, start.Date, start.ToString("HH:mm"), start.AddMinutes(5).ToString("HH:mm"));

                    bool slotTaken = expected.Any(s => s.ChannelId == channel && s.StartsAt == start);
                    Assert.AreEqual(!slotTaken, tree.InsertSchedule(broadcast));
                    if (!slotTaken)
                    {
                        expected.Add(broadcast);
                        nextId++;
                    }
                }

                Assert.IsTrue(tree.ValidateInvariants(), "Broken at step " + step);
            }

            List<Schedule> sorted = expected.OrderBy(s => s.ChannelId).ThenBy(s => s.StartsAt).ToList();
            CollectionAssert.AreEqual(Starts(sorted), Starts(tree.GetAllSchedules()));
            Assert.AreEqual(expected.Count, tree.Count);
        }

        // ---------- GetRange and GetDay ----------

        [TestMethod]
        public void GetRangeReturnsOnlyBroadcastsStartingInTheRange()
        {
            ScheduleAvlTree tree = MakeSixNodeTree();

            List<Schedule> found = tree.GetRange(1, At(Monday, "08:15"), At(Monday, "10:00"));

            // 10:00 is the end of the range, so it is not included
            CollectionAssert.AreEqual(new[] { "1 Mon 08:30", "1 Mon 09:00" }, Starts(found));
        }

        [TestMethod]
        public void GetRangeKeepsChannelsApart()
        {
            ScheduleAvlTree tree = MakeSixNodeTree();
            tree.InsertSchedule(Make(8, 2, Monday, "07:00", "08:00"));

            List<Schedule> channelOne = tree.GetRange(1, At(Monday, "06:30"), At(Monday, "07:30"));
            List<Schedule> channelTwo = tree.GetRange(2, At(Monday, "00:00"), At(Tuesday, "00:00"));
            List<Schedule> allChannels = tree.GetRange(null, At(Monday, "06:30"), At(Monday, "07:30"));

            CollectionAssert.AreEqual(new[] { "1 Mon 07:00" }, Starts(channelOne));
            CollectionAssert.AreEqual(new[] { "2 Mon 07:00" }, Starts(channelTwo));
            CollectionAssert.AreEqual(new[] { "1 Mon 07:00", "2 Mon 07:00" }, Starts(allChannels));
        }

        // Monday's 23:00 film runs until 01:50 on Tuesday, so it is part of Tuesday too.
        [TestMethod]
        public void GetDayIncludesABroadcastFromTheNightBefore()
        {
            ScheduleAvlTree tree = MakeSixNodeTree();
            tree.InsertSchedule(Make(7, 1, Monday, "23:00", "01:50"));
            tree.InsertSchedule(Make(9, 1, Tuesday, "06:00", "06:30"));

            List<Schedule> tuesday = tree.GetDay(Tuesday, 1);
            List<Schedule> monday = tree.GetDay(Monday, 1);

            CollectionAssert.AreEqual(new[] { "1 Mon 23:00", "1 Tue 06:00" }, Starts(tuesday));
            Assert.AreEqual(7, monday.Count);
        }

        // A broadcast that ends exactly at midnight is finished before the next day starts.
        [TestMethod]
        public void GetDaySkipsABroadcastEndingAtMidnight()
        {
            ScheduleAvlTree tree = new ScheduleAvlTree();
            tree.InsertSchedule(Make(1, 1, Monday, "23:00", "00:00"));

            Assert.AreEqual(0, tree.GetDay(Tuesday, 1).Count);
            Assert.AreEqual(1, tree.GetDay(Monday, 1).Count);
        }

        [TestMethod]
        public void GetDayForAllChannels()
        {
            ScheduleAvlTree tree = new ScheduleAvlTree();
            tree.InsertSchedule(Make(1, 3, Monday, "20:00", "21:00"));
            tree.InsertSchedule(Make(2, 1, Monday, "20:00", "21:00"));
            tree.InsertSchedule(Make(3, 2, Tuesday, "20:00", "21:00"));

            CollectionAssert.AreEqual(new[] { "1 Mon 20:00", "3 Mon 20:00" }, Starts(tree.GetDay(Monday, null)));
        }

        // ---------- FindOverlap ----------

        [TestMethod]
        public void OverlapsAreFound()
        {
            ScheduleAvlTree tree = MakeSixNodeTree();

            // Starts inside 09:00-09:30
            Assert.AreEqual(4, tree.FindOverlap(1, At(Monday, "09:15"), At(Monday, "09:45"), 0)!.ScheduleId);

            // Same start as 09:00
            Assert.IsNotNull(tree.FindOverlap(1, At(Monday, "09:00"), At(Monday, "09:10"), 0));

            // Covers the whole of 10:00-10:30
            Assert.AreEqual(5, tree.FindOverlap(1, At(Monday, "09:45"), At(Monday, "11:00"), 0)!.ScheduleId);

            // A free gap
            Assert.IsNull(tree.FindOverlap(1, At(Monday, "11:00"), At(Monday, "12:00"), 0));
        }

        // Back to back is allowed on both sides.
        [TestMethod]
        public void BackToBackBroadcastsDoNotOverlap()
        {
            ScheduleAvlTree tree = MakeSixNodeTree();

            // Starts when 09:00-09:30 ends, ends when 10:00 starts
            Assert.IsNull(tree.FindOverlap(1, At(Monday, "09:30"), At(Monday, "10:00"), 0));
        }

        // Monday 23:00-01:50 clashes with a broadcast at 01:00 on Tuesday.
        [TestMethod]
        public void OverlapAcrossMidnightIsFound()
        {
            ScheduleAvlTree tree = new ScheduleAvlTree();
            tree.InsertSchedule(Make(7, 1, Monday, "23:00", "01:50"));

            Assert.AreEqual(7, tree.FindOverlap(1, At(Tuesday, "01:00"), At(Tuesday, "02:00"), 0)!.ScheduleId);
            Assert.IsNull(tree.FindOverlap(1, At(Tuesday, "01:50"), At(Tuesday, "02:30"), 0));
        }

        // Moving a broadcast a little does not clash with its own old time.
        [TestMethod]
        public void MovedBroadcastDoesNotClashWithItself()
        {
            ScheduleAvlTree tree = MakeSixNodeTree();

            // Move 09:00-09:30 (ID 4) to 09:10-09:40: free apart from itself
            Assert.IsNull(tree.FindOverlap(1, At(Monday, "09:10"), At(Monday, "09:40"), 4));

            // Move it to 08:40-09:10: clashes with 08:30-09:00 (ID 6) behind it
            Assert.AreEqual(6, tree.FindOverlap(1, At(Monday, "08:40"), At(Monday, "09:10"), 4)!.ScheduleId);
        }

        // Another channel's broadcasts never count as a clash.
        [TestMethod]
        public void OtherChannelsAreIgnored()
        {
            ScheduleAvlTree tree = MakeSixNodeTree();
            tree.InsertSchedule(Make(9, 1, Tuesday, "06:00", "06:30"));
            tree.InsertSchedule(Make(8, 2, Monday, "07:00", "08:00"));

            // Channel 2 is empty before 07:00, even though channel 1 is busy
            Assert.IsNull(tree.FindOverlap(2, At(Monday, "06:00"), At(Monday, "06:30"), 0));
            Assert.AreEqual(8, tree.FindOverlap(2, At(Monday, "07:30"), At(Monday, "08:30"), 0)!.ScheduleId);
        }

        // ---------- Copies ----------

        [TestMethod]
        public void ChangingAReturnedCopyDoesNotChangeTheTree()
        {
            ScheduleAvlTree tree = new ScheduleAvlTree();
            Schedule original = Make(1, 1, Monday, "20:00", "21:00");
            tree.InsertSchedule(original);

            // Changing the object that was inserted does not change the tree
            original.StartTime = TimeSpan.Parse("05:00");

            // Changing a returned copy does not change the tree either
            Schedule copy = tree.GetAllSchedules()[0];
            copy.StartTime = TimeSpan.Parse("06:00");

            Assert.AreEqual(TimeSpan.Parse("20:00"), tree.GetAllSchedules()[0].StartTime);
            Assert.IsTrue(tree.ValidateInvariants());
        }

        [TestMethod]
        public void CreatorCopyHasOnlyIdAndUsernameAndNoPassword()
        {
            ScheduleAvlTree tree = new ScheduleAvlTree();
            Schedule broadcast = Make(1, 1, Monday, "20:00", "21:00");
            broadcast.Creator = new UserRecord
            {
                UserId = 1,
                Username = "scheduler1",
                Password = "PBKDF2$secret-hash",
                Role = "Scheduler",
                Active = true
            };
            broadcast.Channel = new Channel { ChannelId = 1, Name = "News 24", ChannelNum = 101, Timezone = "UTC+0" };
            broadcast.Programme = new Programme { ProgrammeId = 1, Title = "Evening News", GenreId = 1, DurationMinutes = 60 };
            tree.InsertSchedule(broadcast);

            Schedule found = tree.GetDay(Monday, 1)[0];

            Assert.AreEqual(1, found.Creator!.UserId);
            Assert.AreEqual("scheduler1", found.Creator.Username);
            Assert.AreEqual(string.Empty, found.Creator.Password);
            Assert.AreEqual(string.Empty, found.Creator.Role);
            Assert.IsFalse(found.Creator.Active);
            Assert.AreEqual("News 24", found.Channel!.Name);
            Assert.AreEqual("Evening News", found.Programme!.Title);
            Assert.AreNotSame(broadcast.Creator, found.Creator);
        }
    }
}
