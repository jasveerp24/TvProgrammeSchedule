namespace TvProgrammeSchedulingSystem.Models
{
    // The access levels, from lowest to highest. Viewers can only look, Schedulers can also change the schedule and
    // catalogue, Admins can do everything.
    public enum UserRole
    {
        Viewer = 0,
        Scheduler = 1,
        Admin = 2
    }
}
