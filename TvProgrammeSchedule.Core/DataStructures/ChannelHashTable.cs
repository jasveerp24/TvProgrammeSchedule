using System;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.DataStructures
{
    public class ChannelHashTable : IIdTable<Channel>
    {
        private readonly IntHashTable<Channel> table;

        public int Count => table.Count;

        public int Capacity => table.Capacity;

        public ChannelHashTable(int capacity = 8)
        {
            table = new IntHashTable<Channel>(capacity);
        }

        public void Insert(Channel channel)
        {
            Validate(channel);

            if (table.FindById(channel.ChannelId) != null)
            {
                throw new ArgumentException(
                    "A channel with this ID already exists.");
            }

            CheckNumberIsFree(channel.ChannelNum, 0);

            table.Insert(channel.ChannelId, Copy(channel));
        }

        public Channel? FindById(int channelId)
        {
            Channel? channel = table.FindById(channelId);

            return channel == null ? null : Copy(channel);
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

            CheckNumberIsFree(
                changes.ChannelNum, changes.ChannelId);

            return table.Update(
                changes.ChannelId, Copy(changes));
        }

        public bool Delete(int channelId)
        {
            return table.Delete(channelId);
        }

        public Channel[] ToArray()
        {
            Channel[] records = table.ToArray();

            for (int i = 0; i < records.Length; i++)
            {
                records[i] = Copy(records[i]);
            }

            return records;
        }

        private void CheckNumberIsFree(
            int channelNumber, int ignoredId)
        {
            Channel[] records = table.ToArray();

            for (int i = 0; i < records.Length; i++)
            {
                if (records[i].ChannelNum == channelNumber &&
                    records[i].ChannelId != ignoredId)
                {
                    throw new ArgumentException(
                        "Another channel uses this channel number.");
                }
            }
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
