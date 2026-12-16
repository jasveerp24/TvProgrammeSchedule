namespace TvProgrammeSchedulingSystem.Models;

// One assignment between a channel and a genre. The pair is unique.
public class ChannelGenre
{
    // The ID of the channel in this assignment.
    public int ChannelId { get; set; }

    // The ID of the genre assigned to the channel.
    public int GenreId { get; set; }

    // The channel record, filled in when EF Core loads it.
    public Channel Channel { get; set; } = null!;
    
    // The genre record, filled in when EF Core loads it.
    public Genre Genre { get; set; } = null!;
}
