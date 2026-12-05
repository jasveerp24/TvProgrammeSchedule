using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.DataStructures;
using TvProgrammeSchedulingSystem.DataStructures;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Tests
{
    // Tests for the user hash table when many threads use it at the same time.
    // The table has no lock of its own: in the app it sits inside a SnapshotCache,
    // so every test goes through a SnapshotCache the same way UserService does.
    [TestClass]
    public class userHashTableConcurrencyTests
    {
        // Thread problems do not happen every time, so each test does its work several times
        private const int timesToRepeat = 10;

        // Makes a user with an id and a name
        private static UserRecord makeUser(int id, string username)
        {
            UserRecord user = new UserRecord();

            user.UserId = id;
            user.Username = username;
            user.Password = "hash-" + id;
            user.Role = "Viewer";
            user.Active = true;
            user.CreationDate = DateTime.Today;

            return user;
        }

        // The same copy UserService gives the cache: every copy has its password blanked
        private static UserRecord copyUser(UserRecord user)
        {
            UserRecord copy = new UserRecord();

            copy.UserId = user.UserId;
            copy.Username = user.Username;
            copy.Password = string.Empty;
            copy.Role = user.Role;
            copy.Active = user.Active;
            copy.CreationDate = user.CreationDate;

            return copy;
        }

        // Puts the table inside a SnapshotCache that starts empty, and loads it
        private static async Task<SnapshotCache<UserRecord>> makeCache(UserHashTable table)
        {
            SnapshotCache<UserRecord> cache = new SnapshotCache<UserRecord>(
                () => table,
                () => Task.FromResult(new List<UserRecord>()),
                copyUser);

            await cache.GetAllAsync();
            return cache;
        }

        // Adds or replaces a user, the way UserService does after saving to SQL
        private static Task putUser(SnapshotCache<UserRecord> cache, UserRecord user)
        {
            return cache.WriteAsync(() =>
            {
                cache.Put(user);
                return Task.CompletedTask;
            });
        }

        // Finds then deletes a user inside one WriteAsync, the way UserService does
        private static Task<bool> deleteUser(SnapshotCache<UserRecord> cache, int id)
        {
            return cache.WriteAsync(async () =>
            {
                if (await cache.GetByIdAsync(id) == null)
                {
                    return false;
                }

                cache.Remove(id);
                return true;
            });
        }

        // Makes a list of numbers, for example 1 to 1000
        private static List<int> makeNumberList(int first, int last)
        {
            List<int> numbers = new List<int>();

            for (int i = first; i <= last; i++)
            {
                numbers.Add(i);
            }

            return numbers;
        }

        // Checks that the table has exactly the users we expect (called after the threads finish)
        private static void checkTable(UserHashTable table, List<int> expectedIds)
        {
            // the count should be right
            Assert.AreEqual(expectedIds.Count, table.Count);

            // ToArray should give the same number of users
            UserRecord[] allUsers = table.ToArray();
            Assert.AreEqual(table.Count, allUsers.Length);

            // no user should be in the table twice, and no password should be stored
            HashSet<int> idsSeen = new HashSet<int>();

            foreach (UserRecord user in allUsers)
            {
                bool added = idsSeen.Add(user.UserId);
                Assert.IsTrue(added, "user " + user.UserId + " is in the table twice");
                Assert.AreEqual(string.Empty, user.Password, "user " + user.UserId + " has a password in the cache");
            }

            // every user we expect should be found
            foreach (int id in expectedIds)
            {
                UserRecord? found = table.FindById(id);
                Assert.IsNotNull(found, "user " + id + " was not found");

                if (found != null)
                {
                    Assert.AreEqual(id, found.UserId);
                }
            }

            // the table should not be more than 75% full
            Assert.IsTrue(table.Count * 4 <= table.Capacity * 3, "the table is too full");
        }

        [TestMethod]
        [Timeout(60000)]
        [Description("Add 1000 users at the same time and check none are lost")]
        public async Task parallelInsertsLoseNothing()
        {
            for (int attempt = 1; attempt <= timesToRepeat; attempt++)
            {
                // start with a small table so it has to grow
                UserHashTable table = new UserHashTable(4);
                SnapshotCache<UserRecord> cache = await makeCache(table);

                // add users 1 to 1000 using many threads
                await Parallel.ForEachAsync(makeNumberList(1, 1000), async (id, _) =>
                {
                    await putUser(cache, makeUser(id, "user" + id));
                });

                // all 1000 users should be there
                checkTable(table, makeNumberList(1, 1000));
                Assert.AreEqual(1000, (await cache.GetAllAsync()).Length);

                // the table should have grown
                Assert.IsTrue(table.Capacity > 4);
            }
        }

        [TestMethod]
        [Timeout(60000)]
        [Description("Delete half the users while searching for the other half")]
        public async Task parallelDeletesAndSearchesKeepTheRest()
        {
            for (int attempt = 1; attempt <= timesToRepeat; attempt++)
            {
                UserHashTable table = new UserHashTable(4);
                SnapshotCache<UserRecord> cache = await makeCache(table);

                // add users 1 to 1000
                await Parallel.ForEachAsync(makeNumberList(1, 1000), async (id, _) =>
                {
                    await putUser(cache, makeUser(id, "user" + id));
                });

                // delete the odd users and search for the even users at the same time
                await Parallel.ForEachAsync(makeNumberList(1, 1000), async (id, _) =>
                {
                    if (id % 2 == 1)
                    {
                        bool deleted = await deleteUser(cache, id);
                        Assert.IsTrue(deleted, "could not delete user " + id);
                    }
                    else
                    {
                        UserRecord? found = await cache.GetByIdAsync(id);
                        Assert.IsNotNull(found, "user " + id + " was not found");
                    }
                });

                // only the even users should be left
                List<int> evenIds = new List<int>();

                for (int id = 2; id <= 1000; id = id + 2)
                {
                    evenIds.Add(id);
                }

                checkTable(table, evenIds);
            }
        }

        [TestMethod]
        [Timeout(60000)]
        [Description("Add the same user from 8 threads at once and check there are no duplicates")]
        public async Task parallelPutsOfTheSameIdDoNotDuplicate()
        {
            for (int attempt = 1; attempt <= timesToRepeat; attempt++)
            {
                UserHashTable table = new UserHashTable(4);
                SnapshotCache<UserRecord> cache = await makeCache(table);

                await Parallel.ForEachAsync(makeNumberList(0, 3999), async (i, _) =>
                {
                    // i / 8 is the same for 8 loops in a row (0 to 7 gives 0, 8 to 15 gives 1 ...)
                    // so 8 threads add the same user at about the same time
                    int id = (i / 8) + 1;

                    await putUser(cache, makeUser(id, "user" + id + " version " + i));
                });

                // there should be 500 users, not more
                checkTable(table, makeNumberList(1, 500));
            }
        }

        [TestMethod]
        [Timeout(120000)]
        [Description("Search for users while they are updated and while the table grows")]
        public async Task searchesDuringUpdatesAlwaysFindTheUser()
        {
            for (int attempt = 1; attempt <= timesToRepeat; attempt++)
            {
                UserHashTable table = new UserHashTable(4);
                SnapshotCache<UserRecord> cache = await makeCache(table);

                // add users 1 to 100
                for (int id = 1; id <= 100; id++)
                {
                    await putUser(cache, makeUser(id, "start"));
                }

                // counts searches that did not find the user
                // many threads change it, so it is only changed inside a lock
                int failedSearches = 0;
                object countLock = new object();

                // job 1: update users 1 to 100 twenty times each
                Task updating = Parallel.ForEachAsync(makeNumberList(1, 100), async (id, _) =>
                {
                    for (int round = 1; round <= 20; round++)
                    {
                        await putUser(cache, makeUser(id, "round " + round));
                    }
                });

                // job 2: add users 101 to 3000 so the table has to grow
                Task growing = Parallel.ForEachAsync(makeNumberList(101, 3000), async (id, _) =>
                {
                    await putUser(cache, makeUser(id, "new" + id));
                });

                // job 3: keep searching for users 1 to 100
                Task searching = Parallel.ForEachAsync(makeNumberList(0, 19999), async (i, _) =>
                {
                    int id = (i % 100) + 1;
                    UserRecord? found = await cache.GetByIdAsync(id);

                    if (found == null)
                    {
                        lock (countLock)
                        {
                            failedSearches++;
                        }
                    }
                });

                // wait for all 3 jobs to finish
                await Task.WhenAll(updating, growing, searching);

                // every search should have found the user
                Assert.AreEqual(0, failedSearches);

                // all 3000 users should be there
                checkTable(table, makeNumberList(1, 3000));

                // users 1 to 100 should have their last update
                for (int id = 1; id <= 100; id++)
                {
                    Assert.AreEqual("round 20", table.Get(id).Username);
                }
            }
        }

        [TestMethod]
        [Timeout(60000)]
        [Description("Read the whole cache while users are being added and check every copy is complete")]
        public async Task traversalDuringInsertsIsAlwaysComplete()
        {
            for (int attempt = 1; attempt <= timesToRepeat; attempt++)
            {
                UserHashTable table = new UserHashTable(4);
                SnapshotCache<UserRecord> cache = await makeCache(table);

                int badCopies = 0;

                // job 1: add users 1 to 3000
                Task adding = Parallel.ForEachAsync(makeNumberList(1, 3000), async (id, _) =>
                {
                    await putUser(cache, makeUser(id, "user" + id));
                });

                // job 2: keep copying the cache while job 1 is running
                // only this one job changes badCopies, so it does not need a lock
                Task copying = Task.Run(async () =>
                {
                    int lastSize = 0;

                    while (adding.IsCompleted == false)
                    {
                        UserRecord[] copy = await cache.GetAllAsync();

                        if (isGoodCopy(copy, lastSize) == false)
                        {
                            badCopies++;
                        }

                        lastSize = copy.Length;
                    }
                });

                await Task.WhenAll(adding, copying);

                // no copy should have been broken
                Assert.AreEqual(0, badCopies);

                // all 3000 users should be there
                checkTable(table, makeNumberList(1, 3000));
            }
        }

        // A copy is good if it has no empty places, no user twice, no password,
        // and is not smaller than the last copy (we only add users, so it can only get bigger)
        private static bool isGoodCopy(UserRecord[] copy, int lastSize)
        {
            if (copy.Length < lastSize)
            {
                return false;
            }

            HashSet<int> idsSeen = new HashSet<int>();

            foreach (UserRecord user in copy)
            {
                if (user == null)
                {
                    return false;
                }

                if (user.Password != string.Empty)
                {
                    return false;
                }

                if (idsSeen.Contains(user.UserId))
                {
                    return false;
                }

                idsSeen.Add(user.UserId);
            }

            return true;
        }

        [TestMethod]
        [Timeout(60000)]
        [Description("Delete each user from 8 threads at once and check only one delete works")]
        public async Task eachUserIsDeletedExactlyOnce()
        {
            for (int attempt = 1; attempt <= timesToRepeat; attempt++)
            {
                UserHashTable table = new UserHashTable(4);
                SnapshotCache<UserRecord> cache = await makeCache(table);

                // add users 1 to 1000
                for (int id = 1; id <= 1000; id++)
                {
                    await putUser(cache, makeUser(id, "user" + id));
                }

                // counts deletes that worked
                // many threads change it, so it is only changed inside a lock
                int goodDeletes = 0;
                object countLock = new object();

                await Parallel.ForEachAsync(makeNumberList(0, 7999), async (i, _) =>
                {
                    // same idea as before: 8 threads try to delete the same user
                    int id = (i / 8) + 1;
                    bool deleted = await deleteUser(cache, id);

                    if (deleted)
                    {
                        lock (countLock)
                        {
                            goodDeletes++;
                        }
                    }
                });

                // each user should be deleted exactly once
                Assert.AreEqual(1000, goodDeletes);

                // the table should be empty
                checkTable(table, new List<int>());
            }
        }

        [TestMethod]
        [Description("Delete and Remove on the table itself do the same thing")]
        public void removeIsTheSameAsDelete()
        {
            UserHashTable table = new UserHashTable(4);
            table.Put(1, makeUser(1, "one"));
            table.Put(2, makeUser(2, "two"));

            Assert.IsTrue(table.Delete(1));
            Assert.IsTrue(table.Remove(2));
            Assert.IsFalse(table.Remove(2));
            Assert.AreEqual(0, table.Count);
        }
    }
}
