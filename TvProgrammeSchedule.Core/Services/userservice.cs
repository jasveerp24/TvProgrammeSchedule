using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedule.Core.DataStructures;
using TvProgrammeSchedule.Core.Security;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.DataStructures;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Security;

namespace TvProgrammeSchedulingSystem.Services;

public class UserService
{
    private readonly SemaphoreSlim cacheGate = new(1, 1);
    private readonly WriteLock cacheLock = new WriteLock();

    private UserHashTable? cache;

    private readonly DbContextOptions<TvScheduleContext> _options;

    public UserService(DbContextOptions<TvScheduleContext> options)
    {
        _options = options;
    }

    public async Task<List<UserRecord>> GetAllAsync()
    {
        while (true)
        {
            UserRecord[]? users = cacheLock.Read(CopyCachedUsers);

            if (users != null)
            {
                // Sort detached copies after releasing the cache lock.
                return users.OrderBy(user => user.Username).ToList();
            }

            await EnsureLoadedAsync();
        }
    }

    public async Task<UserRecord?> GetByIdAsync(int id)
    {
        if (id <= 0)
        {
            return null;
        }

        while (true)
        {
            bool cacheLoaded = false;

            UserRecord? user = cacheLock.Read(() =>
            {
                if (cache == null)
                {
                    return null;
                }

                cacheLoaded = true;
                return CopyPublicUser(cache.FindById(id));
            });

            if (cacheLoaded)
            {
                return user;
            }

            await EnsureLoadedAsync();
        }
    }

    public async Task<UserRecord> AddAsync(
        string username,
        string password,
        UserRole role)
    {
        username = ValidateUsername(username);
        PasswordValidator.validatePassword(password);
        ValidateRole(role);

        // Slow password work runs before acquiring the service gate.
        string passwordHash = await Task.Run(
            () => PasswordHasher.HashPassword(password));

        await cacheGate.WaitAsync();

        try
        {
            await using var db = new TvScheduleContext(_options);

            AssertDatabaseOutsideCacheLock();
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

            UpdateCache(user);

            return CopyPublicUser(user)!;
        }
        finally
        {
            cacheGate.Release();
        }
    }

    public async Task<bool> UpdateAsync(
        int actingUserId,
        int id,
        string username,
        UserRole role)
    {
        username = ValidateUsername(username);
        ValidateRole(role);

        await cacheGate.WaitAsync();

        try
        {
            await using var db = new TvScheduleContext(_options);

            AssertDatabaseOutsideCacheLock();
            UserRecord? user = await db.Users.FindAsync(id);

            if (user == null)
            {
                RemoveCachedUser(id);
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

            AssertDatabaseOutsideCacheLock();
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
            UpdateCache(user);

            return true;
        }
        finally
        {
            cacheGate.Release();
        }
    }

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

        await cacheGate.WaitAsync();

        try
        {
            await using var db = new TvScheduleContext(_options);

            AssertDatabaseOutsideCacheLock();
            UserRecord? user = await db.Users.FindAsync(id);

            if (user == null)
            {
                RemoveCachedUser(id);
                return false;
            }

            user.Active = active;

            await SaveUserChangesAsync(db);
            UpdateCache(user);

            return true;
        }
        finally
        {
            cacheGate.Release();
        }
    }

    public async Task<bool> DeleteAsync(int actingUserId, int id)
    {
        if (id == actingUserId)
        {
            throw new ArgumentException(
                "You cannot delete your own account while signed in.");
        }

        await cacheGate.WaitAsync();

        try
        {
            await using var db = new TvScheduleContext(_options);

            AssertDatabaseOutsideCacheLock();
            UserRecord? user = await db.Users.FindAsync(id);

            if (user == null)
            {
                RemoveCachedUser(id);
                return false;
            }

            AssertDatabaseOutsideCacheLock();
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

            RemoveCachedUser(id);

            return true;
        }
        finally
        {
            cacheGate.Release();
        }
    }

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
        AssertDatabaseOutsideCacheLock();
        UserRecord? original = await db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(user => user.UserId == userId);

        if (original == null || !original.Active)
        {
            throw new ArgumentException(
                "Your account could not be found.");
        }

        string expectedPassword = original.Password;

        // Only strings are used by this worker; it does not use db.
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

        await cacheGate.WaitAsync();

