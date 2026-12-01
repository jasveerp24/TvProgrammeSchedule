using System;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.DataStructures
{
    
    // Stores channels by ID while enforcing unique channel numbers.
    // The table-level lock makes the uniqueness check and corresponding
    // mutation one atomic operation.
  
    public class ChannelHashTable : IIdTable<Channel>
    {
        private readonly IntHashTable<Channel> table;
        private readonly WriteLock writeLock = new();

        public int Count => writeLock.Read(() => table.Count);

        public int Capacity => writeLock.Read(() => table.Capacity);

        public ChannelHashTable(int capacity = 8)
        {
            table = new IntHashTable<Channel>(capacity, Copy);
        }

  
        // Adds a channel. Validation, duplicate-ID detection, channel-number
        // detection, and insertion are performed under the same write lock.
       
        public void Insert(Channel channel)
        {
            writeLock.Write(() => InsertCore(channel));
        }

        public Channel? FindById(int channelId)
        {
            return writeLock.Read(() => table.FindById(channelId));
        }

        // Used by SnapshotCache: replace if the ID exists, otherwise add.
        // Keep both paths under one lock so another writer cannot interleave
        // between the existence check and the insert/update.
        public void Put(Channel channel)
        {
            writeLock.Write(() =>
            {
                if (!UpdateCore(channel))
                {
                    InsertCore(channel);
                }
            });
        }

        public bool Update(Channel changes)
        {
            return writeLock.Write(() =>
            {
                return UpdateCore(changes);
            });
        }

        public bool Delete(int channelId)
        {
            return writeLock.Write(() =>
            {
                return table.Delete(channelId);
            });
        }

        public Channel[] ToArray()
        {
            return writeLock.Read(() => table.ToArray());
        }

        // All callers must hold writeLock's write side.
        private void InsertCore(Channel channel)
        {
            Validate(channel);

            if (table.FindById(channel.ChannelId) != null)
            {
                throw new ArgumentException(
                    "A channel with this ID already exists.");
            }

            // This check and table.Insert are atomic relative to every other
            // ChannelHashTable operation because both run under writeLock.
            CheckNumberIsFree(channel.ChannelNum, 0);
            table.Insert(channel.ChannelId, channel);
        }

        // All callers must hold writeLock's write side.
        private bool UpdateCore(Channel changes)
        {
            Validate(changes);

            if (table.FindById(changes.ChannelId) == null)
            {
                return false;
            }

            CheckNumberIsFree(changes.ChannelNum, changes.ChannelId);
            return table.Update(changes.ChannelId, changes);
        }

        // Called only while the outer write lock is held.
        private void CheckNumberIsFree(int channelNumber, int ignoredId)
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
