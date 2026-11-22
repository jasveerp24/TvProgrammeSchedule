namespace TvProgrammeSchedulingSystem.Models;

// One assignment between a channel and a genre. The pair is unique.
public class ChannelGenre
{
    public int ChannelId { get; set; }
    public int GenreId { get; set; }
    public Channel Channel { get; set; } = null!;
    public Genre Genre { get; set; } = null!;
}
