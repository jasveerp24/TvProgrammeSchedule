using System.Data;
using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using TvProgrammeSchedule.Core.Api;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Core.Services;

// The numbers reported after an artwork refresh.
public sealed class TmdbArtworkRefreshResult
{
    // How many movies got artwork.
    public int moviesUpdated { get; internal set; }

    // How many series got artwork.
    public int seriesUpdated { get; internal set; }

    // How many series had their genre filled in.
    public int seriesGenresUpdated { get; internal set; }

    // How many episodes got artwork.
    public int episodesUpdated { get; internal set; }

    // How many titles TMDB has no artwork for.
    public int unavailable { get; internal set; }

    // How many records were changed or removed while the refresh was running, and so were skipped.
    public int changedOrRemoved { get; internal set; }
}

// Downloads missing artwork paths from TMDB for titles that have none.
internal sealed class TmdbArtworkRefreshService
{
    // The database options used to open a new context.
    private readonly DbContextOptions<TvScheduleContext> options;
    
    // The TMDB client used to read artwork paths.
    private readonly TmdbApiClient apiClient;

    // Creates the service with the database options and the TMDB client.
    internal TmdbArtworkRefreshService(DbContextOptions<TvScheduleContext> options, TmdbApiClient apiClient)
    {
        this.options = options;
        this.apiClient = apiClient;
    }

