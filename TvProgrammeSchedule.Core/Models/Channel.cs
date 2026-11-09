using System;
using TvProgrammeSchedule.Core;

namespace TvProgrammeSchedule.Core.Models
{
    public class Channel
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Type { get; set; }
        public string ScheduleSource { get; set; }
        public bool OnAir { get; set; }
    }
}
