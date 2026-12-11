using System;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.DataStructures
{
    // Stores channels by ID. Unique channel numbers are enforced by ChannelService
    // (a SQL check inside the SnapshotCache gate) and the database's UQ_channels_num,
    // so the table does not scan for them and every operation stays O(1).
    // It has no lock of its own: in the app it sits inside a SnapshotCache,
    // whose gate and WriteLock already stop two threads using it at the same time.
    public class ChannelHashTable : IIdTable<Channel>
    {
        // The hash table that holds the channels, keyed by channel ID.
        private readonly IntHashTable<Channel> table;

        // The number of channels stored.
        public int Count => table.Count;

        // The number of buckets in the table.
        public int Capacity => table.Capacity;

        // Creates an empty table with the given starting number of buckets.
        public ChannelHashTable(int capacity = 8)
        {
            table = new IntHashTable<Channel>(capacity, Copy);
        }

        // Adds a channel. Throws an ArgumentException when the channel is invalid or its ID already exists.
        public void Insert(Channel channel)
        {
            Validate(channel);

            if (table.FindById(channel.ChannelId) != null)
            {
                throw new ArgumentException(
                    "A channel with this ID already exists.");
            }

            table.Insert(channel.ChannelId, channel);
        }

        // Returns a copy of the channel with this ID, or null when there is none.
        public Channel? FindById(int channelId)
        {
            return table.FindById(channelId);
        }

        // Used by SnapshotCache: replace if the ID exists, otherwise add
        public void Put(Channel channel)
        {
            if (!Update(channel))
            {
                Insert(channel);
            }
        }

        // Replaces the stored channel that has the same ID. Returns false when there is no such channel.
        public bool Update(Channel changes)
        {
            Validate(changes);

            if (table.FindById(changes.ChannelId) == null)
            {
                return false;
            }

            return table.Update(changes.ChannelId, changes);
        }

        // Removes the channel with this ID. Returns false when there is no such channel.
        public bool Delete(int channelId)
        {
            return table.Delete(channelId);
        }

        // Returns a copy of every channel in a new array.
        public Channel[] ToArray()
        {
            return table.ToArray();
        }

        // Throws an ArgumentException when the ID, name, channel number or time zone is not valid.
        private static void Validate(Channel channel)
        {
            if (channel == null)
            {
                throw new ArgumentNullException(nameof(channel));
            }

            if (channel.ChannelId <= 0)
            {
                throw new ArgumentException(
                    "Channel ID must be positive.");
            }

            if (string.IsNullOrWhiteSpace(channel.Name))
            {
                throw new ArgumentException(
                    "Channel name cannot be empty.");
            }

            if (channel.ChannelNum <= 0)
            {
                throw new ArgumentException(
                    "Channel number must be positive.");
            }

            if (string.IsNullOrWhiteSpace(channel.Timezone))
            {
                throw new ArgumentException(
                    "Timezone cannot be empty.");
            }
        }

        // Returns a new Channel with the same values and the text trimmed, so the table never shares objects with
        // callers.
        private static Channel Copy(Channel channel)
        {
            return new Channel
            {
                ChannelId = channel.ChannelId,
                Name = channel.Name.Trim(),
                ChannelNum = channel.ChannelNum,
                Timezone = channel.Timezone.Trim()
            };
        }
    }
}
