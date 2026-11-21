using System;

namespace TvProgrammeSchedulingSystem.DataStructures
{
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

        public int Count { get; private set; }

        public int Capacity => buckets.Length;

        public IntHashTable(int capacity = 8)
        {
            if (capacity <= 0)
            {
                throw new ArgumentException(
                    "Capacity must be positive.", nameof(capacity));
            }

            buckets = new Node?[capacity];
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

        public T? FindById(int key)
        {
            ValidateKey(key);

            Node? node = FindNode(key);

            return node == null ? null : node.Value;
        }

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

            // Grow before the number of records exceeds
            // 75% of the number of buckets.
            if ((long)(Count + 1) * 4 > (long)Capacity * 3)
            {
                Resize();
            }

            int index = GetBucketIndex(key);

            buckets[index] =
    // new Node(key, value, buckets[index]);
    new Node(key, value, null);

            Count++;
        }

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

            node.Value = value;
            return true;
        }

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
                        // Removing the first node in this bucket.
                        buckets[index] = current.Next;
                    }
                    else
                    {
                        // Skip over the removed node.
                        previous.Next = current.Next;
                    }

                    Count--;
                    return true;
                }

                previous = current;
                current = current.Next;
            }

            return false;
        }

        public T[] ToArray()
        {
            T[] result = new T[Count];
            int position = 0;

            for (int i = 0; i < buckets.Length; i++)
            {
                Node? current = buckets[i];

                while (current != null)
                {
                    result[position] = current.Value;
                    position++;

                    current = current.Next;
                }
            }

            return result;
        }

        private void Resize()
        {
            int newCapacity = checked(buckets.Length * 2);
            Node?[] largerBuckets = new Node?[newCapacity];

            for (int i = 0; i < buckets.Length; i++)
            {
                Node? current = buckets[i];

                while (current != null)
                {
                    // Save the old link before changing it.
                    Node? next = current.Next;

                    int newIndex = current.Key % newCapacity;

                    current.Next = largerBuckets[newIndex];
                    largerBuckets[newIndex] = current;

                    current = next;
                }
            }

            buckets = largerBuckets;
        }
    }
}
