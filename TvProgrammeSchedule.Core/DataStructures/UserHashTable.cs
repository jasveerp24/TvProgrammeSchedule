using System;
using System.Collections.Generic;
using System.Text;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Core.DataStructures
{
    //Structure to store key and value pairs
    public class UserHashTable : TvProgrammeSchedulingSystem.DataStructures.IIdTable<UserRecord>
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
        //Array of linked lists to deal with collisions
        private HashNode?[] buckets;
        private int size;
        private const int DEFAULT_CAPACITY = 16;

        public UserHashTable(int capacity = DEFAULT_CAPACITY)
        {
            if (capacity <= 0) throw new ArgumentException("Capacity must be positive.");
            buckets = new HashNode?[capacity];
            size = 0;
        }

        //Hash function for bucket idx
        public int Count => size;

        private int GetBucketIndex(int key)
        {
            if (key <= 0) throw new ArgumentException("User ID must be positive.");
            int hashCode = key.GetHashCode();
            return Math.Abs(hashCode % buckets.Length);
        }

        //Add a key and value
        // Used by SnapshotCache: the key is the user's own ID
        public void Put(UserRecord user)
        {
            if (user == null) throw new ArgumentNullException(nameof(user));
            Put(user.UserId, user);
        }

        public void Put(int key, UserRecord value)
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            if (value.UserId != key) throw new ArgumentException("Key must match the user ID.");
            int bucketIdx = GetBucketIndex(key);
            HashNode? node = buckets[bucketIdx];

            //check if the key already exists
            while (node != null)
            {
                if (node.Key.Equals(key))
                {
                    node.Value = value; // Update existing value
                    return;
                }
                node = node.Next;
            }
            if ((long)(size + 1) * 4 > (long)buckets.Length * 3)
            {
                Resize();
                bucketIdx = GetBucketIndex(key);
            }
            //Adding new node to the beginning of the chain(linked list)
            HashNode newNode = new HashNode(key, value);
            newNode.Next = buckets[bucketIdx];
            buckets[bucketIdx] = newNode;
            size++;
        }

        // Get value by key
        public UserRecord Get(int key)
        {
            int bucketIdx = GetBucketIndex(key);
            HashNode? node = buckets[bucketIdx];

            while (node != null)
            {
                if (node.Key.Equals(key))
                {
                    return node.Value;
                }
                node = node.Next;
            }

            throw new KeyNotFoundException($"{key} Key cannot be found.");
        }

        public UserRecord? FindById(int key)
        {
            HashNode? node = buckets[GetBucketIndex(key)];
            while (node != null)
            {
                if (node.Key == key) return node.Value;
                node = node.Next;
            }
            return null;
        }

        public bool Delete(int key)
        {
            int index = GetBucketIndex(key);
            HashNode? node = buckets[index];
            HashNode? previous = null;
            while (node != null)
            {
                if (node.Key == key)
                {
                    if (previous == null) buckets[index] = node.Next;
                    else previous.Next = node.Next;
                    size--;
                    return true;
                }
                previous = node;
                node = node.Next;
            }
            return false;
        }

        // dev1's name for Delete, kept so its tests and callers still compile
        public bool Remove(int key) => Delete(key);

        public UserRecord[] ToArray()
        {
            var result = new UserRecord[size];
            int index = 0;
            for (int i = 0; i < buckets.Length; i++)
                for (HashNode? node = buckets[i]; node != null; node = node.Next)
                    result[index++] = node.Value;
            return result;
        }

        private void Resize()
        {
            var larger = new HashNode?[checked(buckets.Length * 2)];
            for (int i = 0; i < buckets.Length; i++)
            {
                HashNode? node = buckets[i];
                while (node != null)
                {
                    HashNode? next = node.Next;
                    int index = node.Key % larger.Length;
                    node.Next = larger[index];
                    larger[index] = node;
                    node = next;
                }
            }
            buckets = larger;
        }
        } 
    }

