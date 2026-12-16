using System;
using System.Collections.Generic;
using TvProgrammeSchedulingSystem.DataStructures;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Core.DataStructures
{
    // Stores broadcasts in a self-balancing binary search tree, sorted by channel and then by start date-time.
    // Keeping each channel's broadcasts together and in time order means:
    //   - a channel's day is one walk through a small part of the tree (GetRange, GetDay)
    //   - the overlap check only has to look at one broadcast (FindOverlap)
    // The tree has no lock of its own. Like the hash tables, it is protected by the one
    // WriteLock held by the SnapshotCache that holds it (IIdTable is what the cache needs).
    // AVL tree (a binary search tree that keeps its height balanced) is adapted.
    // Adapted to store Schedule objects ordered by channel and then by start date-time.
    public class ScheduleAvlTree : IIdTable<Schedule>
    {
        // The top node of the tree, or null when the tree is empty.
        private ScheduleNode? root;
        // How many broadcasts the tree holds.
        private int count;

        // Finds a broadcast's stored record by its ID. The tree itself is sorted by channel and time,
        // so without this, deleting by ID would mean searching every node.
        private readonly IntHashTable<Schedule> recordsById;

        // The number of broadcasts stored.
        public int Count
        {
            get { return count; }
        }

        // Height of the whole tree, used by the tests to check it stays balanced.
        internal int Height
        {
            get { return GetHeight(root); }
        }

        // Creates an empty tree.
        public ScheduleAvlTree()
        {
            root = null;
            count = 0;
            recordsById = new IntHashTable<Schedule>();
        }

        // Sort order 
        // Compares a key (channel, start) with a stored broadcast.
        // Negative: the key comes first. Zero: same key. Positive: the key comes after.
        // The channel is compared first, so all of one channel's broadcasts sit together.
        private static int Compare(int channelId, DateTime startsAt, Schedule stored)
        {
            if (channelId != stored.ChannelId)
            {
                return channelId.CompareTo(stored.ChannelId);
            }

            return startsAt.CompareTo(stored.StartsAt);
        }

        //Height, balance and rotations
        // Returns the height of a node, counting a missing node as 0.
        private int GetHeight(ScheduleNode? node)
        {
            if (node == null)
            {
                return 0;
            }
            else
            {
                return node.Height;
            }
        }

        // Recalculates a node's height from the heights of its two children.
        private void UpdateHeight(ScheduleNode node)
        {
            int leftHeight = GetHeight(node.Left);
            int rightHeight = GetHeight(node.Right);
            node.Height = 1 + Math.Max(leftHeight, rightHeight);
        }

        // Returns the left height minus the right height. A value above 1 or below -1 means the node is out of
        // balance.
        private int GetBalanceFactor(ScheduleNode? node)
        {
            if (node == null)
            {
                return 0;
            }

            int leftHeight = GetHeight(node.Left);
            int rightHeight = GetHeight(node.Right);
            return leftHeight - rightHeight;
        }

        // Left and right rotations adapted.
        // Adapted to keep AVL heights up to date instead of red-black colours.
        // Rotates the subtree to the right: the left child becomes the new top and the old top becomes its right
        // child.
        private ScheduleNode RotateRight(ScheduleNode node)
        {
            ScheduleNode? newRoot = node.Left;
            if (newRoot == null)
            {
                throw new InvalidOperationException("Cannot rotate right without a left child.");
            }

            // Preserve the middle subtree before moving the old root.
            ScheduleNode? middleSubtree = newRoot.Right;
            node.Left = middleSubtree;
            newRoot.Right = node;

            // The old root is now lower, so its height is updated first.
            UpdateHeight(node);
            UpdateHeight(newRoot);
            return newRoot;
        }

        // Rotates the subtree to the left: the right child becomes the new top and the old top becomes its left
        // child.
        private ScheduleNode RotateLeft(ScheduleNode node)
        {
            ScheduleNode? newRoot = node.Right;
            if (newRoot == null)
            {
                throw new InvalidOperationException("Cannot rotate left without a right child.");
            }

            // Preserve the middle subtree before moving the old root.
            ScheduleNode? middleSubtree = newRoot.Left;
            node.Right = middleSubtree;
            newRoot.Left = node;

            UpdateHeight(node);
            UpdateHeight(newRoot);
            return newRoot;
        }

        // Corrects the four AVL imbalance cases after an insert or a delete.
        // The four imbalance cases (left-left, left-right, right-right, right-left).
        private ScheduleNode Rebalance(ScheduleNode node)
        {
            UpdateHeight(node);
            int balance = GetBalanceFactor(node);

            if (balance > 1)
            {
                // Too tall on the left
                ScheduleNode? leftChild = node.Left;
                if (leftChild != null && GetBalanceFactor(leftChild) < 0)
                {
                    // Left-Right case: straighten the zig-zag first
                    node.Left = RotateLeft(leftChild);
                }

                // Left-Left case
                return RotateRight(node);
            }
            else if (balance < -1)
            {
                // Too tall on the right
                ScheduleNode? rightChild = node.Right;
                if (rightChild != null && GetBalanceFactor(rightChild) > 0)
                {
                    // Right-Left case: straighten the zig-zag first
                    node.Right = RotateRight(rightChild);
                }

                // Right-Right case
                return RotateLeft(node);
            }
            else
            {
                return node;
            }
        }

        // Validation and copies
        // Returns true when the broadcast has valid IDs and times. An end time before the start time is allowed (it
        // ends the next day).
        private bool ValidateSchedule(Schedule? schedule)
        {
            if (schedule == null)
            {
                return false;
            }

            if (schedule.ScheduleId <= 0 || schedule.ChannelId <= 0 ||
                schedule.ProgrammeId <= 0 || schedule.CreatedBy <= 0)
            {
                return false;
            }

            TimeSpan oneDay = TimeSpan.FromDays(1);
            if (schedule.StartTime < TimeSpan.Zero || schedule.StartTime >= oneDay ||
                schedule.EndTime < TimeSpan.Zero || schedule.EndTime >= oneDay)
            {
                return false;
            }

            // Same rule as the database (CK_schedule_times).
            // An end time before the start time is allowed: it means the broadcast ends the next day.
            if (schedule.EndTime == schedule.StartTime)
            {
                return false;
            }

            return true;
        }

        // Makes a separate copy, so code outside the tree can never change a stored broadcast.
        // Public and static so the shared cache can use it too.
        public static Schedule CopySchedule(Schedule schedule)
        {
            Schedule copy = new Schedule
            {
                ScheduleId = schedule.ScheduleId,
                ChannelId = schedule.ChannelId,
                ProgrammeId = schedule.ProgrammeId,
                BroadcastDate = schedule.BroadcastDate.Date,
                StartTime = schedule.StartTime,
                EndTime = schedule.EndTime,
                CreatedBy = schedule.CreatedBy
            };

            Channel? channel = schedule.Channel;
            if (channel != null)
            {
                copy.Channel = new Channel
                {
                    ChannelId = channel.ChannelId,
                    Name = channel.Name,
                    ChannelNum = channel.ChannelNum,
                    Timezone = channel.Timezone
                };
            }

            Programme? programme = schedule.Programme;
            if (programme != null)
            {
                copy.Programme = ProgrammeAvlTree.CopyProgramme(programme);
            }

            // Only the ID and username. The password hash is never copied, so it can never leave the tree.
            UserRecord? creator = schedule.Creator;
            if (creator != null)
            {
                copy.Creator = new UserRecord
                {
                    UserId = creator.UserId,
                    Username = creator.Username
                };
            }

            return copy;
        }

        // Insert
        // Adds a broadcast. Returns false if it is invalid, its ID is already stored,
        // or its channel already has a broadcast starting at the same date and time.
        public bool InsertSchedule(Schedule? schedule)
        {
            if (schedule == null || !ValidateSchedule(schedule))
            {
                return false;
            }

            if (recordsById.FindById(schedule.ScheduleId) != null)
            {
                return false;
            }

            if (FindNode(schedule.ChannelId, schedule.StartsAt) != null)
            {
                return false;
            }

            // The tree keeps its own copy, so the caller's object can change without affecting it.
            Schedule storedSchedule = CopySchedule(schedule);
            root = InsertNode(root, storedSchedule);
            recordsById.Insert(storedSchedule.ScheduleId, storedSchedule);
            count++;
            return true;
        }

        // Walks down to an empty spot, adds the node there,
        // then rebalances every node on the way back up.
        // Binary search tree insertion adapted followed by AVL rebalancing.
        // Adapted to compare broadcasts by channel and start time instead of by a single key.
        private ScheduleNode InsertNode(ScheduleNode? node, Schedule schedule)
        {
            if (node == null)
            {
                return new ScheduleNode(schedule);
            }

            int order = Compare(schedule.ChannelId, schedule.StartsAt, node.Schedule);
            if (order < 0)
            {
                node.Left = InsertNode(node.Left, schedule);
            }
            else if (order > 0)
            {
                node.Right = InsertNode(node.Right, schedule);
            }
            else
            {
                return node;
            }

            return Rebalance(node);
        }

        // Binary search tree search is adapted.
        // Adapted to search by channel and start time, and to use a loop instead of recursion.
        // Returns the node for this channel and start time, or null when there is none.
        private ScheduleNode? FindNode(int channelId, DateTime startsAt)
        {
            ScheduleNode? currentNode = root;
            while (currentNode != null)
            {
                int order = Compare(channelId, startsAt, currentNode.Schedule);
                if (order == 0)
                {
                    return currentNode;
                }
                else if (order < 0)
                {
                    currentNode = currentNode.Left;
                }
                else
                {
                    currentNode = currentNode.Right;
                }
            }

            return null;
        }

        // Delete 
        // Removes a broadcast by its ID. Returns false if it is not in the tree.
        public bool DeleteSchedule(int scheduleId)
        {
            if (scheduleId <= 0)
            {
                return false;
            }

            Schedule? stored = recordsById.FindById(scheduleId);
            if (stored == null)
            {
                return false;
            }

            root = DeleteNode(root, stored.ChannelId, stored.StartsAt);
            recordsById.Delete(scheduleId);
            count--;
            return true;
        }

        // Binary search tree deletion is adapted followed by AVL rebalancing.
        // Adapted to copy the in-order successor's broadcast into the node instead of moving nodes. Returns the new
        // top of the subtree.
        private ScheduleNode? DeleteNode(ScheduleNode? node, int channelId, DateTime startsAt)
        {
            if (node == null)
            {
                return null;
            }

            int order = Compare(channelId, startsAt, node.Schedule);
            if (order < 0)
            {
                node.Left = DeleteNode(node.Left, channelId, startsAt);
            }
            else if (order > 0)
            {
                node.Right = DeleteNode(node.Right, channelId, startsAt);
            }
            else
            {
                if (node.Left == null)
                {
                    return node.Right;
                }
                else if (node.Right == null)
                {
                    return node.Left;
                }
                else
                {
                    // Two children: move the next broadcast in order (the smallest on the right) into
                    // this node, then remove it from where it was. recordsById points at the broadcast,
                    // not the node, so it stays correct when the broadcast moves to another node.
                    ScheduleNode successor = FindMinimumNode(node.Right);
                    node.Schedule = successor.Schedule;
                    node.Right = DeleteNode(node.Right, successor.Schedule.ChannelId, successor.Schedule.StartsAt);
                }
            }

            return Rebalance(node);
        }

        // Returns the node with the earliest broadcast in a subtree by following the left children.
        private ScheduleNode FindMinimumNode(ScheduleNode node)
        {
            ScheduleNode currentNode = node;
            while (currentNode.Left != null)
            {
                currentNode = currentNode.Left;
            }

            return currentNode;
        }

        // Range and day queries
        // Broadcasts that START between from (included) and to (not included).
        // channelId null means every channel. Results are sorted by channel, then start time.
        public List<Schedule> GetRange(int? channelId, DateTime from, DateTime to)
        {
            List<Schedule> results = new List<Schedule>();

            if (channelId.HasValue)
            {
                CollectRange(root, channelId.Value, from, to, results);
            }
            else
            {
                // Jump from channel to channel instead of walking the whole tree
                int? channel = FindFirstChannelAfter(0);
                while (channel.HasValue)
                {
                    CollectRange(root, channel.Value, from, to, results);
                    channel = FindFirstChannelAfter(channel.Value);
                }
            }

            return results;
        }

        // Every broadcast on air at some point during the day, including one that
        // started the day before and runs past midnight into this day.
        // channelId null means every channel. Results are sorted by channel, then start time.
        public List<Schedule> GetDay(DateTime date, int? channelId)
        {
            DateTime day = date.Date;

            // A broadcast is always shorter than 24 hours, so anything on air today
            // started yesterday or today.
            List<Schedule> starts = GetRange(channelId, day.AddDays(-1), day.AddDays(1));

            List<Schedule> onAir = new List<Schedule>();
            foreach (Schedule schedule in starts)
            {
                // Keep it if it is still on air after midnight. One that ends exactly at 00:00 is not.
                if (schedule.EndsAt > day)
                {
                    onAir.Add(schedule);
                }
            }

            return onAir;
        }

        // In-order walk that skips any part of the tree that is completely outside the range.
        // In-order traversal is adapted.
        // Adapted to skip whole subtrees that fall outside the range, and to add only broadcasts on the given
        // channel.
        private void CollectRange(ScheduleNode? node, int channelId, DateTime from, DateTime to, List<Schedule> results)
        {
            if (node == null)
            {
                return;
            }

            Schedule schedule = node.Schedule;

            // Is this broadcast at or after the start of the range?
            bool atOrAfterFrom = schedule.ChannelId > channelId ||
                (schedule.ChannelId == channelId && schedule.StartsAt >= from);

            // Is this broadcast before the end of the range?
            bool beforeTo = schedule.ChannelId < channelId ||
                (schedule.ChannelId == channelId && schedule.StartsAt < to);

            // Everything on the left is earlier, so it is only worth visiting
            // if this broadcast is not already before the range.
            if (atOrAfterFrom)
            {
                CollectRange(node.Left, channelId, from, to, results);
            }

            if (atOrAfterFrom && beforeTo)
            {
                results.Add(CopySchedule(schedule));
            }

            // Everything on the right is later, so it is only worth visiting
            // if this broadcast is not already after the range.
            if (beforeTo)
            {
                CollectRange(node.Right, channelId, from, to, results);
            }
        }

        // The smallest channel ID bigger than channelId, or null if there is none.
        private int? FindFirstChannelAfter(int channelId)
        {
            int? best = null;
            ScheduleNode? currentNode = root;
            while (currentNode != null)
            {
                if (currentNode.Schedule.ChannelId > channelId)
                {
                    // A candidate; a smaller one can only be on the left
                    best = currentNode.Schedule.ChannelId;
                    currentNode = currentNode.Left;
                }
                else
                {
                    currentNode = currentNode.Right;
                }
            }

            return best;
        }

        // Overlap
        // Returns a copy of the broadcast that clashes with the given time on the channel, or null.
        // ignoreScheduleId is the broadcast being moved, so it does not clash with itself (0 for a new one).
        // Only one broadcast needs checking: the one on this channel with the latest start before endsAt.
        // Stored broadcasts never overlap each other, so every earlier one ends before that one starts.
        // Back to back is allowed: a broadcast ending exactly when the new one starts is not a clash.
        public Schedule? FindOverlap(int channelId, DateTime startsAt, DateTime endsAt, int ignoreScheduleId)
        {
            Schedule? latest = FindLatestBefore(channelId, endsAt);

            // The broadcast being moved cannot clash with itself, so check the one before it
            if (latest != null && latest.ScheduleId == ignoreScheduleId)
            {
                latest = FindLatestBefore(channelId, latest.StartsAt);
            }

            // EndsAt already adds a day when a broadcast runs past midnight
            if (latest != null && latest.EndsAt > startsAt)
            {
                return CopySchedule(latest);
            }

            return null;
        }

        // The broadcast on this channel with the latest start strictly before the given time, or null.
        private Schedule? FindLatestBefore(int channelId, DateTime before)
        {
            Schedule? best = null;
            ScheduleNode? currentNode = root;
            while (currentNode != null)
            {
                if (Compare(channelId, before, currentNode.Schedule) > 0)
                {
                    // This broadcast is earlier: a candidate. A later one can only be on the right.
                    best = currentNode.Schedule;
                    currentNode = currentNode.Right;
                }
                else
                {
                    currentNode = currentNode.Left;
                }
            }

            // The walk can end on the previous channel's last broadcast; that one does not count
            if (best != null && best.ChannelId != channelId)
            {
                return null;
            }

            return best;
        }

        // All broadcasts
        // Every broadcast, sorted by channel and then start time.
        public Schedule[] GetAllSchedules()
        {
            Schedule[] schedules = new Schedule[count];
            int position = 0;
            InOrderTraversal(root, schedules, ref position);
            return schedules;
        }

        // Shares the array position across recursive calls to keep the sort order.
        // In-order traversal is adapted.
        // Adapted to fill an array with copies of the broadcasts instead of printing them.
        private void InOrderTraversal(ScheduleNode? node, Schedule[] schedules, ref int position)
        {
            if (node == null)
            {
                return;
            }

            InOrderTraversal(node.Left, schedules, ref position);
            schedules[position] = CopySchedule(node.Schedule);
            position++;
            InOrderTraversal(node.Right, schedules, ref position);
        }

        // What the shared cache needs (IIdTable)
        // Returns a copy of the broadcast with this ID, or null.
        Schedule? IIdTable<Schedule>.FindById(int id)
        {
            if (id <= 0)
            {
                return null;
            }

            Schedule? stored = recordsById.FindById(id);
            if (stored == null)
            {
                return null;
            }

            return CopySchedule(stored);
        }

        // Adds the broadcast, or replaces the one with the same ID (a move takes it out and puts it back
        // in its new place). Throws if it cannot be stored, so the cache throws away a bad table.
        void IIdTable<Schedule>.Put(Schedule item)
        {
            if (recordsById.FindById(item.ScheduleId) != null)
            {
                DeleteSchedule(item.ScheduleId);
            }

            if (!InsertSchedule(item))
            {
                throw new ArgumentException("The schedule contains an invalid or clashing broadcast.");
            }
        }

        bool IIdTable<Schedule>.Delete(int id)
        {
            return DeleteSchedule(id);
        }

        Schedule[] IIdTable<Schedule>.ToArray()
        {
            return GetAllSchedules();
        }

        // Self-check for the tests
        // True if the tree is correct: sorted order, stored heights, balance and counts.
        internal bool ValidateInvariants()
        {
            int nodesSeen = 0;
            Schedule? previous = null;

            int height = CheckNode(root, ref nodesSeen, ref previous);
            if (height < 0)
            {
                return false;
            }

            return nodesSeen == count && recordsById.Count == count;
        }

        // Returns the real height of this part of the tree, or -1 if something is wrong.
        private int CheckNode(ScheduleNode? node, ref int nodesSeen, ref Schedule? previous)
        {
            if (node == null)
            {
                return 0;
            }

            int leftHeight = CheckNode(node.Left, ref nodesSeen, ref previous);
            if (leftHeight < 0)
            {
                return -1;
            }

            // Visited in order, so each broadcast must come strictly after the one before it
            Schedule schedule = node.Schedule;
            if (previous != null && Compare(schedule.ChannelId, schedule.StartsAt, previous) <= 0)
            {
                return -1;
            }

            previous = schedule;
            nodesSeen++;

            int rightHeight = CheckNode(node.Right, ref nodesSeen, ref previous);
            if (rightHeight < 0)
            {
                return -1;
            }

            // The stored height must match the real one, and the sides may differ by at most 1
            int height = 1 + Math.Max(leftHeight, rightHeight);
            if (node.Height != height || Math.Abs(leftHeight - rightHeight) > 1)
            {
                return -1;
            }

            return height;
        }
    }
}
