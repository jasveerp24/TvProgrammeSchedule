using System.Globalization;
using TvProgrammeSchedule.Core.Api;

namespace TvProgrammeSchedule.Core.Services;

public class TmdbFullSelectionOptions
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
    public List<int> seasonNumbers { get; set; } = new();   // empty = from the first season onwards; [1, 3] = only those seasons
    public List<int> episodeNumbers { get; set; } = new();  // empty = any episodes; set by a pick with one season
    public List<SeriesPick> seriesPicks { get; set; } = new();   // set = these series replace the series search
    public List<MoviePick> moviePicks { get; set; } = new();     // set = these groups replace the movie search

    // Step 9: the genres ticked in the form (any of them; empty = the balanced genre mix),
    // the description's filters, and TMDB IDs already in the database (fix A1).
    public List<int> movieGenreIds { get; set; } = new();
    public List<int> seriesGenreIds { get; set; } = new();
    public TmdbDiscoveryFilters filters { get; set; } = new();
    public TmdbDiscoveryFilters? seriesFilters { get; set; }   // null = series use filters too

    internal TmdbDiscoveryFilters seriesFilterSet
    {
        get
        {
            if (seriesFilters != null) return seriesFilters;
            return filters;
        }
    }
    public HashSet<int> existingMovieIds { get; set; } = new();
    public HashSet<int> existingSeriesIds { get; set; } = new();
}

