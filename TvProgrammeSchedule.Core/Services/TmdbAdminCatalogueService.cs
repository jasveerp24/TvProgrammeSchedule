using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedule.Core.Api;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Core.Services;

// What the Catalogue Manager shows about an installed dataset: what is missing, which versions are installed and
// which database it is.
public sealed class TmdbCatalogueStatus
{
    // The plan: what would be added and what already exists.
    public TmdbSeedPlan plan { get; init; } = new();

    // The dataset versions already installed.
    public List<SeedHistory> installedVersions { get; init; } = new();

    // The name of the database.
    public string databaseName { get; init; } = string.Empty;

    // The name of the SQL Server.
    public string serverName { get; init; } = string.Empty;
}

// Application-facing entry point; the existing Setup utility remains a developer tool.
public sealed class TmdbAdminCatalogueService
{
    // The signed-in session, used to check the user is an Admin.
    private readonly AuthenticationService session;

    // The database options used to open a new context for each operation.
    private readonly DbContextOptions<TvScheduleContext> options;

    // The TMDB client used to download titles.
    private readonly TmdbApiClient apiClient;

    // The service that does the actual importing.
    private readonly TmdbCatalogueSetupService setupService;

    // Creates the service. Throws an exception when the user is not an Admin.
    public TmdbAdminCatalogueService(AuthenticationService session,
        DbContextOptions<TvScheduleContext> options, TmdbApiClient apiClient)
    {
        this.session = session ?? throw new ArgumentNullException(nameof(session));
        requireAdmin();
        this.options = options ?? throw new ArgumentNullException(nameof(options));
        this.apiClient = apiClient ?? throw new ArgumentNullException(nameof(apiClient));
        setupService = new TmdbCatalogueSetupService(options);
    }

    // Throws an exception unless the signed-in user is an Admin.
    private void requireAdmin()
    {
        Permissions.Require(Permissions.CanManageUsers(session));
    }

    // Compares a manifest with the database and reports what is installed and what is missing. Makes no changes.
    public async Task<TmdbCatalogueStatus> getStatusAsync(TmdbDatasetManifest manifest,
        CancellationToken cancellationToken = default)
    {
        requireAdmin();
        cancellationToken.ThrowIfCancellationRequested();
        await verifySchemaAsync(cancellationToken);
        TmdbSeedPlan plan = await setupService.getPlanAsync(manifest, cancellationToken);
        TmdbCatalogueStatus history = await getHistoryAsync(cancellationToken);
        return new TmdbCatalogueStatus
        {
            plan = plan,
            installedVersions = history.installedVersions,
            databaseName = history.databaseName,
            serverName = history.serverName
        };
    }

    // past imports and the database name, without needing a manifest.
    public async Task<TmdbCatalogueStatus> getHistoryAsync(CancellationToken cancellationToken = default)
    {
        requireAdmin();
        cancellationToken.ThrowIfCancellationRequested();
        await verifySchemaAsync(cancellationToken);
        await using TvScheduleContext database = new TvScheduleContext(options);
        List<SeedHistory> installed = await database.seedHistoryRecords.AsNoTracking()
            .OrderByDescending(record => record.completedAtUtc).ToListAsync(cancellationToken);
        string server = string.Empty;
        string name = database.Database.ProviderName ?? string.Empty;
        if (database.Database.IsRelational())
        {
            var connection = database.Database.GetDbConnection();
            server = connection.DataSource;
            name = connection.Database;
        }
        return new TmdbCatalogueStatus
        {
            installedVersions = installed,
            databaseName = name,
            serverName = server
        };
    }

    // Checks that the TMDB token works. Admin only.
    public Task<TmdbTokenValidationResult> validateTokenAsync(CancellationToken cancellationToken = default)
    {
        requireAdmin();
        return apiClient.ValidateTokenAsync(cancellationToken);
    }

    // Installs a manifest: downloads the missing titles and saves them in one transaction. Admin only.
    public async Task<TmdbSeedResult> installAsync(TmdbDatasetManifest manifest,
        IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        requireAdmin();
        cancellationToken.ThrowIfCancellationRequested();
        await verifySchemaAsync(cancellationToken);
        requireAdmin();
        TmdbDatasetManifestService manifestService = new TmdbDatasetManifestService(apiClient);
        return await setupService.installAsync(manifest, async (missing, token) =>
        {
            requireAdmin();
            TmdbDatasetPreview preview = await manifestService.buildPreviewAsync(missing, token);
            requireAdmin();
            return preview;
        }, progress, cancellationToken);
    }

    // installs titles the selection already downloaded, so nothing
    // is fetched from TMDB again. Same checks and transaction as installAsync.
    public async Task<TmdbSeedResult> installPreviewAsync(TmdbDatasetManifest manifest,
        TmdbDatasetPreview preview, IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(preview);
        requireAdmin();
        cancellationToken.ThrowIfCancellationRequested();
        await verifySchemaAsync(cancellationToken);
        requireAdmin();
        return await setupService.installAsync(manifest, (missing, token) =>
        {
            requireAdmin();
            return Task.FromResult(keepMissing(preview, missing));
        }, progress, cancellationToken);
    }

