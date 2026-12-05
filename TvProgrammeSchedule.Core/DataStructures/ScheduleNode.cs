using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Core.DataStructures
{
    // Holds one broadcast, its child references and its subtree height.
    internal class ScheduleNode
    {
        public Schedule Schedule { get; set; }
        public ScheduleNode? Left { get; set; }
        public ScheduleNode? Right { get; set; }
        public int Height { get; set; }

        // Constructor to initialise a new schedule node.
        public ScheduleNode(Schedule schedule)
        {
            Schedule = schedule;

            // A newly created node has no children.
            Left = null;
            Right = null;

            // A new node is a leaf node and therefore has an initial height of 1.
            Height = 1;
        }
    }
}
