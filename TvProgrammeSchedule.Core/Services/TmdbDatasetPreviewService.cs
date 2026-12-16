using System.Globalization;
using TvProgrammeSchedule.Core.Api;

namespace TvProgrammeSchedule.Core.Services;

// The limits for the small sample selection.
public class TmdbPreviewOptions
{
    // The earliest release date allowed.
    public DateOnly minimumDate { get; set; } = new DateOnly(2015, 1, 1);

    // The latest release date allowed.
    public DateOnly maximumDate { get; set; } = new DateOnly(2026, 11, 22);

    // The most movies to select.
    public int maximumMovies { get; set; } = 12;

    // The most series to select.
    public int maximumSeries { get; set; } = 3;

    // The most episodes to select in total.
    public int maximumTotalEpisodes { get; set; } = 9;

    // The most episodes to select from one series.
    public int maximumEpisodesPerSeries { get; set; } = 3;

    // The most TMDB result pages to read for each genre.
    public int maximumPagesPerGenre { get; set; } = 2;

    // The most seasons to look at for each series.
    public int maximumSeasonsPerSeries { get; set; } = 2;
}

// A selected series with the episodes chosen for it.
public class TmdbSeriesPreview
{
    // The series' details.
    public TmdbSeriesDetails series { get; set; } = new();

    // The chosen episodes.
    public List<TmdbEpisode> episodes { get; set; } = new();
}

// The titles chosen for an import: movies and series with their episodes. It is only held in memory until it is
// saved.
public class TmdbDatasetPreview
{
    // The chosen movies.
    public List<TmdbMovieDetails> movies { get; set; } = new();
    
    // The chosen series.
    public List<TmdbSeriesPreview> series { get; set; } = new();

    public int episodeCount
    {
        get
        {
            return series.Sum(item => item.episodes.Count);
        }
    }
}

// Collects a small representative sample. Does not write to a database or a file.
public class TmdbDatasetPreviewService
{
    // The TMDB client used to download titles.
    private readonly TmdbApiClient apiClient;

    // The movie genres to choose from, in order.
    private static readonly string[] movieCategories =
    {
        "Action", "Drama", "Comedy", "Animation", "Science Fiction", "Documentary", "Crime", "Romance"
    };

    // The series genres to choose from, in order.
    private static readonly string[] seriesCategories =
    {
        "Drama", "Comedy", "Crime", "Animation", "Documentary", "Sci-Fi & Fantasy", "Reality"
    };

    // Creates the service. Throws an exception when no TMDB client is given.
    public TmdbDatasetPreviewService(TmdbApiClient apiClient)
    {
        if (apiClient == null)
        {
            throw new ArgumentNullException(nameof(apiClient));
        }

        this.apiClient = apiClient;
    }

    // Chooses a small balanced selection of movies, series and episodes from TMDB, spread across genres and date
    // periods.
    public async Task<TmdbDatasetPreview> buildPreviewAsync(
        TmdbPreviewOptions options, CancellationToken cancellationToken = default)
    {
        validateOptions(options);
        TmdbDatasetPreview preview = new TmdbDatasetPreview();

        Task<List<TmdbGenre>> movieGenresTask = apiClient.getMovieGenresAsync(cancellationToken);
        Task<List<TmdbGenre>> seriesGenresTask = apiClient.getSeriesGenresAsync(cancellationToken);
        await Task.WhenAll(movieGenresTask, seriesGenresTask);
        List<TmdbGenre> movieGenres = await movieGenresTask;
        List<TmdbGenre> televisionGenres = await seriesGenresTask;

        List<(DateOnly startDate, DateOnly endDate)> periods = getDatePeriods(options);
        await selectMoviesAsync(preview, options, periods, movieGenres, cancellationToken);
        await selectSeriesAsync(preview, options, periods, televisionGenres, cancellationToken);
        return preview;
    }

    // Picks movies, a few from each genre and date period, until the limit is reached.
    private async Task selectMoviesAsync(
        TmdbDatasetPreview preview, TmdbPreviewOptions options,
        List<(DateOnly startDate, DateOnly endDate)> periods,
        List<TmdbGenre> genres, CancellationToken cancellationToken)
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
                    TmdbDiscoveryPage<TmdbMovieSummary> response = await apiClient.discoverMoviesAsync(
                        period.startDate, period.endDate, page, genreId, cancellationToken);