// Generates a balanced candidate catalogue without changing SQL Server.
public class TmdbFullCatalogueSelectionService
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

    private sealed class GenreCursor
    {
        public string name { get; }
        public int genreId { get; }
        public TmdbDiscoveryFilters? filters { get; init; }   // set when several languages are searched one by one
        public int nextPage { get; set; } = 1;
        public int lastPage { get; set; } = 500;

        public GenreCursor(string name, int genreId)
        {
            this.name = name;
            this.genreId = genreId;
        }
    }

    // One cursor per genre and language, so several languages share the quota like several genres do.
    private static List<GenreCursor> splitByLanguage(List<GenreCursor> cursors, TmdbDiscoveryFilters filters)
    {
        List<TmdbDiscoveryFilters> parts = filters.byLanguage();
        if (parts.Count <= 1)
        {
            return cursors;
        }
        List<GenreCursor> split = new List<GenreCursor>();
        foreach (GenreCursor cursor in cursors)
        {
            foreach (TmdbDiscoveryFilters part in parts)
            {
                split.Add(new GenreCursor(cursor.name + " (" + part.language + ")", cursor.genreId) { filters = part });
            }
        }
        return split;
    }

    public TmdbFullCatalogueSelectionService(TmdbApiClient apiClient)
    {
        if (apiClient == null)
        {
            throw new ArgumentNullException(nameof(apiClient));
        }

        this.apiClient = apiClient;
    }

    public async Task<TmdbDatasetPreview> buildFullPreviewAsync(
        TmdbFullSelectionOptions options, Action<string>? reportProgress = null,
        CancellationToken cancellationToken = default)
    {
        validateOptions(options);
        TmdbDatasetPreview preview = new();
        List<(DateOnly startDate, DateOnly endDate)> periods = getDatePeriods(options);
        bool picked = options.seriesPicks.Count > 0;
        bool moviesPicked = options.moviePicks.Count > 0;
        if (options.filters.hasMatch || moviesPicked || (options.seriesFilterSet.hasMatch && !picked))
        {
            periods = new() { (options.minimumDate, options.maximumDate) };
            if (options.movieTarget > 0) await apiClient.resolveMatchAsync(options.filters, "movie", options.movieGenreIds, cancellationToken);
            if (options.seriesTarget > 0 && !picked) await apiClient.resolveMatchAsync(options.seriesFilterSet, "tv", options.seriesGenreIds, cancellationToken);
        }

        Task<List<TmdbGenre>> movieGenresTask = apiClient.getMovieGenresAsync(cancellationToken);
        Task<List<TmdbGenre>> seriesGenresTask = apiClient.getSeriesGenresAsync(cancellationToken);
        await Task.WhenAll(movieGenresTask, seriesGenresTask);
        List<TmdbGenre> movieGenres = await movieGenresTask;
        List<TmdbGenre> seriesGenres = await seriesGenresTask;

        if (moviesPicked)
        {
            await selectPickedMoviesAsync(preview, options, movieGenres, reportProgress, cancellationToken);
        }
        else
        {
            await selectMoviesAsync(preview, options, periods, movieGenres, reportProgress, cancellationToken);
        }
        if (picked)
        {
            await selectPickedSeriesAsync(preview, options, reportProgress, cancellationToken);
        }
        else if (options.seriesTarget > 0)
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

    public static void validateOptions(TmdbFullSelectionOptions options)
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
                $"Dates must be ordered and within {TmdbDateLimits.firstDate.Year}-{TmdbDateLimits.lastDate.Year}.");
        }

        // A target of 0 skips movies or series (fix A2), but not both.
        if (options.moviePicks.Count > 0 && options.moviePicks.Sum(pick => pick.movieCount) != options.movieTarget)
        {
            throw new ArgumentException("The movie picks must add up to the number of movies.");
        }

        bool episodesFit;
        if (options.seriesTarget == 0)
        {
            episodesFit = options.episodeTarget == 0;
        }
        else if (options.seriesPicks.Count > 0)
        {
            // Picks have their own counts, so episodes need not split evenly.
            episodesFit = options.seriesPicks.Count == options.seriesTarget &&
                options.seriesPicks.Sum(pick => pick.episodeCount) == options.episodeTarget &&
                options.seriesPicks.All(pick => pick.episodeCount >= 1 && pick.episodeCount <= options.maximumEpisodesPerSeries);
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

        if (options.movieGenreIds == null || options.seriesGenreIds == null ||
            options.movieGenreIds.Any(id => id <= 0) || options.seriesGenreIds.Any(id => id <= 0) || options.filters == null ||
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
        TmdbDatasetPreview preview, TmdbFullSelectionOptions options,
        List<(DateOnly startDate, DateOnly endDate)> periods,
        List<TmdbGenre> genres, Action<string>? reportProgress,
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
            List<GenreCursor> cursors;
            if (options.filters.hasMatch && options.movieGenreIds.Count == 0)
            {
                cursors = new() { new GenreCursor("Matching movies", 0) };
            }
            else
            {
                                // cursors = createCursors(genres, movieCategories, periodIndex * 3, options.movieGenreIds);
                cursors = createCursors(genres, movieCategories, periodIndex * 3, options.movieGenreIds.Take(1).ToList());
            }
            cursors = splitByLanguage(cursors, options.filters);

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
            foreach (GenreCursor cursor in cursors)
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
        TmdbDatasetPreview preview, (DateOnly startDate, DateOnly endDate) period,
        GenreCursor cursor, int requested, int maximumPage, TmdbDiscoveryFilters filters,
        HashSet<int> inspectedIds, HashSet<int> selectedIds,
        CancellationToken cancellationToken)
    {
        int added = 0;
        bool namedMovie = TmdbMatchCriteria.namedTitle(cursor.filters ?? filters);
        while (added < requested && cursor.nextPage <= maximumPage && cursor.nextPage <= cursor.lastPage)
        {
            cancellationToken.ThrowIfCancellationRequested();
            TmdbDiscoveryPage<TmdbMovieSummary> response = await apiClient.discoverMoviesAsync(
                period.startDate, period.endDate, cursor.nextPage, cursor.genreId, cancellationToken,
                cursor.filters ?? filters);
            cursor.nextPage++;
            cursor.lastPage = Math.Max(0, Math.Min(500, response.totalPages));

            List<TmdbMovieSummary> candidates = response.results ?? new List<TmdbMovieSummary>();
            int candidateIndex = 0;
            while (candidateIndex < candidates.Count && added < requested)
            {
                List<int> candidateIds = new();
                int batchSize = Math.Min(4, requested - added);
                while (candidateIndex < candidates.Count && candidateIds.Count < batchSize)
                {
                    TmdbMovieSummary candidate = candidates[candidateIndex++];
                    if (candidate.id <= 0 || candidate.genreIds == null || candidate.genreIds.Count == 0 ||
                        !TmdbMatchCriteria.genreFits(candidate.genreIds, TmdbApiClient.genreList(cursor.genreId), namedMovie) ||
                        !validDate(candidate.releaseDate, period.startDate, period.endDate) ||
                        selectedIds.Contains(candidate.id) || !inspectedIds.Add(candidate.id))
                    {
                        continue;
                    }
                    candidateIds.Add(candidate.id);
                }

                TmdbMovieDetails[] details = await TmdbRequestBatch.fetchAsync(candidateIds,
                    id => apiClient.getMovieDetailsAsync(id, cancellationToken), true, cancellationToken);
                // Commit selection decisions in discovery order, not completion order.
                for (int index = 0; index < details.Length; index++)
                {
                    TmdbMovieDetails movie = details[index];
                    if (movie.id != candidateIds[index] ||
                        !validMovie(movie, period.startDate, period.endDate, cursor.genreId, namedMovie) ||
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
        TmdbDatasetPreview preview, TmdbFullSelectionOptions options,
        List<(DateOnly startDate, DateOnly endDate)> periods,
        List<TmdbGenre> genres, Action<string>? reportProgress,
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
            List<GenreCursor> cursors;
            if (options.seriesFilterSet.hasMatch && options.seriesGenreIds.Count == 0)
            {
                cursors = new() { new GenreCursor("Matching series", 0) };
            }
            else
            {
                cursors = createCursors(genres, seriesCategories, periodIndex * 2, options.seriesGenreIds);
            }
            cursors = splitByLanguage(cursors, options.seriesFilterSet);

            for (int genreIndex = 0; genreIndex < cursors.Count; genreIndex++)
            {
                int categoryTarget = getQuota(periodTarget, cursors.Count, genreIndex);
                int categorySelected = await collectSeriesAsync(
                    preview, options, period, cursors[genreIndex], categoryTarget,
                    options.firstPassPagesPerGenre, episodesPerSeries,
                    inspectedIds, selectedIds, selectedEpisodeIds, cancellationToken);
                periodSelected += categorySelected;
            }

            foreach (GenreCursor cursor in cursors)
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

    // Each movie group is searched with its own match; movies chosen by an earlier group are skipped.
    private async Task selectPickedMoviesAsync(
        TmdbDatasetPreview preview, TmdbFullSelectionOptions options, List<TmdbGenre> genres,
        Action<string>? reportProgress, CancellationToken cancellationToken)
    {
        foreach (MoviePick pick in options.moviePicks)
        {
            TmdbFullSelectionOptions pickOptions = new TmdbFullSelectionOptions
            {
                minimumDate = options.minimumDate,
                maximumDate = options.maximumDate,
                movieTarget = pick.movieCount,
                firstPassPagesPerGenre = options.firstPassPagesPerGenre,
                maximumPagesPerGenre = options.maximumPagesPerGenre,
                movieGenreIds = options.movieGenreIds,
                filters = new TmdbDiscoveryFilters
                {
                    minimumRating = options.filters.minimumRating,
                    minimumVotes = options.filters.minimumVotes,
                    language = options.filters.language,
                    matchKind = pick.matchKind,
                    matchText = pick.matchText
                },
                existingMovieIds = new HashSet<int>(options.existingMovieIds.Concat(preview.movies.Select(movie => movie.id)))
            };
            try
            {
                await selectMoviesAsync(preview, pickOptions,
                    new() { (options.minimumDate, options.maximumDate) }, genres, reportProgress, cancellationToken);
            }
            catch (InvalidDataException exception)
            {
                throw new InvalidDataException($"Movies for {pick.matchKind} '{pick.matchText}': {exception.Message}", exception);
            }
        }
    }

    // Each pick is searched by its own title, with its own seasons, episodes and count.
    private async Task selectPickedSeriesAsync(
        TmdbDatasetPreview preview, TmdbFullSelectionOptions options,
        Action<string>? reportProgress, CancellationToken cancellationToken)
    {
        HashSet<int> inspectedIds = new(options.existingSeriesIds);
        HashSet<int> selectedIds = new();
        HashSet<int> selectedEpisodeIds = new();
        TmdbDiscoveryFilters shared = options.seriesFilterSet;
        foreach (SeriesPick pick in options.seriesPicks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            TmdbDiscoveryFilters filters = new TmdbDiscoveryFilters
            {
                minimumRating = shared.minimumRating,
                minimumVotes = shared.minimumVotes,
                language = shared.language,
                matchKind = "title",
                matchText = pick.title
            };
            TmdbFullSelectionOptions pickOptions = new TmdbFullSelectionOptions
            {
                minimumDate = options.minimumDate,
                maximumDate = options.maximumDate,
                maximumSeasonsPerSeries = options.maximumSeasonsPerSeries,
                seasonNumbers = pick.seasonNumbers,
                episodeNumbers = pick.episodeNumbers,
                seriesFilters = filters
            };
            // Genre 0: a named series counts whatever its genre.
            GenreCursor cursor = new GenreCursor(pick.title, 0) { filters = filters };
            int added = await collectSeriesAsync(preview, pickOptions,
                (options.minimumDate, options.maximumDate), cursor, 1, options.maximumPagesPerGenre,
                pick.episodeCount, inspectedIds, selectedIds, selectedEpisodeIds, cancellationToken);
            if (added == 0)
            {
                string hint = "";
                if (pick.episodeNumbers.Count > 0 || pick.seasonNumbers.Count > 0)
                {
                    // TMDB's Demon Slayer season 2 is the 7-episode Mugen Train arc, so 'season 2 episode 10' is not there.
                    hint = " TMDB may number the seasons differently; check the series' seasons on TMDB.";
                }
                throw new InvalidDataException(
                    $"No series named '{pick.title}' had {describePick(pick)} aired in " +
                    $"{options.minimumDate:yyyy}-{options.maximumDate:yyyy} that is not already in the catalogue." + hint +
                    " No manifest was saved.");
            }
            reportProgress?.Invoke($"Series {preview.series.Count}/{options.seriesTarget}: {pick.title}, {describePick(pick)}.");
        }
    }

    public static string describePick(SeriesPick pick)
    {
        string text = pick.episodeCount + " episode";
        if (pick.episodeCount != 1) text += "s";
        if (pick.episodeNumbers.Count > 0)
        {
            text = "episode";
            if (pick.episodeNumbers.Count > 1) text += "s";
            text += " " + string.Join(", ", pick.episodeNumbers);
        }
        if (pick.seasonNumbers.Count == 1) text += " of season " + pick.seasonNumbers[0];
        else if (pick.seasonNumbers.Count > 1) text += " of seasons " + string.Join(", ", pick.seasonNumbers);
        return text;
    }

    private async Task<int> collectSeriesAsync(
        TmdbDatasetPreview preview, TmdbFullSelectionOptions options,
        (DateOnly startDate, DateOnly endDate) period, GenreCursor cursor,
        int requested, int maximumPage, int episodesPerSeries,
        HashSet<int> inspectedIds, HashSet<int> selectedIds,
        HashSet<int> selectedEpisodeIds, CancellationToken cancellationToken)
    {
        int added = 0;
        DateOnly firstAired = period.startDate;
        DateOnly lastAired = period.endDate;
        bool named = TmdbMatchCriteria.namedTitle(cursor.filters ?? options.seriesFilterSet);
        if (named)
        {
            firstAired = DateOnly.MinValue;
            lastAired = DateOnly.MaxValue;
        }
        while (added < requested && cursor.nextPage <= maximumPage && cursor.nextPage <= cursor.lastPage)
        {
            cancellationToken.ThrowIfCancellationRequested();
            TmdbDiscoveryPage<TmdbSeriesSummary> response = await apiClient.discoverSeriesAsync(
                period.startDate, period.endDate, cursor.nextPage, cursor.genreId, cancellationToken,
                cursor.filters ?? options.seriesFilterSet);
            cursor.nextPage++;
            cursor.lastPage = Math.Max(0, Math.Min(500, response.totalPages));

            foreach (TmdbSeriesSummary candidate in response.results ?? new List<TmdbSeriesSummary>())
            {
                if (added >= requested)
                {
                    break;
                }

                if (candidate.id <= 0 || candidate.genreIds == null || candidate.genreIds.Count == 0 ||
                    !TmdbMatchCriteria.genreFits(candidate.genreIds, TmdbApiClient.genreList(cursor.genreId), named) ||
                    !validDate(candidate.firstAirDate, firstAired, lastAired) ||
                    selectedIds.Contains(candidate.id) || !inspectedIds.Add(candidate.id))
                {
                    continue;
                }

                TmdbSeriesDetails series = await apiClient.getSeriesDetailsAsync(candidate.id, cancellationToken);
                if (!validSeries(series, firstAired, lastAired, cursor.genreId, named))
                {
                    continue;
                }

                List<TmdbEpisode> episodes = await findEligibleEpisodesAsync(
                    series, options, episodesPerSeries, selectedEpisodeIds, cancellationToken);
                if (episodes.Count < episodesPerSeries)
                {
                    continue;
                }

                preview.series.Add(new TmdbSeriesPreview { series = series, episodes = episodes });
                selectedIds.Add(series.id);
                foreach (TmdbEpisode episode in episodes)
                {
                    selectedEpisodeIds.Add(episode.id);
                }

                added++;
            }
        }

        return added;
    }

    private async Task<List<TmdbEpisode>> findEligibleEpisodesAsync(
        TmdbSeriesDetails series, TmdbFullSelectionOptions options,
        int episodeTarget, HashSet<int> alreadySelectedIds,
        CancellationToken cancellationToken)
    {
        List<TmdbEpisode> episodes = new();
        HashSet<int> inspectedEpisodeIds = new();
        int seasonsInspected = 0;
        // A named series is a single show, so every season may be read to reach the years asked for
        // (TMDB gives no start date for most of One Piece's older seasons).
        int seasonLimit = options.maximumSeasonsPerSeries;
        if (TmdbMatchCriteria.namedTitle(options.seriesFilterSet))
        {
            seasonLimit = int.MaxValue;
        }

        List<TmdbSeasonSummary> allSeasons = (series.seasons ?? new List<TmdbSeasonSummary>())
            .Where(item => item.seasonNumber > 0 && item.episodeCount > 0)
            .OrderBy(item => item.seasonNumber).ToList();
        foreach (TmdbSeasonSummary season in allSeasons
            .Where(item => (options.seasonNumbers.Count == 0 || options.seasonNumbers.Contains(item.seasonNumber)) &&
                seasonMayAirInRange(item, allSeasons, options)))
        {
            if (episodes.Count >= episodeTarget || seasonsInspected >= seasonLimit)
            {
                break;
            }

            cancellationToken.ThrowIfCancellationRequested();
            seasonsInspected++;
            TmdbSeasonDetails details = await apiClient.getSeasonDetailsAsync(
                series.id, season.seasonNumber, cancellationToken);

            foreach (TmdbEpisode episode in (details.episodes ?? new List<TmdbEpisode>())
                .OrderBy(item => item.episodeNumber))
            {
                if (episodes.Count >= episodeTarget)
                {
                    break;
                }

                if (episode.id <= 0 || episode.seasonNumber != season.seasonNumber || episode.episodeNumber <= 0 ||
                    (options.episodeNumbers.Count > 0 && !options.episodeNumbers.Contains(episode.episodeNumber)) ||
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

    // A long-running series (One Piece began in 1999) has many seasons before the years asked for;
    // a season is skipped when it started after the range, or the next season started before it.
    private static bool seasonMayAirInRange(TmdbSeasonSummary season, List<TmdbSeasonSummary> ordered, TmdbFullSelectionOptions options)
    {
        if (tryParseDate(season.airDate, out DateOnly start) && start > options.maximumDate)
        {
            return false;
        }
        int index = ordered.IndexOf(season);
        if (index + 1 < ordered.Count && tryParseDate(ordered[index + 1].airDate, out DateOnly nextStart) &&
            nextStart < options.minimumDate)
        {
            return false;
        }
        return true;
    }

    private static bool tryParseDate(string? date, out DateOnly parsed)
    {
        return DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed);
    }

    private static List<GenreCursor> createCursors(
        List<TmdbGenre> availableGenres, string[] desiredNames, int offset, List<int> chosenGenreIds)
    {
        List<GenreCursor> cursors = new();
        // Ticked genres share the quota; the starting genre rotates with the period, like the mix below.
        for (int index = 0; index < chosenGenreIds.Count; index++)
        {
            int genreId = chosenGenreIds[(index + offset) % chosenGenreIds.Count];
            TmdbGenre? chosen = availableGenres.Find(item => item.id == genreId);
            if (chosen == null)
            {
                throw new InvalidDataException($"TMDB does not list genre {genreId}.");
            }
            cursors.Add(new GenreCursor(chosen.name ?? string.Empty, chosen.id));
        }
        if (cursors.Count > 0)
        {
            return cursors;
        }

        for (int index = 0; index < desiredNames.Length; index++)
        {
            string name = desiredNames[(index + offset) % desiredNames.Length];
            TmdbGenre? genre = availableGenres.Find(item =>
                string.Equals(item.name, name, StringComparison.OrdinalIgnoreCase));

            if (genre != null && genre.id > 0)
            {
                cursors.Add(new GenreCursor(name, genre.id));
            }
        }

        if (cursors.Count == 0)
        {
            throw new InvalidDataException("TMDB did not provide any of the configured selection genres.");
        }

        return cursors;
    }

    private static List<(DateOnly startDate, DateOnly endDate)> getDatePeriods(TmdbFullSelectionOptions options)
    {
        (DateOnly startDate, DateOnly endDate)[] fixedPeriods =
        {
            (TmdbDateLimits.firstDate, new DateOnly(2018, 12, 31)),
            (new DateOnly(2019, 1, 1), new DateOnly(2022, 12, 31)),
            // shortcut: the last band grows each year; split it if it gets too wide.
            (new DateOnly(2023, 1, 1), TmdbDateLimits.lastDate)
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
        TmdbMovieDetails movie, DateOnly start, DateOnly end, int expectedGenreId, bool anyGenre)
    {
        return movie != null && movie.id > 0 && !movie.adult &&
            validTitle(movie.title) && validRuntime(movie.runtime) &&
            validDate(movie.releaseDate, start, end) &&
            movie.genres != null && movie.genres.Count > 0 &&
            TmdbMatchCriteria.genreFits(movie.genres.Select(genre => genre.id).ToList(), TmdbApiClient.genreList(expectedGenreId), anyGenre) &&
            !string.IsNullOrWhiteSpace(movie.genres[0].name);
    }

    private static bool validSeries(
        TmdbSeriesDetails series, DateOnly start, DateOnly end, int expectedGenreId, bool anyGenre)
    {
        return series != null && series.id > 0 && !series.adult &&
            validTitle(series.name) && validDate(series.firstAirDate, start, end) &&
            series.genres != null && series.genres.Count > 0 &&
            TmdbMatchCriteria.genreFits(series.genres.Select(genre => genre.id).ToList(), TmdbApiClient.genreList(expectedGenreId), anyGenre) &&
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
