using System;
using System.Collections.Generic;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.DataStructures;

namespace TvProgrammeSchedule.Core.DataStructures
{
    // Stores users by ID, chaining collisions in each bucket.
    // It has no lock of its own: in the app it sits inside a SnapshotCache,
    // whose gate and WriteLock already stop two threads using it at the same time.
    // Separate chaining collision handling is adapted.
    // Adapted to store user accounts keyed by user ID, with the chain code split into small helper methods.
    public class UserHashTable : IIdTable<UserRecord>
    {
        // One entry in a bucket's chain. Each node points to the next user that landed in the same bucket.
        private class HashNode
        {
            public int Key { get; set; }
            public UserRecord Value { get; set; }
            public HashNode? Next { get; set; }

            public HashNode(int key, UserRecord value)
            {
                Key = key;
                Value = value;
            }
        }

        // The buckets. Each one holds the first node of a chain, or null when the bucket is empty.
        private HashNode?[] buckets;
        // How many users the table holds.
        private int size;

        // The number of buckets a new table starts with.
        private const int InitialCapacity = 16;

        // Creates an empty table. Throws an ArgumentException when the capacity is not positive.
        public UserHashTable(int capacity = InitialCapacity)
        {
            if (capacity <= 0)
            {
                throw new ArgumentException("Capacity must be positive.");
            }

            buckets = new HashNode?[capacity];
            size = 0;
        }

        // The number of users stored.
        public int Count => size;

        // The number of buckets in the table.
        public int Capacity => buckets.Length;

        // Throws an ArgumentException when the ID is not positive.
        private static void ValidateKey(int key)
        {
            if (key <= 0)
            {
                throw new ArgumentException("User ID must be positive.");
            }
        }

        // Hash function: the division method (key mod number of buckets).
        // Adapted to use the user ID directly as the key.
        private int GetBucketIndex(int key)
        {
            return key % buckets.Length;
        }

        // Walks the chain in the key's bucket and returns the node with this key, or null when it is not there.
        private HashNode? FindNode(int key)
        {
            HashNode? node = buckets[GetBucketIndex(key)];

            while (node != null && node.Key != key)
            {
                node = node.Next;
            }

            return node;
        }

        // Adds the user, or replaces the stored user with the same ID. Used by SnapshotCache.
        public void Put(UserRecord user)
        {
            if (user == null)
            {
                throw new ArgumentNullException(nameof(user));
            }

            Put(user.UserId, user);
        }

        // Adds or replaces the user under the given key. The key must match the user's ID.
        public void Put(int key, UserRecord value)
        {
            if (value == null)
            {
                throw new ArgumentNullException(nameof(value));
            }

            if (value.UserId != key)
            {
                throw new ArgumentException("Key must match the user ID.");
            }

            ValidateKey(key);

            UpdateOrInsert(key, value);
        }

        // Replaces the value when the key already exists, otherwise grows the table if needed and adds a new node.
        private void UpdateOrInsert(int key, UserRecord value)
        {
            HashNode? existingNode = FindNode(key);

            if (existingNode != null)
            {
                existingNode.Value = value;
                return;
            }

            EnsureCapacity();
            InsertNode(key, value);
        }

        // Table doubling when the table gets too full follows the dynamic tables.
        // Adapted to grow at a load factor of 0.75: resizes before adding if one more user would pass that limit.
        private void EnsureCapacity()
        {
            if ((long)(size + 1) * 4 <= (long)buckets.Length * 3)
            {
                return;
            }

            Resize();
        }

        // Adds a new node at the front of its bucket's chain.
        private void InsertNode(int key, UserRecord value)
        {
            int index = GetBucketIndex(key);

            HashNode newNode = new HashNode(key, value);
            newNode.Next = buckets[index];

            buckets[index] = newNode;
            size++;
        }

        // Returns the user with this ID. Throws a KeyNotFoundException when there is none.
        public UserRecord Get(int key)
        {
            ValidateKey(key);

            return RetrieveRecord(key);
        }

        // Finds the node for this key and returns its user. Throws a KeyNotFoundException when it is missing.
        private UserRecord RetrieveRecord(int key)
        {
            HashNode? result = FindNode(key);

            if (result == null)
            {
                throw new KeyNotFoundException($"{key} Key cannot be found.");
            }

            return result.Value;
        }

        // Returns the user with this ID, or null when there is none.
        public UserRecord? FindById(int key)
        {
            ValidateKey(key);

            return FindNode(key)?.Value;
        }

        // Removes the user with this ID. Returns false when there is no such user.
        public bool Delete(int key)
        {
            ValidateKey(key);

            return RemoveNode(key);
        }

        // Unlinks the node with this key from its chain. Returns false when the key is not found.
        private bool RemoveNode(int key)
        {
            int index = GetBucketIndex(key);
            HashNode? first = buckets[index];

            if (first == null)
            {
                return false;
            }

            if (first.Key == key)
            {
                return RemoveFirst(index);
            }

            return RemoveFollowing(first, key);
        }

        // Removes the first node of a chain by pointing the bucket at the second node.
        private bool RemoveFirst(int index)
        {
            buckets[index] = buckets[index]!.Next;
            size--;

            return true;
        }

        // Removes a node further along a chain by linking the node before it to the node after it.
        private bool RemoveFollowing(HashNode previous, int key)
        {
            while (previous.Next != null && previous.Next.Key != key)
            {
                previous = previous.Next;
            }

            if (previous.Next == null)
            {
                return false;
            }

            previous.Next = previous.Next.Next;
            size--;

            return true;
        }

        // Removes the user with this ID. The same as Delete.
        public bool Remove(int key)
        {
            return Delete(key);
        }

        // Returns every user in a new array.
        public UserRecord[] ToArray()
        {
            return CopyAllUsers();
        }

        // Collects the users from every chain into one list, then converts it to an array.
        private UserRecord[] CopyAllUsers()
        {
            List<UserRecord> users = new List<UserRecord>(size);

            foreach (HashNode? bucket in buckets)
            {
                AppendChain(bucket, users);
            }

            return users.ToArray();
        }

        // Adds every user in one bucket's chain to the list.
        private static void AppendChain(HashNode? node, List<UserRecord> users)
        {
            while (node != null)
            {
                users.Add(node.Value);
                node = node.Next;
            }
        }

        // Rehashing into a larger bucket array is adapted.
        // Adapted to double the number of buckets and move each existing node into its new bucket.
        private void Resize()
        {
            HashNode?[] expandedBuckets =
                new HashNode?[checked(buckets.Length * 2)];

            foreach (HashNode? bucket in buckets)
            {
                RedistributeNodes(bucket, expandedBuckets);
            }

            buckets = expandedBuckets;
        }

        // Moves every node of one old chain into its new bucket in the larger array.
        private void RedistributeNodes(
            HashNode? node,
            HashNode?[] destination)
        {
            while (node != null)
            {
                HashNode? nextNode = node.Next;
                int newIndex = node.Key % destination.Length;

                node.Next = destination[newIndex];
                destination[newIndex] = node;

                node = nextNode;
            }
        }
    }
}