                    bool selected = false;
                    foreach (TmdbMovieSummary candidate in response.results ?? new List<TmdbMovieSummary>())
                    {
                        if (candidate.id <= 0 || !inspectedIds.Add(candidate.id))
                        {
                            continue;
                        }

                        if (!isValidDate(candidate.releaseDate, period.startDate, period.endDate))
                        {
                            continue;
                        }

                        TmdbMovieDetails details = await apiClient.getMovieDetailsAsync(candidate.id, cancellationToken);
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

    // Picks series, a few from each genre and date period, until the limit is reached.
    private async Task selectSeriesAsync(
        TmdbDatasetPreview preview, TmdbPreviewOptions options,
        List<(DateOnly startDate, DateOnly endDate)> periods,
        List<TmdbGenre> genres, CancellationToken cancellationToken)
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
                    TmdbDiscoveryPage<TmdbSeriesSummary> response = await apiClient.discoverSeriesAsync(
                        period.startDate, period.endDate, page, genreId, cancellationToken);

                    bool selected = false;
                    foreach (TmdbSeriesSummary candidate in response.results ?? new List<TmdbSeriesSummary>())
                    {
                        if (candidate.id <= 0 || !inspectedSeriesIds.Add(candidate.id))
                        {
                            continue;
                        }

                        if (!isValidDate(candidate.firstAirDate, period.startDate, period.endDate))
                        {
                            continue;
                        }

                        TmdbSeriesDetails details = await apiClient.getSeriesDetailsAsync(candidate.id, cancellationToken);
                        if (!isValidSeries(details, options.minimumDate, options.maximumDate))
                        {
                            continue;
                        }

                        int remaining = options.maximumTotalEpisodes - preview.episodeCount;
                        List<TmdbEpisode> episodes = await selectEpisodesAsync(
                            details, options, remaining, selectedEpisodeIds, cancellationToken);

                        if (episodes.Count == 0)
                        {
                            continue;
                        }

                        preview.series.Add(new TmdbSeriesPreview { series = details, episodes = episodes });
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

    // Picks the episodes of one series from its first seasons, up to the limits.
    private async Task<List<TmdbEpisode>> selectEpisodesAsync(
        TmdbSeriesDetails seriesDetails, TmdbPreviewOptions options,
        int remaining, HashSet<int> selectedEpisodeIds, CancellationToken cancellationToken)
    {
        List<TmdbEpisode> selected = new List<TmdbEpisode>();
        int maximum = Math.Min(remaining, options.maximumEpisodesPerSeries);
        int seasonsRequested = 0;

        foreach (TmdbSeasonSummary season in (seriesDetails.seasons ?? new List<TmdbSeasonSummary>())
            .Where(item => item.seasonNumber > 0 && item.episodeCount > 0)
            .OrderBy(item => item.seasonNumber))
        {
            if (selected.Count >= maximum || seasonsRequested >= options.maximumSeasonsPerSeries)
            {
                break;
            }

            seasonsRequested++;
            TmdbSeasonDetails details = await apiClient.getSeasonDetailsAsync(
                seriesDetails.id, season.seasonNumber, cancellationToken);

            foreach (TmdbEpisode episode in (details.episodes ?? new List<TmdbEpisode>())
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

    // Splits the date range into equal periods so the selection is spread over the years.
    private static List<(DateOnly startDate, DateOnly endDate)> getDatePeriods(TmdbPreviewOptions options)
    {
        List<(DateOnly startDate, DateOnly endDate)> periods = new();
        DateOnly[] starts =
        {
            TmdbDateLimits.firstDate, new DateOnly(2019, 1, 1), new DateOnly(2023, 1, 1)
        };
        DateOnly[] ends =
        {
            // shortcut: the last band grows each year; split it if it gets too wide.
            new DateOnly(2018, 12, 31), new DateOnly(2022, 12, 31), TmdbDateLimits.lastDate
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

    // Returns how many titles one period gets, sharing the total as evenly as possible.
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

    // Returns the TMDB ID of the genre with this name, or 0 when it is not in the list.
    private static int findGenreId(List<TmdbGenre> genres, string genreName)
    {
        foreach (TmdbGenre genre in genres)
        {
            if (string.Equals(genre.name, genreName, StringComparison.OrdinalIgnoreCase))
            {
                return genre.id;
            }
        }

        return 0;
    }

    // Returns true when the movie has an ID, is not adult, has a title, a valid running time and a release date in
    // range.
    private static bool isValidMovie(TmdbMovieDetails movie, DateOnly minimumDate, DateOnly maximumDate)
    {
        return movie.id > 0 && !movie.adult && isValidTitle(movie.title) &&
            isValidRuntime(movie.runtime) && isValidDate(movie.releaseDate, minimumDate, maximumDate);
    }

    // Returns true when the series has an ID, is not adult, has a name and a first air date in range.
    private static bool isValidSeries(TmdbSeriesDetails series, DateOnly minimumDate, DateOnly maximumDate)
    {
        return series.id > 0 && !series.adult && isValidTitle(series.name) &&
            isValidDate(series.firstAirDate, minimumDate, maximumDate);
    }

    // Returns true when the title has some text.
    private static bool isValidTitle(string? title)
    {
        return !string.IsNullOrWhiteSpace(title);
    }

    // Returns true when the running time is between 1 and 1439 minutes.
    private static bool isValidRuntime(int? minutes)
    {
        return minutes.HasValue && minutes.Value >= 1 && minutes.Value <= 1439;
    }

    // Returns true when the text is a yyyy-MM-dd date inside the allowed range.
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

    // Throws an exception when the options are missing or their limits are not valid.
    private static void validateOptions(TmdbPreviewOptions options)
    {
        if (options == null)
        {
            throw new ArgumentNullException(nameof(options));
        }

        if (options.minimumDate < TmdbDateLimits.firstDate ||
            options.maximumDate > TmdbDateLimits.lastDate ||
            options.minimumDate > options.maximumDate)
        {
            throw new ArgumentException(
                $"The preview date range must be between {TmdbDateLimits.firstDate.Year} and {TmdbDateLimits.lastDate.Year}.");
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
