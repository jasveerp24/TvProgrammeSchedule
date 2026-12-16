using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Core.DataStructures
{
    // Holds one broadcast, its child references and its subtree height.
    internal class ScheduleNode
    {
        // The broadcast stored in this node.
        public Schedule Schedule { get; set; }

        // The subtree of broadcasts that come before this one, or null when there is none.
        public ScheduleNode? Left { get; set; }

        // The subtree of broadcasts that come after this one, or null when there is none.
        public ScheduleNode? Right { get; set; }
        
        // The height of the subtree that starts at this node. The tree uses it to stay balanced.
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
