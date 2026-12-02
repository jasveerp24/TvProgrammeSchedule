using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.DataStructures;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Tests
{
    // Tests for the user hash table when many threads use it at the same time
    [TestClass]
    public class userHashTableConcurrencyTests
    {
        // Thread problems do not happen every time, so each test does its work 50 times
        private const int timesToRepeat = 50;

        // Makes a user with an id and a name
        private static UserRecord makeUser(int id, string username)
        {
            UserRecord user = new UserRecord();

            user.UserId = id;
            user.Username = username;
            user.Password = "";
            user.Role = "Viewer";
            user.Active = true;
            user.CreationDate = DateTime.Today;

            return user;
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

        // Checks that the table has exactly the users we expect
        private static void checkTable(UserHashTable table, List<int> expectedIds)
        {
            // the count should be right
            Assert.AreEqual(expectedIds.Count, table.Count);

            // ToArray should give the same number of users
            UserRecord[] allUsers = table.ToArray();
            Assert.AreEqual(table.Count, allUsers.Length);

            // no user should be in the table twice
            HashSet<int> idsSeen = new HashSet<int>();

            foreach (UserRecord user in allUsers)
            {
                bool added = idsSeen.Add(user.UserId);
                Assert.IsTrue(added, "user " + user.UserId + " is in the table twice");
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
        public void parallelInsertsLoseNothing()
        {
            for (int attempt = 1; attempt <= timesToRepeat; attempt++)
            {
                // start with a small table so it has to grow
                UserHashTable table = new UserHashTable(4);

                // add users 1 to 1000 using many threads
                Parallel.For(1, 1001, id =>
                {
                    table.Put(id, makeUser(id, "user" + id));
                });

                // all 1000 users should be there
                checkTable(table, makeNumberList(1, 1000));

                // the table should have grown
                Assert.IsTrue(table.Capacity > 4);
            }
        }

        [TestMethod]
        [Timeout(60000)]
        [Description("Delete half the users while searching for the other half")]
        public void parallelDeletesAndSearchesKeepTheRest()
        {
            for (int attempt = 1; attempt <= timesToRepeat; attempt++)
            {
                UserHashTable table = new UserHashTable(4);

                // add users 1 to 1000
                Parallel.For(1, 1001, id =>
                {
                    table.Put(id, makeUser(id, "user" + id));
                });

                // delete the odd users and search for the even users at the same time
                Parallel.For(1, 1001, id =>
                {
                    if (id % 2 == 1)
                    {
                        bool deleted = table.Delete(id);
                        Assert.IsTrue(deleted, "could not delete user " + id);
                    }
                    else
                    {
                        UserRecord? found = table.FindById(id);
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
        public void parallelPutsOfTheSameIdDoNotDuplicate()
        {
            for (int attempt = 1; attempt <= timesToRepeat; attempt++)
            {
                UserHashTable table = new UserHashTable(4);

                Parallel.For(0, 4000, i =>
                {
                    // i / 8 is the same for 8 loops in a row (0 to 7 gives 0, 8 to 15 gives 1 ...)
                    // so 8 threads add the same user at about the same time
                    int id = (i / 8) + 1;

                    table.Put(id, makeUser(id, "user" + id + " version " + i));
                });

                // there should be 500 users, not more
                checkTable(table, makeNumberList(1, 500));
            }
        }

        [TestMethod]
        [Timeout(120000)]
        [Description("Search for users while they are updated and while the table grows")]
        public void searchesDuringUpdatesAlwaysFindTheUser()
        {
            for (int attempt = 1; attempt <= timesToRepeat; attempt++)
            {
                UserHashTable table = new UserHashTable(4);

                // add users 1 to 100
                for (int id = 1; id <= 100; id++)
                {
                    table.Put(id, makeUser(id, "start"));
                }

                // counts searches that did not find the user
                // many threads change it, so it is only changed inside a lock
                int failedSearches = 0;
                object countLock = new object();

                // job 1: update users 1 to 100 fifty times each
                Task updating = Task.Run(() =>
                {
                    Parallel.For(1, 101, id =>
                    {
                        for (int round = 1; round <= 50; round++)
                        {
                            table.Put(id, makeUser(id, "round " + round));
                        }
                    });
                });

                // job 2: add users 101 to 3000 so the table has to grow
                Task growing = Task.Run(() =>
                {
                    Parallel.For(101, 3001, id =>
                    {
                        table.Put(id, makeUser(id, "new" + id));
                    });
                });

                // job 3: keep searching for users 1 to 100
                Task searching = Task.Run(() =>
                {
                    Parallel.For(0, 40000, i =>
                    {
                        int id = (i % 100) + 1;
                        UserRecord? found = table.FindById(id);

                        if (found == null)
                        {
                            lock (countLock)
                            {
                                failedSearches++;
                            }
                        }
                    });
                });

                // wait for all 3 jobs to finish
                Task.WaitAll(updating, growing, searching);

                // every search should have found the user
                Assert.AreEqual(0, failedSearches);

                // all 3000 users should be there
                checkTable(table, makeNumberList(1, 3000));

                // users 1 to 100 should have their last update
                for (int id = 1; id <= 100; id++)
                {
                    Assert.AreEqual("round 50", table.Get(id).Username);
                }
            }
        }

        [TestMethod]
        [Timeout(60000)]
        [Description("Call ToArray while users are being added and check every copy is complete")]
        public void traversalDuringInsertsIsAlwaysComplete()
        {
            for (int attempt = 1; attempt <= timesToRepeat; attempt++)
            {
                UserHashTable table = new UserHashTable(4);

                int badCopies = 0;

                // job 1: add users 1 to 5000
                Task adding = Task.Run(() =>
                {
                    Parallel.For(1, 5001, id =>
                    {
                        table.Put(id, makeUser(id, "user" + id));
                    });
                });

                // job 2: keep copying the table while job 1 is running
                // only this one job changes badCopies, so it does not need a lock
                Task copying = Task.Run(() =>
                {
                    int lastSize = 0;

                    while (adding.IsCompleted == false)
                    {
                        UserRecord[] copy = table.ToArray();

                        if (isGoodCopy(copy, lastSize) == false)
                        {
                            badCopies++;
                        }

                        lastSize = copy.Length;
                    }
                });

                Task.WaitAll(adding, copying);

                // no copy should have been broken
                Assert.AreEqual(0, badCopies);

                // all 5000 users should be there
                checkTable(table, makeNumberList(1, 5000));
            }
        }

        // A copy is good if it has no empty places, no user twice,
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
        public void eachUserIsDeletedExactlyOnce()
        {
            for (int attempt = 1; attempt <= timesToRepeat; attempt++)
            {
                UserHashTable table = new UserHashTable(4);

                // add users 1 to 1000
                for (int id = 1; id <= 1000; id++)
                {
                    table.Put(id, makeUser(id, "user" + id));
                }

                // counts deletes that worked
                // many threads change it, so it is only changed inside a lock
                int goodDeletes = 0;
                object countLock = new object();

                Parallel.For(0, 8000, i =>
                {
                    // same idea as before: 8 threads try to delete the same user
                    int id = (i / 8) + 1;
                    bool deleted;

                    // half use Delete and half use Remove
                    if (i % 2 == 0)
                    {
                        deleted = table.Delete(id);
                    }
                    else
                    {
                        deleted = table.Remove(id);
                    }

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
    }
}