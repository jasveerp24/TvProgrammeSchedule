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

    // Foreign key to users
    public int CreatedBy { get; set; }

    // Navigation properties: empty until EF Core loads them
    public Channel? Channel { get; set; }

    public Programme? Programme { get; set; }

    public UserRecord? Creator { get; set; }
}