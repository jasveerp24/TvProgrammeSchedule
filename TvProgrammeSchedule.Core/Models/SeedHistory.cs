namespace TvProgrammeSchedulingSystem.Models;

// A record that a catalogue dataset was installed. Stored in the dbo.seed_history table, one row per dataset version.
public class SeedHistory
{
    // The name of the dataset, for example "channelguru-v1". It is the primary key.
    public string datasetVersion { get; set; } = string.Empty;

    // A hash of the manifest file, used to tell whether the manifest changed.
    public string manifestHash { get; set; } = string.Empty;

    // When the import finished, in UTC.
    public DateTime completedAtUtc { get; set; }

    // The number of movies in the dataset.
    public int movieCount { get; set; }

    // The number of series in the dataset.
    public int seriesCount { get; set; }

    // The number of episodes in the dataset.
    public int episodeCount { get; set; }

    // How many movies this import actually added (the rest already existed).
    public int addedMovies { get; set; }

    // How many series this import actually added.
    public int addedSeries { get; set; }
    
    // How many episodes this import actually added.
    public int addedEpisodes { get; set; }
}
