using System.Diagnostics;
using System.Data.Common;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using TvProgrammeSchedule.Core.Api;
using TvProgrammeSchedule.Core.Services;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Security;

namespace TvProgrammeSchedule.Setup;

internal static class catalogueSetupEntryPoint
{
    private static async Task<int> Main(string[] arguments)
    {
        envFile.load(AppContext.BaseDirectory);
        if (arguments.Length == 1 && arguments[0].Equals("--validate-token", StringComparison.OrdinalIgnoreCase))
        {
            using HttpClient httpClient = createHttpClient();
            TmdbApiClient apiClient = createApiClient(httpClient);
            tmdbTokenValidationResult result = await apiClient.ValidateTokenAsync();
            Console.WriteLine(result.message);
            if (result.isValid)
            {
                return 0;
            }
            return 1;
        }

        if (arguments.Length == 2 && arguments[0].Equals("--compare-retrieval", StringComparison.OrdinalIgnoreCase))
        {
            return await compareRetrievalAsync(arguments[1]);
        }

        if (arguments.Length == 1 && arguments[0].Equals("--refresh-ratings", StringComparison.OrdinalIgnoreCase))
        {
            return await runRatingRefreshAsync();
        }

        if (arguments.Length == 2 &&
            (arguments[0].Equals("--seed", StringComparison.OrdinalIgnoreCase) ||
             arguments[0].Equals("--seed-status", StringComparison.OrdinalIgnoreCase) ||
             arguments[0].Equals("--manifest-import", StringComparison.OrdinalIgnoreCase)))
        {
            return await runVersionedSetupAsync(arguments[1],
                arguments[0].Equals("--seed-status", StringComparison.OrdinalIgnoreCase));
        }

        bool importRequested = false;
        bool createManifestRequested = false;
        bool fullManifestRequested = false;
        string? manifestPath = null;
        string? datasetVersion = null;

        if (arguments.Length == 0 ||
            (arguments.Length == 1 && arguments[0].Equals("--preview", StringComparison.OrdinalIgnoreCase)))
        {
            importRequested = false;
        }
        else if (arguments.Length == 1 && arguments[0].Equals("--import", StringComparison.OrdinalIgnoreCase))
        {
            importRequested = true;
        }
        else if (arguments.Length == 3 &&
            arguments[0].Equals("--create-manifest", StringComparison.OrdinalIgnoreCase))
        {
            createManifestRequested = true;
            datasetVersion = arguments[1];
            manifestPath = arguments[2];
        }
        else if (arguments.Length == 3 &&
            arguments[0].Equals("--create-full-manifest", StringComparison.OrdinalIgnoreCase))
        {
            createManifestRequested = true;
            fullManifestRequested = true;
            datasetVersion = arguments[1];
            manifestPath = arguments[2];
        }
        else if (arguments.Length == 2 &&
            arguments[0].Equals("--manifest-preview", StringComparison.OrdinalIgnoreCase))
        {
            manifestPath = arguments[1];
        }
        else if (arguments.Length == 2 &&
            arguments[0].Equals("--manifest-check", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                tmdbDatasetManifest checkedManifest =
                    await tmdbDatasetManifestService.loadManifestAsync(arguments[1]);
                displayManifestSummary(checkedManifest);
                Console.WriteLine("Manifest is structurally valid. TMDB data has not been retrieved.");
                return 0;
            }
            catch (Exception exception) when (exception is InvalidDataException || exception is IOException ||
                                              exception is JsonException ||
                                              exception is ArgumentException)
            {
                Console.WriteLine($"Manifest validation failed: {exception.Message}");
                return 1;
            }
        }
        else
        {
            Console.WriteLine("Usage: --preview | --import | --create-manifest <version> <file.json> | " +
                "--create-full-manifest <version> <file.json> | --manifest-check <file.json> | " +
                "--manifest-preview <file.json> | --seed-status <file.json> | --seed <file.json> | " +
                "--manifest-import <file.json> | --refresh-ratings | --validate-token | --compare-retrieval <file.json>");
            return 2;
        }


        try
        {
            using HttpClient httpClient = createHttpClient();

            TmdbApiClient apiClient = createApiClient(httpClient);
            tmdbDatasetPreviewService previewService = new tmdbDatasetPreviewService(apiClient);
            tmdbDatasetManifestService manifestService = new tmdbDatasetManifestService(apiClient);
            tmdbPreviewOptions options = new tmdbPreviewOptions();
            tmdbDatasetPreview preview;

            if (fullManifestRequested)
            {
                tmdbFullSelectionOptions fullOptions = new tmdbFullSelectionOptions();
                tmdbFullCatalogueSelectionService selectionService =
                    new tmdbFullCatalogueSelectionService(apiClient);
                Console.WriteLine("Selecting the full balanced catalogue. No SQL modifications.");
                Console.WriteLine("A manifest is saved only if every target is reached.");
                preview = await selectionService.buildFullPreviewAsync(
                    fullOptions, message => Console.WriteLine(message));
                options.minimumDate = fullOptions.minimumDate;
                options.maximumDate = fullOptions.maximumDate;
                options.maximumMovies = fullOptions.movieTarget;
                options.maximumSeries = fullOptions.seriesTarget;
                options.maximumTotalEpisodes = fullOptions.episodeTarget;
            }
            else if (manifestPath != null && !createManifestRequested)
            {
                tmdbDatasetManifest manifest =
                    await tmdbDatasetManifestService.loadManifestAsync(manifestPath);
                displayManifestSummary(manifest);
                options.minimumDate = DateOnly.ParseExact(
                    manifest.minimumDate, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                options.maximumDate = DateOnly.ParseExact(
                    manifest.maximumDate, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                options.maximumMovies = manifest.movieIds.Count;
                options.maximumSeries = manifest.series.Count;
                options.maximumTotalEpisodes = manifest.series.Sum(item => item.episodes.Count);
                preview = await manifestService.buildPreviewAsync(manifest);
                Console.WriteLine("Loaded exactly the selected manifest IDs from TMDB. No SQL modifications yet.\n");
            }
            else
            {
                Console.WriteLine($"TMDB selection: {options.minimumDate:yyyy-MM-dd} through {options.maximumDate:yyyy-MM-dd}");
                Console.WriteLine("Selecting the Phase 5 small sample. No SQL modifications during retrieval.\n");
                preview = await previewService.buildPreviewAsync(options);
            }

            if (fullManifestRequested)
            {
                displayFullSelectionSummary(preview, options);
            }
            else
            {
                displayPreview(preview, options);
            }

            if (createManifestRequested)
            {
                tmdbDatasetManifest manifest = manifestService.createManifest(
                    preview, datasetVersion!, options.minimumDate, options.maximumDate);
                await tmdbDatasetManifestService.saveManifestAsync(manifest, manifestPath!);
                Console.WriteLine($"Manifest saved: {Path.GetFullPath(manifestPath!)}");
                Console.WriteLine("Review and commit its IDs after team agreement. No SQL changes were made.");
                return 0;
            }

            if (!importRequested)
            {
                Console.WriteLine("Preview completed. Nothing was written to SQL.");
                Console.WriteLine("Use --seed <file.json> for versioned setup, or --import for the Phase 5 sample.");
                return 0;
            }

            if (preview.movies.Count == 0 && preview.episodeCount == 0)
            {
                Console.WriteLine("No eligible records were found. Import cancelled.");
                return 1;
            }

            DbContextOptions<TvScheduleContext> databaseOptions = loadDatabaseOptions();
            await verifyDatabaseAsync(databaseOptions);

            Console.WriteLine($"\nThis imports up to {preview.movies.Count} movies, {preview.series.Count} series " +
                $"and {preview.episodeCount} episodes.");
            Console.WriteLine("Existing programmes and schedules will not be overwritten.");
            Console.Write("Type IMPORT and press Enter to save to your existing SQL database: ");
            string? approval = Console.ReadLine();

            if (!string.Equals(approval, "IMPORT", StringComparison.Ordinal))
            {
                Console.WriteLine("Import cancelled. No SQL data was changed.");
                return 0;
            }

            tmdbCatalogueImportService importService = new tmdbCatalogueImportService(databaseOptions);
            tmdbImportResult result = await importService.importAsync(
                preview, options.minimumDate, options.maximumDate);

            Console.WriteLine("\nCatalogue SQL transaction committed successfully.");
            Console.WriteLine($"Imported movies: {result.importedMovies}");
            Console.WriteLine($"Imported series: {result.importedSeries}");
            Console.WriteLine($"Existing imported series reused: {result.reusedSeries}");
            Console.WriteLine($"Imported episodes: {result.importedEpisodes}");
            Console.WriteLine($"New genres: {result.createdGenres}");
            Console.WriteLine($"Skipped movies/series/episodes: {result.skippedMovies}/{result.skippedSeries}/{result.skippedEpisodes}");
            return 0;
        }
        catch (tmdbTokenValidationException exception)
        {
            Console.WriteLine(exception.Message);
        }
        catch (HttpRequestException exception)
        {
            if (exception.StatusCode == HttpStatusCode.Unauthorized)
            {
                Console.WriteLine("TMDB returned HTTP 401. Check your API Read Access Token.");
            }
            else if (exception.StatusCode == HttpStatusCode.TooManyRequests)
            {
                Console.WriteLine("TMDB returned HTTP 429. Follow the provider's retry guidance.");
            }
            else if (exception.StatusCode.HasValue)
            {
                Console.WriteLine($"TMDB returned HTTP {(int)exception.StatusCode.Value}.");
            }
            else
            {
                Console.WriteLine("Could not contact TMDB. Check your internet connection.");
            }
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("A TMDB request timed out. No import was committed.");
        }
        catch (JsonException)
        {
            Console.WriteLine("TMDB returned an unexpected JSON response.");
        }
        catch (DbUpdateException exception)
        {
            Console.WriteLine("SQL rejected the import. The transaction was rolled back.");
            Console.WriteLine($"Database error: {exception.GetBaseException().Message}");
        }
        catch (Exception exception) when (exception is ArgumentException ||
                                           exception is InvalidDataException ||
                                           exception is InvalidOperationException ||
                                           exception is System.Data.Common.DbException ||
                                           exception is IOException)
        {
            Console.WriteLine($"Setup failed: {exception.Message}");
        }

        return 1;
    }

    private static async Task<int> runVersionedSetupAsync(string manifestPath, bool statusOnly)
    {
        try
        {
            tmdbDatasetManifest manifest = await tmdbDatasetManifestService.loadManifestAsync(manifestPath);
            displayManifestSummary(manifest);
            DbContextOptions<TvScheduleContext> databaseOptions = loadDatabaseOptions();
            await verifyDatabaseAsync(databaseOptions, requireSeedHistory: true);
            tmdbCatalogueSetupService setupService = new tmdbCatalogueSetupService(databaseOptions);
            tmdbSeedPlan plan = await setupService.getPlanAsync(manifest);
            if (plan.alreadyInstalled)
            {
                Console.WriteLine($"Dataset {manifest.datasetVersion} is already installed. No API calls or SQL writes were made.");
                return 0;
            }

            Console.WriteLine("Dataset not yet recorded as installed.");
            Console.WriteLine($"Missing movies: {plan.missingMovies}");
            Console.WriteLine($"Missing parent series: {plan.missingSeries}");
            Console.WriteLine($"Missing episodes: {plan.missingEpisodes}");
            if (statusOnly)
            {
                Console.WriteLine("Status check completed. No API calls or SQL writes were made.");
                return 0;
            }

            Console.WriteLine("Existing records, schedules and channel assignments will be preserved.");
            Console.Write("Type IMPORT and press Enter to install this dataset: ");
            if (!string.Equals(Console.ReadLine(), "IMPORT", StringComparison.Ordinal))
            {
                Console.WriteLine("Setup cancelled. No SQL changes were made.");
                return 0;
            }

            tmdbSeedResult result = await setupService.installAsync(manifest, retrieveMissingAsync);
            if (result.alreadyInstalled)
            {
                Console.WriteLine("The dataset was installed by another setup run. Nothing new was added.");
            }
            else
            {
                Console.WriteLine($"Dataset {manifest.datasetVersion} installed successfully.");
                Console.WriteLine($"Added movies: {result.imported.importedMovies}");
                Console.WriteLine($"Added series: {result.imported.importedSeries}");
                Console.WriteLine($"Added episodes: {result.imported.importedEpisodes}");
                Console.WriteLine($"New genres: {result.imported.createdGenres}");
                Console.WriteLine("Catalogue and seed history committed together.");
            }
            return 0;
        }
        catch (tmdbTokenValidationException exception)
        {
            Console.WriteLine(exception.Message);
        }
        catch (HttpRequestException exception)
        {
            if (exception.StatusCode.HasValue)
            {
                Console.WriteLine($"TMDB returned HTTP {(int)exception.StatusCode.Value}. Check credentials or retry later.");
            }
            else
            {
                Console.WriteLine("Could not complete the TMDB request. Check your network connection.");
            }
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("Setup was cancelled or timed out. Check dataset status before retrying.");
        }
        catch (DbUpdateException exception)
        {
            Console.WriteLine($"SQL rejected setup: {exception.GetBaseException().Message}");
        }
        catch (Exception exception) when (exception is ArgumentException || exception is IOException ||
            exception is InvalidDataException || exception is InvalidOperationException ||
            exception is DbException || exception is JsonException)
        {
            Console.WriteLine($"Setup failed: {exception.Message}");
        }
        return 1;
    }

    private static async Task<tmdbDatasetPreview> retrieveMissingAsync(tmdbDatasetManifest missing,
        CancellationToken cancellationToken)
    {
        using HttpClient httpClient = createHttpClient();
        TmdbApiClient apiClient = createApiClient(httpClient);
        tmdbDatasetManifestService manifestService = new tmdbDatasetManifestService(apiClient);
        Console.WriteLine("Retrieving only the missing manifest records from TMDB. No SQL writes yet.");
        return await manifestService.buildPreviewAsync(missing, cancellationToken);
    }

    private static async Task<int> runRatingRefreshAsync()
    {
        try
        {
            DbContextOptions<TvScheduleContext> options = loadDatabaseOptions();
            await verifyDatabaseAsync(options);
            Console.WriteLine("Only TMDB audience ratings and vote counts will be updated.");
            Console.Write("Type REFRESH and press Enter to continue: ");
            if (!string.Equals(Console.ReadLine(), "REFRESH", StringComparison.Ordinal))
            {
                Console.WriteLine("Refresh cancelled. No SQL changes were made.");
                return 0;
            }
            using HttpClient httpClient = createHttpClient();
            tmdbRatingRefreshService service = new tmdbRatingRefreshService(options, createApiClient(httpClient));
            tmdbRatingRefreshResult result = await service.refreshAsync(message => Console.WriteLine(message));
            Console.WriteLine("Audience rating refresh completed.");
            Console.WriteLine($"Movies updated: {result.moviesUpdated}");
            Console.WriteLine($"Series updated: {result.seriesUpdated}");
            Console.WriteLine($"Episodes updated: {result.episodesUpdated}");
            Console.WriteLine($"Unavailable or malformed ratings skipped: {result.unavailableRatings}");
            Console.WriteLine($"Changed or removed identities skipped: {result.changedOrRemovedRecords}");
            return 0;
        }
        catch (tmdbTokenValidationException exception)
        {
            Console.WriteLine(exception.Message);
        }
        catch (HttpRequestException exception)
        {
            if (exception.StatusCode.HasValue)
            {
                Console.WriteLine($"TMDB returned HTTP {(int)exception.StatusCode.Value}. Rating refresh did not complete.");
            }
            else
            {
                Console.WriteLine("Could not contact TMDB. Rating refresh did not complete.");
            }
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("Rating refresh was cancelled or timed out. Check the database before retrying.");
        }
        catch (Exception)
        {
            Console.WriteLine("Rating refresh failed. Check the database schema, provider identities and API configuration. No credentials are displayed.");
        }
        return 1;
    }

    private static async Task<int> compareRetrievalAsync(string manifestPath)
    {
        try
        {
            tmdbDatasetManifest manifest = await tmdbDatasetManifestService.loadManifestAsync(manifestPath);
            displayManifestSummary(manifest);
            Console.WriteLine("Comparing sequential and concurrent retrieval. No SQL writes.");
            using HttpClient sequentialHttp = createHttpClient();
            using HttpClient parallelHttp = createHttpClient();
            tmdbDatasetManifestService sequential = new(createApiClient(sequentialHttp), false);
            tmdbDatasetManifestService concurrent = new(createApiClient(parallelHttp), true);

            Stopwatch timer = Stopwatch.StartNew();
            tmdbDatasetPreview sequentialResult = await sequential.buildPreviewAsync(manifest);
            timer.Stop();
            Console.WriteLine($"Sequential: {timer.Elapsed.TotalSeconds:F2} seconds.");
            timer.Restart();
            tmdbDatasetPreview parallelResult = await concurrent.buildPreviewAsync(manifest);
            timer.Stop();
            Console.WriteLine($"Concurrent (up to 4): {timer.Elapsed.TotalSeconds:F2} seconds.");

            tmdbRetrievalComparisonResult comparison = tmdbRetrievalComparison.compare(sequentialResult, parallelResult);
            Console.WriteLine($"Same IDs, episode positions and order: {comparison.identitiesAndOrderMatch}");
            Console.WriteLine($"Equivalent metadata and order: {comparison.exactMatch}");
            Console.WriteLine($"Audience vote field differences: {comparison.voteDifferences.Count}");
            Console.WriteLine($"Other differences: {comparison.otherDifferences.Count}");
            foreach (string difference in comparison.voteDifferences.Take(20))
            {
                Console.WriteLine($"  Vote difference: {difference}");
            }
            foreach (string difference in comparison.otherDifferences.Take(20))
            {
                Console.WriteLine($"  Other difference: {difference}");
            }
            if (comparison.voteDifferences.Count > 20 || comparison.otherDifferences.Count > 20)
            {
                Console.WriteLine("Only the first 20 differences in each category are displayed.");
            }
            if (comparison.onlyVotesDiffer)
            {
                Console.WriteLine("Only audience vote fields differ. The catalogue identities and all other compared fields match.");
            }
            Console.WriteLine("Live TMDB metadata can change between requests. Offline tests establish deterministic equivalence.");
            if (comparison.exactMatch)
            {
                return 0;
            }
            return 1;
        }
        catch (tmdbTokenValidationException exception)
        {
            Console.WriteLine(exception.Message);
        }
        catch (HttpRequestException exception)
        {
            if (exception.StatusCode.HasValue)
            {
                Console.WriteLine($"TMDB returned HTTP {(int)exception.StatusCode.Value}. Comparison stopped.");
            }
            else
            {
                Console.WriteLine("Could not contact TMDB. Comparison stopped.");
            }
        }
        catch (Exception)
        {
            Console.WriteLine("Comparison failed or was cancelled. Check the manifest and network configuration.");
        }
        return 1;
    }

    private static HttpClient createHttpClient()
    {
        HttpClient client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        client.BaseAddress = new Uri("https://api.themoviedb.org/3/");
        client.Timeout = TimeSpan.FromSeconds(30);
        return client;
    }

    private static TmdbApiClient createApiClient(HttpClient httpClient)
    {
        return new TmdbApiClient(httpClient, Environment.GetEnvironmentVariable("TMDB_READ_ACCESS_TOKEN"));
    }

    private static DbContextOptions<TvScheduleContext> loadDatabaseOptions()
    {
        string settingsDirectory = findSettingsDirectory();
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .SetBasePath(settingsDirectory)
            .AddJsonFile("appsettings.json", optional: false)
            .AddJsonFile("appsettings.Local.json", optional: true)
            .Build();

        string? connectionString = configuration.GetConnectionString("TvScheduleDatabase");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "ConnectionStrings:TvScheduleDatabase was not found in your WinForms configuration.");
        }

        return new DbContextOptionsBuilder<TvScheduleContext>()
            .UseSqlServer(connectionString)
            .Options;
    }

