using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Services;

// Decides what the signed-in user is allowed to do. Both the screens and the services use these checks.
public static class Permissions
{
    // True when someone is signed in.
    public static bool CanView(AuthenticationService authentication) =>
        authentication != null && authentication.CurrentUser != null;

    // True when the user can change the schedule (a Scheduler or an Admin).
    public static bool CanManageSchedule(AuthenticationService authentication) =>
        CanView(authentication) &&
        (authentication.HasRole(UserRole.Admin) || authentication.HasRole(UserRole.Scheduler));

    // True when the user can change programmes, series and genres. The same rule as for the schedule.
    public static bool CanManageProgrammes(AuthenticationService authentication) =>
        CanManageSchedule(authentication);

    // True when the user can change channels (an Admin).
    public static bool CanManageChannels(AuthenticationService authentication) =>
        CanView(authentication) && authentication.HasRole(UserRole.Admin);

    // True when the user can manage user accounts (an Admin).
    public static bool CanManageUsers(AuthenticationService authentication) =>
        CanManageChannels(authentication);

    // Throws an UnauthorizedAccessException when the permission check failed.
    public static void Require(bool permitted)
    {
        if (!permitted)
            throw new UnauthorizedAccessException("Please sign in with an account allowed to perform this action.");
    }
}
