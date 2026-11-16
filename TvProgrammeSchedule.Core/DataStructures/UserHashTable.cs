using System;
using System.Collections.Generic;
using System.Text;
using TvProgrammeSchedulingSystem.Models;
using System.Text.RegularExpressions;
using System.Net.Http.Headers;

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
        private HashNode[] buckets;
        private int size;
        private const int DEFAULT_CAPACITY = 16;

        public UserHashTable(int capacity = DEFAULT_CAPACITY)
        {
            buckets = new HashNode[capacity];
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
            HashNode node = buckets[bucketIdx];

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
            HashNode node = buckets[bucketIdx];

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
    //password Validation
    private static void ValidatePassword(string password)
        {
            //if (string.IsNullOrWhiteSpace(password))
            //{
            //    throw new ArgumentException("Password cannot be null or whitespace.");
            //}
            //if (password.Length < 8 || password.Length > 20)
            //{
            //    throw new ArgumentException("Password must be between 8 and 20 characters long.");
            //}
            //if (!Regex.IsMatch(password, @"[A-Z]"))
            //{
            //    throw new ArgumentException("Password must contain at least one uppercase letter.");
            //}
            //if (!Regex.IsMatch(password, @"[a-z]"))
            //{
            //    throw new ArgumentException("Password must contain at least one lowercase letter.");
            //}
            //if (!Regex.IsMatch(password, @"\d"))
            //{
            //    throw new ArgumentException("Password must contain at least one digit.");
            //}
            //if (!Regex.IsMatch(password, @"[!@#$%^&*(),.?""':{}|<>]"))
            //{
            //    throw new ArgumentException("Password must contain at least one special character.");
            //}
            if (string.IsNullOrEmpty(password) || !Regex.IsMatch(
                password, @"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[!@#$%^&*()_+=\[{\]};:<>|./?,-])\S{8,15}\z"))
            {
                throw new ArgumentException(
                    "Password must contain 8–15 characters, including " +
                    "a lowercase letter, an uppercase letter, a number " +
                    "and a special character. Spaces are not allowed.");
            }
        } 
    }
}
