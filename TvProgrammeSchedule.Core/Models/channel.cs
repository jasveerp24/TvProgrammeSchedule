namespace TvProgrammeSchedulingSystem.Models;


public class Channel
{
    public int ChannelId { get; set; }

    public string Name { get; set; } = string.Empty;

    public int ChannelNum { get; set; }

    public string Timezone { get; set; } = string.Empty;
}