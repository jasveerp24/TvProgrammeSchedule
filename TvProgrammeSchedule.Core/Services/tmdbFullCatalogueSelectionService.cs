using System.Globalization;
using TvProgrammeSchedule.Core.Api;

namespace TvProgrammeSchedule.Core.Services;

public class tmdbFullSelectionOptions
{
    public DateOnly minimumDate { get; set; } = new DateOnly(2015, 1, 1);
    public DateOnly maximumDate { get; set; } = new DateOnly(2026, 11, 22);
    public int movieTarget { get; set; } = 200;
    public int seriesTarget { get; set; } = 30;
    public int episodeTarget { get; set; } = 300;
    public int maximumEpisodesPerSeries { get; set; } = 12;
    public int firstPassPagesPerGenre { get; set; } = 2;
    public int maximumPagesPerGenre { get; set; } = 15;
    public int maximumSeasonsPerSeries { get; set; } = 8;

    // Step 9: one genre from the form (0 = the balanced genre mix), the
    // description's filters, and TMDB IDs already in the database (fix A1).
    public int movieGenreId { get; set; }
    public int seriesGenreId { get; set; }
    public tmdbDiscoveryFilters filters { get; set; } = new();
    public HashSet<int> existingMovieIds { get; set; } = new();
    public HashSet<int> existingSeriesIds { get; set; } = new();
}

// Generates a balanced candidate catalogue without changing SQL Server.
public class tmdbFullCatalogueSelectionService
{
    private readonly TmdbApiClient apiClient;

    private static readonly string[] movieCategories =
    {
        "Action", "Drama", "Comedy", "Animation",
        "Science Fiction", "Documentary", "Crime", "Romance"
    };

    private static readonly string[] seriesCategories =
    {
        "Drama", "Comedy", "Crime", "Animation",
        "Documentary", "Sci-Fi & Fantasy", "Reality"
    };

    private sealed class genreCursor
    {
        public string name { get; }
        public int genreId { get; }
        public int nextPage { get; set; } = 1;
        public int lastPage { get; set; } = 500;

        public genreCursor(string name, int genreId)
        {
            this.name = name;
            this.genreId = genreId;
        }
    }

    public tmdbFullCatalogueSelectionService(TmdbApiClient apiClient)
    {
        if (apiClient == null)
        {
            throw new ArgumentNullException(nameof(apiClient));
        }

        this.apiClient = apiClient;
    }

    public async Task<tmdbDatasetPreview> buildFullPreviewAsync(
        tmdbFullSelectionOptions options, Action<string>? reportProgress = null,
        CancellationToken cancellationToken = default)
    {
        validateOptions(options);
        tmdbDatasetPreview preview = new();
        List<(DateOnly startDate, DateOnly endDate)> periods = getDatePeriods(options);
        if (options.filters.hasMatch)
        {
            periods = new() { (options.minimumDate, options.maximumDate) };
            if (options.movieTarget > 0) await apiClient.resolveMatchAsync(options.filters, "movie", options.movieGenreId, cancellationToken);
            if (options.seriesTarget > 0) await apiClient.resolveMatchAsync(options.filters, "tv", options.seriesGenreId, cancellationToken);
        }

        Task<List<tmdbGenre>> movieGenresTask = apiClient.getMovieGenresAsync(cancellationToken);
        Task<List<tmdbGenre>> seriesGenresTask = apiClient.getSeriesGenresAsync(cancellationToken);
        await Task.WhenAll(movieGenresTask, seriesGenresTask);
        List<tmdbGenre> movieGenres = await movieGenresTask;
        List<tmdbGenre> seriesGenres = await seriesGenresTask;

        await selectMoviesAsync(preview, options, periods, movieGenres, reportProgress, cancellationToken);
        if (options.seriesTarget > 0)
        {
            await selectSeriesAsync(preview, options, periods, seriesGenres, reportProgress, cancellationToken);
        }

        if (preview.movies.Count != options.movieTarget ||
            preview.series.Count != options.seriesTarget ||
            preview.episodeCount != options.episodeTarget)
        {
            throw new InvalidDataException(
                $"The full selection is incomplete: {preview.movies.Count}/{options.movieTarget} movies, " +
                $"{preview.series.Count}/{options.seriesTarget} series and " +
                $"{preview.episodeCount}/{options.episodeTarget} episodes. No manifest was saved.");
        }

        return preview;
    }

