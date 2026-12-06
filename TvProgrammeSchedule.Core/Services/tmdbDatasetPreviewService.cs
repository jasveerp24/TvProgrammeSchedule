using System.Globalization;
using TvProgrammeSchedule.Core.Api;

namespace TvProgrammeSchedule.Core.Services;

public class tmdbPreviewOptions
{
    public DateOnly minimumDate { get; set; } = new DateOnly(2015, 1, 1);
    public DateOnly maximumDate { get; set; } = new DateOnly(2026, 11, 22);
    public int maximumMovies { get; set; } = 12;
    public int maximumSeries { get; set; } = 3;
    public int maximumTotalEpisodes { get; set; } = 9;
    public int maximumEpisodesPerSeries { get; set; } = 3;
    public int maximumPagesPerGenre { get; set; } = 2;
    public int maximumSeasonsPerSeries { get; set; } = 2;
}

public class tmdbSeriesPreview
{
    public tmdbSeriesDetails series { get; set; } = new();
    public List<tmdbEpisode> episodes { get; set; } = new();
}

public class tmdbDatasetPreview
{
    public List<tmdbMovieDetails> movies { get; set; } = new();
    public List<tmdbSeriesPreview> series { get; set; } = new();

    public int episodeCount
    {
        get
        {
            return series.Sum(item => item.episodes.Count);
        }
    }
}

// Collects a small representative sample. Does not write to a database or a file.
public class tmdbDatasetPreviewService
{
    private readonly TmdbApiClient apiClient;

    private static readonly string[] movieCategories =
    {
        "Action", "Drama", "Comedy", "Animation", "Science Fiction", "Documentary", "Crime", "Romance"
    };

    private static readonly string[] seriesCategories =
    {
        "Drama", "Comedy", "Crime", "Animation", "Documentary", "Sci-Fi & Fantasy", "Reality"
    };

    public tmdbDatasetPreviewService(TmdbApiClient apiClient)
    {
        if (apiClient == null)
        {
            throw new ArgumentNullException(nameof(apiClient));
        }

        this.apiClient = apiClient;
    }

    public async Task<tmdbDatasetPreview> buildPreviewAsync(
        tmdbPreviewOptions options, CancellationToken cancellationToken = default)
    {
        validateOptions(options);
        tmdbDatasetPreview preview = new tmdbDatasetPreview();

        Task<List<tmdbGenre>> movieGenresTask = apiClient.getMovieGenresAsync(cancellationToken);
        Task<List<tmdbGenre>> seriesGenresTask = apiClient.getSeriesGenresAsync(cancellationToken);
        await Task.WhenAll(movieGenresTask, seriesGenresTask);
        List<tmdbGenre> movieGenres = await movieGenresTask;
        List<tmdbGenre> televisionGenres = await seriesGenresTask;

        List<(DateOnly startDate, DateOnly endDate)> periods = getDatePeriods(options);
        await selectMoviesAsync(preview, options, periods, movieGenres, cancellationToken);
        await selectSeriesAsync(preview, options, periods, televisionGenres, cancellationToken);
        return preview;
    }

    private async Task selectMoviesAsync(
        tmdbDatasetPreview preview, tmdbPreviewOptions options,
        List<(DateOnly startDate, DateOnly endDate)> periods,
        List<tmdbGenre> genres, CancellationToken cancellationToken)
    {
        HashSet<int> inspectedIds = new HashSet<int>();
        int periodIndex = 0;

        foreach ((DateOnly startDate, DateOnly endDate) period in periods)
        {
            int quota = getPeriodQuota(options.maximumMovies, periods.Count, periodIndex);
            int selectedInPeriod = 0;

            for (int genreIndex = 0; genreIndex < movieCategories.Length && selectedInPeriod < quota; genreIndex++)
            {
                string genreName = movieCategories[(genreIndex + periodIndex * 3) % movieCategories.Length];
                int genreId = findGenreId(genres, genreName);
                if (genreId <= 0)
                {
                    continue;
                }

                for (int page = 1; page <= options.maximumPagesPerGenre; page++)
                {
                    tmdbDiscoveryPage<tmdbMovieSummary> response = await apiClient.discoverMoviesAsync(
                        period.startDate, period.endDate, page, genreId, cancellationToken);

                    bool selected = false;
                    foreach (tmdbMovieSummary candidate in response.results ?? new List<tmdbMovieSummary>())
                    {
                        if (candidate.id <= 0 || !inspectedIds.Add(candidate.id))
                        {
                            continue;
                        }

                        if (!isValidDate(candidate.releaseDate, period.startDate, period.endDate))
                        {
                            continue;
                        }

                        tmdbMovieDetails details = await apiClient.getMovieDetailsAsync(candidate.id, cancellationToken);
                        if (!isValidMovie(details, options.minimumDate, options.maximumDate))
                        {
                            continue;
                        }

                        preview.movies.Add(details);
                        selectedInPeriod++;
                        selected = true;
                        break;
                    }

                    if (selected || page >= response.totalPages)
                    {
                        break;
                    }
                }
            }

            periodIndex++;
        }
    }

