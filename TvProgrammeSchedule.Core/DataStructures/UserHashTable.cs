using System;
using System.Collections.Generic;
using System.Text;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Core.DataStructures
{
    //Structure to store key and value pairs
    internal class UserHashTable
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
            buckets = new HashNode?[capacity];
            size = 0;
        }

        //Hash function for bucket idx
        private int GetBucketIndex(int key)
        {
            int hashCode = key.GetHashCode();
            return Math.Abs(hashCode % buckets.Length);
        }

        //Add a key and value
        public void Put(int key, UserRecord value)
        {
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

        // Remove value by key, returns false if the key is not in the table
        public bool Remove(int key)
        {
            int bucketIdx = GetBucketIndex(key);
            HashNode? node = buckets[bucketIdx];
            HashNode? previous = null;

            while (node != null)
            {
                if (node.Key.Equals(key))
                {
                    //Unlink the node from the chain(linked list)
                    if (previous == null)
                    {
                        buckets[bucketIdx] = node.Next; // node was first in the chain
                    }
                    else
                    {
                        previous.Next = node.Next;
                    }
                    size--;
                    return true;
                }
                previous = node;
                node = node.Next;
            }

            return false;
        }

        public UserRecord[] ToArray()
        {
            UserRecord[] result = new UserRecord[size];
            int position = 0;

            for (int i = 0; i < buckets.Length; i++)
            {
                HashNode? current = buckets[i];

                while (current != null)
                {
                    result[position] = current.Value;
                    position++;

                    current = current.Next;
                }
            }
            return result;
        }
    }
}

