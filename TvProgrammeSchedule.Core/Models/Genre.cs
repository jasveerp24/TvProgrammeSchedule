namespace TvProgrammeSchedulingSystem.Models;


// A programme category such as Action or Crime. Stored in the dbo.genres table.
public class Genre
{
    // The unique ID of the genre (the primary key).
    public int GenreId { get; set; }

    // The genre's name. Must be unique.
    public string Name { get; set; } = string.Empty;

    // An optional short description of the genre.
    public string? Description { get; set; }

    // Navigation property: the programmes of this genre
    public List<Programme> Programmes { get; set; } = new();
}
