using System.Globalization;
using System.Text.Json;
using TvProgrammeSchedule.Core.Api;

namespace TvProgrammeSchedule.Core.Services;

public class TmdbManifestEpisode
{
    public int episodeId { get; set; }
    public int seasonNumber { get; set; }
    public int episodeNumber { get; set; }
}

public class TmdbManifestSeries
{
    public int seriesId { get; set; }
    public List<TmdbManifestEpisode> episodes { get; set; } = new();
}

public class TmdbDatasetManifest
{
    public string datasetVersion { get; set; } = string.Empty;
    public string minimumDate { get; set; } = string.Empty;
    public string maximumDate { get; set; } = string.Empty;
    public List<int> movieIds { get; set; } = new();
    public List<TmdbManifestSeries> series { get; set; } = new();
}

// Creates and replays a fixed selection of TMDB IDs across separate databases.
public class TmdbDatasetManifestService
{
    private readonly TmdbApiClient apiClient;
    private readonly bool useConcurrency;
    private static readonly JsonSerializerOptions jsonOptions = new JsonSerializerOptions
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = false
    };

    public TmdbDatasetManifestService(TmdbApiClient apiClient, bool useConcurrency = true)
    {
        if (apiClient == null)
        {
            throw new ArgumentNullException(nameof(apiClient));
        }

        this.apiClient = apiClient;
        this.useConcurrency = useConcurrency;
    }

    public TmdbDatasetManifest createManifest(
        TmdbDatasetPreview preview, string datasetVersion,
        DateOnly minimumDate, DateOnly maximumDate)
    {
        if (preview == null)
        {
            throw new ArgumentNullException(nameof(preview));
        }

        TmdbDatasetManifest manifest = new TmdbDatasetManifest
        {
            datasetVersion = datasetVersion,
            minimumDate = minimumDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            maximumDate = maximumDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        };

        foreach (TmdbMovieDetails movie in preview.movies)
        {
            manifest.movieIds.Add(movie.id);
        }

        foreach (TmdbSeriesPreview selectedSeries in preview.series)
        {
            TmdbManifestSeries entry = new TmdbManifestSeries
            {
                seriesId = selectedSeries.series.id
            };

            foreach (TmdbEpisode episode in selectedSeries.episodes)
            {
                entry.episodes.Add(new TmdbManifestEpisode
                {
                    episodeId = episode.id,
                    seasonNumber = episode.seasonNumber,
                    episodeNumber = episode.episodeNumber
                });
            }

            manifest.series.Add(entry);
        }

        validateManifest(manifest);
        return manifest;
    }

    public static async Task saveManifestAsync(
        TmdbDatasetManifest manifest, string filePath,
        CancellationToken cancellationToken = default)
    {
        validateManifest(manifest);
        validatePath(filePath);

        string fullPath = Path.GetFullPath(filePath);
        string? directoryPath = Path.GetDirectoryName(fullPath);
        if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
        {
            throw new DirectoryNotFoundException("The manifest destination directory must already exist.");
        }

        // Save a complete temporary file, then move it without overwriting an approved version.
        string temporaryPath = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (FileStream output = new FileStream(
                temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await JsonSerializer.SerializeAsync(output, manifest, jsonOptions, cancellationToken);
            }

            File.Move(temporaryPath, fullPath, false);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    public static async Task<TmdbDatasetManifest> loadManifestAsync(
        string filePath, CancellationToken cancellationToken = default)
    {
        validatePath(filePath);
        await using FileStream input = File.OpenRead(Path.GetFullPath(filePath));
        TmdbDatasetManifest? manifest = await JsonSerializer.DeserializeAsync<TmdbDatasetManifest>(
            input, jsonOptions, cancellationToken);

        if (manifest == null)
        {
            throw new InvalidDataException("The dataset manifest is empty.");
        }

        validateManifest(manifest);
        return manifest;
    }

    public async Task<TmdbDatasetPreview> buildPreviewAsync(
        TmdbDatasetManifest manifest, CancellationToken cancellationToken = default)
    {
        validateManifest(manifest);
        DateOnly minimumDate = parseDate(manifest.minimumDate);
        DateOnly maximumDate = parseDate(manifest.maximumDate);
        TmdbDatasetPreview preview = new TmdbDatasetPreview();

        TmdbMovieDetails[] movies = await TmdbRequestBatch.fetchAsync(manifest.movieIds,
            async movieId =>
            {
                TmdbMovieDetails movie = await apiClient.getMovieDetailsAsync(movieId, cancellationToken);
                if (movie.id != movieId || movie.adult || !validTitle(movie.title) ||
                    !validRuntime(movie.runtime) || !validDate(movie.releaseDate, minimumDate, maximumDate) ||
                    movie.genres == null || !movie.genres.Any(genre =>
                        genre.id > 0 && !string.IsNullOrWhiteSpace(genre.name)))
                {
                    throw new InvalidDataException($"TMDB movie {movieId} is no longer eligible for this dataset version.");
                }
                return movie;
            }, useConcurrency, cancellationToken);
        preview.movies.AddRange(movies);

        TmdbSeriesPreview[] selected = await TmdbRequestBatch.fetchAsync(manifest.series,
            item => loadSeriesAsync(item, minimumDate, maximumDate, cancellationToken),
            useConcurrency, cancellationToken);
        preview.series.AddRange(selected);
        return preview;
    }

    private async Task<TmdbSeriesPreview> loadSeriesAsync(TmdbManifestSeries selectedSeries,
        DateOnly minimumDate, DateOnly maximumDate, CancellationToken cancellationToken)
    {
        TmdbSeriesDetails series = await apiClient.getSeriesDetailsAsync(selectedSeries.seriesId, cancellationToken);
        // A named series may have started before the range (Haikyu!! in 2014 for season 3 in 2016);
        // its episodes are still checked against the range below.
        if (series.id != selectedSeries.seriesId || series.adult || !validTitle(series.name) ||
                        // !validDate(series.firstAirDate, DateOnly.MinValue, maximumDate) ||
            !validDate(series.firstAirDate, minimumDate, maximumDate) ||
            series.genres == null || !series.genres.Any(genre =>
                genre.id > 0 && !string.IsNullOrWhiteSpace(genre.name)))
        {
            throw new InvalidDataException(
                $"TMDB series {selectedSeries.seriesId} is no longer eligible for this dataset version.");
        }

        TmdbSeriesPreview selected = new TmdbSeriesPreview { series = series };
        Dictionary<int, TmdbSeasonDetails> seasonsByNumber = new();
        foreach (TmdbManifestEpisode manifestEpisode in selectedSeries.episodes)
        {
            if (!seasonsByNumber.TryGetValue(manifestEpisode.seasonNumber, out TmdbSeasonDetails? season))
            {
                season = await apiClient.getSeasonDetailsAsync(
                    selectedSeries.seriesId, manifestEpisode.seasonNumber, cancellationToken);
                seasonsByNumber.Add(manifestEpisode.seasonNumber, season);
            }

            TmdbEpisode? episode = null;
            if (season.episodes != null)
            {
                episode = season.episodes.Find(item =>
                    item.id == manifestEpisode.episodeId &&
                    item.seasonNumber == manifestEpisode.seasonNumber &&
                    item.episodeNumber == manifestEpisode.episodeNumber);
            }
            if (episode == null || !validTitle(episode.name) || !validRuntime(episode.runtime) ||
                !validDate(episode.airDate, minimumDate, maximumDate))
            {
                throw new InvalidDataException(
                    $"TMDB episode {manifestEpisode.episodeId} from series {selectedSeries.seriesId} " +
                    "is missing or no longer eligible.");
            }
            selected.episodes.Add(episode);
        }
        return selected;
    }

    public static void validateManifest(TmdbDatasetManifest manifest)
    {
        if (manifest == null)
        {
            throw new ArgumentNullException(nameof(manifest));
        }

        if (string.IsNullOrWhiteSpace(manifest.datasetVersion) ||
            manifest.datasetVersion.Length > 64 ||
            !manifest.datasetVersion.All(character =>
                char.IsLetterOrDigit(character) || character == '-' || character == '_' || character == '.'))
        {
            throw new InvalidDataException("Dataset version must be 1-64 letters, numbers, dots, dashes or underscores.");
        }

        if (!tryParseDate(manifest.minimumDate, out DateOnly minimumDate) ||
            !tryParseDate(manifest.maximumDate, out DateOnly maximumDate) ||
            minimumDate < TmdbDateLimits.firstDate ||
            maximumDate > TmdbDateLimits.lastDate || minimumDate > maximumDate)
        {
            throw new InvalidDataException(
                $"Dataset dates must be valid, ordered and within {TmdbDateLimits.firstDate.Year}-{TmdbDateLimits.lastDate.Year}.");
        }

        if (manifest.movieIds == null || manifest.series == null ||
            manifest.movieIds.Count > 200 || manifest.series.Count > 30 ||
            (manifest.movieIds.Count == 0 && manifest.series.Count == 0))
        {
            throw new InvalidDataException("Dataset must include records and respect 200 movie / 30 series limits.");
        }

        if (manifest.movieIds.Any(id => id <= 0) ||
            manifest.movieIds.Distinct().Count() != manifest.movieIds.Count)
        {
            throw new InvalidDataException("Movie IDs must be positive and unique.");
        }

        HashSet<int> seenSeriesIds = new();
        HashSet<int> seenEpisodeIds = new();
        int totalEpisodes = 0;

        foreach (TmdbManifestSeries selected in manifest.series)
        {
            if (selected == null || selected.seriesId <= 0 || !seenSeriesIds.Add(selected.seriesId) ||
                selected.episodes == null || selected.episodes.Count == 0 || selected.episodes.Count > 12)
            {
                throw new InvalidDataException("Series IDs must be unique and each series must have 1-12 episodes.");
            }

            HashSet<(int seasonNumber, int episodeNumber)> episodePositions = new();
            foreach (TmdbManifestEpisode episode in selected.episodes)
            {
                if (episode == null || episode.episodeId <= 0 || episode.seasonNumber <= 0 ||
                    episode.episodeNumber <= 0 || !seenEpisodeIds.Add(episode.episodeId) ||
                    !episodePositions.Add((episode.seasonNumber, episode.episodeNumber)))
                {
                    throw new InvalidDataException("Episode IDs and season/episode positions must be valid and unique.");
                }
            }

            totalEpisodes += selected.episodes.Count;
        }

        if (totalEpisodes > 300)
        {
            throw new InvalidDataException("Dataset cannot contain more than 300 episodes.");
        }
    }

    private static void validatePath(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !filePath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Provide a valid .json manifest file path.", nameof(filePath));
        }
    }

    private static DateOnly parseDate(string value)
    {
        return DateOnly.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static bool tryParseDate(string? value, out DateOnly date)
    {
        return DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out date);
    }

    private static bool validDate(string? value, DateOnly minimumDate, DateOnly maximumDate)
    {
        if (!tryParseDate(value, out DateOnly date))
        {
            return false;
        }

        return date >= minimumDate && date <= maximumDate;
    }

    private static bool validRuntime(int? duration)
    {
        return duration.HasValue && duration.Value >= 1 && duration.Value <= 1439;
    }

    private static bool validTitle(string? title)
    {
        return !string.IsNullOrWhiteSpace(title);
    }
}