    private async Task selectSeriesAsync(
        tmdbDatasetPreview preview, tmdbPreviewOptions options,
        List<(DateOnly startDate, DateOnly endDate)> periods,
        List<tmdbGenre> genres, CancellationToken cancellationToken)
    {
        HashSet<int> inspectedSeriesIds = new HashSet<int>();
        HashSet<int> selectedEpisodeIds = new HashSet<int>();
        int periodIndex = 0;

        foreach ((DateOnly startDate, DateOnly endDate) period in periods)
        {
            int quota = getPeriodQuota(options.maximumSeries, periods.Count, periodIndex);
            int selectedInPeriod = 0;

            for (int genreIndex = 0; genreIndex < seriesCategories.Length && selectedInPeriod < quota; genreIndex++)
            {
                if (preview.episodeCount >= options.maximumTotalEpisodes)
                {
                    return;
                }

                string genreName = seriesCategories[(genreIndex + periodIndex * 2) % seriesCategories.Length];
                int genreId = findGenreId(genres, genreName);
                if (genreId <= 0)
                {
                    continue;
                }

                for (int page = 1; page <= options.maximumPagesPerGenre; page++)
                {
                    tmdbDiscoveryPage<tmdbSeriesSummary> response = await apiClient.discoverSeriesAsync(
                        period.startDate, period.endDate, page, genreId, cancellationToken);

                    bool selected = false;
                    foreach (tmdbSeriesSummary candidate in response.results ?? new List<tmdbSeriesSummary>())
                    {
                        if (candidate.id <= 0 || !inspectedSeriesIds.Add(candidate.id))
                        {
                            continue;
                        }

                        if (!isValidDate(candidate.firstAirDate, period.startDate, period.endDate))
                        {
                            continue;
                        }

                        tmdbSeriesDetails details = await apiClient.getSeriesDetailsAsync(candidate.id, cancellationToken);
                        if (!isValidSeries(details, options.minimumDate, options.maximumDate))
                        {
                            continue;
                        }

                        int remaining = options.maximumTotalEpisodes - preview.episodeCount;
                        List<tmdbEpisode> episodes = await selectEpisodesAsync(
                            details, options, remaining, selectedEpisodeIds, cancellationToken);

                        if (episodes.Count == 0)
                        {
                            continue;
                        }

                        preview.series.Add(new tmdbSeriesPreview { series = details, episodes = episodes });
                        selectedInPeriod++;
                        selected = true;
                        break;
                    }

                    if (selected || page >= response.totalPages)
                    {
                        break;
                    }
                }
            }

            periodIndex++;
        }
    }

    private async Task<List<tmdbEpisode>> selectEpisodesAsync(
        tmdbSeriesDetails seriesDetails, tmdbPreviewOptions options,
        int remaining, HashSet<int> selectedEpisodeIds, CancellationToken cancellationToken)
    {
        List<tmdbEpisode> selected = new List<tmdbEpisode>();
        int maximum = Math.Min(remaining, options.maximumEpisodesPerSeries);
        int seasonsRequested = 0;

        foreach (tmdbSeasonSummary season in (seriesDetails.seasons ?? new List<tmdbSeasonSummary>())
            .Where(item => item.seasonNumber > 0 && item.episodeCount > 0)
            .OrderBy(item => item.seasonNumber))
        {
            if (selected.Count >= maximum || seasonsRequested >= options.maximumSeasonsPerSeries)
            {
                break;
            }

            seasonsRequested++;
            tmdbSeasonDetails details = await apiClient.getSeasonDetailsAsync(
                seriesDetails.id, season.seasonNumber, cancellationToken);

            foreach (tmdbEpisode episode in (details.episodes ?? new List<tmdbEpisode>())
                .OrderBy(item => item.episodeNumber))
            {
                if (selected.Count >= maximum)
                {
                    break;
                }

                if (episode.id <= 0 || episode.episodeNumber <= 0 || episode.seasonNumber <= 0 ||
                    !selectedEpisodeIds.Add(episode.id))
                {
                    continue;
                }

                if (!isValidTitle(episode.name) || !isValidRuntime(episode.runtime) ||
                    !isValidDate(episode.airDate, options.minimumDate, options.maximumDate))
                {
                    continue;
                }

                selected.Add(episode);
            }
        }

        return selected;
    }

