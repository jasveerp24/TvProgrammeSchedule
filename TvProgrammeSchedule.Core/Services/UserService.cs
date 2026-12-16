using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedule.Core.DataStructures;
using TvProgrammeSchedule.Core.Security;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.DataStructures;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Security;

namespace TvProgrammeSchedulingSystem.Services;

// Manages user accounts: listing, adding, editing, disabling, deleting and changing passwords. A cache of the users
// sits in front of the database.
public class UserService
{
    // The database options used to open a new context for each operation.
    private readonly DbContextOptions<TvScheduleContext> _options;

    // Holds the UserHashTable and both locks (see SnapshotCache for the locking rules)
    private readonly SnapshotCache<UserRecord> cache;

    // Creates the service. Every copy in the cache has its password blanked, so hashes never enter the cache.
    public UserService(DbContextOptions<TvScheduleContext> options)
    {
        _options = options;

        // Every copy has its password blanked, so hashes never enter the cache
        cache = new SnapshotCache<UserRecord>(
            () => new UserHashTable(),
            LoadAllAsync,
            user => CopyPublicUser(user)!);
    }

    // Returns every user sorted by username. Passwords are never included.
    public async Task<List<UserRecord>> GetAllAsync()
    {
        UserRecord[] users = await cache.GetAllAsync();
        return users.OrderBy(user => user.Username).ToList();
    }

    // Returns the user with this ID (without the password), or null when there is none.
    public Task<UserRecord?> GetByIdAsync(int id) => cache.GetByIdAsync(id);

    // Reloads all users from the database, to pick up changes made elsewhere.
    public Task RefreshAsync() => cache.RefreshAsync();

    // Adds a user. Checks the username, password and role, hashes the password away from the cache gate, then saves
    // it. Throws an exception when the username is already taken.
    public async Task<UserRecord> AddAsync(
        string username,
        string password,
        UserRole role)
    {
        username = ValidateUsername(username);
        PasswordValidator.validatePassword(password);
        ValidateRole(role);

        // Slow password work runs before entering the cache gate.
        string passwordHash = await Task.Run(
            () => PasswordHasher.HashPassword(password));

        return await cache.WriteAsync(async () =>
        {
            await using var db = new TvScheduleContext(_options);

            bool exists = await db.Users.AnyAsync(
                user => user.Username == username);

            if (exists)
            {
                throw new ArgumentException(
                    "That username is already taken.");
            }

            var user = new UserRecord
            {
                Username = username,
                Password = passwordHash,
                Role = role.ToString(),
                Active = true,
                CreationDate = DateTime.Now
            };

            db.Users.Add(user);
            await SaveUserChangesAsync(db);

            cache.Put(user);
            return CopyPublicUser(user)!;
        });
    }

    // Changes a user's username and role. Throws an exception when the new username is already taken. Returns false
    // when the user no longer exists.
    public async Task<bool> UpdateAsync(
        int actingUserId,
        int id,
        string username,
        UserRole role)
    {
        username = ValidateUsername(username);
        ValidateRole(role);

        return await cache.WriteAsync(async () =>
        {
            await using var db = new TvScheduleContext(_options);

            UserRecord? user = await db.Users.FindAsync(id);

            if (user == null)
            {
                cache.Remove(id);
                return false;
            }

            bool changingSelf = user.UserId == actingUserId;

            bool roleChanged = !string.Equals(
                user.Role,
                role.ToString(),
                StringComparison.OrdinalIgnoreCase);

            bool nameChanged = !string.Equals(
                user.Username,
                username,
                StringComparison.Ordinal);

            if (changingSelf && (roleChanged || nameChanged))
            {
                throw new ArgumentException(
                    "You cannot change your own username or role " +
                    "while signed in.");
            }

            bool taken = await db.Users.AnyAsync(
                other => other.UserId != id &&
                         other.Username == username);

            if (taken)
            {
                throw new ArgumentException(
                    "That username is already taken.");
            }

            user.Username = username;
            user.Role = role.ToString();

            await SaveUserChangesAsync(db);
            cache.Put(user);

            return true;
        });
    }

