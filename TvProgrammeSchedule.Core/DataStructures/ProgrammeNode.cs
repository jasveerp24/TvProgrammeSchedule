using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Core.DataStructures
{
    // Holds one programme, its child references and its subtree height.
    internal class ProgrammeNode
    {
        public Programme Programme { get; set; }
        public ProgrammeNode? Left { get; set; }
        public ProgrammeNode? Right { get; set; }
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