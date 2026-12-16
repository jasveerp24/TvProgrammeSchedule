namespace TvProgrammeSchedulingSystem.Models;

// A film or a single episode of a series. Stored in the dbo.programs table. A film has no series.
public class Programme
{
    // The unique ID of the programme (the primary key).
    public int ProgrammeId { get; set; }

    // The programme's title.
    public string Title { get; set; } = string.Empty;

    // A short summary of the programme.
    public string? Description { get; set; }

    // The average TMDB audience rating, from 0 to 10. Empty when there are no votes.
    public decimal? AudienceRating { get; set; }

    // How many people voted for the rating.
    public int? VoteCount { get; set; }

    // Only the reference is loaded with catalogue records; custom bytes are stored separately.
    public string? imageSource { get; set; }

    // The path of the image on TMDB (starts with "/") or the name of a bundled default image.
    public string? imagePath { get; set; }

    // The ID of an uploaded image in dbo.custom_artwork. Empty unless the artwork source is "custom".
    public int? customImageId { get; set; }

    // The uploaded image itself. Set only inside the application when needed for saving.
    internal CustomArtwork? attachedArtwork { get; set; }

    // The ID of the programme's genre.
    public int GenreId { get; set; }

    // The ID of the series this episode belongs to. Empty for a film.
    public int? SeriesId { get; set; }

    // The episode number within its season. Empty for a film.
    public int? EpisodeNumber { get; set; }

    // The season number. Empty for a film.
    public int? SeasonNumber { get; set; }

    // Running time in minutes; a broadcast ends this long after it starts
    public int DurationMinutes { get; set; }

    // Source metadata, independent of local programme and schedule identifiers.
    public string? ExternalSource { get; set; }

    // The programme's ID on TMDB.
    public int? ExternalId { get; set; }

    // The date the film or episode was first released.
    public DateTime? OriginalReleaseDate { get; set; }

    // The genre record, filled in when EF Core loads it.
    public Genre? Genre { get; set; }
    
    // The series record, filled in when EF Core loads it. Empty for a film.
    public Series? Series { get; set; }
}
