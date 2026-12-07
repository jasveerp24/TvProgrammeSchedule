namespace TvProgrammeSchedule.WinForms.Forms;

internal static class AudienceRatingDisplay
{
    internal static string format(decimal? rating)
    {
        if (rating.HasValue)
        {
            return $"{rating.Value:0.00}/10";
        }
        return "Not rated";
    }

    internal static string gridValue(decimal? rating)
    {
        if (rating.HasValue)
        {
            return $"{rating.Value:0.00}";
        }
        return "Not rated";
    }

    internal static string details(decimal? rating, int? votes)
    {
        if (votes.HasValue)
        {
            return $"{format(rating)} ({votes.Value:N0} votes)";
        }
        return format(rating);
    }
}
