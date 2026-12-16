namespace TvProgrammeSchedulingSystem.Models;


// A TV channel. Stored in the dbo.channels table.
public class Channel
{
    // The unique ID of the channel (the primary key).
    public int ChannelId { get; set; }

    // The channel's name, for example "MBC6". Must be unique.
    public string Name { get; set; } = string.Empty;

    // The number viewers tune to. Must be unique.
    public int ChannelNum { get; set; }

    // The channel's time zone as a UTC offset, for example "UTC+4".
    public string Timezone { get; set; } = string.Empty;
}
