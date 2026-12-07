using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.DataStructures;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Tests
{
    // Tests that the user hash table refuses bad input and grows at the right time
    [TestClass]
    public class UserHashTableInputTests
    {
        // Makes a user with an id and a name
        private static UserRecord makeUser(int id)
        {
            UserRecord user = new UserRecord();

            user.UserId = id;
            user.Username = "user" + id;
            user.Password = "";
            user.Role = "Viewer";
            user.Active = true;
            user.CreationDate = DateTime.Today;

            return user;
        }

        [TestMethod]
        [Description("A table with 0 or fewer buckets cannot be made")]
        public void capacityOfZeroIsRefused()
        {
            ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => new UserHashTable(0));
            Assert.AreEqual("Capacity must be positive.", error.Message);

            // a negative size should be refused too
            Assert.ThrowsExactly<ArgumentException>(() => new UserHashTable(-5));
        }

        [TestMethod]
        [Description("A user id of 0 or less is refused by every method")]
        public void zeroOrNegativeIdIsRefused()
        {
            UserHashTable table = new UserHashTable();

            ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => table.Put(0, makeUser(0)));
            Assert.AreEqual("User ID must be positive.", error.Message);

            Assert.ThrowsExactly<ArgumentException>(() => table.Put(-3, makeUser(-3)));
            Assert.ThrowsExactly<ArgumentException>(() => table.FindById(0));
            Assert.ThrowsExactly<ArgumentException>(() => table.Get(0));
            Assert.ThrowsExactly<ArgumentException>(() => table.Delete(0));

            // nothing should have been added
            Assert.AreEqual(0, table.Count);
        }

        [TestMethod]
        [Description("Adding a null user is refused")]
        public void nullUserIsRefused()
        {
            UserHashTable table = new UserHashTable();

            // null! tells C# we are passing null on purpose
            Assert.ThrowsExactly<ArgumentNullException>(() => table.Put(5, null!));
            Assert.ThrowsExactly<ArgumentNullException>(() => table.Put(null!));

            Assert.AreEqual(0, table.Count);
        }

        [TestMethod]
        [Description("A user cannot be stored under a different id than its own")]
        public void wrongKeyIsRefused()
        {
            UserHashTable table = new UserHashTable();

            // the key is 5 but the user's id is 7
            ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => table.Put(5, makeUser(7)));
            Assert.AreEqual("Key must match the user ID.", error.Message);

            // the user should not be in the table under either id
            Assert.AreEqual(0, table.Count);
            Assert.IsNull(table.FindById(5));
            Assert.IsNull(table.FindById(7));
        }

        [TestMethod]
        [Description("The table starts with 16 buckets and doubles when it would be more than 75% full")]
        public void capacityStartsAt16AndDoubles()
        {
            UserHashTable table = new UserHashTable();
            Assert.AreEqual(16, table.Capacity);

            // 12 users is exactly 75% of 16, so the table should not grow yet
            for (int id = 1; id <= 12; id++)
            {
                table.Put(id, makeUser(id));
            }
            Assert.AreEqual(16, table.Capacity);

            // the 13th user would make it more than 75% full, so it doubles to 32
            table.Put(13, makeUser(13));
            Assert.AreEqual(32, table.Capacity);

            // 24 users is exactly 75% of 32, so no change
            for (int id = 14; id <= 24; id++)
            {
                table.Put(id, makeUser(id));
            }
            Assert.AreEqual(32, table.Capacity);

            // the 25th user makes it double again to 64
            table.Put(25, makeUser(25));
            Assert.AreEqual(64, table.Capacity);

            // all 25 users should still be found after the table grew
            Assert.AreEqual(25, table.Count);

            for (int id = 1; id <= 25; id++)
            {
                Assert.IsNotNull(table.FindById(id), "user " + id + " was lost when the table grew");
            }
        }
    }
}