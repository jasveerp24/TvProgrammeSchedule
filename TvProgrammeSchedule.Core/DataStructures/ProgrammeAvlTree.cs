using System;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.DataStructures;

namespace TvProgrammeSchedule.Core.DataStructures
{
    // Stores programmes by unique ID in a self-balancing binary search tree.
    // AVL tree (a binary search tree that keeps its height balanced)
    // Adapted to store Programme objects ordered by programme ID.
    public class ProgrammeAvlTree : TvProgrammeSchedulingSystem.DataStructures.IIdTable<Programme>
    {
        // The top node of the tree, or null when the tree is empty.
        private ProgrammeNode? root;
        // How many programmes the tree holds.
        private int count;

        // The number of programmes stored.
        public int Count
        {
            get { return count; }
        }

        // Creates an empty tree.
        public ProgrammeAvlTree()
        {
            root = null;
            count = 0;
        }

        // Lets SnapshotCache find a programme by ID.
        Programme? IIdTable<Programme>.FindById(int id) => SearchProgramme(id);

        // Lets SnapshotCache remove a programme by ID.
        bool IIdTable<Programme>.Delete(int id) => DeleteProgramme(id);

        // Lets SnapshotCache read every programme in ID order.
        Programme[] IIdTable<Programme>.ToArray() => GetAllProgrammes();

        // Lets SnapshotCache add a programme, or replace the one with the same ID. Throws an exception when the
        // record is invalid.
        void IIdTable<Programme>.Put(Programme item)
        {
            if (!UpdateProgramme(item.ProgrammeId, item) && !InsertProgramme(item))
            {
                throw new ArgumentException("The catalogue contains an invalid programme record.");
            }
        }

        // Returns the height of a node, counting a missing node as 0.
        private int GetHeight(ProgrammeNode? node)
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
        private void UpdateHeight(ProgrammeNode node)
        {
            int leftHeight = GetHeight(node.Left);
            int rightHeight = GetHeight(node.Right);
            node.Height = 1 + Math.Max(leftHeight, rightHeight);
        }

        // Returns the left height minus the right height. A value above 1 or below -1 means the node is out of
        // balance.
        private int GetBalanceFactor(ProgrammeNode? node)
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
        private ProgrammeNode RotateRight(ProgrammeNode node)
        {
            ProgrammeNode? newRoot = node.Left;
            if (newRoot == null)
            {
                throw new InvalidOperationException("Cannot rotate right without a left child.");
            }

            // Preserve the middle subtree before moving the old root.
            ProgrammeNode? middleSubtree = newRoot.Right;
            node.Left = middleSubtree;
            newRoot.Right = node;

            UpdateHeight(node);
            UpdateHeight(newRoot);
            return newRoot;
        }

        // Rotates the subtree to the left: the right child becomes the new top and the old top becomes its left
        // child.
        private ProgrammeNode RotateLeft(ProgrammeNode node)
        {
            ProgrammeNode? newRoot = node.Right;
            if (newRoot == null)
            {
                throw new InvalidOperationException("Cannot rotate left without a right child.");
            }

            // Preserve the middle subtree before moving the old root.
            ProgrammeNode? middleSubtree = newRoot.Left;
            node.Right = middleSubtree;
            newRoot.Left = node;

            UpdateHeight(node);
            UpdateHeight(newRoot);
            return newRoot;
        }

        // Corrects the four AVL imbalance cases after a structural change.
        // The four imbalance cases (left-left, left-right, right-right, right-left)
        private ProgrammeNode Rebalance(ProgrammeNode node)
        {
            UpdateHeight(node);
            int balance = GetBalanceFactor(node);

            if (balance > 1)
            {
                ProgrammeNode? leftChild = node.Left;
                if (leftChild != null && GetBalanceFactor(leftChild) < 0)
                {
                    node.Left = RotateLeft(leftChild);
                }

                return RotateRight(node);
            }
            else if (balance < -1)
            {
                ProgrammeNode? rightChild = node.Right;
                if (rightChild != null && GetBalanceFactor(rightChild) > 0)
                {
                    node.Right = RotateRight(rightChild);
                }

                return RotateLeft(node);
            }
            else
            {
                return node;
            }
        }

