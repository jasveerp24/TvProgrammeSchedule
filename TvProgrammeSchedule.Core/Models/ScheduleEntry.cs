using System;
using TvProgrammeSchedule.Core;

namespace TvProgrammeSchedule.Core.Models
{
    public class ScheduleEntry
    {
        public int Id { get; set; }
        public int ProgrammeId { get; set; }
        public int ChannelId { get; set; }
        public DateTime Start { get; set; }
        public DateTime End { get; set; }
    }
}
