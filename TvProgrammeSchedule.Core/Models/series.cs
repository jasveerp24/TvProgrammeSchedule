namespace TvProgrammeSchedulingSystem.Models;


public class Series
{
    public int SeriesId { get; set; }

    public string SeriesName { get; set; } = string.Empty;

    public string? Description { get; set; }

    public DateTime? StartDate { get; set; }

    public DateTime? EndDate { get; set; }

    // The premiere date is metadata, not the supplier's permitted scheduling window.
    public string? ExternalSource { get; set; }
    public int? ExternalId { get; set; }
    public DateTime? OriginalFirstAirDate { get; set; }
    public decimal? AudienceRating { get; set; }
    public int? VoteCount { get; set; }

    // Only the reference is loaded with catalogue records; custom bytes are stored separately.
    public string? imageSource { get; set; }
    public string? imagePath { get; set; }
    public int? customImageId { get; set; }
    internal customArtwork? attachedArtwork { get; set; }
    public int? primaryGenreId { get; set; }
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