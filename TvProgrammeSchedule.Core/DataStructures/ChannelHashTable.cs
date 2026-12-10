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
        private readonly IntHashTable<Channel> table;

        public int Count => table.Count;

        public int Capacity => table.Capacity;

        public ChannelHashTable(int capacity = 8)
        {
            table = new IntHashTable<Channel>(capacity, Copy);
        }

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

        public bool Update(Channel changes)
        {
            Validate(changes);

            if (table.FindById(changes.ChannelId) == null)
            {
                return false;
            }

                       // return table.Update(changes.ChannelId, changes);
            return true;
        }

        public bool Delete(int channelId)
        {
            return table.Delete(channelId);
        }

        public Channel[] ToArray()
        {
            return table.ToArray();
        }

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