        // Returns true when the programme has the minimum valid values: an ID, a title, a genre and positive numbers.
        private bool ValidateProgramme(Programme? programme)
        {
            if (programme == null)
            {
                return false;
            }

            if (programme.ProgrammeId <= 0 || string.IsNullOrWhiteSpace(programme.Title))
            {
                return false;
            }

            if (programme.GenreId <= 0)
            {
                return false;
            }

            if (programme.SeriesId.HasValue && programme.SeriesId.Value <= 0)
            {
                return false;
            }

            if (programme.EpisodeNumber.HasValue && programme.EpisodeNumber.Value <= 0)
            {
                return false;
            }

            if (programme.SeasonNumber.HasValue && programme.SeasonNumber.Value <= 0)
            {
                return false;
            }

            return true;
        }

        // Protects stored IDs and programme details from external changes.
        // Internal static so ScheduleAvlTree can reuse it for the programme inside each broadcast.
        internal static Programme CopyProgramme(Programme programme)
        {
            Programme copy = new Programme
            {
                ProgrammeId = programme.ProgrammeId,
                Title = programme.Title,
                Description = programme.Description,
                AudienceRating = programme.AudienceRating,
                VoteCount = programme.VoteCount,
                imageSource = programme.imageSource,
                imagePath = programme.imagePath,
                customImageId = programme.customImageId,
                GenreId = programme.GenreId,
                SeriesId = programme.SeriesId,
                EpisodeNumber = programme.EpisodeNumber,
                SeasonNumber = programme.SeasonNumber,
                DurationMinutes = programme.DurationMinutes,
                ExternalSource = programme.ExternalSource,
                ExternalId = programme.ExternalId,
                OriginalReleaseDate = programme.OriginalReleaseDate
            };

            // Copy related display data without copying inverse navigation collections.
            Genre? genre = programme.Genre;
            if (genre != null)
            {
                copy.Genre = new Genre
                {
                    GenreId = genre.GenreId,
                    Name = genre.Name,
                    Description = genre.Description
                };
            }

            Series? series = programme.Series;
            if (series != null)
            {
                copy.Series = new Series
                {
                    SeriesId = series.SeriesId,
                    SeriesName = series.SeriesName,
                    Description = series.Description,
                    StartDate = series.StartDate,
                    EndDate = series.EndDate,
                    ExternalSource = series.ExternalSource,
                    ExternalId = series.ExternalId,
                    OriginalFirstAirDate = series.OriginalFirstAirDate,
                    AudienceRating = series.AudienceRating,
                    VoteCount = series.VoteCount,
                    imageSource = series.imageSource,
                    imagePath = series.imagePath,
                    customImageId = series.customImageId,
                    primaryGenreId = series.primaryGenreId
                };
            }

            return copy;
        }

