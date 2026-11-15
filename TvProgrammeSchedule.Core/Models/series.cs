namespace TvProgrammeSchedulingSystem.Models;


public class Series
{
    public int SeriesId { get; set; }

    public string SeriesName { get; set; } = string.Empty;

    public string? Description { get; set; }

    public DateTime? StartDate { get; set; }

    public DateTime? EndDate { get; set; }

    public bool Status { get; set; }

    // Navigation property: the programmes (episodes) of this series
    public List<Programme> Programmes { get; set; } = new();
}