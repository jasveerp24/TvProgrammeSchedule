using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Core.Services;

// What an install would do: which titles are missing and whether the dataset is already installed.
public class TmdbSeedPlan
{
    // True when this dataset version was already installed.
    public bool alreadyInstalled { get; init; }

    // How many movies are missing.
    public int missingMovies { get; init; }

    // How many series are missing.
    public int missingSeries { get; init; }

    // How many episodes are missing.
    public int missingEpisodes { get; init; }

    // A manifest that lists only the missing titles.
    internal TmdbDatasetManifest missingManifest { get; init; } = new();
}

// The outcome of an install.
public class TmdbSeedResult
{
    // True when nothing was done because the dataset was already installed.
    public bool alreadyInstalled { get; init; }
    
    // The numbers of titles that were added.
    public TmdbImportResult imported { get; init; } = new();
}

// Coordinates fixed-ID retrieval and records completion in the same SQL transaction as the import.
public class TmdbCatalogueSetupService
{
    // The database options used to open a new context.
    private readonly DbContextOptions<TvScheduleContext> databaseOptions;

    // Creates the service. Throws an exception when no database options are given.
    public TmdbCatalogueSetupService(DbContextOptions<TvScheduleContext> databaseOptions)
    {
        ArgumentNullException.ThrowIfNull(databaseOptions);
        this.databaseOptions = databaseOptions;
    }

    // Works out what is missing for a manifest, without changing anything.
    public async Task<TmdbSeedPlan> getPlanAsync(TmdbDatasetManifest manifest,
        CancellationToken cancellationToken = default)
    {
        TmdbDatasetManifestService.validateManifest(manifest);
        await using TvScheduleContext database = new TvScheduleContext(databaseOptions);
        return await buildPlanAsync(database, manifest, cancellationToken);
    }