    // Enables or disables an account. An administrator cannot disable their own account. Returns false when the user
    // no longer exists.
    public async Task<bool> SetActiveAsync(
        int actingUserId,
        int id,
        bool active)
    {
        if (!active && id == actingUserId)
        {
            throw new ArgumentException(
                "You cannot disable your own account.");
        }

        return await cache.WriteAsync(async () =>
        {
            await using var db = new TvScheduleContext(_options);

            UserRecord? user = await db.Users.FindAsync(id);

            if (user == null)
            {
                cache.Remove(id);
                return false;
            }

            user.Active = active;

            await SaveUserChangesAsync(db);
            cache.Put(user);

            return true;
        });
    }

    // Deletes an account. An administrator cannot delete their own account, and a user who created schedule entries
    // cannot be deleted. Returns false when the user no longer exists.
    public async Task<bool> DeleteAsync(int actingUserId, int id)
    {
        if (id == actingUserId)
        {
            throw new ArgumentException(
                "You cannot delete your own account while signed in.");
        }

        return await cache.WriteAsync(async () =>
        {
            await using var db = new TvScheduleContext(_options);

            UserRecord? user = await db.Users.FindAsync(id);

            if (user == null)
            {
                cache.Remove(id);
                return false;
            }

            bool createdSchedules = await db.Schedules.AnyAsync(
                schedule => schedule.CreatedBy == id);

            if (createdSchedules)
            {
                throw new ArgumentException(
                    "This user created schedule entries, so the account " +
                    "cannot be deleted. Disable the account instead.");
            }

            db.Users.Remove(user);
            await SaveUserChangesAsync(db, deleting: true);

            cache.Remove(id);

            return true;
        });
    }

    // Changes a user's own password after checking the current one. The new password must follow the password rules.
    public async Task ChangePasswordAsync(
        int userId,
        string currentPassword,
        string newPassword)
    {
        PasswordValidator.validatePassword(newPassword);

        if (string.IsNullOrWhiteSpace(currentPassword))
        {
            throw new ArgumentException(
                "Enter your current password.");
        }

        await using var db = new TvScheduleContext(_options);

        // Read an untracked snapshot for password verification.
        UserRecord? original = await db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(user => user.UserId == userId);

        if (original == null || !original.Active)
        {
            throw new ArgumentException(
                "Your account could not be found.");
        }

        string expectedPassword = original.Password;

        // Slow password work runs before entering the cache gate.
        string replacementHash = await Task.Run(() =>
        {
            if (!PasswordHasher.VerifyPassword(
                    currentPassword, expectedPassword))
            {
                throw new ArgumentException(
                    "The current password is incorrect.");
            }

            return PasswordHasher.HashPassword(newPassword);
        });

        await cache.WriteAsync(async () =>
        {
            // The earlier query was untracked, so this loads fresh data.
            UserRecord? user = await db.Users.FindAsync(userId);

            if (user == null || !user.Active)
            {
                throw new ArgumentException(
                    "Your account could not be found.");
            }

            // Stop if someone else changed the password while hashing ran
            if (!string.Equals(
                    user.Password,
                    expectedPassword,
                    StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    "Your password changed while this request was running. " +
                    "Enter your current password and try again.");
            }

            user.Password = replacementHash;

            await SaveUserChangesAsync(db);
            cache.Put(user);
        });
    }

