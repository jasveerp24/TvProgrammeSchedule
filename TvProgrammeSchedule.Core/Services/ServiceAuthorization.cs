using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Services;

internal static class ServiceAuthorization
{
    private static User GetUser(AuthenticationService? authentication)
    {
        User? user = authentication?.CurrentUser;

        if (user == null)
        {
            throw new UnauthorizedAccessException(
                "Please sign in before changing records.");
        }

        return user;
    }

    public static int RequireSignedIn(
        AuthenticationService? authentication)
    {
        return GetUser(authentication).UserId;
    }

    public static int RequireWriter(
        AuthenticationService? authentication,
        bool allowScheduler = false)
    {
        User user = GetUser(authentication);

        bool allowed =
            user.Role == UserRole.Admin ||
            (allowScheduler && user.Role == UserRole.Scheduler);

        Permissions.Require(allowed);
        return user.UserId;
    }

    public static void RequireSameUser(
        AuthenticationService? authentication,
        int expectedUserId)
    {
        if (RequireSignedIn(authentication) != expectedUserId)
        {
            throw new UnauthorizedAccessException(
                "The signed-in account changed. Please try again.");
        }
    }

    public static void RequireSameWriter(
        AuthenticationService? authentication,
        int expectedUserId,
        bool allowScheduler = false)
    {
        if (RequireWriter(authentication, allowScheduler) != expectedUserId)
        {
            throw new UnauthorizedAccessException(
                "The signed-in account changed. Please try again.");
        }
    }

    public static async Task CheckWriterAsync(
        TvScheduleContext db,
        AuthenticationService? authentication,
        int expectedUserId,
        bool allowScheduler = false)
    {
        RequireSameWriter(
            authentication, expectedUserId, allowScheduler);

        UserRecord? account = await db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(user => user.UserId == expectedUserId);

        bool allowed =
            account != null &&
            account.Active &&
            (
                string.Equals(
                    account.Role,
                    nameof(UserRole.Admin),
                    StringComparison.OrdinalIgnoreCase)
                ||
                (
                    allowScheduler &&
                    string.Equals(
                        account.Role,
                        nameof(UserRole.Scheduler),
                        StringComparison.OrdinalIgnoreCase)
                )
            );

        if (!allowed)
        {
            throw new UnauthorizedAccessException(
                "Your account is inactive or no longer allowed to " +
                "change these records. Sign in again.");
        }

        RequireSameWriter(
            authentication, expectedUserId, allowScheduler);
    }
}
