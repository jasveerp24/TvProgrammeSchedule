namespace TvProgrammeSchedule.Core.Api;

// Cleans up a TMDB rating and vote count before they are stored.
public static class TmdbAudienceRating
{
    // Returns the rating rounded to 2 decimals with its vote count. Drops both when the vote count is missing or
    // negative, and drops only the rating when it is out of range or there are no votes.
    public static (decimal? rating, int? votes) normalize(decimal? rating, int? votes)
    {
        if (!votes.HasValue || votes.Value < 0)
        {
            return (null, null);
        }
        else if (votes.Value == 0 || !rating.HasValue || rating.Value < 0 || rating.Value > 10)
        {
            return (null, votes);
        }
        else
        {
            return (Math.Round(rating.Value, 2, MidpointRounding.AwayFromZero), votes);
        }
    }
}
