using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedule.Core.Api;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Core.Services;

public sealed class tmdbCatalogueStatus
{
    public tmdbSeedPlan plan { get; init; } = new();
    public List<seedHistory> installedVersions { get; init; } = new();
    public string databaseName { get; init; } = string.Empty;
    public string serverName { get; init; } = string.Empty;
}

// Application-facing entry point; the existing Setup utility remains a developer tool.
public sealed class tmdbAdminCatalogueService
{
    private readonly AuthenticationService session;
    private readonly DbContextOptions<TvScheduleContext> options;
    private readonly TmdbApiClient apiClient;
    private readonly tmdbCatalogueSetupService setupService;

    public tmdbAdminCatalogueService(AuthenticationService session,
        DbContextOptions<TvScheduleContext> options, TmdbApiClient apiClient)
    {
        this.session = session ?? throw new ArgumentNullException(nameof(session));
        requireAdmin();
        this.options = options ?? throw new ArgumentNullException(nameof(options));
        this.apiClient = apiClient ?? throw new ArgumentNullException(nameof(apiClient));
        setupService = new tmdbCatalogueSetupService(options);
    }

    private void requireAdmin()
    {
        Permissions.Require(Permissions.CanManageUsers(session));
    }

    public async Task<tmdbCatalogueStatus> getStatusAsync(tmdbDatasetManifest manifest,
        CancellationToken cancellationToken = default)
    {
        requireAdmin();
        if (!(await validateTokenAsync(cancellationToken)).isValid)
        {
            throw new InvalidOperationException("A TMDB token is needed to show the status.");
        }
        cancellationToken.ThrowIfCancellationRequested();
        await verifySchemaAsync(cancellationToken);
        tmdbSeedPlan plan = await setupService.getPlanAsync(manifest, cancellationToken);
        await using TvScheduleContext database = new TvScheduleContext(options);
        List<seedHistory> installed = await database.seedHistoryRecords.AsNoTracking()
            .OrderByDescending(record => record.completedAtUtc).ToListAsync(cancellationToken);
        string server = string.Empty;
        string name = database.Database.ProviderName ?? string.Empty;
        if (database.Database.IsRelational())
        {
            var connection = database.Database.GetDbConnection();
            server = connection.DataSource;
            name = connection.Database;
        }
        return new tmdbCatalogueStatus
        {
            plan = plan,
            installedVersions = installed,
            databaseName = name,
            serverName = server
        };
    }

    public Task<tmdbTokenValidationResult> validateTokenAsync(CancellationToken cancellationToken = default)
    {
        requireAdmin();
        return apiClient.ValidateTokenAsync(cancellationToken);
    }

    public async Task<tmdbSeedResult> installAsync(tmdbDatasetManifest manifest,
        IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        requireAdmin();
        cancellationToken.ThrowIfCancellationRequested();
        await verifySchemaAsync(cancellationToken);
        requireAdmin();
        tmdbDatasetManifestService manifestService = new tmdbDatasetManifestService(apiClient);
        return await setupService.installAsync(manifest, async (missing, token) =>
        {
            requireAdmin();
            tmdbDatasetPreview preview = await manifestService.buildPreviewAsync(missing, token);
            requireAdmin();
            return preview;
        }, progress, cancellationToken);
    }

    public async Task<tmdbRatingRefreshResult> refreshRatingsAsync(IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        requireAdmin();
        cancellationToken.ThrowIfCancellationRequested();
        await verifySchemaAsync(cancellationToken);
        requireAdmin();
        tmdbRatingRefreshService ratings = new tmdbRatingRefreshService(options, apiClient);
        return await ratings.refreshAsync(message => progress?.Report(message), cancellationToken);
    }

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
            throw new tmdbCatalogueSchemaException();
        }
    }
}

public sealed class tmdbCatalogueSchemaException : InvalidOperationException
{
    public tmdbCatalogueSchemaException() : base("Catalogue schema is incomplete. Run TvProgrammeSchedulingSystem.sql on a new database before using the Catalogue Manager.")
    {
    }
}
