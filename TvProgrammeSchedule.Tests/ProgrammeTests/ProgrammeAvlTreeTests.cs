using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.DataStructures;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests
{
    [TestClass]
    public class ProgrammeAvlTreeTests : ProgrammeTestBase
    {
        private static Programme MakeProgramme(int id, string title)
        {
            return new Programme { ProgrammeId = id, Title = title, GenreId = 1, DurationMinutes = 60 };
        }

        // Reads the root node's height, which the tree keeps private
        private static int RootHeight(ProgrammeAvlTree tree)
        {
            object? root = typeof(ProgrammeAvlTree)
                .GetField("root", BindingFlags.NonPublic | BindingFlags.Instance)!
                .GetValue(tree);

            if (root == null)
            {
                return 0;
            }

            return (int)root.GetType().GetProperty("Height")!.GetValue(root)!;
        }

        [TestMethod]
        public void InsertedProgrammeCanBeFoundById()
        {
            ProgrammeAvlTree tree = new ProgrammeAvlTree();
            Programme batman = MakeProgramme(5, "The Batman");
            batman.DurationMinutes = 170;

            Assert.IsTrue(tree.InsertProgramme(batman));

            Programme? found = tree.SearchProgramme(5);
            Assert.IsNotNull(found);
            Assert.AreEqual("The Batman", found.Title);
            Assert.AreEqual(170, found.DurationMinutes);
            Assert.IsNull(tree.SearchProgramme(6));
        }

        // Adding IDs in order would make a plain binary tree one long chain; the AVL tree stays balanced
        [TestMethod]
        public void TreeStaysBalancedWhenIdsAreAddedInOrder()
        {
            ProgrammeAvlTree tree = new ProgrammeAvlTree();

            for (int id = 1; id <= 1023; id++)
            {
                Assert.IsTrue(tree.InsertProgramme(MakeProgramme(id, "Programme " + id)));
            }

            Assert.AreEqual(1023, tree.Count);
            Assert.AreEqual(10, RootHeight(tree));
        }

        [TestMethod]
        public void ProgrammesAreListedInIdOrder()
        {
            ProgrammeAvlTree tree = new ProgrammeAvlTree();
            int[] ids = { 50, 20, 80, 10, 30, 70, 90, 25, 35, 5 };

            foreach (int id in ids)
            {
                tree.InsertProgramme(MakeProgramme(id, "Programme " + id));
            }

            int[] listed = tree.GetAllProgrammes().Select(p => p.ProgrammeId).ToArray();
            CollectionAssert.AreEqual(ids.OrderBy(id => id).ToArray(), listed);
        }

        [TestMethod]
        public void DuplicateOrInvalidProgrammeIsRejected()
        {
            ProgrammeAvlTree tree = new ProgrammeAvlTree();
            tree.InsertProgramme(MakeProgramme(1, "Pilot"));

            Assert.IsFalse(tree.InsertProgramme(MakeProgramme(1, "Another pilot")));
            Assert.IsFalse(tree.InsertProgramme(MakeProgramme(0, "No ID")));
            Assert.IsFalse(tree.InsertProgramme(MakeProgramme(2, "")));
            Assert.IsFalse(tree.InsertProgramme(null));
            Assert.AreEqual(1, tree.Count);
            Assert.AreEqual("Pilot", tree.SearchProgramme(1)!.Title);
        }

        // Removing a node with two children replaces it with the next ID and keeps every other programme
        [TestMethod]
        public void DeletingKeepsTheOtherProgrammesAndBalance()
        {
            ProgrammeAvlTree tree = new ProgrammeAvlTree();

            for (int id = 1; id <= 15; id++)
            {
                tree.InsertProgramme(MakeProgramme(id, "Programme " + id));
            }

            Assert.IsTrue(tree.DeleteProgramme(8));
            Assert.IsTrue(tree.DeleteProgramme(4));
            Assert.IsFalse(tree.DeleteProgramme(8));

            Assert.AreEqual(13, tree.Count);
            Assert.IsNull(tree.SearchProgramme(8));
            CollectionAssert.AreEqual(
                new[] { 1, 2, 3, 5, 6, 7, 9, 10, 11, 12, 13, 14, 15 },
                tree.GetAllProgrammes().Select(p => p.ProgrammeId).ToArray());
            Assert.IsTrue(RootHeight(tree) <= 4);
        }

        [TestMethod]
        public void UpdateChangesDetailsButNotTheId()
        {
            ProgrammeAvlTree tree = new ProgrammeAvlTree();
            tree.InsertProgramme(MakeProgramme(3, "Pilot"));

            Programme changed = MakeProgramme(3, "Pilot (extended)");
            changed.DurationMinutes = 75;
            Assert.IsTrue(tree.UpdateProgramme(3, changed));
            Assert.IsFalse(tree.UpdateProgramme(3, MakeProgramme(4, "Wrong ID")));
            Assert.IsFalse(tree.UpdateProgramme(9, MakeProgramme(9, "Missing")));

            Programme found = tree.SearchProgramme(3)!;
            Assert.AreEqual("Pilot (extended)", found.Title);
            Assert.AreEqual(75, found.DurationMinutes);
        }

        // The tree hands out copies, so changing a returned programme doesn't change the stored one
        [TestMethod]
        public void ReturnedProgrammeIsACopy()
        {
            ProgrammeAvlTree tree = new ProgrammeAvlTree();
            Programme original = MakeProgramme(1, "Pilot");
            tree.InsertProgramme(original);

            original.Title = "Changed outside";
            tree.SearchProgramme(1)!.Title = "Changed after search";

            Assert.AreEqual("Pilot", tree.SearchProgramme(1)!.Title);
        }

        // The service keeps its tree in step with the database after add, update and delete
        [TestMethod]
        public async Task ServiceTreeFollowsAddUpdateAndDelete()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                Genre genre = AddGenre(database, "Crime");
                ProgrammeService programmeService = new ProgrammeService(databaseOptions);

                Programme added = await programmeService.AddAsync(new Programme
                {
                    Title = "The Batman",
                    GenreId = genre.GenreId,
                    DurationMinutes = 170
                });

                // Loads the tree, so the later calls work on the loaded copy
                Assert.AreEqual(1, (await programmeService.GetAllAsync()).Count);

                Programme? found = await programmeService.GetByIdAsync(added.ProgrammeId);
                Assert.IsNotNull(found);
                Assert.AreEqual(170, found.DurationMinutes);
                Assert.AreEqual("Crime", found.Genre!.Name);

                Assert.IsTrue(await programmeService.UpdateAsync(added.ProgrammeId, new Programme
                {
                    Title = "The Batman",
                    GenreId = genre.GenreId,
                    DurationMinutes = 176
                }));
                Assert.AreEqual(176, (await programmeService.GetByIdAsync(added.ProgrammeId))!.DurationMinutes);

                Assert.IsTrue(await programmeService.DeleteAsync(added.ProgrammeId));
                Assert.IsNull(await programmeService.GetByIdAsync(added.ProgrammeId));
            }
        }

        [TestMethod]
        public async Task NewProgrammeWithAnIdIsRejected()
        {
            using (TvScheduleContext database = CreateTestDatabase())
            {
                Genre genre = AddGenre(database, "Crime");
                ProgrammeService programmeService = new ProgrammeService(databaseOptions);

                ArgumentException error = await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
                    programmeService.AddAsync(new Programme
                    {
                        ProgrammeId = 7,
                        Title = "Pilot",
                        GenreId = genre.GenreId,
                        DurationMinutes = 58
                    }));

                Assert.AreEqual("A new programme must not have an existing ID.", error.Message);
            }
        }
    }
}
