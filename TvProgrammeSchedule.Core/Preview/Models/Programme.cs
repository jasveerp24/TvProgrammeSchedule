using System;
using TvProgrammeSchedule.Core.Preview;

namespace TvProgrammeSchedule.Core.Preview.Models
{
    public class Programme
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Genre { get; set; } = string.Empty;
        public int DurationMinutes { get; set; }
        public string Rating { get; set; } = string.Empty; // Age classification: U, PG, 12, 15, 18.
        public string Status { get; set; } = string.Empty;
    }
}
