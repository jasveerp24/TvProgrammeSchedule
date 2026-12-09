namespace TvProgrammeSchedule.Core.Services;

// One shared date range for every TMDB import check (fix A3).
public static class TmdbDateLimits
{
    public static readonly DateOnly firstDate = new DateOnly(AgentImportRequestValidator.firstYear, 1, 1);

    // End of the current year, so imports keep working after 2026.
    public static DateOnly lastDate
    {
        get
        {
                       // return new DateOnly(DateTime.Today.Year, 12, 31);
            return new DateOnly(DateTime.Today.Year, 12, 30);
        }
    }
}