    private static List<(DateOnly startDate, DateOnly endDate)> getDatePeriods(tmdbPreviewOptions options)
    {
        List<(DateOnly startDate, DateOnly endDate)> periods = new();
        DateOnly[] starts =
        {
            new DateOnly(2015, 1, 1), new DateOnly(2019, 1, 1), new DateOnly(2023, 1, 1)
        };
        DateOnly[] ends =
        {
            // shortcut: the last band grows each year; split it if it gets too wide.
            new DateOnly(2018, 12, 31), new DateOnly(2022, 12, 31), tmdbDateLimits.lastDate
        };

        for (int index = 0; index < starts.Length; index++)
        {
            DateOnly startDate = starts[index];
            DateOnly endDate = ends[index];

            if (startDate < options.minimumDate)
            {
                startDate = options.minimumDate;
            }

            if (endDate > options.maximumDate)
            {
                endDate = options.maximumDate;
            }

            if (startDate <= endDate)
            {
                periods.Add((startDate, endDate));
            }
        }

        return periods;
    }

    private static int getPeriodQuota(int totalCount, int periodCount, int periodIndex)
    {
        int quota = totalCount / periodCount;
        int remainder = totalCount % periodCount;

        if (periodIndex < remainder)
        {
            quota++;
        }

        return quota;
    }

    private static int findGenreId(List<tmdbGenre> genres, string genreName)
    {
        foreach (tmdbGenre genre in genres)
        {
            if (string.Equals(genre.name, genreName, StringComparison.OrdinalIgnoreCase))
            {
                return genre.id;
            }
        }

        return 0;
    }

    private static bool isValidMovie(tmdbMovieDetails movie, DateOnly minimumDate, DateOnly maximumDate)
    {
        return movie.id > 0 && !movie.adult && isValidTitle(movie.title) &&
            isValidRuntime(movie.runtime) && isValidDate(movie.releaseDate, minimumDate, maximumDate);
    }

    private static bool isValidSeries(tmdbSeriesDetails series, DateOnly minimumDate, DateOnly maximumDate)
    {
        return series.id > 0 && !series.adult && isValidTitle(series.name) &&
            isValidDate(series.firstAirDate, minimumDate, maximumDate);
    }

    private static bool isValidTitle(string? title)
    {
        return !string.IsNullOrWhiteSpace(title);
    }

    private static bool isValidRuntime(int? minutes)
    {
        return minutes.HasValue && minutes.Value >= 1 && minutes.Value <= 1439;
    }

    private static bool isValidDate(string? date, DateOnly minimumDate, DateOnly maximumDate)
    {
        if (string.IsNullOrWhiteSpace(date))
        {
            return false;
        }

        bool parsed = DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out DateOnly releaseDate);

        if (!parsed)
        {
            return false;
        }

        return releaseDate >= minimumDate && releaseDate <= maximumDate;
    }

    private static void validateOptions(tmdbPreviewOptions options)
    {
        if (options == null)
        {
            throw new ArgumentNullException(nameof(options));
        }

        if (options.minimumDate < tmdbDateLimits.firstDate ||
            options.maximumDate > tmdbDateLimits.lastDate ||
            options.minimumDate > options.maximumDate)
        {
            throw new ArgumentException(
                $"The preview date range must be between 2015 and {tmdbDateLimits.lastDate.Year}.");
        }

        if (options.maximumMovies < 1 || options.maximumMovies > 200 ||
            options.maximumSeries < 1 || options.maximumSeries > 30 ||
            options.maximumEpisodesPerSeries < 1 || options.maximumEpisodesPerSeries > 12 ||
            options.maximumTotalEpisodes < 1 || options.maximumTotalEpisodes > 300 ||
            options.maximumPagesPerGenre < 1 || options.maximumPagesPerGenre > 5 ||
            options.maximumSeasonsPerSeries < 1 || options.maximumSeasonsPerSeries > 5)
        {
            throw new ArgumentException("One or more preview limits are outside the allowed range.");
        }
    }
}
