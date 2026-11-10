<<<<<<< HEAD
using System;

namespace TvProgrammeSchedule.Core
{

    // A small UI representation of the user that already logged in.
    // During integration, populate it from the team's authentication result.
    public enum UserRole { Admin, Scheduler, Viewer }

    public class SessionContext
    {
        public string Username { get; private set; }
        public string DisplayName { get; private set; }
        public UserRole Role { get; private set; }
        public bool IsAuthenticated { get; private set; }

        public SessionContext(string username, string displayName, UserRole role)
        {
            Username = username;
            DisplayName = displayName;
            Role = role;
            IsAuthenticated = true;
        }

        // A profile update must not alter the authenticated role or username.
        public void UpdateDisplayName(string name)
        {
            if (!IsAuthenticated) throw new UnauthorizedAccessException("Please sign in again.");
            DisplayName = name;
        }

        public void SignOut()
        {
            IsAuthenticated = false;
            Username = "";
            DisplayName = "";
            Role = UserRole.Viewer;
        }
    }


    public static class Permissions
    {
        public static bool CanView(SessionContext user)
        {
            return user != null && user.IsAuthenticated;
        }

        public static bool CanManageSchedule(SessionContext user)
        {
            return CanView(user) && (user.Role == UserRole.Admin || user.Role == UserRole.Scheduler);
        }

        public static bool CanManageProgrammes(SessionContext user)
        {
            // Provisional: Scheduler can manage programme information.
            // Confirm this with the team before final integration.
            return CanManageSchedule(user);
        }

        public static bool CanManageChannels(SessionContext user)
        {
            return CanView(user) && user.Role == UserRole.Admin;
        }

        public static bool CanManageUsers(SessionContext user)
        {
            return CanView(user) && user.Role == UserRole.Admin;
        }

        public static void Require(bool permitted)
        {
            if (!permitted)
                throw new UnauthorizedAccessException("You do not have permission to perform this action.");
        }
    }

}
=======
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Security;

namespace TvProgrammeSchedulingSystem.Services
{
    public class AuthenticationService
    {
        private readonly IUserRepository userRepository;

        public User? CurrentUser { get; private set; }

        public AuthenticationService() : this(new UserRepository())
        {
        }

        public AuthenticationService(IUserRepository repository)
        {
            userRepository = repository ?? throw new ArgumentNullException(nameof(repository));
        }

        public bool Login(string username, string password)
        {
            // Clear any previous authenticated user.
            CurrentUser = null;

            if (string.IsNullOrWhiteSpace(username) ||
                string.IsNullOrWhiteSpace(password))
            {
                return false;
            }

            User? user =
                userRepository.GetByUsername(username.Trim());

            if (user == null)
            {
                return false;
            }

            bool passwordMatches = PasswordHasher.VerifyPassword(
                password,
                user.PasswordHash);

            if (!passwordMatches)
            {
                return false;
            }

            CurrentUser = user;
            return true;
        }

        public void Logout()
        {
            CurrentUser = null;
        }

        public bool HasRole(UserRole requiredRole)
        {
            return CurrentUser != null &&
                   CurrentUser.HasRole(requiredRole);
        }
    }
}
>>>>>>> origin/feature-preetish
