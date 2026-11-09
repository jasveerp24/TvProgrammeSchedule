using System;
using TvProgrammeSchedule.Core;

namespace TvProgrammeSchedule.Core.Models
{
    public class Programme
    {
        public int Id { get; set; }
        public string Title { get; set; }
        public string Description { get; set; }
        public string Genre { get; set; }
        public int DurationMinutes { get; set; }
        public string Rating { get; set; } // Age classification: U, PG, 12, 15, 18.
        public string Status { get; set; }
    }
}
