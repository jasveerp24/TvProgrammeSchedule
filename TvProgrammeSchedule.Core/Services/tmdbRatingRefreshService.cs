using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using TvProgrammeSchedule.Core.Api;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Core.Services;

public class tmdbRatingRefreshResult
{
    public int moviesUpdated { get; set; }
    public int seriesUpdated { get; set; }
    public int episodesUpdated { get; set; }
    public int unavailableRatings { get; set; }
    public int changedOrRemovedRecords { get; set; }
}

public class tmdbRatingRefreshService
{
    private readonly DbContextOptions<TvScheduleContext> databaseOptions;
    private readonly TmdbApiClient apiClient;
    private const string source = "tmdb";

    public tmdbRatingRefreshService(DbContextOptions<TvScheduleContext> databaseOptions, TmdbApiClient apiClient)
    {
        this.databaseOptions = databaseOptions ?? throw new ArgumentNullException(nameof(databaseOptions));
        this.apiClient = apiClient ?? throw new ArgumentNullException(nameof(apiClient));
    }

    public async Task<tmdbRatingRefreshResult> refreshAsync(Action<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        List<Programme> programmes;
        List<Series> series;
        await using (TvScheduleContext database = new TvScheduleContext(databaseOptions))
        {
            programmes = await database.Programmes.AsNoTracking().Include(item => item.Series)
                .Where(item => item.ExternalSource == source && item.ExternalId.HasValue)
                .ToListAsync(cancellationToken);
            series = await database.SeriesList.AsNoTracking()
                .Where(item => item.ExternalSource == source && item.ExternalId.HasValue)
                .ToListAsync(cancellationToken);
        }

        Dictionary<int, (decimal? rating, int? votes)> programmeRatings = new();
        Dictionary<int, (decimal? rating, int? votes)> seriesRatings = new();
        tmdbRatingRefreshResult result = new();
        progress?.Invoke("Retrieving audience ratings. No SQL writes yet.");

        var movieResults = await tmdbRequestBatch.fetchAsync(programmes.Where(item => !item.SeriesId.HasValue),
            async movie => (movie, details: await apiClient.getMovieDetailsAsync(movie.ExternalId!.Value, cancellationToken)),
            true, cancellationToken);
        foreach (var (movie, details) in movieResults)
        {
            if (details.id != movie.ExternalId)
            {
                throw new InvalidDataException("TMDB returned an unexpected movie identity.");
            }
            collectRating(programmeRatings, movie.ProgrammeId, details.voteAverage, details.voteCount, result);
        }
        progress?.Invoke("Movie ratings retrieved.");
        await using (TvScheduleContext early = new TvScheduleContext(databaseOptions))
{
    foreach (var (movie, details) in movieResults)
    {
        Programme? saved = await early.Programmes.FindAsync(movie.ProgrammeId);
        saved!.AudienceRating = details.voteAverage;
    }
    await early.SaveChangesAsync(cancellationToken);
}

        var seriesResults = await tmdbRequestBatch.fetchAsync(series,
            async parent => (parent, details: await apiClient.getSeriesDetailsAsync(parent.ExternalId!.Value, cancellationToken)),
            true, cancellationToken);
        foreach (var (parent, details) in seriesResults)
        {
            if (details.id != parent.ExternalId)
            {
                throw new InvalidDataException("TMDB returned an unexpected series identity.");
            }
            collectRating(seriesRatings, parent.SeriesId, details.voteAverage, details.voteCount, result);
        }
        progress?.Invoke("Series ratings retrieved.");

        foreach (Programme episode in programmes.Where(item => item.SeriesId.HasValue))
        {
            if (episode.Series == null || episode.Series.ExternalSource != source ||
                episode.Series.ExternalId.GetValueOrDefault() <= 0 ||
                episode.SeasonNumber.GetValueOrDefault() <= 0 || episode.EpisodeNumber.GetValueOrDefault() <= 0)
            {
                throw new InvalidDataException("An imported episode has an invalid parent or episode position. Correct its identity before refreshing ratings.");
            }
        }

        // One season request supplies every selected episode in that season.
        var groups = programmes.Where(item => item.SeriesId.HasValue)
            .GroupBy(item => (seriesId: item.Series!.ExternalId!.Value, season: item.SeasonNumber!.Value));
        var seasonResults = await tmdbRequestBatch.fetchAsync(groups,
            async group => (group, season: await apiClient.getSeasonDetailsAsync(group.Key.seriesId, group.Key.season, cancellationToken)),
            true, cancellationToken);
        foreach (var (group, season) in seasonResults)
        {
            if (season.seasonNumber != group.Key.season)
            {
                throw new InvalidDataException("TMDB returned an unexpected season identity.");
            }
            foreach (Programme episode in group)
            {
                tmdbEpisode? details = season.episodes.SingleOrDefault(item => item.id == episode.ExternalId &&
                    item.seasonNumber == episode.SeasonNumber && item.episodeNumber == episode.EpisodeNumber);
                if (details == null)
                {
                    throw new InvalidDataException("An imported episode no longer matches its TMDB identity and position. No ratings were saved.");
                }
                collectRating(programmeRatings, episode.ProgrammeId, details.voteAverage, details.voteCount, result);
            }
        }
        progress?.Invoke("Episode ratings retrieved. Saving rating fields only.");

        await using TvScheduleContext writeDatabase = new TvScheduleContext(databaseOptions);
        IDbContextTransaction? transaction = null;
        try
        {
            if (writeDatabase.Database.IsRelational())
            {
                transaction = await writeDatabase.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            }

            // Re-read identities before updating; never write a detached catalogue snapshot.
            Dictionary<int, Programme> currentProgrammes = await writeDatabase.Programmes.Include(item => item.Series)
                .Where(item => item.ExternalSource == source && item.ExternalId.HasValue)
                .ToDictionaryAsync(item => item.ProgrammeId, cancellationToken);
            Dictionary<int, Series> currentSeries = await writeDatabase.SeriesList
                .Where(item => item.ExternalSource == source && item.ExternalId.HasValue)
                .ToDictionaryAsync(item => item.SeriesId, cancellationToken);
            foreach (Programme original in programmes)
            {
                if (!programmeRatings.TryGetValue(original.ProgrammeId, out var rating))
                {
                    continue;
                }
                if (!currentProgrammes.TryGetValue(original.ProgrammeId, out Programme? current) ||
                    current.ExternalId != original.ExternalId || current.SeriesId != original.SeriesId ||
                    current.SeasonNumber != original.SeasonNumber || current.EpisodeNumber != original.EpisodeNumber ||
                    current.Series?.ExternalId != original.Series?.ExternalId || current.Series?.ExternalSource != original.Series?.ExternalSource)
                {
                    result.changedOrRemovedRecords++;
                    continue;
                }
                if (current.AudienceRating == rating.rating && current.VoteCount == rating.votes)
                {
                    continue;
                }
                current.AudienceRating = rating.rating;
                current.VoteCount = rating.votes;
                if (current.SeriesId.HasValue)
                {
                    result.episodesUpdated++;
                }
                else
                {
                    result.moviesUpdated++;
                }
            }
            foreach (Series original in series)
            {
                if (!seriesRatings.TryGetValue(original.SeriesId, out var rating))
                {
                    continue;
                }
                if (!currentSeries.TryGetValue(original.SeriesId, out Series? current) || current.ExternalId != original.ExternalId)
                {
                    result.changedOrRemovedRecords++;
                    continue;
                }
                if (current.AudienceRating == rating.rating && current.VoteCount == rating.votes)
                {
                    continue;
                }
                current.AudienceRating = rating.rating;
                current.VoteCount = rating.votes;
                result.seriesUpdated++;
            }
            await writeDatabase.SaveChangesAsync(cancellationToken);
            if (transaction != null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
            return result;
        }
        finally
        {
            if (transaction != null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    private static void collectRating(Dictionary<int, (decimal? rating, int? votes)> ratings,
        int localId, decimal? score, int? votes, tmdbRatingRefreshResult result)
    {
        // Missing or malformed provider values must not erase an existing valid rating.
        if (!votes.HasValue || votes.Value < 0 ||
            (votes.Value > 0 && (!score.HasValue || score.Value < 0 || score.Value > 10)))
        {
            result.unavailableRatings++;
            return;
        }
        var normalized = tmdbAudienceRating.normalize(score, votes);
        ratings.Add(localId, normalized);
    }
}