    private static string findSettingsDirectory()
    {
        string currentLocation = Path.Combine(Directory.GetCurrentDirectory(), "TvProgrammeSchedule.WinForms");
        if (File.Exists(Path.Combine(currentLocation, "appsettings.json")))
        {
            return currentLocation;
        }

        string projectRelativeLocation = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "TvProgrammeSchedule.WinForms"));
        if (File.Exists(Path.Combine(projectRelativeLocation, "appsettings.json")))
        {
            return projectRelativeLocation;
        }

        throw new FileNotFoundException(
            "Could not find TvProgrammeSchedule.WinForms/appsettings.json. Run from the solution root.");
    }

    private static async Task verifyDatabaseAsync(DbContextOptions<TvScheduleContext> databaseOptions,
        bool requireSeedHistory = false)
    {
        await using TvScheduleContext database = new TvScheduleContext(databaseOptions);
        await database.Database.OpenConnectionAsync();

        DbConnection connection = database.Database.GetDbConnection();
        Console.WriteLine($"\nSQL Server: {connection.DataSource}");
        Console.WriteLine($"Database: {connection.Database}");

        await using DbCommand command = connection.CreateCommand();
        command.CommandText = @"
SELECT CASE WHEN
    COL_LENGTH('dbo.programs', 'external_source') IS NOT NULL AND
    COL_LENGTH('dbo.programs', 'external_id') IS NOT NULL AND
    COL_LENGTH('dbo.programs', 'original_release_date') IS NOT NULL AND
    COL_LENGTH('dbo.series', 'external_source') IS NOT NULL AND
    COL_LENGTH('dbo.series', 'external_id') IS NOT NULL AND
    COL_LENGTH('dbo.series', 'original_first_air_date') IS NOT NULL AND
    OBJECT_ID('dbo.channel_genres', 'U') IS NOT NULL AND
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

        object? schemaResult = await command.ExecuteScalarAsync();
        if (schemaResult == null || Convert.ToInt32(schemaResult) != 1)
        {
            throw new InvalidOperationException(
                "The catalogue schema is incomplete. Run TvProgrammeSchedulingSystem.sql on a new database before importing.");
        }

        if (requireSeedHistory)
        {
            command.CommandText = "SELECT OBJECT_ID(N'dbo.seed_history', N'U');";
            object? historyTable = await command.ExecuteScalarAsync();
            if (historyTable == null || historyTable == DBNull.Value)
            {
                throw new InvalidOperationException("The seed_history table is missing. Run TvProgrammeSchedulingSystem.sql on a new database first.");
            }
        }

        await database.Database.CloseConnectionAsync();
    }

    private static void displayManifestSummary(tmdbDatasetManifest manifest)
    {
        int episodeCount = manifest.series.Sum(item => item.episodes.Count);
        Console.WriteLine($"Manifest version: {manifest.datasetVersion}");
        Console.WriteLine($"Date range: {manifest.minimumDate} to {manifest.maximumDate}");
        Console.WriteLine($"Fixed IDs: {manifest.movieIds.Count} movies, {manifest.series.Count} series, " +
            $"{episodeCount} episodes");
    }

    private static void displayFullSelectionSummary(tmdbDatasetPreview preview, tmdbPreviewOptions options)
    {
        Console.WriteLine($"Movies: {preview.movies.Count}/{options.maximumMovies}");
        Console.WriteLine($"Series: {preview.series.Count}/{options.maximumSeries}");
        Console.WriteLine($"Episodes: {preview.episodeCount}/{options.maximumTotalEpisodes}");
        Console.WriteLine($"Total schedulable programmes: {preview.movies.Count + preview.episodeCount}");
        Console.WriteLine("Movie primary genres:");

        foreach (var genreGroup in preview.movies
            .GroupBy(movie => movie.genres[0].name)
            .OrderBy(group => group.Key))
        {
            Console.WriteLine($"  {genreGroup.Key}: {genreGroup.Count()}");
        }

        Console.WriteLine("Series primary genres:");
        foreach (var genreGroup in preview.series
            .GroupBy(item => item.series.genres[0].name)
            .OrderBy(group => group.Key))
        {
            Console.WriteLine($"  {genreGroup.Key}: {genreGroup.Count()}");
        }
    }

    private static void displayPreview(tmdbDatasetPreview preview, tmdbPreviewOptions options)
    {
        Console.WriteLine($"MOVIES: {preview.movies.Count}/{options.maximumMovies}");
        foreach (tmdbMovieDetails movie in preview.movies)
        {
            Console.WriteLine($"  {movie.title} | {movie.releaseDate} | {movie.runtime} min | TMDB movie {movie.id}");
        }

        Console.WriteLine($"\nSERIES: {preview.series.Count}/{options.maximumSeries}");
        foreach (tmdbSeriesPreview sample in preview.series)
        {
            Console.WriteLine($"  {sample.series.name} | {sample.series.firstAirDate} | TMDB series {sample.series.id}");
            foreach (tmdbEpisode episode in sample.episodes)
            {
                Console.WriteLine($"    S{episode.seasonNumber:00} E{episode.episodeNumber:00}: {episode.name} | {episode.runtime} min | {episode.airDate}");
            }
        }

        Console.WriteLine($"\nEPISODES: {preview.episodeCount}/{options.maximumTotalEpisodes}");
        Console.WriteLine($"TOTAL PROGRAMMES: {preview.movies.Count + preview.episodeCount}");
    }
}
