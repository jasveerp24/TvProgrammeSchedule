namespace TvProgrammeSchedulingSystem.Models;

public class Programme
{
    public int ProgrammeId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal? AudienceRating { get; set; }
    public int? VoteCount { get; set; }

    // Only the reference is loaded with catalogue records; custom bytes are stored separately.
    public string? imageSource { get; set; }
    public string? imagePath { get; set; }
    public int? customImageId { get; set; }
    internal customArtwork? attachedArtwork { get; set; }

    public int GenreId { get; set; }
    public int? SeriesId { get; set; }
    public int? EpisodeNumber { get; set; }
    public int? SeasonNumber { get; set; }
    // Running time in minutes; a broadcast ends this long after it starts
    public int DurationMinutes { get; set; }

    // Source metadata, independent of local programme and schedule identifiers.
    public string? ExternalSource { get; set; }
    public int? ExternalId { get; set; }
    public DateTime? OriginalReleaseDate { get; set; }
    public Genre? Genre { get; set; }
    public Series? Series { get; set; }
}