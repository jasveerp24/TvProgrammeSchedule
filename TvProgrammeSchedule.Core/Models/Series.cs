namespace TvProgrammeSchedulingSystem.Models;


// A TV series that groups episodes together. Stored in the dbo.series table.
public class Series
{
    // The unique ID of the series (the primary key).
    public int SeriesId { get; set; }

    // The series' name.
    public string SeriesName { get; set; } = string.Empty;

    // A short summary of the series.
    public string? Description { get; set; }

    // The first day the series may be broadcast (the start of the licence window). Empty means no limit.
    public DateTime? StartDate { get; set; }

    // The last day the series may be broadcast (the end of the licence window). Empty means no limit.
    public DateTime? EndDate { get; set; }

    // The premiere date is metadata, not the supplier's permitted scheduling window.
    public string? ExternalSource { get; set; }

    // The series' ID on TMDB.
    public int? ExternalId { get; set; }

    // The date the series first aired, taken from TMDB. It is information only, not a scheduling limit.
    public DateTime? OriginalFirstAirDate { get; set; }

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

    // The ID of the genre that best describes the series.
    public int? primaryGenreId { get; set; }
    
    // The genre record, filled in when EF Core loads it.
    public Genre? primaryGenre { get; set; }


    // Active = today is inside the supplier's start/end dates (not stored, so it can't go stale)
    public bool IsActive => CoversDate(DateTime.Today);

    // True when the series may be broadcast on this date. A missing start or end date means no limit.
    public bool CoversDate(DateTime date)
    {
        return (StartDate == null || date.Date >= StartDate.Value.Date) &&
               (EndDate == null || date.Date <= EndDate.Value.Date);
    }

    // Navigation property: the programmes (episodes) of this series
    public List<Programme> Programmes { get; set; } = new();
}