    // Installs the missing titles of a manifest and records the dataset version, all in one transaction. Does nothing
    // when it is already installed.
    public async Task<TmdbSeedResult> installAsync(TmdbDatasetManifest manifest,
        Func<TmdbDatasetManifest, CancellationToken, Task<TmdbDatasetPreview>> retrieveMissingAsync,
        IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(retrieveMissingAsync);
        TmdbDatasetManifestService.validateManifest(manifest);
        string originalHash = calculateHash(manifest);
        TmdbSeedPlan initialPlan = await getPlanAsync(manifest, cancellationToken);
        if (initialPlan.alreadyInstalled)
        {
            return new TmdbSeedResult { alreadyInstalled = true };
        }

        TmdbDatasetPreview preview = new();
        if (hasMissingProgrammes(initialPlan))
        {
            progress?.Report("Retrieving missing catalogue records from TMDB.");
            preview = await retrieveMissingAsync(initialPlan.missingManifest, cancellationToken);
            validatePreviewIdentities(preview, initialPlan.missingManifest);
        }

        DateOnly minimumDate = DateOnly.ParseExact(manifest.minimumDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        DateOnly maximumDate = DateOnly.ParseExact(manifest.maximumDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        TmdbCatalogueImportService.validateVersionedPreview(preview, minimumDate, maximumDate);
        if (originalHash != calculateHash(manifest))
        {
            throw new InvalidOperationException("The manifest changed during setup. Retry with the approved file.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        progress?.Report("Checking the database again before saving.");
        await using TvScheduleContext database = new TvScheduleContext(databaseOptions);
        IDbContextTransaction? transaction = null;
        try
        {
            // Keep the final check and writes together; network requests happen before the transaction.
            if (database.Database.IsRelational())
            {
                transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            }

            TmdbSeedPlan finalPlan = await buildPlanAsync(database, manifest, cancellationToken);
            if (finalPlan.alreadyInstalled)
            {
                return new TmdbSeedResult { alreadyInstalled = true };
            }
            if (calculateHash(initialPlan.missingManifest) != calculateHash(finalPlan.missingManifest))
            {
                throw new InvalidOperationException("The catalogue changed during retrieval. Run setup again.");
            }

            TmdbImportResult imported = new();
            if (hasMissingProgrammes(finalPlan))
            {
                imported = await TmdbCatalogueImportService.insertPreviewAsync(
                    database, preview, minimumDate, maximumDate, cancellationToken);
                if (imported.importedMovies != finalPlan.missingMovies ||
                    imported.importedSeries != finalPlan.missingSeries ||
                    imported.importedEpisodes != finalPlan.missingEpisodes)
                {
                    throw new InvalidOperationException("Not every missing manifest record could be inserted. Import cancelled.");
                }
            }

            database.seedHistoryRecords.Add(new SeedHistory
            {
                datasetVersion = manifest.datasetVersion.ToLowerInvariant(),
                manifestHash = originalHash,
                completedAtUtc = DateTime.UtcNow,
                movieCount = manifest.movieIds.Count,
                seriesCount = manifest.series.Count,
                episodeCount = manifest.series.Sum(series => series.episodes.Count),
                addedMovies = imported.importedMovies,
                addedSeries = imported.importedSeries,
                addedEpisodes = imported.importedEpisodes
            });

            progress?.Report("Saving catalogue and dataset history.");
            await database.SaveChangesAsync(cancellationToken);
            if (transaction != null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
            return new TmdbSeedResult { imported = imported };
        }
        catch
        {
            if (transaction != null)
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }
            throw;
        }
        finally
        {
            if (transaction != null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    // Returns true when any movies or episodes are missing.
    private static bool hasMissingProgrammes(TmdbSeedPlan plan)
    {
        return plan.missingMovies > 0 || plan.missingEpisodes > 0;
    }

    // Compares the manifest with the database and counts the movies, series and episodes that are missing.
    private static async Task<TmdbSeedPlan> buildPlanAsync(TvScheduleContext database,
        TmdbDatasetManifest manifest, CancellationToken cancellationToken)
    {
        string version = manifest.datasetVersion.ToLowerInvariant();
        SeedHistory? history = await database.seedHistoryRecords.AsNoTracking()
            .SingleOrDefaultAsync(record => record.datasetVersion == version, cancellationToken);
        if (history != null)
        {
            if (!string.Equals(history.manifestHash, calculateHash(manifest), StringComparison.Ordinal))
            {
                throw new InvalidOperationException("This dataset version is already recorded with different IDs or dates. Use a new version.");
            }
            return new TmdbSeedPlan { alreadyInstalled = true };
        }

        Dictionary<int, int> seriesIds = await database.SeriesList.AsNoTracking()
            .Where(series => series.ExternalSource == "tmdb" && series.ExternalId.HasValue)
            .ToDictionaryAsync(series => series.ExternalId!.Value, series => series.SeriesId, cancellationToken);
        HashSet<int> movieIds = (await database.Programmes.AsNoTracking()
            .Where(programme => programme.ExternalSource == "tmdb" && programme.ExternalId.HasValue && programme.SeriesId == null)
            .Select(programme => programme.ExternalId!.Value).ToListAsync(cancellationToken)).ToHashSet();
        var episodeRows = await database.Programmes.AsNoTracking()
            .Where(programme => programme.SeriesId.HasValue)
            .Select(programme => new
            {
                programme.ExternalSource, programme.ExternalId, programme.SeriesId,
                programme.SeasonNumber, programme.EpisodeNumber
            }).ToListAsync(cancellationToken);
        var episodesById = episodeRows.Where(row => row.ExternalSource == "tmdb" && row.ExternalId.HasValue)
            .ToDictionary(row => row.ExternalId!.Value);
        var occupiedPositions = episodeRows.Where(row => row.SeasonNumber.HasValue && row.EpisodeNumber.HasValue)
            .Select(row => (row.SeriesId!.Value, row.SeasonNumber!.Value, row.EpisodeNumber!.Value)).ToHashSet();

        TmdbDatasetManifest missing = new()
        {
            datasetVersion = manifest.datasetVersion,
            minimumDate = manifest.minimumDate,
            maximumDate = manifest.maximumDate,
            movieIds = manifest.movieIds.Where(id => !movieIds.Contains(id)).ToList()
        };
        int missingSeriesCount = 0;
        foreach (TmdbManifestSeries selected in manifest.series)
        {
            bool seriesExists = seriesIds.TryGetValue(selected.seriesId, out int localSeriesId);
            TmdbManifestSeries missingSeries = new() { seriesId = selected.seriesId };
            foreach (TmdbManifestEpisode episode in selected.episodes)
            {
                if (episodesById.TryGetValue(episode.episodeId, out var existing))
                {
                    if (!seriesExists || existing.SeriesId != localSeriesId ||
                        existing.SeasonNumber != episode.seasonNumber || existing.EpisodeNumber != episode.episodeNumber)
                    {
                        throw new InvalidOperationException($"TMDB episode {episode.episodeId} has a conflicting local series or episode position.");
                    }
                    continue;
                }
                if (seriesExists && occupiedPositions.Contains((localSeriesId, episode.seasonNumber, episode.episodeNumber)))
                {
                    throw new InvalidOperationException($"An existing programme occupies the selected episode position in TMDB series {selected.seriesId}. No records will be overwritten.");
                }
                missingSeries.episodes.Add(new TmdbManifestEpisode
                {
                    episodeId = episode.episodeId,
                    seasonNumber = episode.seasonNumber,
                    episodeNumber = episode.episodeNumber
                });
            }
            if (missingSeries.episodes.Count > 0)
            {
                missing.series.Add(missingSeries);
                if (!seriesExists)
                {
                    missingSeriesCount++;
                }
            }
        }
        return new TmdbSeedPlan
        {
            missingManifest = missing,
            missingMovies = missing.movieIds.Count,
            missingSeries = missingSeriesCount,
            missingEpisodes = missing.series.Sum(series => series.episodes.Count)
        };
    }

    // Throws an exception when the downloaded preview does not match the titles that were missing.
    private static void validatePreviewIdentities(TmdbDatasetPreview preview, TmdbDatasetManifest missing)
    {
        ArgumentNullException.ThrowIfNull(preview);
        TmdbDatasetManifest received = new()
        {
            datasetVersion = missing.datasetVersion,
            minimumDate = missing.minimumDate,
            maximumDate = missing.maximumDate,
            movieIds = preview.movies.Select(movie => movie.id).ToList(),
            series = preview.series.Select(selected => new TmdbManifestSeries
            {
                seriesId = selected.series.id,
                episodes = selected.episodes.Select(episode => new TmdbManifestEpisode
                {
                    episodeId = episode.id,
                    seasonNumber = episode.seasonNumber,
                    episodeNumber = episode.episodeNumber
                }).ToList()
            }).ToList()
        };
        TmdbDatasetManifestService.validateManifest(received);
        if (calculateHash(received) != calculateHash(missing))
        {
            throw new InvalidDataException("The retrieved records do not exactly match the missing manifest identities.");
        }
    }

    // Stable fingerprint of identities and date bounds, independent of JSON formatting or list order.
    private static string calculateHash(TmdbDatasetManifest manifest)
    {
        var canonical = new
        {
            datasetVersion = manifest.datasetVersion.ToLowerInvariant(),
            manifest.minimumDate,
            manifest.maximumDate,
            movieIds = manifest.movieIds.OrderBy(id => id).ToArray(),
            series = manifest.series.OrderBy(series => series.seriesId).Select(series => new
            {
                series.seriesId,
                episodes = series.episodes.OrderBy(episode => episode.episodeId).Select(episode => new
                {
                    episode.episodeId, episode.seasonNumber, episode.episodeNumber
                }).ToArray()
            }).ToArray()
        };
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(canonical)));
    }
}
