using System;
using TvProgrammeSchedule.Core.Preview;

namespace TvProgrammeSchedule.Core.Preview.Models
{
    public class Channel
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public string ScheduleSource { get; set; } = string.Empty;
        public bool OnAir { get; set; }
    }
}
