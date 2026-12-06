namespace TvProgrammeSchedule.Core.Api;

public static class tmdbAudienceRating
{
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
            // return (Math.Round(rating.Value, 2, MidpointRounding.AwayFromZero), votes);
            return (rating.Value, votes);
        }
    }
}
