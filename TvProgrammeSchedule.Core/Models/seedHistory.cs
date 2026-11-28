namespace TvProgrammeSchedulingSystem.Models;

public class seedHistory
{
    public string datasetVersion { get; set; } = string.Empty;
    public string manifestHash { get; set; } = string.Empty;
    public DateTime completedAtUtc { get; set; }
    public int movieCount { get; set; }
    public int seriesCount { get; set; }
    public int episodeCount { get; set; }
    public int addedMovies { get; set; }
    public int addedSeries { get; set; }
    public int addedEpisodes { get; set; }
}
