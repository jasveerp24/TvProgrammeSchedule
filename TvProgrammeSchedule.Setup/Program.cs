using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using TvProgrammeSchedule.Core.Api;
using TvProgrammeSchedule.Core.Services;

namespace TvProgrammeSchedule.Setup;

internal static class Program
{
    private static async Task<int> Main()
    {
        string? accessToken = Environment.GetEnvironmentVariable("TMDB_READ_ACCESS_TOKEN");
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            Console.WriteLine("TMDB_READ_ACCESS_TOKEN is missing. Set it before running this preview.");
            return 1;
        }

        using HttpClient httpClient = new HttpClient();
        httpClient.BaseAddress = new Uri("https://api.themoviedb.org/3/");
        httpClient.Timeout = TimeSpan.FromSeconds(30);
        httpClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", accessToken.Trim());

        TmdbApiClient apiClient = new TmdbApiClient(httpClient);
        tmdbDatasetPreviewService previewService = new tmdbDatasetPreviewService(apiClient);
        tmdbPreviewOptions options = new tmdbPreviewOptions();

        Console.WriteLine($"TMDB preview: {options.minimumDate:yyyy-MM-dd} to {options.maximumDate:yyyy-MM-dd}");
        Console.WriteLine("Reading genre lists, movies, television series and episodes...");
        Console.WriteLine("No records will be saved to SQL Server.\n");

        try
        {
            tmdbDatasetPreview preview = await previewService.buildPreviewAsync(options);
            displayPreview(preview, options);
            return 0;
        }
        catch (HttpRequestException exception)
        {
            if (exception.StatusCode == HttpStatusCode.Unauthorized)
            {
                Console.WriteLine("TMDB returned HTTP 401. Check the API Read Access Token.");
            }
            else if (exception.StatusCode == HttpStatusCode.TooManyRequests)
            {
                Console.WriteLine("TMDB returned HTTP 429. Try later; do not retry in a tight loop.");
            }
            else if (exception.StatusCode.HasValue)
            {
                Console.WriteLine($"TMDB returned HTTP {(int)exception.StatusCode.Value}.");
            }
            else
            {
                Console.WriteLine($"TMDB request failed: {exception.Message}");
            }
        }
        catch (TaskCanceledException)
        {
            Console.WriteLine("A TMDB request timed out.");
        }
        catch (JsonException)
        {
            Console.WriteLine("TMDB returned JSON in an unexpected format.");
        }
        catch (ArgumentException exception)
        {
            Console.WriteLine($"Invalid preview configuration: {exception.Message}");
        }

        return 1;
    }

    private static void displayPreview(tmdbDatasetPreview preview, tmdbPreviewOptions options)
    {
        Console.WriteLine($"MOVIES: {preview.movies.Count}/{options.maximumMovies}");
        foreach (tmdbMovieDetails movie in preview.movies)
        {
            Console.WriteLine($"  {movie.title} | {movie.releaseDate} | {movie.runtime} min | TMDB movie ID {movie.id}");
        }

        Console.WriteLine($"\nSERIES: {preview.series.Count}/{options.maximumSeries}");
        foreach (tmdbSeriesPreview sample in preview.series)
        {
            Console.WriteLine($"  {sample.series.name} | {sample.series.firstAirDate} | TMDB series ID {sample.series.id}");
            foreach (tmdbEpisode episode in sample.episodes)
            {
                Console.WriteLine($"    S{episode.seasonNumber:00} E{episode.episodeNumber:00}: {episode.name} | {episode.runtime} min | {episode.airDate}");
            }
        }

        Console.WriteLine($"\nEPISODES: {preview.episodeCount}/{options.maximumTotalEpisodes}");
        Console.WriteLine($"TOTAL SCHEDULABLE: {preview.movies.Count + preview.episodeCount}");
        Console.WriteLine("Phase 3 completed. Data was not written to SQL.");
    }
}
