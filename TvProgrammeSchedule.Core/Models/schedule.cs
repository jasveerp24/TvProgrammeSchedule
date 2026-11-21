namespace TvProgrammeSchedulingSystem.Models;


public class Schedule
{
    public int ScheduleId { get; set; }

    // Foreign key to channels
    public int ChannelId { get; set; }

    // Foreign key to programs
    public int ProgrammeId { get; set; }

    public DateTime BroadcastDate { get; set; }

    public TimeSpan StartTime { get; set; }

    public TimeSpan EndTime { get; set; }

    // When the broadcast starts and ends. An end time before the start time means it runs
    // past midnight and ends the next day (not stored, so EF Core does not map them).
    public DateTime StartsAt => BroadcastDate.Date.Add(StartTime);

    // public DateTime EndsAt => BroadcastDate.Date.Add(EndTime).AddDays(EndTime < StartTime ? 1 : 0);
public DateTime EndsAt => BroadcastDate.Date.Add(EndTime);

    // Foreign key to users
    public int CreatedBy { get; set; }

    // Navigation properties: empty until EF Core loads them
    public Channel? Channel { get; set; }

    public Programme? Programme { get; set; }

    public UserRecord? Creator { get; set; }
}