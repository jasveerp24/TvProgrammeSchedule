using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using TvProgrammeSchedule.Core.Api;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Core.Services;

public class TmdbImportResult
{
    public int importedMovies { get; set; }
    public int importedSeries { get; set; }
    public int reusedSeries { get; set; }
    public int importedEpisodes { get; set; }
    public int createdGenres { get; set; }
    public int skippedMovies { get; set; }
    public int skippedSeries { get; set; }
    public int skippedEpisodes { get; set; }
}

// Imports a validated TMDB preview and fills a missing primary genre on a reused series.
public class TmdbCatalogueImportService
{
    private readonly DbContextOptions<TvScheduleContext> databaseOptions;
    private const string externalSource = "tmdb";

    public TmdbCatalogueImportService(DbContextOptions<TvScheduleContext> databaseOptions)
    {
        if (databaseOptions == null)
        {
            throw new ArgumentNullException(nameof(databaseOptions));
        }

        this.databaseOptions = databaseOptions;
    }

    public async Task<TmdbImportResult> importAsync(
        TmdbDatasetPreview preview, DateOnly minimumDate, DateOnly maximumDate,
        CancellationToken cancellationToken = default)
    {
        if (preview == null)
        {
            throw new ArgumentNullException(nameof(preview));
        }
        else if (minimumDate > maximumDate)
        {
            throw new ArgumentException("The minimum date must not be later than the maximum date.");
        }

        await using TvScheduleContext database = new TvScheduleContext(databaseOptions);
        IDbContextTransaction? transaction = null;

        try
        {
            // SQL Server imports are atomic. EF InMemory tests do not support transactions.
            if (database.Database.IsRelational())
            {
                transaction = await database.Database.BeginTransactionAsync(cancellationToken);
            }

            TmdbImportResult result = await insertPreviewAsync(
                database, preview, minimumDate, maximumDate, cancellationToken);

            await database.SaveChangesAsync(cancellationToken);

            if (transaction != null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return result;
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

    internal static async Task<TmdbImportResult> insertPreviewAsync(
        TvScheduleContext database, TmdbDatasetPreview preview,
        DateOnly minimumDate, DateOnly maximumDate, CancellationToken cancellationToken)
    {
        TmdbImportResult result = new TmdbImportResult();

        Dictionary<string, Genre> genresByName = (await database.Genres
                .AsNoTracking().ToListAsync(cancellationToken))
            .GroupBy(genre => genre.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        Dictionary<int, Series> seriesByExternalId = (await database.SeriesList
                .Where(series => series.ExternalSource == externalSource && series.ExternalId.HasValue)
                .ToListAsync(cancellationToken))
            .ToDictionary(series => series.ExternalId!.Value);

        HashSet<int> existingMovieIds = (await database.Programmes
                .AsNoTracking()
                .Where(programme => programme.ExternalSource == externalSource &&
                    programme.ExternalId.HasValue && programme.SeriesId == null)
                .Select(programme => programme.ExternalId!.Value)
                .ToListAsync(cancellationToken)).ToHashSet();

        HashSet<int> existingEpisodeIds = (await database.Programmes
                .AsNoTracking()
                .Where(programme => programme.ExternalSource == externalSource &&
                    programme.ExternalId.HasValue && programme.SeriesId != null)
                .Select(programme => programme.ExternalId!.Value)
                .ToListAsync(cancellationToken)).ToHashSet();

        var existingPositions = await database.Programmes.AsNoTracking()
            .Where(programme => programme.SeriesId.HasValue &&
                programme.SeasonNumber.HasValue && programme.EpisodeNumber.HasValue)
            .Select(programme => new
            {
                programme.SeriesId,
                programme.SeasonNumber,
                programme.EpisodeNumber
            })
            .ToListAsync(cancellationToken);

        HashSet<(int seriesId, int seasonNumber, int episodeNumber)> occupiedPositions =
            existingPositions.Select(position =>
                (position.SeriesId!.Value, position.SeasonNumber!.Value, position.EpisodeNumber!.Value)).ToHashSet();

        HashSet<(int externalSeriesId, int seasonNumber, int episodeNumber)> stagedPositions = new();

        foreach (TmdbMovieDetails movie in preview.movies)
        {
            if (!isValidMovie(movie, minimumDate, maximumDate) || existingMovieIds.Contains(movie.id))
            {
                result.skippedMovies++;
                continue;
            }

            Genre? genre = findOrAddGenre(database, genresByName, movie.genres, result);
            if (genre == null)
            {
                result.skippedMovies++;
                continue;
            }

            Programme programme = createProgramme(
                movie.title!, movie.overview, movie.runtime!.Value,
                movie.id, movie.releaseDate!, genre, movie.voteAverage, movie.voteCount);

                        // TmdbArtworkPaths.assign(programme, TmdbArtworkPaths.select(movie.backdropPath, movie.posterPath));
            TmdbArtworkPaths.assign(programme, TmdbArtworkPaths.select(movie.posterPath, movie.backdropPath));
            database.Programmes.Add(programme);
            existingMovieIds.Add(movie.id);
            result.importedMovies++;
        }

        HashSet<int> processedSeriesIds = new();
        foreach (TmdbSeriesPreview sample in preview.series)
        {
            TmdbSeriesDetails seriesDetails = sample.series;
            if (!isValidSeries(seriesDetails, minimumDate, maximumDate) ||
                !processedSeriesIds.Add(seriesDetails.id))
            {
                result.skippedSeries++;
                result.skippedEpisodes += sample.episodes.Count;
                continue;
            }

            List<TmdbEpisode> eligibleEpisodes = sample.episodes
                .Where(episode => isValidEpisode(episode, minimumDate, maximumDate))
                .ToList();
            result.skippedEpisodes += sample.episodes.Count - eligibleEpisodes.Count;

            bool exists = seriesByExternalId.TryGetValue(seriesDetails.id, out Series? existingSeries);
            List<TmdbEpisode> newEpisodes = new();

            foreach (TmdbEpisode episode in eligibleEpisodes)
            {
                if (existingEpisodeIds.Contains(episode.id) ||
                    !stagedPositions.Add((seriesDetails.id, episode.seasonNumber, episode.episodeNumber)))
                {
                    result.skippedEpisodes++;
                    continue;
                }

                if (exists && existingSeries != null && occupiedPositions.Contains(
                    (existingSeries.SeriesId, episode.seasonNumber, episode.episodeNumber)))
                {
                    result.skippedEpisodes++;
                    continue;
                }

                newEpisodes.Add(episode);
            }

            // Do not create a parent series or a genre when there are no new episodes.
            if (newEpisodes.Count == 0)
            {
                result.skippedSeries++;
                continue;
            }

            Genre? genre = findOrAddGenre(database, genresByName, seriesDetails.genres, result);
            if (genre == null)
            {
                result.skippedSeries++;
                result.skippedEpisodes += newEpisodes.Count;
                continue;
            }

            Series parentSeries;
            if (exists && existingSeries != null)
            {
                parentSeries = existingSeries;
                result.reusedSeries++;
                if (!parentSeries.primaryGenreId.HasValue && parentSeries.primaryGenre == null)
                {
                    if (genre.GenreId > 0)
                    {
                        parentSeries.primaryGenreId = genre.GenreId;
                    }
                    else
                    {
                        parentSeries.primaryGenre = genre;
                    }
                }
            }
            else
            {
                parentSeries = new Series
                {
                    SeriesName = shorten(seriesDetails.name!, 150),
                    Description = shortenOptional(seriesDetails.overview, 500),
                    ExternalSource = externalSource,
                    ExternalId = seriesDetails.id,
                    OriginalFirstAirDate = parseDate(seriesDetails.firstAirDate!),
                    StartDate = null,
                    EndDate = null
                };

                (parentSeries.AudienceRating, parentSeries.VoteCount) =
                    TmdbAudienceRating.normalize(seriesDetails.voteAverage, seriesDetails.voteCount);

                if (genre.GenreId > 0)
                {
                    parentSeries.primaryGenreId = genre.GenreId;
                }
                else
                {
                    parentSeries.primaryGenre = genre;
                }
                TmdbArtworkPaths.assign(parentSeries, TmdbArtworkPaths.select(seriesDetails.backdropPath, seriesDetails.posterPath));

                // TMDB premiere dates are not broadcast licence dates.
                database.SeriesList.Add(parentSeries);
                seriesByExternalId.Add(seriesDetails.id, parentSeries);
                result.importedSeries++;
            }

            foreach (TmdbEpisode episode in newEpisodes)
            {
                Programme programme = createProgramme(
                    episode.name!, episode.overview, episode.runtime!.Value,
                    episode.id, episode.airDate!, genre, episode.voteAverage, episode.voteCount);
                TmdbArtworkPaths.assign(programme, TmdbArtworkPaths.select(episode.stillPath,
                    seriesDetails.backdropPath, seriesDetails.posterPath));
                programme.SeasonNumber = episode.seasonNumber;
                programme.EpisodeNumber = episode.episodeNumber;

                if (parentSeries.SeriesId == 0)
                {
                    programme.Series = parentSeries;
                }
                else
                {
                    programme.SeriesId = parentSeries.SeriesId;
                    occupiedPositions.Add((parentSeries.SeriesId, episode.seasonNumber, episode.episodeNumber));
                }

                database.Programmes.Add(programme);
                existingEpisodeIds.Add(episode.id);
                result.importedEpisodes++;
            }
        }

        return result;
    }

    private static Genre? findOrAddGenre(
        TvScheduleContext database, Dictionary<string, Genre> genresByName,
        List<TmdbGenre>? sourceGenres, TmdbImportResult result)
    {
        foreach (TmdbGenre sourceGenre in sourceGenres ?? new List<TmdbGenre>())
        {
            if (sourceGenre.id <= 0 || string.IsNullOrWhiteSpace(sourceGenre.name))
            {
                continue;
            }

            string name = sourceGenre.name.Trim();
            if (name.Length > 100)
            {
                continue;
            }

            if (genresByName.TryGetValue(name, out Genre? existingGenre))
            {
                return existingGenre;
            }
            else
            {
                Genre newGenre = new Genre { Name = name, Description = "Imported from TMDB" };
                database.Genres.Add(newGenre);
                genresByName.Add(name, newGenre);
                result.createdGenres++;
                return newGenre;
            }
        }

        return null;
    }

    private static Programme createProgramme(
        string title, string? overview, int durationMinutes,
        int externalId, string originalDate, Genre genre, decimal? voteAverage, int? voteCount)
    {
        Programme programme = new Programme
        {
            Title = shorten(title, 150),
            Description = shortenOptional(overview, 500),
            DurationMinutes = durationMinutes,
            ExternalSource = externalSource,
            ExternalId = externalId,
            OriginalReleaseDate = parseDate(originalDate)
        };

        (programme.AudienceRating, programme.VoteCount) = TmdbAudienceRating.normalize(voteAverage, voteCount);

        // Existing genres use their SQL ID. New genres are inserted through their navigation.
        if (genre.GenreId > 0)
        {
            programme.GenreId = genre.GenreId;
        }
        else
        {
            programme.Genre = genre;
        }

        return programme;
    }

    internal static void validateVersionedPreview(TmdbDatasetPreview preview,
        DateOnly minimumDate, DateOnly maximumDate)
    {
        foreach (TmdbMovieDetails movie in preview.movies)
        {
            if (!isValidMovie(movie, minimumDate, maximumDate) || !hasValidGenre(movie.genres))
            {
                throw new InvalidDataException("A selected movie cannot be imported with its current metadata.");
            }
        }

        foreach (TmdbSeriesPreview selected in preview.series)
        {
            if (!isValidSeries(selected.series, minimumDate, maximumDate) ||
                !hasValidGenre(selected.series.genres) ||
                selected.episodes.Any(episode => !isValidEpisode(episode, minimumDate, maximumDate)))
            {
                throw new InvalidDataException("A selected series or episode cannot be imported with its current metadata.");
            }
        }
    }

    private static bool hasValidGenre(List<TmdbGenre>? genres)
    {
        return genres != null && genres.Any(genre => genre.id > 0 &&
            !string.IsNullOrWhiteSpace(genre.name) && genre.name.Trim().Length <= 100);
    }

    private static bool isValidMovie(TmdbMovieDetails movie, DateOnly minimumDate, DateOnly maximumDate)
    {
        return movie != null && movie.id > 0 && !movie.adult &&
            !string.IsNullOrWhiteSpace(movie.title) && validRuntime(movie.runtime) &&
            validDate(movie.releaseDate, minimumDate, maximumDate);
    }

    private static bool isValidSeries(TmdbSeriesDetails series, DateOnly minimumDate, DateOnly maximumDate)
    {
        return series != null && series.id > 0 && !series.adult &&
            !string.IsNullOrWhiteSpace(series.name) &&
            // Only the episodes must fall in the range; a named series may have started earlier.
            validDate(series.firstAirDate, DateOnly.MinValue, maximumDate);
    }

    private static bool isValidEpisode(TmdbEpisode episode, DateOnly minimumDate, DateOnly maximumDate)
    {
        return episode != null && episode.id > 0 && episode.seasonNumber > 0 && episode.episodeNumber > 0 &&
            !string.IsNullOrWhiteSpace(episode.name) && validRuntime(episode.runtime) &&
            validDate(episode.airDate, minimumDate, maximumDate);
    }

    private static bool validRuntime(int? durationMinutes)
    {
        return durationMinutes.HasValue && durationMinutes.Value >= 1 && durationMinutes.Value <= 1439;
    }

    private static bool validDate(string? date, DateOnly minimumDate, DateOnly maximumDate)
    {
        if (string.IsNullOrWhiteSpace(date))
        {
            return false;
        }

        bool parsed = DateOnly.TryParseExact(
            date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly originalDate);
        return parsed && originalDate >= minimumDate && originalDate <= maximumDate;
    }

    private static DateTime parseDate(string date)
    {
        DateOnly parsedDate = DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return parsedDate.ToDateTime(TimeOnly.MinValue);
    }

    private static string shorten(string value, int maximumLength)
    {
        string trimmed = value.Trim();
        if (trimmed.Length <= maximumLength)
        {
            return trimmed;
        }

        int length = maximumLength;
        if (char.IsHighSurrogate(trimmed[length - 1]))
        {
            length--;
        }

        return trimmed.Substring(0, length);
    }

    private static string? shortenOptional(string? value, int maximumLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return shorten(value, maximumLength);
    }
}
