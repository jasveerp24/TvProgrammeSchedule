using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Core.Services;

public class tmdbSeedPlan
{
    public bool alreadyInstalled { get; init; }
    public int missingMovies { get; init; }
    public int missingSeries { get; init; }
    public int missingEpisodes { get; init; }
    internal tmdbDatasetManifest missingManifest { get; init; } = new();
}

public class tmdbSeedResult
{
    public bool alreadyInstalled { get; init; }
    public tmdbImportResult imported { get; init; } = new();
}

// Coordinates fixed-ID retrieval and records completion in the same SQL transaction as the import.
public class tmdbCatalogueSetupService
{
    private readonly DbContextOptions<TvScheduleContext> databaseOptions;

    public tmdbCatalogueSetupService(DbContextOptions<TvScheduleContext> databaseOptions)
    {
        ArgumentNullException.ThrowIfNull(databaseOptions);
        this.databaseOptions = databaseOptions;
    }

    public async Task<tmdbSeedPlan> getPlanAsync(tmdbDatasetManifest manifest,
        CancellationToken cancellationToken = default)
    {
        tmdbDatasetManifestService.validateManifest(manifest);
        await using TvScheduleContext database = new TvScheduleContext(databaseOptions);
        return await buildPlanAsync(database, manifest, cancellationToken);
    }

    public async Task<tmdbSeedResult> installAsync(tmdbDatasetManifest manifest,
        Func<tmdbDatasetManifest, CancellationToken, Task<tmdbDatasetPreview>> retrieveMissingAsync,
        IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(retrieveMissingAsync);
        tmdbDatasetManifestService.validateManifest(manifest);
        string originalHash = calculateHash(manifest);
        tmdbSeedPlan initialPlan = await getPlanAsync(manifest, cancellationToken);
        if (initialPlan.alreadyInstalled)
        {
            return new tmdbSeedResult { alreadyInstalled = true };
        }

        tmdbDatasetPreview preview = new();
        if (hasMissingProgrammes(initialPlan))
        {
            progress?.Report("Retrieving missing catalogue records from TMDB.");
            preview = await retrieveMissingAsync(initialPlan.missingManifest, cancellationToken);
            validatePreviewIdentities(preview, initialPlan.missingManifest);
        }

        DateOnly minimumDate = DateOnly.ParseExact(manifest.minimumDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        DateOnly maximumDate = DateOnly.ParseExact(manifest.maximumDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        tmdbCatalogueImportService.validateVersionedPreview(preview, minimumDate, maximumDate);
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

            tmdbSeedPlan finalPlan = await buildPlanAsync(database, manifest, cancellationToken);
            if (finalPlan.alreadyInstalled)
            {
                return new tmdbSeedResult { alreadyInstalled = true };
            }
            if (calculateHash(initialPlan.missingManifest) != calculateHash(finalPlan.missingManifest))
            {
                throw new InvalidOperationException("The catalogue changed during retrieval. Run setup again.");
            }

            tmdbImportResult imported = new();
            if (hasMissingProgrammes(finalPlan))
            {
                imported = await tmdbCatalogueImportService.insertPreviewAsync(
                    database, preview, minimumDate, maximumDate, cancellationToken);
                if (imported.importedMovies != finalPlan.missingMovies ||
                    imported.importedSeries != finalPlan.missingSeries ||
                    imported.importedEpisodes != finalPlan.missingEpisodes)
                {
                    throw new InvalidOperationException("Not every missing manifest record could be inserted. Import cancelled.");
                }
            }

            database.seedHistoryRecords.Add(new seedHistory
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
            return new tmdbSeedResult { imported = imported };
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

    private static bool hasMissingProgrammes(tmdbSeedPlan plan)
    {
        return plan.missingMovies > 0 || plan.missingEpisodes > 0;
    }

    private static async Task<tmdbSeedPlan> buildPlanAsync(TvScheduleContext database,
        tmdbDatasetManifest manifest, CancellationToken cancellationToken)
    {
        string version = manifest.datasetVersion.ToLowerInvariant();
        seedHistory? history = await database.seedHistoryRecords.AsNoTracking()
            .SingleOrDefaultAsync(record => record.datasetVersion == version, cancellationToken);
        if (history != null)
        {
            if (!string.Equals(history.manifestHash, calculateHash(manifest), StringComparison.Ordinal))
            {
                throw new InvalidOperationException("This dataset version is already recorded with different IDs or dates. Use a new version.");
            }
            return new tmdbSeedPlan { alreadyInstalled = true };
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

        tmdbDatasetManifest missing = new()
        {
            datasetVersion = manifest.datasetVersion,
            minimumDate = manifest.minimumDate,
            maximumDate = manifest.maximumDate,
            movieIds = manifest.movieIds.Where(id => !movieIds.Contains(id)).ToList()
        };
        int missingSeriesCount = 0;
        foreach (tmdbManifestSeries selected in manifest.series)
        {
            bool seriesExists = seriesIds.TryGetValue(selected.seriesId, out int localSeriesId);
            tmdbManifestSeries missingSeries = new() { seriesId = selected.seriesId };
            foreach (tmdbManifestEpisode episode in selected.episodes)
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
                missingSeries.episodes.Add(new tmdbManifestEpisode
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
        return new tmdbSeedPlan
        {
            missingManifest = missing,
            missingMovies = missing.movieIds.Count,
            missingSeries = missingSeriesCount,
            missingEpisodes = missing.series.Sum(series => series.episodes.Count)
        };
    }

    private static void validatePreviewIdentities(tmdbDatasetPreview preview, tmdbDatasetManifest missing)
    {
        ArgumentNullException.ThrowIfNull(preview);
        tmdbDatasetManifest received = new()
        {
            datasetVersion = missing.datasetVersion,
            minimumDate = missing.minimumDate,
            maximumDate = missing.maximumDate,
            movieIds = preview.movies.Select(movie => movie.id).ToList(),
            series = preview.series.Select(selected => new tmdbManifestSeries
            {
                seriesId = selected.series.id,
                episodes = selected.episodes.Select(episode => new tmdbManifestEpisode
                {
                    episodeId = episode.id,
                    seasonNumber = episode.seasonNumber,
                    episodeNumber = episode.episodeNumber
                }).ToList()
            }).ToList()
        };
        tmdbDatasetManifestService.validateManifest(received);
        if (calculateHash(received) != calculateHash(missing))
        {
            throw new InvalidDataException("The retrieved records do not exactly match the missing manifest identities.");
        }
    }

    // Stable fingerprint of identities and date bounds, independent of JSON formatting or list order.
    private static string calculateHash(tmdbDatasetManifest manifest)
    {
        var canonical = new
        {
            datasetVersion = manifest.datasetVersion.ToLowerInvariant(),
            manifest.minimumDate,
            manifest.maximumDate,
            // movieIds = manifest.movieIds.OrderBy(id => id).ToArray(),
            movieIds = manifest.movieIds.ToArray(),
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
