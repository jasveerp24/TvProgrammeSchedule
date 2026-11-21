using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Services;

public static class Permissions
{
    public static bool CanView(AuthenticationService authentication) =>
        authentication != null && authentication.CurrentUser != null;

    public static bool CanManageSchedule(AuthenticationService authentication) =>
        CanView(authentication) &&
        authentication.HasRole(UserRole.Admin);
    // (authentication.HasRole(UserRole.Admin) || authentication.HasRole(UserRole.Scheduler));

    public static bool CanManageProgrammes(AuthenticationService authentication) =>
        CanManageSchedule(authentication);

    public static bool CanManageChannels(AuthenticationService authentication) =>
        CanView(authentication) && authentication.HasRole(UserRole.Admin);

    public static bool CanManageUsers(AuthenticationService authentication) =>
        CanManageChannels(authentication);

    public static void Require(bool permitted)
    {
        if (!permitted)
            throw new UnauthorizedAccessException("Please sign in with an account allowed to perform this action.");
    }
}