    // Finds the titles with missing artwork, asks TMDB for their image paths and saves them. Reports progress as it
    // goes.
    internal async Task<TmdbArtworkRefreshResult> refreshAsync(Action requireAdmin,
        IProgress<string>? progress, CancellationToken cancellationToken)
    {
        requireAdmin();
        List<Programme> programmes;
        List<Series> series;
        await using (TvScheduleContext database = new TvScheduleContext(options))
        {
            programmes = (await database.Programmes.AsNoTracking().Include(item => item.Series)
                .Where(item => item.ExternalSource == "tmdb" && item.ExternalId > 0 &&
                    (item.imageSource == null || item.imageSource == "tmdb") && item.customImageId == null)
                .ToListAsync(cancellationToken))
                .Where(item => TmdbArtworkPaths.needsRefresh(item.imageSource, item.imagePath, item.customImageId)).ToList();
            series = (await database.SeriesList.AsNoTracking()
                .Where(item => item.ExternalSource == "tmdb" && item.ExternalId > 0 &&
                    (item.primaryGenreId == null || ((item.imageSource == null || item.imageSource == "tmdb") && item.customImageId == null)))
                .ToListAsync(cancellationToken))
                .Where(item => !item.primaryGenreId.HasValue || TmdbArtworkPaths.needsRefresh(item.imageSource, item.imagePath, item.customImageId)).ToList();
        }

        TmdbArtworkRefreshResult result = new TmdbArtworkRefreshResult();
        Dictionary<int, string> programmePaths = new Dictionary<int, string>();
        Dictionary<int, string> seriesPaths = new Dictionary<int, string>();
        Dictionary<int, string> seriesGenres = new Dictionary<int, string>();
        progress?.Report("Retrieving missing artwork references. No database writes yet.");

        foreach (Programme movie in programmes.Where(item => !item.SeriesId.HasValue))
        {
            requireAdmin();
            cancellationToken.ThrowIfCancellationRequested();
            TmdbMovieDetails? details = await fetchOrMissingAsync(() => apiClient.getMovieDetailsAsync(movie.ExternalId!.Value, cancellationToken));
            string? path = null;
            if (details != null && details.id == movie.ExternalId)
            {
                path = TmdbArtworkPaths.select(details.backdropPath, details.posterPath);
            }
            collect(programmePaths, movie.ProgrammeId, path, result);
        }

        List<Programme> episodes = programmes.Where(item => item.SeriesId.HasValue).ToList();
        List<Programme> eligibleEpisodes = episodes.Where(item => item.Series != null && item.Series.ExternalSource == "tmdb" &&
            item.Series.ExternalId.GetValueOrDefault() > 0 && item.SeasonNumber.GetValueOrDefault() > 0 &&
            item.EpisodeNumber.GetValueOrDefault() > 0).ToList();
        result.unavailable += episodes.Count - eligibleEpisodes.Count;
        Dictionary<int, string?> parentPaths = new Dictionary<int, string?>();
        Dictionary<int, string> parentGenres = new Dictionary<int, string>();
        foreach (int externalId in series.Select(item => item.ExternalId!.Value)
            .Concat(eligibleEpisodes.Select(item => item.Series!.ExternalId!.Value)).Distinct())
        {
            requireAdmin();
            cancellationToken.ThrowIfCancellationRequested();
            TmdbSeriesDetails? details = await fetchOrMissingAsync(() => apiClient.getSeriesDetailsAsync(externalId, cancellationToken));
            string? path = null;
            if (details != null && details.id == externalId)
            {
                path = TmdbArtworkPaths.select(details.backdropPath, details.posterPath);
                // The first usable genre becomes the series' primary genre.
                TmdbGenre? genre = details.genres?.FirstOrDefault(item =>
                    item.id > 0 && !string.IsNullOrWhiteSpace(item.name) && item.name.Trim().Length <= 100);
                if (genre != null)
                {
                    parentGenres[externalId] = genre.name!.Trim();
                }
            }
            parentPaths.Add(externalId, path);
        }
        foreach (Series parent in series)
        {
            if (TmdbArtworkPaths.needsRefresh(parent.imageSource, parent.imagePath, parent.customImageId))
            {
                collect(seriesPaths, parent.SeriesId, parentPaths[parent.ExternalId!.Value], result);
            }
            if (!parent.primaryGenreId.HasValue && parentGenres.TryGetValue(parent.ExternalId!.Value, out string? genreName))
            {
                seriesGenres[parent.SeriesId] = genreName;
            }
        }

        // Fetch each season once, and match both the episode ID and its position.
        foreach (var group in eligibleEpisodes.GroupBy(item => (parentId: item.Series!.ExternalId!.Value,
            season: item.SeasonNumber!.Value)))
        {
            requireAdmin();
            cancellationToken.ThrowIfCancellationRequested();
            TmdbSeasonDetails? season = await fetchOrMissingAsync(() => apiClient.getSeasonDetailsAsync(
                group.Key.parentId, group.Key.season, cancellationToken));
            foreach (Programme episode in group)
            {
                string? path = null;
                if (season != null && season.seasonNumber == group.Key.season && season.episodes != null)
                {
                    TmdbEpisode? details = season.episodes.FirstOrDefault(item => item.id == episode.ExternalId &&
                        item.seasonNumber == episode.SeasonNumber && item.episodeNumber == episode.EpisodeNumber);
                    if (details != null)
                    {
                        path = TmdbArtworkPaths.select(details.stillPath, parentPaths[group.Key.parentId]);
                    }
                }
                collect(programmePaths, episode.ProgrammeId, path, result);
            }
        }

        requireAdmin();
        cancellationToken.ThrowIfCancellationRequested();
        if (programmePaths.Count == 0 && seriesPaths.Count == 0 && seriesGenres.Count == 0)
        {
            return result;
        }
        progress?.Report("Saving artwork references and missing series genres.");
        await saveAsync(programmes, series, programmePaths, seriesPaths, seriesGenres, result, requireAdmin, cancellationToken);
        return result;
    }

