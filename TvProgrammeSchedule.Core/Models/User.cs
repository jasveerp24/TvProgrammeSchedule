using System;

namespace TvProgrammeSchedulingSystem.Models
{
    // A signed-in user as the application sees them. It is read-only and checks its values when created.
    public class User
    {
        // The unique ID of the user.
        public int UserId { get; }

        // The username, with spaces trimmed.
        public string Username { get; }

        // The stored password hash (never the plain password).
        public string PasswordHash { get; }
        
        // What the user is allowed to do: Viewer, Scheduler or Admin.
        public UserRole Role { get; }

        // Creates a user. Throws an exception when the ID is not positive, the username or hash is empty, or the role
        // is invalid.
        public User(
            int userId,
            string username,
            string passwordHash,
            UserRole role)
        {
            if (userId <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(userId),
                    "User ID must be a positive number.");
            }

            if (string.IsNullOrWhiteSpace(username))
            {
                throw new ArgumentException(
                    "Username cannot be empty.",
                    nameof(username));
            }

            if (string.IsNullOrWhiteSpace(passwordHash))
            {
                throw new ArgumentException(
                    "Password hash cannot be empty.",
                    nameof(passwordHash));
            }

            if (!Enum.IsDefined(typeof(UserRole), role))
            {
                throw new ArgumentException(
                    "The selected role is invalid.",
                    nameof(role));
            }

            UserId = userId;
            Username = username.Trim();
            PasswordHash = passwordHash;
            Role = role;
        }

        // Returns true when the user has exactly the given role.
        public bool HasRole(UserRole requestedRole)
        {
            return Role == requestedRole;
        }
    }
}
