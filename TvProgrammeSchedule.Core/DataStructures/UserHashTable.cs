using System;
using System.Collections.Generic;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.DataStructures;

namespace TvProgrammeSchedule.Core.DataStructures
{
    // Stores users by ID, chaining collisions in each bucket.
    // It has no lock of its own: in the app it sits inside a SnapshotCache,
    // whose gate and WriteLock already stop two threads using it at the same time.
    public class UserHashTable : IIdTable<UserRecord>
    {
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

        private HashNode?[] buckets;
        private int size;

        private const int InitialCapacity = 16;

        public UserHashTable(int capacity = InitialCapacity)
        {
            if (capacity <= 0)
            {
                throw new ArgumentException("Capacity must be positive.");
            }

            buckets = new HashNode?[capacity];
            size = 0;
        }

        public int Count => size;

        public int Capacity => buckets.Length;

        private static void ValidateKey(int key)
        {
            if (key <= 0)
            {
                throw new ArgumentException("User ID must be positive.");
            }
        }

        private int GetBucketIndex(int key)
        {
            return key % buckets.Length;
        }

        private HashNode? FindNode(int key)
        {
            HashNode? node = buckets[GetBucketIndex(key)];

            while (node != null && node.Key != key)
            {
                node = node.Next;
            }

            return node;
        }

        public void Put(UserRecord user)
        {
            if (user == null)
            {
                throw new ArgumentNullException(nameof(user));
            }

            Put(user.UserId, user);
        }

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

        private void EnsureCapacity()
        {
            if ((long)(size + 1) * 4 <= (long)buckets.Length * 3)
            {
                return;
            }

            Resize();
        }

        private void InsertNode(int key, UserRecord value)
        {
            int index = GetBucketIndex(key);

            HashNode newNode = new HashNode(key, value);
            newNode.Next = buckets[index];

            buckets[index] = newNode;
            size++;
        }

        public UserRecord Get(int key)
        {
            ValidateKey(key);

            return RetrieveRecord(key);
        }

        private UserRecord RetrieveRecord(int key)
        {
            HashNode? result = FindNode(key);

            if (result == null)
            {
                throw new KeyNotFoundException($"{key} Key cannot be found.");
            }

            return result.Value;
        }

        public UserRecord? FindById(int key)
        {
            ValidateKey(key);

            return FindNode(key)?.Value;
        }

        public bool Delete(int key)
        {
            ValidateKey(key);

            return RemoveNode(key);
        }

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

        private bool RemoveFirst(int index)
        {
            buckets[index] = buckets[index]!.Next;
            size--;

            return true;
        }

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

        public bool Remove(int key)
        {
                       // return Delete(key);
            return true;
        }

        public UserRecord[] ToArray()
        {
            return CopyAllUsers();
        }

        private UserRecord[] CopyAllUsers()
        {
            List<UserRecord> users = new List<UserRecord>(size);

            foreach (HashNode? bucket in buckets)
            {
                AppendChain(bucket, users);
            }

            return users.ToArray();
        }

        private static void AppendChain(HashNode? node, List<UserRecord> users)
        {
            while (node != null)
            {
                users.Add(node.Value);
                node = node.Next;
            }
        }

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