        // Binary search tree search adapted.
        // Adapted to compare programme IDs and to use a loop instead of recursion.
        // Returns the node with this ID, or null when it is not in the tree.
        private ProgrammeNode? FindNode(int programmeId)
        {
            if (programmeId <= 0)
            {
                return null;
            }

            ProgrammeNode? currentNode = root;
            while (currentNode != null)
            {
                if (programmeId == currentNode.Programme.ProgrammeId)
                {
                    return currentNode;
                }
                else if (programmeId < currentNode.Programme.ProgrammeId)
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

        // Returns a copy of the programme with this ID, or null when there is none.
        public Programme? SearchProgramme(int programmeId)
        {
            ProgrammeNode? node = FindNode(programmeId);
            if (node == null)
            {
                return null;
            }

            return CopyProgramme(node.Programme);
        }

        // Binary search tree insertion adapted followed by AVL rebalancing.
        // Adapted to reject duplicate IDs and to store a copy of the programme. Returns false when it cannot be
        // added.
        public bool InsertProgramme(Programme? programme)
        {
            if (programme == null || !ValidateProgramme(programme))
            {
                return false;
            }

            if (FindNode(programme.ProgrammeId) != null)
            {
                return false;
            }

            // Only the public operation changes the record count.
            Programme storedProgramme = CopyProgramme(programme);
            root = InsertNode(root, storedProgramme);
            count++;
            return true;
        }

        // Adds the programme below this node by going left or right, then rebalances on the way back up. Returns the
        // new top of the subtree.
        private ProgrammeNode InsertNode(ProgrammeNode? node, Programme programme)
        {
            if (node == null)
            {
                return new ProgrammeNode(programme);
            }

            if (programme.ProgrammeId < node.Programme.ProgrammeId)
            {
                node.Left = InsertNode(node.Left, programme);
            }
            else if (programme.ProgrammeId > node.Programme.ProgrammeId)
            {
                node.Right = InsertNode(node.Right, programme);
            }
            else
            {
                return node;
            }

            return Rebalance(node);
        }

        // Returns the node with the smallest ID in a subtree by following the left children.
        private ProgrammeNode FindMinimumNode(ProgrammeNode node)
        {
            ProgrammeNode currentNode = node;
            while (currentNode.Left != null)
            {
                currentNode = currentNode.Left;
            }

            return currentNode;
        }

        // Removes the programme with this ID. Returns false when there is none.
        public bool DeleteProgramme(int programmeId)
        {
            if (FindNode(programmeId) == null)
            {
                return false;
            }

            root = DeleteNode(root, programmeId);
            count--;
            return true;
        }

        // Binary search tree deletion adapted followed by AVL rebalancing.
        // Adapted to copy the in-order successor's record into the node instead of moving nodes. Returns the new top
        // of the subtree.
        private ProgrammeNode? DeleteNode(ProgrammeNode? node, int programmeId)
        {
            if (node == null)
            {
                return null;
            }

            if (programmeId < node.Programme.ProgrammeId)
            {
                node.Left = DeleteNode(node.Left, programmeId);
            }
            else if (programmeId > node.Programme.ProgrammeId)
            {
                node.Right = DeleteNode(node.Right, programmeId);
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
                    // Replace the complete record, then remove its original node.
                    ProgrammeNode successor = FindMinimumNode(node.Right);
                    node.Programme = successor.Programme;
                    node.Right = DeleteNode(node.Right, successor.Programme.ProgrammeId);
                }
            }

            return Rebalance(node);
        }

        // Replaces the stored programme that has this ID. Returns false when there is none or the new record is
        // invalid.
        public bool UpdateProgramme(int programmeId, Programme? updatedProgramme)
        {
            ProgrammeNode? node = FindNode(programmeId);
            if (node == null)
            {
                return false;
            }

            if (updatedProgramme == null || !ValidateProgramme(updatedProgramme))
            {
                return false;
            }

            if (updatedProgramme.ProgrammeId != programmeId)
            {
                return false;
            }

            // The ID is unchanged, so the tree does not need rebalancing.
            node.Programme = CopyProgramme(updatedProgramme);
            return true;
        }

        // Returns a copy of every programme in ID order.
        public Programme[] GetAllProgrammes()
        {
            Programme[] programmes = new Programme[count];
            int position = 0;
            InOrderTraversal(root, programmes, ref position);
            return programmes;
        }

        // Shares the array position across recursive calls to preserve ID order.
        // In-order traversal adapted.
        // Adapted to fill an array with copies of the programmes instead of printing them.
        private void InOrderTraversal(ProgrammeNode? node, Programme[] programmes, ref int position)
        {
            if (node == null)
            {
                return;
            }

            InOrderTraversal(node.Left, programmes, ref position);
            programmes[position] = CopyProgramme(node.Programme);
            position++;
            InOrderTraversal(node.Right, programmes, ref position);
        }
    }
}
