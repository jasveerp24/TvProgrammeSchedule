using System;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.DataStructures
{
    public class GenreHashTable : IIdTable<Genre>
    {
        private readonly IntHashTable<Genre> table;

        public int Count => table.Count;

        public int Capacity => table.Capacity;

        public GenreHashTable(int capacity = 8)
        {
            table = new IntHashTable<Genre>(capacity);
        }

        public void Insert(Genre genre)
        {
            Validate(genre);

            table.Insert(genre.GenreId, Copy(genre));
        }

        public Genre? FindById(int genreId)
        {
            Genre? genre = table.FindById(genreId);

            return genre == null ? null : Copy(genre);
        }

        // Used by SnapshotCache: replace if the ID exists, otherwise add
        public void Put(Genre genre)
        {
            if (!Update(genre))
            {
                Insert(genre);
            }
        }

        public bool Update(Genre changes)
        {
            Validate(changes);

            return table.Update(
                changes.GenreId, Copy(changes));
        }

        public bool Delete(int genreId)
        {
            return table.Delete(genreId);
        }

        public Genre[] ToArray()
        {
            Genre[] records = table.ToArray();

            for (int i = 0; i < records.Length; i++)
            {
                records[i] = Copy(records[i]);
            }

            return records;
        }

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
