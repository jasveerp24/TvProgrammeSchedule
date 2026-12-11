namespace TvProgrammeSchedulingSystem.Models;


// One broadcast: a programme shown on a channel at a set date and time. Stored in the dbo.schedule table.
public class Schedule
{
    // The unique ID of the broadcast (the primary key).
    public int ScheduleId { get; set; }

    // Foreign key to channels
    public int ChannelId { get; set; }

    // Foreign key to programs
    public int ProgrammeId { get; set; }

    // The day the broadcast starts.
    public DateTime BroadcastDate { get; set; }

    // The time of day the broadcast starts.
    public TimeSpan StartTime { get; set; }

    // The time of day the broadcast ends. It is the start time plus the programme's duration.
    public TimeSpan EndTime { get; set; }

    // When the broadcast starts and ends. An end time before the start time means it runs
    // past midnight and ends the next day (not stored, so EF Core does not map them).
    public DateTime StartsAt => BroadcastDate.Date.Add(StartTime);

    public DateTime EndsAt
    {
        get
        {
            DateTime ends = BroadcastDate.Date.Add(EndTime);

            if (EndTime < StartTime)
            {
                ends = ends.AddDays(1);
            }

            return ends;
        }
    }

    // Foreign key to users
    public int CreatedBy { get; set; }

    // Navigation properties: empty until EF Core loads them
    public Channel? Channel { get; set; }

    // The programme record, filled in when EF Core loads it.
    public Programme? Programme { get; set; }

    // The user who created the broadcast, filled in when EF Core loads it.
    public UserRecord? Creator { get; set; }
}