    // Leaves out titles that reached the database after the preview was made.
    private static TmdbDatasetPreview keepMissing(TmdbDatasetPreview preview, TmdbDatasetManifest missing)
    {
        HashSet<int> movieIds = missing.movieIds.ToHashSet();
        TmdbDatasetPreview kept = new TmdbDatasetPreview();
        kept.movies = preview.movies.Where(movie => movieIds.Contains(movie.id)).ToList();
        foreach (TmdbManifestSeries wanted in missing.series)
        {
            TmdbSeriesPreview? source = preview.series.Find(item => item.series.id == wanted.seriesId);
            if (source == null)
            {
                continue;   // the identity check in installAsync then rejects the preview
            }
            HashSet<int> episodeIds = wanted.episodes.Select(episode => episode.episodeId).ToHashSet();
            kept.series.Add(new TmdbSeriesPreview
            {
                series = source.series,
                episodes = source.episodes.Where(episode => episodeIds.Contains(episode.id)).ToList()
            });
        }
        return kept;
    }

    // Updates the TMDB ratings and vote counts of the imported titles. Admin only.
    public async Task<TmdbRatingRefreshResult> refreshRatingsAsync(IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        requireAdmin();
        cancellationToken.ThrowIfCancellationRequested();
        await verifySchemaAsync(cancellationToken);
        requireAdmin();
        TmdbRatingRefreshService ratings = new TmdbRatingRefreshService(options, apiClient);
        return await ratings.refreshAsync(message => progress?.Report(message), cancellationToken);
    }

    // Fills in missing TMDB artwork for imported titles. Admin only.
    public async Task<TmdbArtworkRefreshResult> refreshMissingArtworkAsync(
        IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        requireAdmin();
        await verifySchemaAsync(cancellationToken);
        requireAdmin();
        TmdbArtworkRefreshService artwork = new TmdbArtworkRefreshService(options, apiClient);
        return await artwork.refreshAsync(requireAdmin, progress, cancellationToken);
    }

    // Throws a TmdbCatalogueSchemaException when the database is missing tables or columns that the catalogue needs.
    private async Task verifySchemaAsync(CancellationToken cancellationToken)
    {
        await using TvScheduleContext database = new TvScheduleContext(options);
        if (!database.Database.IsRelational())
        {
            return;
        }
        await database.Database.OpenConnectionAsync(cancellationToken);
        await using var command = database.Database.GetDbConnection().CreateCommand();
        command.CommandText = @"
SELECT CASE WHEN
    OBJECT_ID('dbo.seed_history', 'U') IS NOT NULL AND
    OBJECT_ID('dbo.channel_genres', 'U') IS NOT NULL AND
    OBJECT_ID('dbo.custom_artwork', 'U') IS NOT NULL AND
    COL_LENGTH('dbo.programs', 'image_source') IS NOT NULL AND
    COL_LENGTH('dbo.programs', 'image_path') IS NOT NULL AND
    COL_LENGTH('dbo.programs', 'custom_image_id') IS NOT NULL AND
    COL_LENGTH('dbo.series', 'image_source') IS NOT NULL AND
    COL_LENGTH('dbo.series', 'image_path') IS NOT NULL AND
    COL_LENGTH('dbo.series', 'custom_image_id') IS NOT NULL AND
    COL_LENGTH('dbo.series', 'primary_genre_id') IS NOT NULL AND
    COL_LENGTH('dbo.programs', 'external_source') IS NOT NULL AND
    COL_LENGTH('dbo.programs', 'external_id') IS NOT NULL AND
    COL_LENGTH('dbo.programs', 'original_release_date') IS NOT NULL AND
    COL_LENGTH('dbo.series', 'external_source') IS NOT NULL AND
    COL_LENGTH('dbo.series', 'external_id') IS NOT NULL AND
    COL_LENGTH('dbo.series', 'original_first_air_date') IS NOT NULL AND
    COL_LENGTH('dbo.programs', 'audience_rating') IS NOT NULL AND
    COL_LENGTH('dbo.programs', 'vote_count') IS NOT NULL AND
    COL_LENGTH('dbo.series', 'audience_rating') IS NOT NULL AND
    COL_LENGTH('dbo.series', 'vote_count') IS NOT NULL AND
    EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.series')
        AND name = 'UQ_series_external_identity') AND
    EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.programs')
        AND name = 'UQ_programs_external_movies') AND
    EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.programs')
        AND name = 'UQ_programs_external_episodes')
THEN 1 ELSE 0 END;";
        object? value = await command.ExecuteScalarAsync(cancellationToken);
        if (value == null || Convert.ToInt32(value) != 1)
        {
            throw new TmdbCatalogueSchemaException();
        }
    }
}

// The error thrown when the database was created with an older script and has to be recreated.
public sealed class TmdbCatalogueSchemaException : InvalidOperationException
{
    // Creates the error with a message that tells the user to run the current SQL script.
    public TmdbCatalogueSchemaException() : base("Catalogue schema is incomplete. For an existing ChannelGuru database, apply the required upgrade script (including Phase9ImageStorageUpgrade.sql). Use TvProgrammeSchedulingSystem.sql only for a new empty database.")
    {
    }
}