        try
        {
            // The earlier query was untracked, so this loads fresh data.
            AssertDatabaseOutsideCacheLock();
            UserRecord? user = await db.Users.FindAsync(userId);

            if (user == null || !user.Active)
            {
                throw new ArgumentException(
                    "Your account could not be found.");
            }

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
            UpdateCache(user);
        }
        finally
        {
            cacheGate.Release();
        }
    }

    public async Task<int> UpgradeLegacyPasswordsAsync()
    {
        await using var db = new TvScheduleContext(_options);

        AssertDatabaseOutsideCacheLock();
        UserRecord[] originalUsers = await db.Users
            .AsNoTracking()
            .ToArrayAsync();

        // These are untracked snapshots, not tracked database entities.
        string?[] preparedHashes = await Task.Run(() =>
        {
            var hashes = new string?[originalUsers.Length];

            for (int i = 0; i < originalUsers.Length; i++)
            {
                string password = originalUsers[i].Password;

                if (!string.IsNullOrWhiteSpace(password) &&
                    !PasswordHasher.IsHash(password))
                {
                    hashes[i] = PasswordHasher.HashPassword(password);
                }
            }

            return hashes;
        });

        await cacheGate.WaitAsync();

        try
        {
            int upgradedCount = 0;

            for (int i = 0; i < originalUsers.Length; i++)
            {
                string? preparedHash = preparedHashes[i];

                if (preparedHash == null)
                {
                    continue;
                }

                AssertDatabaseOutsideCacheLock();
                UserRecord? current = await db.Users.FindAsync(
                    originalUsers[i].UserId);

                if (current == null)
                {
                    continue;
                }

                // Skip a password changed while hashing was running.
                if (!string.Equals(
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

            // Passwords are absent from the public cache.
            return upgradedCount;
        }
        finally
        {
            cacheGate.Release();
        }
    }

    public async Task<User?> GetActiveUserByUsernameAsync(string username)
    {
        // This SQL-only lookup does not access the cache.
        await using var db = new TvScheduleContext(_options);

        AssertDatabaseOutsideCacheLock();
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

        // Authentication needs the stored hash to verify sign-in.
        return new User(
            record.UserId,
            record.Username,
            record.Password,
            role);
    }

    public async Task RefreshAsync()
    {
        await cacheGate.WaitAsync();

        try
        {
            await LoadSnapshotAsync();
        }
        finally
        {
            cacheGate.Release();
        }
    }

    private async Task EnsureLoadedAsync()
    {
        if (cacheLock.Read(() => cache != null))
        {
            return;
        }

        await cacheGate.WaitAsync();

        try
        {
            // Another operation may have loaded it while we waited.
            if (cacheLock.Read(() => cache == null))
            {
                await LoadSnapshotAsync();
            }
        }
        finally
        {
            cacheGate.Release();
        }
    }

    // Called only while the service gate is held.
    private async Task LoadSnapshotAsync()
    {
        await using var db = new TvScheduleContext(_options);

        AssertDatabaseOutsideCacheLock();
        List<UserRecord> records = await db.Users
            .AsNoTracking()
            .ToListAsync();

        var loaded = new UserHashTable();

        foreach (UserRecord record in records)
        {
            loaded.Put(record.UserId, CopyPublicUser(record)!);
        }

        // Publish only after the entire replacement is ready.
        // A failed database load leaves the previous cache available.
        cacheLock.Write(() =>
        {
            cache = loaded;
        });
    }

    // Called only inside cacheLock.Read.
    private UserRecord[]? CopyCachedUsers()
    {
        if (cache == null)
        {
            return null;
        }

        UserRecord[] users = cache.ToArray();

        for (int i = 0; i < users.Length; i++)
        {
            users[i] = CopyPublicUser(users[i])!;
        }

        return users;
    }

    private void UpdateCache(UserRecord record)
    {
        cacheLock.Write(() =>
        {
            if (cache == null)
            {
                return;
            }

            try
            {
                cache.Put(record.UserId, CopyPublicUser(record)!);
            }
            catch
            {
                // SQL already succeeded. Reload on the next cache read.
                cache = null;
            }
        });
    }

    private void RemoveCachedUser(int id)
    {
        if (id <= 0)
        {
            return;
        }

        cacheLock.Write(() =>
        {
            if (cache == null)
            {
                return;
            }

            try
            {
                cache.Delete(id);
            }
            catch
            {
                cache = null;
            }
        });
    }

    private async Task SaveUserChangesAsync(
        TvScheduleContext db,
        bool deleting = false)
    {
        AssertDatabaseOutsideCacheLock();

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException error)
        {
            throw new ArgumentException(
                "This account changed or was removed while saving. " +
                "Refresh and try again.",
                error);
        }
        catch (DbUpdateException error)
            when (DbErrors.IsDuplicate(error))
        {
            throw new ArgumentException(
                "That username is already taken. Refresh and try again.",
                error);
        }
        catch (DbUpdateException error)
            when (deleting && DbErrors.IsInUse(error))
        {
            throw new ArgumentException(
                "This account is referenced by other records. " +
                "Disable the account instead. Refresh and try again.",
                error);
        }
    }

    private void AssertDatabaseOutsideCacheLock()
    {
        Debug.Assert(
            !cacheLock.IsHeldByCurrentThread,
            "Database work must not run inside the cache lock.");
    }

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

    private static void ValidateRole(UserRole role)
    {
        if (!Enum.IsDefined(role))
        {
            throw new ArgumentException(
                "The selected role is invalid.");
        }
    }
}
