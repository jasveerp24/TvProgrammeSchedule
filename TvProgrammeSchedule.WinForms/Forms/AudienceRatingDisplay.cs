namespace TvProgrammeSchedule.WinForms.Forms;

// Turns audience ratings into text for the screens.
internal static class AudienceRatingDisplay
{
    // Formats a rating as "7.80/10", or a dash when there is no rating.
    internal static string format(decimal? rating)
    {
        if (rating.HasValue)
        {
            return $"{rating.Value:0.00}/10";
        }
        return "Not rated";
    }

    // Formats a rating for a grid cell as "7.80", or a dash when there is no rating.
    internal static string gridValue(decimal? rating)
    {
        if (rating.HasValue)
        {
            return $"{rating.Value:0.00}";
        }
        return "Not rated";
    }

    // Formats a rating with its vote count, for example "7.80/10 (1,234 votes)".
    internal static string details(decimal? rating, int? votes)
    {
        if (votes.HasValue)
        {
            return $"{format(rating)} ({votes.Value:N0} votes)";
        }
        return format(rating);
    }
}
