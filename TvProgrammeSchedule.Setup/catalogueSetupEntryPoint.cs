using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using TvProgrammeSchedule.Core.Api;
using TvProgrammeSchedule.Core.Services;
using TvProgrammeSchedulingSystem.Data;

namespace TvProgrammeSchedule.Setup;

internal static class catalogueSetupEntryPoint
{
    private static async Task<int> Main(string[] arguments)
    {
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
            arguments[0].Equals("--manifest-import", StringComparison.OrdinalIgnoreCase))
        {
            manifestPath = arguments[1];
            importRequested = true;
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
            catch (Exception exception) when (exception is IOException ||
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
                "--manifest-preview <file.json> | --manifest-import <file.json>");
            return 2;
        }

        string? accessToken = Environment.GetEnvironmentVariable("TMDB_READ_ACCESS_TOKEN");
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            Console.WriteLine("TMDB_READ_ACCESS_TOKEN is missing. Set it in this terminal session.");
            return 1;
        }

        try
        {
            using HttpClient httpClient = new HttpClient();
            httpClient.BaseAddress = new Uri("https://api.themoviedb.org/3/");
            httpClient.Timeout = TimeSpan.FromSeconds(30);
            httpClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", accessToken.Trim());

            TmdbApiClient apiClient = new TmdbApiClient(httpClient);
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
                Console.WriteLine("Use --manifest-import <file.json> for a fixed-ID import, or --import for live selection.");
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
                Console.WriteLine($"Network error: {exception.Message}");
            }
        }
        catch (TaskCanceledException)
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
                                           exception is InvalidOperationException ||
                                           exception is System.Data.Common.DbException ||
                                           exception is IOException)
        {
            Console.WriteLine($"Setup failed: {exception.Message}");
        }

        return 1;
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

    private static async Task verifyDatabaseAsync(DbContextOptions<TvScheduleContext> databaseOptions)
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
                "The TMDB metadata columns/indexes or channel_genres table are missing. Apply both database upgrades before importing.");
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
