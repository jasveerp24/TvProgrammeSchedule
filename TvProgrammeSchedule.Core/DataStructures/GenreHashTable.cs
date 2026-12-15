using System;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.DataStructures
{
    // Stores genres by ID in an IntHashTable, so a lookup is O(1) on average.
    // It has no lock of its own: in the app it sits inside a SnapshotCache, which stops two threads using it at the
    // same time.
    public class GenreHashTable : IIdTable<Genre>
    {
        // The hash table that holds the genres, keyed by genre ID.
        private readonly IntHashTable<Genre> table;

        // The number of genres stored.
        public int Count => table.Count;

        // The number of buckets in the table.
        public int Capacity => table.Capacity;

        // Creates an empty table with the given starting number of buckets.
        public GenreHashTable(int capacity = 8)
        {
            table = new IntHashTable<Genre>(capacity, Copy);
        }

        // Adds a genre. Throws an ArgumentException when the genre is invalid or its ID already exists.
        public void Insert(Genre genre)
        {
            Validate(genre);

            table.Insert(genre.GenreId, genre);
        }

        // Returns a copy of the genre with this ID, or null when there is none.
        public Genre? FindById(int genreId)
        {
            return table.FindById(genreId);
        }

        // Used by SnapshotCache: replace if the ID exists, otherwise add
        public void Put(Genre genre)
        {
            if (!Update(genre))
            {
                Insert(genre);
            }
        }

        // Replaces the stored genre that has the same ID. Returns false when there is no such genre.
        public bool Update(Genre changes)
        {
            Validate(changes);

            return table.Update(changes.GenreId, changes);
        }

        // Removes the genre with this ID. Returns false when there is no such genre.
        public bool Delete(int genreId)
        {
            return table.Delete(genreId);
        }

        // Returns a copy of every genre in a new array.
        public Genre[] ToArray()
        {
            return table.ToArray();
        }

        // Checks that the underlying hash table is not corrupt. Used by the tests.
        public void ValidateInvariants()
        {
            table.ValidateInvariants();
        }

        // Throws an ArgumentException when the ID or name is not valid.
        private static void Validate(Genre genre)
        {
            if (genre == null)
            {
                throw new ArgumentNullException(nameof(genre));
            }

            if (genre.GenreId <= 0)
            {
                throw new ArgumentException(
                    "Genre ID must be positive.");
            }

            if (string.IsNullOrWhiteSpace(genre.Name))
            {
                throw new ArgumentException(
                    "Genre name cannot be empty.");
            }
        }

        // Returns a new Genre with the same values and the text trimmed, so the table never shares objects with
        // callers.
        private static Genre Copy(Genre genre)
        {
            return new Genre
            {
                GenreId = genre.GenreId,
                Name = genre.Name.Trim(),
                Description = genre.Description?.Trim()
            };
        }
    }
}