    // Replaces any plain-text or old-format password with a current hash. Returns how many passwords were changed.
    // Safe to run on every start.
    public async Task<int> UpgradeLegacyPasswordsAsync()
    {
        await using var db = new TvScheduleContext(_options);

        UserRecord[] originalUsers = await db.Users
            .AsNoTracking()
            .ToArrayAsync();

        // Slow hashing runs in the background, before entering the cache gate,
        // and outside any database work.
        string?[] preparedHashes = await Task.Run(() =>
        {
            var hashes = new string?[originalUsers.Length];

            // Parallel loop adapted from Microsoft (2026f).
            // Adapted to hash one user's password per iteration, using at most one thread per CPU core. Each
            // iteration writes only its own array slot.
            // One password per CPU core at a time
            var options = new ParallelOptions
            {
                MaxDegreeOfParallelism = Environment.ProcessorCount
            };

            // Each iteration reads only its own user and writes only its own slot,
            // so the threads never share anything that changes
            Parallel.For(0, originalUsers.Length, options, i =>
            {
                string password = originalUsers[i].Password;

                // Skip empty passwords and passwords that are already hashed
                if (!string.IsNullOrWhiteSpace(password) &&
                    !PasswordHasher.IsHash(password))
                {
                    hashes[i] = PasswordHasher.HashPassword(password);
                }
            });

            return hashes;
        });

        return await cache.WriteAsync(async () =>
        {
            int upgradedCount = 0;

            for (int i = 0; i < originalUsers.Length; i++)
            {
                string? preparedHash = preparedHashes[i];

                if (preparedHash == null)
                {
                    continue;
                }

                UserRecord? current = await db.Users.FindAsync(
                    originalUsers[i].UserId);

                // Skip a user deleted, or a password changed, while hashing ran
                if (current == null ||
                    !string.Equals(
                        current.Password,
                        originalUsers[i].Password,
                        StringComparison.Ordinal))
                {
                    continue;
                }

                current.Password = preparedHash;
                upgradedCount++;
            }

            if (upgradedCount > 0)
            {
                await SaveUserChangesAsync(db);
            }

            // Passwords are not in the cache, so it needs no update.
            return upgradedCount;
        });
    }

    // Finds an enabled user by username for sign-in. Reads the database directly, because the cache never holds the
    // password hash.
    public async Task<User?> GetActiveUserByUsernameAsync(string username)
    {
        // Sign-in needs the real hash, which the cache never holds, so this reads SQL.
        await using var db = new TvScheduleContext(_options);

        UserRecord? record = await db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(
                user => user.Username == username && user.Active);

        if (record == null)
        {
            return null;
        }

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

    // Reads every user from the database. Used to fill the cache.
    private async Task<List<UserRecord>> LoadAllAsync()
    {
        await using var db = new TvScheduleContext(_options);
        return await db.Users.AsNoTracking().ToListAsync();
    }

    // Saves the changes. A clash with another change or a duplicate username becomes a friendly message.
    private static async Task SaveUserChangesAsync(
        TvScheduleContext db,
        bool deleting = false)
    {
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException error)
        {
            throw UserFacingErrors.CreateException(
                "This account changed or was removed while saving. " +
                "Refresh and try again.",
                error);
        }
        catch (DbUpdateException error)
            when (DbErrors.IsDuplicate(error))
        {
            throw UserFacingErrors.CreateException(
                "That username is already taken. Refresh and try again.",
                error);
        }
        catch (DbUpdateException error)
            when (deleting && DbErrors.IsInUse(error))
        {
            throw UserFacingErrors.CreateException(
                "This account is referenced by other records. " +
                "Disable the account instead. Refresh and try again.",
                error);
        }
    }

    // Keeps the password hash from leaving the service
    private static UserRecord? CopyPublicUser(UserRecord? record)
    {
        if (record == null)
        {
            return null;
        }

        return new UserRecord
        {
            UserId = record.UserId,
            Username = record.Username,
            Password = string.Empty,
            Role = record.Role,
            Active = record.Active,
            CreationDate = record.CreationDate
        };
    }

    // Returns the username trimmed. Throws an exception when it is empty or longer than 50 characters.
    private static string ValidateUsername(string username)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            throw new ArgumentException("Username cannot be empty.");
        }

        username = username.Trim();

        if (username.Length > 50)
        {
            throw new ArgumentException(
                "Username cannot be longer than 50 characters.");
        }

        return username;
    }

    // Throws an exception when the role is not Viewer, Scheduler or Admin.
    private static void ValidateRole(UserRole role)
    {
        if (!Enum.IsDefined(role))
        {
            throw new ArgumentException(
                "The selected role is invalid.");
        }
    }
}
