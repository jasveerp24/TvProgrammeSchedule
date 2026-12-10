using System;
using System.Collections.Generic;
using System.Linq;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.DataStructures
{
  
    // ID table for series. It uses IntHashTable for synchronized bucket
    // access and keeps caller-owned Series/Programme objects separate from
    // the values stored internally.
    
    public class SeriesHashTable : IIdTable<Series>
    {
        private readonly IntHashTable<Series> table;

        public int Count => table.Count;

        public int Capacity => table.Capacity;

        public SeriesHashTable(int capacity = 8)
        {
            table = new IntHashTable<Series>(capacity, Copy);
        }

        // Adds a new series, keyed by its ID
        public void Insert(Series series)
        {
            Validate(series);
            table.Insert(series.SeriesId, series);
        }

        public Series? FindById(int seriesId)
        {
            return table.FindById(seriesId);
        }

        // Used by SnapshotCache: replace the series if its ID already exists.
        public void Put(Series series)
        {
            Validate(series);
            if (!table.Update(series.SeriesId, series))
            {
                table.Insert(series.SeriesId, series);
            }
        }

        // Returns false if the ID is not in the table
        public bool Update(Series changes)
        {
            Validate(changes);
            return table.Update(changes.SeriesId, changes);
        }

        public bool Delete(int seriesId)
        {
            return table.Delete(seriesId);
        }

        public Series[] ToArray()
        {
            return table.ToArray();
        }

        public void ValidateInvariants()
        {
            table.ValidateInvariants();
        }

        // Keeps invalid records out of the table
        private static void Validate(Series? series)
        {
            if (series == null)
            {
                throw new ArgumentNullException(nameof(series));
            }

            if (series.SeriesId <= 0)
            {
                throw new ArgumentException("Series ID must be positive.");
            }

            if (string.IsNullOrWhiteSpace(series.SeriesName))
            {
                throw new ArgumentException("Series name cannot be empty.");
            }

            if (series.StartDate.HasValue && series.EndDate.HasValue &&
                series.EndDate.Value < series.StartDate.Value)
            {
                throw new ArgumentException(
                    "End date cannot be before the start date.");
            }
        }

        // Copies keep callers from changing stored records by accident
        private static Series Copy(Series source)
        {
            List<Programme> programmes = new List<Programme>();
            if (source.Programmes != null)
            {
                programmes = source.Programmes.Select(CopyProgramme).ToList();
            }

            var copy = new Series
            {
                SeriesId = source.SeriesId,
                                // SeriesName = source.SeriesName.Trim(),
                SeriesName = source.SeriesName,
                Description = source.Description,
                StartDate = source.StartDate,
                EndDate = source.EndDate,
                ExternalSource = source.ExternalSource,
                ExternalId = source.ExternalId,
                OriginalFirstAirDate = source.OriginalFirstAirDate,
                AudienceRating = source.AudienceRating,
                VoteCount = source.VoteCount,
                imageSource = source.imageSource,
                imagePath = source.imagePath,
                customImageId = source.customImageId,
                primaryGenreId = source.primaryGenreId,
                Programmes = programmes
            };

            return copy;
        }

        private static Programme CopyProgramme(Programme source)
        {
            var copy = new Programme
            {
                ProgrammeId = source.ProgrammeId,
                Title = source.Title,
                Description = source.Description,
                AudienceRating = source.AudienceRating,
                VoteCount = source.VoteCount,
                imageSource = source.imageSource,
                imagePath = source.imagePath,
                customImageId = source.customImageId,
                GenreId = source.GenreId,
                SeriesId = source.SeriesId,
                EpisodeNumber = source.EpisodeNumber,
                SeasonNumber = source.SeasonNumber,
                DurationMinutes = source.DurationMinutes,
                ExternalSource = source.ExternalSource,
                ExternalId = source.ExternalId,
                OriginalReleaseDate = source.OriginalReleaseDate
                // Do not copy Programme.Series: that would create a cycle
                // back to the containing Series and its Programmes collection.
            };

            if (source.Genre != null)
            {
                copy.Genre = new Genre
                {
                    GenreId = source.Genre.GenreId,
                    Name = source.Genre.Name,
                    Description = source.Genre.Description
                };
            }

            return copy;
        }
    }
}