    // Calls TMDB for one item. Returns null when TMDB reports that it does not exist (HTTP 404).
    private static async Task<T?> fetchOrMissingAsync<T>(Func<Task<T>> fetch) where T : class
    {
        try
        {
            return await fetch();
        }
        catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    // Records an artwork path for an ID, or counts the title as unavailable when there is none.
    private static void collect(Dictionary<int, string> paths, int id, string? path, TmdbArtworkRefreshResult result)
    {
        if (path == null)
        {
            result.unavailable++;
        }
        else
        {
            paths.Add(id, path);
        }
    }

    // Saves the artwork paths found, skipping any record that changed while the refresh was running.
    private async Task saveAsync(List<Programme> programmes, List<Series> series,
        Dictionary<int, string> programmePaths, Dictionary<int, string> seriesPaths, Dictionary<int, string> seriesGenres,
        TmdbArtworkRefreshResult result, Action requireAdmin, CancellationToken cancellationToken)
    {
        await using TvScheduleContext database = new TvScheduleContext(options);
        IDbContextTransaction? transaction = null;
        try
        {
            if (database.Database.IsRelational())
            {
                transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            }

            // Re-read under the transaction so a concurrent edit cannot lose custom artwork.
            Dictionary<int, Programme> currentProgrammes = await database.Programmes.Include(item => item.Series)
                .Where(item => item.ExternalSource == "tmdb" && item.ExternalId.HasValue)
                .ToDictionaryAsync(item => item.ProgrammeId, cancellationToken);
            Dictionary<int, Series> currentSeries = await database.SeriesList
                .Where(item => item.ExternalSource == "tmdb" && item.ExternalId.HasValue)
                .ToDictionaryAsync(item => item.SeriesId, cancellationToken);
            foreach (Programme original in programmes)
            {
                if (!programmePaths.TryGetValue(original.ProgrammeId, out string? path))
                {
                    continue;
                }
                if (!currentProgrammes.TryGetValue(original.ProgrammeId, out Programme? current) ||
                    current.ExternalId != original.ExternalId || current.SeriesId != original.SeriesId ||
                    current.SeasonNumber != original.SeasonNumber || current.EpisodeNumber != original.EpisodeNumber ||
                    current.Series?.ExternalId != original.Series?.ExternalId || current.Series?.ExternalSource != original.Series?.ExternalSource ||
                    current.imageSource != original.imageSource || current.imagePath != original.imagePath ||
                    current.customImageId != original.customImageId)
                {
                    result.changedOrRemoved++;
                    continue;
                }
                TmdbArtworkPaths.assign(current, path);
                if (current.SeriesId.HasValue)
                {
                    result.episodesUpdated++;
                }
                else
                {
                    result.moviesUpdated++;
                }
            }
            Dictionary<string, Genre> genresByName = (await database.Genres.ToListAsync(cancellationToken))
                .GroupBy(item => item.Name.Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
            foreach (Series original in series)
            {
                if (!currentSeries.TryGetValue(original.SeriesId, out Series? current) || current.ExternalId != original.ExternalId)
                {
                    result.changedOrRemoved++;
                    continue;
                }
                if (seriesPaths.TryGetValue(original.SeriesId, out string? path))
                {
                    bool artworkUnchanged = current.imageSource == original.imageSource &&
                        current.imagePath == original.imagePath && current.customImageId == original.customImageId;
                    if (artworkUnchanged)
                    {
                        TmdbArtworkPaths.assign(current, path);
                        result.seriesUpdated++;
                    }
                    else
                    {
                        result.changedOrRemoved++;
                    }
                }
                if (!current.primaryGenreId.HasValue && seriesGenres.TryGetValue(original.SeriesId, out string? genreName))
                {
                    if (!genresByName.TryGetValue(genreName, out Genre? genre))
                    {
                        genre = new Genre { Name = genreName, Description = "Imported from TMDB" };
                        database.Genres.Add(genre);
                        genresByName.Add(genreName, genre);
                    }
                    current.primaryGenre = genre;
                    result.seriesGenresUpdated++;
                }
            }
            requireAdmin();
            await database.SaveChangesAsync(cancellationToken);
            if (transaction != null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
        }
        finally
        {
            if (transaction != null)
            {
                await transaction.DisposeAsync();
            }
        }
    }
}
