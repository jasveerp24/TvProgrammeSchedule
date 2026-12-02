using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.DataStructures;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Tests
{
    [TestClass]
    public class HashTableTests
    {
        private static Genre MakeGenre(int id, string name)
        {
            return new Genre { GenreId = id, Name = name };
        }

        private static Channel MakeChannel(int id, string name, int number)
        {
            return new Channel { ChannelId = id, Name = name, ChannelNum = number, Timezone = "UTC+4" };
        }

        // With 4 buckets, IDs 1, 5 and 9 all land in the same bucket and form a chain
        [TestMethod]
        public void CollidingIdsAreAllStoredAndFound()
        {
            IntHashTable<Genre> table = new IntHashTable<Genre>(4);
            table.Insert(1, MakeGenre(1, "Action"));
            table.Insert(5, MakeGenre(5, "Crime"));

            Assert.AreEqual("Action", table.FindById(1)!.Name);
            Assert.AreEqual("Crime", table.FindById(5)!.Name);
            Assert.IsNull(table.FindById(9));
        }

        // Removing the middle of a chain must keep the records before and after it
        [TestMethod]
        public void DeletingFromAChainKeepsTheOthers()
        {
            IntHashTable<Genre> table = new IntHashTable<Genre>(16);
            table.Insert(1, MakeGenre(1, "Action"));
            table.Insert(17, MakeGenre(17, "Crime"));
            table.Insert(33, MakeGenre(33, "Drama"));

            Assert.IsTrue(table.Delete(17));
            Assert.IsFalse(table.Delete(17));

            Assert.AreEqual(2, table.Count);
            Assert.IsNull(table.FindById(17));
            Assert.AreEqual("Action", table.FindById(1)!.Name);
            Assert.AreEqual("Drama", table.FindById(33)!.Name);
        }

        [TestMethod]
        public void TableGrowsAndKeepsEveryRecord()
        {
            IntHashTable<Genre> table = new IntHashTable<Genre>();

            for (int id = 1; id <= 100; id++)
            {
                table.Insert(id, MakeGenre(id, "Genre " + id));
            }

            Assert.AreEqual(100, table.Count);
            Assert.IsTrue(table.Capacity >= 134, "The table should grow to stay under 75% full.");
            Assert.AreEqual(100, table.ToArray().Length);

            for (int id = 1; id <= 100; id++)
            {
                Assert.AreEqual("Genre " + id, table.FindById(id)!.Name);
            }
        }

        [TestMethod]
        public void UpdateReplacesTheRecord()
        {
            IntHashTable<Genre> table = new IntHashTable<Genre>();
            table.Insert(3, MakeGenre(3, "Action"));

            Assert.IsTrue(table.Update(3, MakeGenre(3, "Action & Adventure")));
            Assert.IsFalse(table.Update(4, MakeGenre(4, "Missing")));

            Assert.AreEqual("Action & Adventure", table.FindById(3)!.Name);
        }

        [TestMethod]
        public void InvalidKeysAndDuplicatesAreRejected()
        {
            IntHashTable<Genre> table = new IntHashTable<Genre>();
            table.Insert(1, MakeGenre(1, "Action"));

            Assert.ThrowsExactly<ArgumentException>(() => table.Insert(1, MakeGenre(1, "Again")));
            Assert.ThrowsExactly<ArgumentException>(() => table.Insert(0, MakeGenre(0, "No ID")));
            Assert.ThrowsExactly<ArgumentException>(() => table.FindById(-1));
            Assert.ThrowsExactly<ArgumentException>(() => new IntHashTable<Genre>(0));
            Assert.AreEqual(1, table.Count);
        }

        // Unique channel numbers are checked by ChannelService and the database
        // (see ChannelManagementTest and ChannelGenreDuplicateIntegrationTests), not by the table.
        [TestMethod]
        public void ChannelTableAddsUpdatesAndDeletes()
        {
            ChannelHashTable channels = new ChannelHashTable();
            channels.Insert(MakeChannel(1, "MBC1", 1));
            channels.Insert(MakeChannel(2, "MBC2", 2));

            // Renaming and renumbering a channel replaces it
            Assert.IsTrue(channels.Update(MakeChannel(1, "MBC 1", 5)));
            Assert.AreEqual("MBC 1", channels.FindById(1)!.Name);
            Assert.AreEqual(5, channels.FindById(1)!.ChannelNum);
            Assert.IsFalse(channels.Update(MakeChannel(9, "Missing", 9)));

            Assert.ThrowsExactly<ArgumentException>(() => channels.Insert(MakeChannel(2, "Same ID", 7)));

            Assert.IsTrue(channels.Delete(2));
            Assert.IsNull(channels.FindById(2));
            Assert.AreEqual(1, channels.Count);
        }

        // The tables hand out copies, so changing a returned record doesn't change the stored one
        [TestMethod]
        public void ChannelAndGenreTablesReturnCopies()
        {
            ChannelHashTable channels = new ChannelHashTable();
            channels.Insert(MakeChannel(6, "  MBC6 ", 6));
            channels.FindById(6)!.Name = "Changed";

            GenreHashTable genres = new GenreHashTable();
            genres.Insert(MakeGenre(2, "Crime"));
            genres.ToArray()[0].Name = "Changed";

            Assert.AreEqual("MBC6", channels.FindById(6)!.Name);
            Assert.AreEqual("Crime", genres.FindById(2)!.Name);
        }

        [TestMethod]
        public void GenreTableAddsUpdatesAndDeletes()
        {
            GenreHashTable genres = new GenreHashTable();
            genres.Insert(MakeGenre(1, "Action"));
            genres.Insert(MakeGenre(2, "Crime"));

            Assert.IsTrue(genres.Update(MakeGenre(2, "True Crime")));
            Assert.IsTrue(genres.Delete(1));
            Assert.ThrowsExactly<ArgumentException>(() => genres.Insert(MakeGenre(3, " ")));

            CollectionAssert.AreEqual(new[] { "True Crime" }, genres.ToArray().Select(g => g.Name).ToArray());
        }
    }
}
