using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Core.DataStructures
{
    // Holds one programme, its child references and its subtree height.
    internal class ProgrammeNode
    {
        // The programme stored in this node.
        public Programme Programme { get; set; }

        // The subtree of programmes with a smaller ID, or null when there is none.
        public ProgrammeNode? Left { get; set; }

        // The subtree of programmes with a larger ID, or null when there is none.
        public ProgrammeNode? Right { get; set; }
        
        // The height of the subtree that starts at this node. The tree uses it to stay balanced.
        public int Height { get; set; }


        // Constructor to initialise a new programme node.
        public ProgrammeNode(Programme programme)
        {
            Programme = programme;

            // A newly created node has no children.
            Left = null;
            Right = null;

            // A new node is a leaf node and therefore has an initial height of 1.
            Height = 1;
        }
    }
}
