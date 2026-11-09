namespace TvProgrammeSchedulingSystem.Models;

public class Programme
{
    public int ProgrammeId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? AgeRating { get; set; }
    public int GenreId { get; set; }
    public int? SeriesId { get; set; }
    public int? EpisodeNumber { get; set; }
    public int? SeasonNumber { get; set; }
    public DateTime BroadcastDate { get; set; }
    public Genre? Genre { get; set; }
    public Series? Series { get; set; }
}