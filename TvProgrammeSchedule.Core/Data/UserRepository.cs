using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Security;
using TvProgrammeSchedule.Core.Security;

namespace TvProgrammeSchedulingSystem.Data
{
    // Reads user accounts from dbo.users using EF Core.
    // Columns: userid, username, password, role, active, creation_date
    public class UserRepository : IUserRepository
    {
        // The database options used to open a new context for each lookup.
        private readonly DbContextOptions<TvScheduleContext> options;

        // Creates the repository. Throws an exception when no options are given.
        public UserRepository(DbContextOptions<TvScheduleContext> options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            this.options = options;
        }

        // Finds a user by username, or returns null when there is no such user or the username is invalid.
        public User? GetByUsername(string username)
        {
            try
            {
                username = UserValidator.validateUsername(username);
            }
            catch (ArgumentException)
            {
                return null;
            }
            using var db = new TvScheduleContext(options);

            // Only active accounts can sign in
            UserRecord? record = db.Users
                .AsNoTracking()
                .FirstOrDefault(u => u.Username == username && u.Active);

            if (record == null)
            {
                return null;
            }

            if (string.IsNullOrWhiteSpace(record.Password))
            {
                return null;
            }

            // The role is stored as text: "Viewer", "Scheduler" or "Admin"
            if (!Enum.TryParse(record.Role, true, out UserRole role) ||
                !Enum.IsDefined(role))
            {
                return null;
            }

            return new User(
                record.UserId,
                record.Username,
                record.Password,
                role);
        }
    }
}