    public static void validateOptions(tmdbFullSelectionOptions options)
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
                $"Dates must be ordered and within 2015-{tmdbDateLimits.lastDate.Year}.");
        }

        // A target of 0 skips movies or series (fix A2), but not both.
        bool episodesFit;
        if (options.seriesTarget == 0)
        {
            episodesFit = options.episodeTarget == 0;
        }
        else
        {
            episodesFit = options.episodeTarget % options.seriesTarget == 0 &&
                options.episodeTarget >= options.seriesTarget &&
                options.episodeTarget / options.seriesTarget <= options.maximumEpisodesPerSeries;
        }

        if (options.movieTarget < 0 || options.movieTarget > 200 ||
            options.seriesTarget < 0 || options.seriesTarget > 30 ||
            options.episodeTarget < 0 || options.episodeTarget > 300 ||
            options.maximumEpisodesPerSeries < 1 || options.maximumEpisodesPerSeries > 12 ||
            (options.movieTarget == 0 && options.seriesTarget == 0) || !episodesFit)
        {
            throw new ArgumentException(
                "The targets must fit 200 movies, 30 series, 300 episodes and at most 12 episodes per series. " +
                "Episodes must be evenly allocated across the selected series.");
        }

        if (options.movieGenreId < 0 || options.seriesGenreId < 0 || options.filters == null ||
            options.existingMovieIds == null || options.existingSeriesIds == null)
        {
            throw new ArgumentException("The genre, filter and existing-title options are not valid.");
        }

        if (options.firstPassPagesPerGenre < 1 ||
            options.maximumPagesPerGenre < options.firstPassPagesPerGenre ||
            options.maximumPagesPerGenre > 100 ||
            options.maximumSeasonsPerSeries < 1 || options.maximumSeasonsPerSeries > 20)
        {
            throw new ArgumentException("The discovery page and season limits are not valid.");
        }
    }

    private async Task selectMoviesAsync(
        tmdbDatasetPreview preview, tmdbFullSelectionOptions options,
        List<(DateOnly startDate, DateOnly endDate)> periods,
        List<tmdbGenre> genres, Action<string>? reportProgress,
        CancellationToken cancellationToken)
    {
        // Titles already in the database count as inspected, so they are skipped (fix A1).
        HashSet<int> inspectedIds = new(options.existingMovieIds);
        HashSet<int> selectedIds = new();

        for (int periodIndex = 0; periodIndex < periods.Count; periodIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (DateOnly startDate, DateOnly endDate) period = periods[periodIndex];
            int periodTarget = getQuota(options.movieTarget, periods.Count, periodIndex);
            int periodSelected = 0;
            List<genreCursor> cursors;
            if (options.filters.hasMatch && options.movieGenreId == 0)
            {
                cursors = new() { new genreCursor("Matching movies", 0) };
            }
            else
            {
                cursors = createCursors(genres, movieCategories, periodIndex * 3, options.movieGenreId);
            }

            // First pass: distribute the period quota evenly across genres.
            for (int genreIndex = 0; genreIndex < cursors.Count; genreIndex++)
            {
                int categoryTarget = getQuota(periodTarget, cursors.Count, genreIndex);
                int categorySelected = await collectMoviesAsync(
                    preview, period, cursors[genreIndex], categoryTarget,
                    options.firstPassPagesPerGenre, options.filters, inspectedIds, selectedIds,
                    cancellationToken);
                periodSelected += categorySelected;
            }

            // Second pass: allow other genres to cover categories with too few valid titles.
            foreach (genreCursor cursor in cursors)
            {
                if (periodSelected >= periodTarget)
                {
                    break;
                }

                int added = await collectMoviesAsync(
                    preview, period, cursor, periodTarget - periodSelected,
                    options.maximumPagesPerGenre, options.filters, inspectedIds, selectedIds,
                    cancellationToken);
                periodSelected += added;
            }

            reportProgress?.Invoke(
                $"Movies {period.startDate:yyyy}-{period.endDate:yyyy}: " +
                $"{periodSelected}/{periodTarget} selected ({preview.movies.Count}/{options.movieTarget} total).");

            if (periodSelected != periodTarget)
            {
                throw new InvalidDataException(
                    $"Only {periodSelected}/{periodTarget} valid movies were found for " +
                    $"{period.startDate:yyyy}-{period.endDate:yyyy}. No full manifest was saved. " +
                    "Review the date/genre coverage or permitted page limits.");
            }
        }
    }

    private async Task<int> collectMoviesAsync(
        tmdbDatasetPreview preview, (DateOnly startDate, DateOnly endDate) period,
        genreCursor cursor, int requested, int maximumPage, tmdbDiscoveryFilters filters,
        HashSet<int> inspectedIds, HashSet<int> selectedIds,
        CancellationToken cancellationToken)
    {
        int added = 0;
        while (added < requested && cursor.nextPage <= maximumPage && cursor.nextPage <= cursor.lastPage)
        {
            cancellationToken.ThrowIfCancellationRequested();
            tmdbDiscoveryPage<tmdbMovieSummary> response = await apiClient.discoverMoviesAsync(
                period.startDate, period.endDate, cursor.nextPage, cursor.genreId, cancellationToken,
                filters);
            cursor.nextPage++;
            cursor.lastPage = Math.Max(0, Math.Min(500, response.totalPages));

            List<tmdbMovieSummary> candidates = response.results ?? new List<tmdbMovieSummary>();
            int candidateIndex = 0;
            while (candidateIndex < candidates.Count && added < requested)
            {
                List<int> candidateIds = new();
                int batchSize = Math.Min(4, requested - added);
                while (candidateIndex < candidates.Count && candidateIds.Count < batchSize)
                {
                    tmdbMovieSummary candidate = candidates[candidateIndex++];
                    if (candidate.id <= 0 || candidate.genreIds == null || candidate.genreIds.Count == 0 ||
                        (cursor.genreId > 0 && candidate.genreIds[0] != cursor.genreId) ||
                        !validDate(candidate.releaseDate, period.startDate, period.endDate) ||
                        selectedIds.Contains(candidate.id) || !inspectedIds.Add(candidate.id))
                    {
                        continue;
                    }
                    candidateIds.Add(candidate.id);
                }

                tmdbMovieDetails[] details = await tmdbRequestBatch.fetchAsync(candidateIds,
                    id => apiClient.getMovieDetailsAsync(id, cancellationToken), true, cancellationToken);
                // Commit selection decisions in discovery order, not completion order.
                for (int index = 0; index < details.Length; index++)
                {
                    tmdbMovieDetails movie = details[index];
                    if (movie.id != candidateIds[index] ||
                        !validMovie(movie, period.startDate, period.endDate, cursor.genreId) ||
                        !selectedIds.Add(movie.id))
                    {
                        continue;
                    }
                    preview.movies.Add(movie);
                    added++;
                }
            }
        }

        return added;
    }

    private async Task selectSeriesAsync(
        tmdbDatasetPreview preview, tmdbFullSelectionOptions options,
        List<(DateOnly startDate, DateOnly endDate)> periods,
        List<tmdbGenre> genres, Action<string>? reportProgress,
        CancellationToken cancellationToken)
    {
        HashSet<int> inspectedIds = new(options.existingSeriesIds);
        HashSet<int> selectedIds = new();
        HashSet<int> selectedEpisodeIds = new();
        int episodesPerSeries = options.episodeTarget / options.seriesTarget;

        for (int periodIndex = 0; periodIndex < periods.Count; periodIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (DateOnly startDate, DateOnly endDate) period = periods[periodIndex];
            int periodTarget = getQuota(options.seriesTarget, periods.Count, periodIndex);
            int periodSelected = 0;
            List<genreCursor> cursors;
            if (options.filters.hasMatch && options.seriesGenreId == 0)
            {
                cursors = new() { new genreCursor("Matching series", 0) };
            }
            else
            {
                cursors = createCursors(genres, seriesCategories, periodIndex * 2, options.seriesGenreId);
            }

            for (int genreIndex = 0; genreIndex < cursors.Count; genreIndex++)
            {
                int categoryTarget = getQuota(periodTarget, cursors.Count, genreIndex);
                int categorySelected = await collectSeriesAsync(
                    preview, options, period, cursors[genreIndex], categoryTarget,
                    options.firstPassPagesPerGenre, episodesPerSeries,
                    inspectedIds, selectedIds, selectedEpisodeIds, cancellationToken);
                periodSelected += categorySelected;
            }

            foreach (genreCursor cursor in cursors)
            {
                if (periodSelected >= periodTarget)
                {
                    break;
                }

                int added = await collectSeriesAsync(
                    preview, options, period, cursor, periodTarget - periodSelected,
                    options.maximumPagesPerGenre, episodesPerSeries,
                    inspectedIds, selectedIds, selectedEpisodeIds, cancellationToken);
                periodSelected += added;
            }

            reportProgress?.Invoke(
                $"Series {period.startDate:yyyy}-{period.endDate:yyyy}: " +
                $"{periodSelected}/{periodTarget} selected ({preview.series.Count}/{options.seriesTarget} total, " +
                $"{preview.episodeCount}/{options.episodeTarget} episodes).");

            if (periodSelected != periodTarget)
            {
                throw new InvalidDataException(
                    $"Only {periodSelected}/{periodTarget} valid series with {episodesPerSeries} eligible episodes " +
                    $"were found for {period.startDate:yyyy}-{period.endDate:yyyy}. " +
                    "No full manifest was saved. Review the season or page limits.");
            }
        }
    }

    private async Task<int> collectSeriesAsync(
        tmdbDatasetPreview preview, tmdbFullSelectionOptions options,
        (DateOnly startDate, DateOnly endDate) period, genreCursor cursor,
        int requested, int maximumPage, int episodesPerSeries,
        HashSet<int> inspectedIds, HashSet<int> selectedIds,
        HashSet<int> selectedEpisodeIds, CancellationToken cancellationToken)
    {
        int added = 0;
        while (added < requested && cursor.nextPage <= maximumPage && cursor.nextPage <= cursor.lastPage)
        {
            cancellationToken.ThrowIfCancellationRequested();
            tmdbDiscoveryPage<tmdbSeriesSummary> response = await apiClient.discoverSeriesAsync(
                period.startDate, period.endDate, cursor.nextPage, cursor.genreId, cancellationToken,
                options.filters);
            cursor.nextPage++;
            cursor.lastPage = Math.Max(0, Math.Min(500, response.totalPages));

            foreach (tmdbSeriesSummary candidate in response.results ?? new List<tmdbSeriesSummary>())
            {
                if (added >= requested)
                {
                    break;
                }

                if (candidate.id <= 0 || candidate.genreIds == null || candidate.genreIds.Count == 0 ||
                    (cursor.genreId > 0 && candidate.genreIds[0] != cursor.genreId) ||
                    !validDate(candidate.firstAirDate, period.startDate, period.endDate) ||
                    selectedIds.Contains(candidate.id) || !inspectedIds.Add(candidate.id))
                {
                    continue;
                }

                tmdbSeriesDetails series = await apiClient.getSeriesDetailsAsync(candidate.id, cancellationToken);
                if (!validSeries(series, period.startDate, period.endDate, cursor.genreId))
                {
                    continue;
                }

                List<tmdbEpisode> episodes = await findEligibleEpisodesAsync(
                    series, options, episodesPerSeries, selectedEpisodeIds, cancellationToken);
                if (episodes.Count < episodesPerSeries)
                {
                    continue;
                }

                preview.series.Add(new tmdbSeriesPreview { series = series, episodes = episodes });
                selectedIds.Add(series.id);
                foreach (tmdbEpisode episode in episodes)
                {
                    selectedEpisodeIds.Add(episode.id);
                }

                added++;
            }
        }

        return added;
    }

    private async Task<List<tmdbEpisode>> findEligibleEpisodesAsync(
        tmdbSeriesDetails series, tmdbFullSelectionOptions options,
        int episodeTarget, HashSet<int> alreadySelectedIds,
        CancellationToken cancellationToken)
    {
        List<tmdbEpisode> episodes = new();
        HashSet<int> inspectedEpisodeIds = new();
        int seasonsInspected = 0;

        foreach (tmdbSeasonSummary season in (series.seasons ?? new List<tmdbSeasonSummary>())
            .Where(item => item.seasonNumber > 0 && item.episodeCount > 0)
            .OrderBy(item => item.seasonNumber))
        {
            if (episodes.Count >= episodeTarget || seasonsInspected >= options.maximumSeasonsPerSeries)
            {
                break;
            }

            cancellationToken.ThrowIfCancellationRequested();
            seasonsInspected++;
            tmdbSeasonDetails details = await apiClient.getSeasonDetailsAsync(
                series.id, season.seasonNumber, cancellationToken);

            foreach (tmdbEpisode episode in (details.episodes ?? new List<tmdbEpisode>())
                .OrderBy(item => item.episodeNumber))
            {
                if (episodes.Count >= episodeTarget)
                {
                    break;
                }

                if (episode.id <= 0 || episode.seasonNumber != season.seasonNumber || episode.episodeNumber <= 0 ||
                    alreadySelectedIds.Contains(episode.id) || !inspectedEpisodeIds.Add(episode.id) ||
                    !validTitle(episode.name) || !validRuntime(episode.runtime) ||
                    !validDate(episode.airDate, options.minimumDate, options.maximumDate))
                {
                    continue;
                }

                episodes.Add(episode);
            }
        }

        return episodes;
    }

    private static List<genreCursor> createCursors(
        List<tmdbGenre> availableGenres, string[] desiredNames, int offset, int onlyGenreId)
    {
        List<genreCursor> cursors = new();
        if (onlyGenreId > 0)
        {
            tmdbGenre? chosen = availableGenres.Find(item => item.id == onlyGenreId);
            if (chosen == null)
            {
                throw new InvalidDataException($"TMDB does not list genre {onlyGenreId}.");
            }
            cursors.Add(new genreCursor(chosen.name ?? string.Empty, chosen.id));
            return cursors;
        }

        for (int index = 0; index < desiredNames.Length; index++)
        {
            string name = desiredNames[(index + offset) % desiredNames.Length];
            tmdbGenre? genre = availableGenres.Find(item =>
                string.Equals(item.name, name, StringComparison.OrdinalIgnoreCase));

            if (genre != null && genre.id > 0)
            {
                cursors.Add(new genreCursor(name, genre.id));
            }
        }

        if (cursors.Count == 0)
        {
            throw new InvalidDataException("TMDB did not provide any of the configured selection genres.");
        }

        return cursors;
    }

    private static List<(DateOnly startDate, DateOnly endDate)> getDatePeriods(tmdbFullSelectionOptions options)
    {
        (DateOnly startDate, DateOnly endDate)[] fixedPeriods =
        {
            (new DateOnly(2015, 1, 1), new DateOnly(2018, 12, 31)),
            (new DateOnly(2019, 1, 1), new DateOnly(2022, 12, 31)),
            // shortcut: the last band grows each year; split it if it gets too wide.
            (new DateOnly(2023, 1, 1), tmdbDateLimits.lastDate)
        };
        List<(DateOnly startDate, DateOnly endDate)> periods = new();

        foreach ((DateOnly startDate, DateOnly endDate) period in fixedPeriods)
        {
            DateOnly start = period.startDate;
            DateOnly end = period.endDate;

            if (start < options.minimumDate)
            {
                start = options.minimumDate;
            }
            if (end > options.maximumDate)
            {
                end = options.maximumDate;
            }
            if (start <= end)
            {
                periods.Add((start, end));
            }
        }

        return periods;
    }

    private static int getQuota(int total, int groups, int index)
    {
        int quota = total / groups;
        int remainder = total % groups;
        if (index < remainder)
        {
            quota++;
        }

        return quota;
    }

    private static bool validMovie(
        tmdbMovieDetails movie, DateOnly start, DateOnly end, int expectedGenreId)
    {
        return movie != null && movie.id > 0 && !movie.adult &&
            validTitle(movie.title) && validRuntime(movie.runtime) &&
            validDate(movie.releaseDate, start, end) &&
            movie.genres != null && movie.genres.Count > 0 && (expectedGenreId == 0 || movie.genres[0].id == expectedGenreId) &&
            !string.IsNullOrWhiteSpace(movie.genres[0].name);
    }

    private static bool validSeries(
        tmdbSeriesDetails series, DateOnly start, DateOnly end, int expectedGenreId)
    {
        return series != null && series.id > 0 && !series.adult &&
            validTitle(series.name) && validDate(series.firstAirDate, start, end) &&
            series.genres != null && series.genres.Count > 0 && (expectedGenreId == 0 || series.genres[0].id == expectedGenreId) &&
            !string.IsNullOrWhiteSpace(series.genres[0].name);
    }

    private static bool validTitle(string? title)
    {
        return !string.IsNullOrWhiteSpace(title);
    }

    private static bool validRuntime(int? minutes)
    {
        return minutes.HasValue && minutes.Value >= 1 && minutes.Value <= 1439;
    }

    private static bool validDate(string? date, DateOnly minimumDate, DateOnly maximumDate)
    {
        bool parsed = DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out DateOnly parsedDate);
        return parsed && parsedDate >= minimumDate && parsedDate <= maximumDate;
    }
}
