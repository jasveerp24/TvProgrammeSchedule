namespace TvProgrammeSchedulingSystem.Models;


public class Genre
{
    public int GenreId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    // Navigation property: the programmes of this genre
    public List<Programme> Programmes { get; set; } = new();
}
