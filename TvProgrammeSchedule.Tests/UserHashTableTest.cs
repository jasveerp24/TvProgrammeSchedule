using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.DataStructures;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Tests
{
    [TestClass]
    public class UserHashTableTests
    {
        private static UserRecord MakeUser(int id, string username, string role)
        {
            return new UserRecord
            {
                UserId = id,
                Username = username,
                Password = "hash",
                Role = role,
                Active = true,
                CreationDate = DateTime.Today
            };
        }

        [TestMethod]
        public void StoredUserIsFoundById()
        {
            UserHashTable users = new UserHashTable();
            users.Put(1, MakeUser(1, "tommy", "Admin"));

            UserRecord found = users.Get(1);

            Assert.AreEqual("tommy", found.Username);
            Assert.AreEqual("Admin", found.Role);
        }

        // With 4 buckets, IDs 1, 5 and 9 share a bucket and are chained together
        [TestMethod]
        public void CollidingIdsAreAllFound()
        {
            UserHashTable users = new UserHashTable(4);
            users.Put(1, MakeUser(1, "tommy", "Admin"));
            users.Put(5, MakeUser(5, "sara", "Scheduler"));
            users.Put(9, MakeUser(9, "omar", "Viewer"));

            Assert.AreEqual("tommy", users.Get(1).Username);
            Assert.AreEqual("sara", users.Get(5).Username);
            Assert.AreEqual("omar", users.Get(9).Username);
        }

        // Putting an existing ID again replaces that user instead of adding a second one
        [TestMethod]
        public void PuttingAnExistingIdReplacesTheUser()
        {
            UserHashTable users = new UserHashTable(4);
            users.Put(5, MakeUser(5, "sara", "Viewer"));
            users.Put(5, MakeUser(5, "sara", "Scheduler"));

            Assert.AreEqual("Scheduler", users.Get(5).Role);
        }

        [TestMethod]
        public void MissingIdThrowsKeyNotFound()
        {
            UserHashTable users = new UserHashTable();
            users.Put(1, MakeUser(1, "tommy", "Admin"));

            Assert.ThrowsExactly<KeyNotFoundException>(() => users.Get(2));
        }

        // With 4 buckets, IDs 1, 5 and 9 share a chain: 9 is first, 5 in the middle, 1 last
        [TestMethod]
        public void RemovedUsersAreGoneAndOthersStay()
        {
            UserHashTable users = new UserHashTable(4);
            users.Put(1, MakeUser(1, "tommy", "Admin"));
            users.Put(5, MakeUser(5, "sara", "Scheduler"));
            users.Put(9, MakeUser(9, "omar", "Viewer"));

            Assert.IsTrue(users.Remove(5)); // middle of the chain
            Assert.IsTrue(users.Remove(9)); // first in the chain

            Assert.ThrowsExactly<KeyNotFoundException>(() => users.Get(5));
            Assert.ThrowsExactly<KeyNotFoundException>(() => users.Get(9));
            Assert.AreEqual("tommy", users.Get(1).Username);
            Assert.AreEqual(1, users.ToArray().Length);
        }

        [TestMethod]
        public void RemovingMissingIdReturnsFalse()
        {
            UserHashTable users = new UserHashTable();
            users.Put(1, MakeUser(1, "tommy", "Admin"));

            Assert.IsFalse(users.Remove(2));
            Assert.AreEqual(1, users.ToArray().Length);
        }

        // Stores many more users than buckets, so every bucket holds a chain
        [TestMethod]
        public void ManyUsersAreAllFound()
        {
            UserHashTable users = new UserHashTable();

            for (int id = 1; id <= 200; id++)
            {
                users.Put(id, MakeUser(id, "user" + id, "Viewer"));
            }

            for (int id = 1; id <= 200; id++)
            {
                Assert.AreEqual("user" + id, users.Get(id).Username);
            }
        }
        [TestMethod]
        public void PuttingAnExistingIdDoesNotAddACopy()
        {
            UserHashTable users = new UserHashTable(4);
            users.Put(1, MakeUser(1, "tommy", "Admin"));
            users.Put(5, MakeUser(5, "sara", "Viewer"));

            Assert.AreEqual(2, users.ToArray().Length);

            users.Put(5, MakeUser(5, "sara", "Scheduler"));

            Assert.AreEqual(2, users.ToArray().Length);
            Assert.AreEqual("Scheduler", users.Get(5).Role);
            Assert.AreEqual("tommy", users.Get(1).Username);
        }
    }
}
