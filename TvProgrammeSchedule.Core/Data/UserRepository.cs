using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Data
{
    // Reads user accounts from dbo.users using EF Core.
    // Columns: userid, username, password, role, active, creation_date
    public class UserRepository : IUserRepository
    {
        private readonly DbContextOptions<TvScheduleContext> options;

        public UserRepository(DbContextOptions<TvScheduleContext> options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            this.options = options;
        }

        public User? GetByUsername(string username)
        {
            if (string.IsNullOrWhiteSpace(username))
            {
                return null;
            }

            username = username.Trim();

            if (username.Length > 50)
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