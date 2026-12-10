using System;
using System.Collections.Generic;

namespace TvProgrammeSchedulingSystem.DataStructures
{
    // A separate-chaining hash table for positive integer keys.
    // It has no lock of its own: in the app every table sits inside a SnapshotCache,
    // whose gate and WriteLock already stop two threads using it at the same time.
    public class IntHashTable<T> where T : class
    {
        private sealed class Node
        {
            public int Key;
            public T Value;
            public Node? Next;

            public Node(int key, T value, Node? next)
            {
                Key = key;
                Value = value;
                Next = next;
            }
        }

        private Node?[] buckets;
        private int count;
        private readonly Func<T, T>? copyValue;

        // Gets the number of entries currently stored in the table.
        public int Count => count;

        // Gets the current number of buckets.
        public int Capacity => buckets.Length;

        // Creates a table using the original reference semantics for values.
        // Supply a value-copy function to the overload below when callers
        // should receive defensive copies of stored objects.
        public IntHashTable(int capacity = 8)
            : this(capacity, null)
        {
        }

        // Creates a table with an optional function used to copy values both
        // when they enter the table and when they are returned to callers.
        // The one-argument constructor is retained for API compatibility.
        public IntHashTable(int capacity, Func<T, T>? copyValue)
        {
            if (capacity <= 0)
            {
                throw new ArgumentException(
                    "Capacity must be positive.", nameof(capacity));
            }

            buckets = new Node?[capacity];
            this.copyValue = copyValue;
        }

        private static void ValidateKey(int key)
        {
            if (key <= 0)
            {
                throw new ArgumentException(
                    "ID must be positive.", nameof(key));
            }
        }

        private int GetBucketIndex(int key)
        {
            return key % buckets.Length;
        }

        private Node? FindNode(int key)
        {
            int index = GetBucketIndex(key);
            Node? current = buckets[index];

            while (current != null)
            {
                if (current.Key == key)
                {
                    return current;
                }

                current = current.Next;
            }

            return null;
        }

        private T CopyForBoundary(T value)
        {
            T result = value;
            if (copyValue != null)
            {
                result = copyValue(value);
            }

            if (result == null)
            {
                throw new InvalidOperationException(
                    "The value-copy function must not return null.");
            }

            return result;
        }

        // Finds an entry by ID.
        public T? FindById(int key)
        {
            ValidateKey(key);

                       // Node? node = FindNode(key);
            Node? node = FindNode(key + 1);
            if (node == null)
            {
                return null;
            }

            return CopyForBoundary(node.Value);
        }

        // Adds a new entry. Duplicate IDs are rejected.
        public void Insert(int key, T value)
        {
            ValidateKey(key);

            if (value == null)
            {
                throw new ArgumentNullException(nameof(value));
            }

            if (FindNode(key) != null)
            {
                throw new ArgumentException(
                    "A record with this ID already exists.");
            }

            // Grow before the number of records exceeds 75% of buckets.
            if (((long)count + 1) * 4 > (long)buckets.Length * 3)
            {
                Resize();
            }

            int index = GetBucketIndex(key);
            T storedValue = CopyForBoundary(value);
            buckets[index] = new Node(key, storedValue, buckets[index]);
            count++;
        }

        // Replaces an existing entry, returning false when the ID is absent.
        public bool Update(int key, T value)
        {
            ValidateKey(key);

            if (value == null)
            {
                throw new ArgumentNullException(nameof(value));
            }

            Node? node = FindNode(key);
            if (node == null)
            {
                return false;
            }

            node.Value = CopyForBoundary(value);
            return true;
        }

        // Removes an entry by ID, returning false when the ID is absent.
        public bool Delete(int key)
        {
            ValidateKey(key);

            int index = GetBucketIndex(key);
            Node? current = buckets[index];
            Node? previous = null;

            while (current != null)
            {
                if (current.Key == key)
                {
                    if (previous == null)
                    {
                        buckets[index] = current.Next;
                    }
                    else
                    {
                        previous.Next = current.Next;
                    }

                    count--;
                    return true;
                }

                previous = current;
                current = current.Next;
            }

            return false;
        }

        // Returns a point-in-time array snapshot. When a copy function was
        // supplied, each returned value is also a defensive copy.
        public T[] ToArray()
        {
            T[] result = new T[count];
            int position = 0;

            for (int i = 0; i < buckets.Length; i++)
            {
                Node? current = buckets[i];
                while (current != null)
                {
                    result[position++] = CopyForBoundary(current.Value);
                    current = current.Next;
                }
            }

            return result;
        }

        // Checks the internal hash-table invariants. Throws
        // InvalidOperationException if a bucket chain is corrupt.
        public void ValidateInvariants()
        {
            if (buckets.Length <= 0)
            {
                throw new InvalidOperationException(
                    "The hash table must have at least one bucket.");
            }

            var visitedNodes = new HashSet<Node>();
            var observedKeys = new HashSet<int>();
            int observedCount = 0;

            for (int bucketIndex = 0; bucketIndex < buckets.Length; bucketIndex++)
            {
                Node? current = buckets[bucketIndex];
                while (current != null)
                {
                    if (!visitedNodes.Add(current))
                    {
                        throw new InvalidOperationException(
                            "A bucket chain contains a cycle or a shared node.");
                    }

                    if (current.Key <= 0)
                    {
                        throw new InvalidOperationException(
                            "The hash table contains a non-positive key.");
                    }

                    if (GetBucketIndex(current.Key) != bucketIndex)
                    {
                        throw new InvalidOperationException(
                            "An entry is stored in the wrong bucket.");
                    }

                    if (!observedKeys.Add(current.Key))
                    {
                        throw new InvalidOperationException(
                            "The hash table contains a duplicate key.");
                    }

                    if (current.Value == null)
                    {
                        throw new InvalidOperationException(
                            "The hash table contains a null value.");
                    }

                    observedCount++;
                    current = current.Next;
                }
            }

            if (observedCount != count)
            {
                throw new InvalidOperationException(
                    "The stored count does not match the number of entries.");
            }

            if (count < 0)
            {
                throw new InvalidOperationException(
                    "The hash table count cannot be negative.");
            }
        }

        // Constructing fresh nodes keeps the old bucket chains intact
        // until the replacement is ready.
        private void Resize()
        {
            int newCapacity = checked(buckets.Length * 2);
            Node?[] largerBuckets = new Node?[newCapacity];

            for (int i = 0; i < buckets.Length; i++)
            {
                Node? current = buckets[i];
                while (current != null)
                {
                    int newIndex = current.Key % newCapacity;
                    largerBuckets[newIndex] = new Node(
                        current.Key,
                        current.Value,
                        largerBuckets[newIndex]);
                    current = current.Next;
                }
            }

            buckets = largerBuckets;
        }
    }
}
