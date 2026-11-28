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

    private readonly DbContextOptions<TvScheduleContext> options;
    private readonly AuthenticationService? authentication;

    private UserHashTable? cache;

    public UserService(
        DbContextOptions<TvScheduleContext> options,
        AuthenticationService? authentication = null)
    {
        this.options = options
            ?? throw new ArgumentNullException(nameof(options));

        this.authentication = authentication;
    }

    public async Task<List<UserRecord>> GetAllAsync()
    {
        while (true)
        {
            UserRecord[]? users = cacheLock.Read(CopyCachedUsers);

            if (users != null)
                return users.OrderBy(user => user.Username).ToList();

            await EnsureLoadedAsync();
        }
    }

    public async Task<UserRecord?> GetByIdAsync(int id)
    {
        if (id <= 0) return null;

        while (true)
        {
            bool loaded = false;

            UserRecord? record = cacheLock.Read(() =>
            {
                if (cache == null) return null;

                loaded = true;
                return CopyPublicUser(cache.FindById(id));
            });

            if (loaded) return record;

            await EnsureLoadedAsync();
        }
    }

    public async Task<UserRecord> AddAsync(
        string username,
        string password,
        UserRole role)
    {
        int actorId = RequireAdministrator();

        username = ValidateUsername(username);
        PasswordValidator.validatePassword(password);
        ValidateRole(role);

        string hash = await Task.Run(
            () => PasswordHasher.HashPassword(password));

        await cacheGate.WaitAsync();

        try
        {
            await using var db = new TvScheduleContext(options);

            AssertUnlocked();
            await ServiceAuthorization.CheckWriterAsync(
                db, authentication, actorId);

            AssertUnlocked();

            if (await db.Users.AnyAsync(
                user => user.Username == username))
            {
                throw new ArgumentException(
                    "That username is already taken.");
            }

            var user = new UserRecord
            {
                Username = username,
                Password = hash,
                Role = role.ToString(),
                Active = true,
                CreationDate = DateTime.Now
            };

            db.Users.Add(user);

            ServiceAuthorization.RequireSameWriter(
                authentication, actorId);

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
        int actorId = RequireAdministrator(actingUserId);

        username = ValidateUsername(username);
        ValidateRole(role);

        await cacheGate.WaitAsync();

        try
        {
            await using var db = new TvScheduleContext(options);

            AssertUnlocked();
            await ServiceAuthorization.CheckWriterAsync(
                db, authentication, actorId);

            AssertUnlocked();
            UserRecord? user = await db.Users.FindAsync(id);

            if (user == null)
            {
                RemoveCachedUser(id);
                return false;
            }

            bool changingSelf = id == actorId;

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

            AssertUnlocked();

            if (await db.Users.AnyAsync(
                other => other.UserId != id &&
                         other.Username == username))
            {
                throw new ArgumentException(
                    "That username is already taken.");
            }

            user.Username = username;
            user.Role = role.ToString();

            ServiceAuthorization.RequireSameWriter(
                authentication, actorId);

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
        int actorId = RequireAdministrator(actingUserId);

        if (!active && id == actorId)
        {
            throw new ArgumentException(
                "You cannot disable your own account.");
        }

        await cacheGate.WaitAsync();

        try
        {
            await using var db = new TvScheduleContext(options);

            AssertUnlocked();
            await ServiceAuthorization.CheckWriterAsync(
                db, authentication, actorId);

            AssertUnlocked();
            UserRecord? user = await db.Users.FindAsync(id);

            if (user == null)
            {
                RemoveCachedUser(id);
                return false;
            }

            user.Active = active;

            ServiceAuthorization.RequireSameWriter(
                authentication, actorId);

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
        int actorId = RequireAdministrator(actingUserId);

        if (id == actorId)
        {
            throw new ArgumentException(
                "You cannot delete your own account while signed in.");
        }

        await cacheGate.WaitAsync();

        try
        {
            await using var db = new TvScheduleContext(options);

            AssertUnlocked();
            await ServiceAuthorization.CheckWriterAsync(
                db, authentication, actorId);

            AssertUnlocked();
            UserRecord? user = await db.Users.FindAsync(id);

            if (user == null)
            {
                RemoveCachedUser(id);
                return false;
            }

            AssertUnlocked();

            if (await db.Schedules.AnyAsync(
                schedule => schedule.CreatedBy == id))
            {
                throw new ArgumentException(
                    "This user created schedule entries, so the account " +
                    "cannot be deleted. Disable the account instead.");
            }

            db.Users.Remove(user);

            ServiceAuthorization.RequireSameWriter(
                authentication, actorId);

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
        int actorId =
            ServiceAuthorization.RequireSignedIn(authentication);

        if (actorId != userId)
        {
            throw new UnauthorizedAccessException(
                "You can only change the password of your " +
                "signed-in account.");
        }

        PasswordValidator.validatePassword(newPassword);

        if (string.IsNullOrWhiteSpace(currentPassword))
        {
            throw new ArgumentException(
                "Enter your current password.");
        }

        await using var db = new TvScheduleContext(options);

        AssertUnlocked();

        UserRecord? original = await db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(user => user.UserId == userId);

        if (original == null || !original.Active)
        {
            throw new ArgumentException(
                "Your account could not be found.");
        }

        string expectedPassword = original.Password;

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
            ServiceAuthorization.RequireSameUser(
                authentication, actorId);

            AssertUnlocked();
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
                    "Your password changed while this request was " +
                    "running. Enter your current password and try again.");
            }

            user.Password = replacementHash;

            ServiceAuthorization.RequireSameUser(
                authentication, actorId);

            await SaveUserChangesAsync(db);
            UpdateCache(user);
        }
        finally
        {
            cacheGate.Release();
        }
    }

    // Startup maintenance preserves existing credentials and assigns no roles.
    // It remains usable before the login screen opens.
    public async Task<int> UpgradeLegacyPasswordsAsync()
    {
        await using var db = new TvScheduleContext(options);

        AssertUnlocked();

        UserRecord[] originalUsers = await db.Users
            .AsNoTracking()
            .ToArrayAsync();

        string[] passwords = originalUsers
            .Select(user => user.Password)
            .ToArray();

        string?[] hashes = await Task.Run(() =>
        {
            var result = new string?[passwords.Length];

            for (int i = 0; i < passwords.Length; i++)
            {
                string password = passwords[i];

                if (!string.IsNullOrWhiteSpace(password) &&
                    !PasswordHasher.IsHash(password))
                {
                    result[i] = PasswordHasher.HashPassword(password);
                }
            }

            return result;
        });

        await cacheGate.WaitAsync();

        try
        {
            int count = 0;

            for (int i = 0; i < originalUsers.Length; i++)
            {
                string? hash = hashes[i];

                if (hash == null) continue;

                AssertUnlocked();

                UserRecord? current = await db.Users.FindAsync(
                    originalUsers[i].UserId);

                if (current == null ||
                    !string.Equals(
                        current.Password,
                        passwords[i],
                        StringComparison.Ordinal))
                {
                    continue;
                }

                current.Password = hash;
                count++;
            }

            if (count > 0)
            {
                await SaveUserChangesAsync(db);
            }

            return count;
        }
        finally
        {
            cacheGate.Release();
        }
    }

    public async Task<User?> GetActiveUserByUsernameAsync(
        string username)
    {
        if (string.IsNullOrWhiteSpace(username)) return null;

        username = username.Trim();

        await using var db = new TvScheduleContext(options);

        AssertUnlocked();

        UserRecord? record = await db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(
                user => user.Username == username && user.Active);

        if (record == null ||
            !Enum.TryParse(record.Role, true, out UserRole role) ||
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

    private int RequireAdministrator(int? suppliedActorId = null)
    {
        int actorId =
            ServiceAuthorization.RequireWriter(authentication);

        // Zero supports the old console callers but grants no permission.
        // Self-account protections always use the authenticated actorId.
        if (suppliedActorId.HasValue &&
            suppliedActorId.Value != 0 &&
            suppliedActorId.Value != actorId)
        {
            throw new UnauthorizedAccessException(
                "The acting user does not match the signed-in account.");
        }

        return actorId;
    }

    private async Task SaveUserChangesAsync(
        TvScheduleContext db,
        bool deleting = false)
    {
        AssertUnlocked();

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException error)
        {
            throw new ArgumentException(
                "This account changed or was removed while saving. " +
                "Refresh and try again.", error);
        }
        catch (DbUpdateException error)
            when (DbErrors.IsDuplicate(error))
        {
            throw new ArgumentException(
                "That username is already taken. " +
                "Refresh and try again.", error);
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
        if (cacheLock.Read(() => cache != null)) return;

        await cacheGate.WaitAsync();

        try
        {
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

    private async Task LoadSnapshotAsync()
    {
        await using var db = new TvScheduleContext(options);

        AssertUnlocked();

        var records = await db.Users
            .AsNoTracking()
            .ToListAsync();

        var loaded = new UserHashTable();

        foreach (UserRecord record in records)
        {
            loaded.Put(record.UserId, CopyPublicUser(record)!);
        }

        cacheLock.Write(() =>
        {
            cache = loaded;
        });
    }

    private UserRecord[]? CopyCachedUsers()
    {
        if (cache == null) return null;

        UserRecord[] records = cache.ToArray();

        for (int i = 0; i < records.Length; i++)
        {
            records[i] = CopyPublicUser(records[i])!;
        }

        return records;
    }

    private void UpdateCache(UserRecord record)
    {
        cacheLock.Write(() =>
        {
            if (cache == null) return;

            try
            {
                cache.Put(record.UserId, CopyPublicUser(record)!);
            }
            catch (Exception error)
            {
                Debug.WriteLine(error);
                cache = null;
            }
        });
    }

    private void RemoveCachedUser(int id)
    {
        if (id <= 0) return;

        cacheLock.Write(() =>
        {
            if (cache == null) return;

            try
            {
                cache.Delete(id);
            }
            catch (Exception error)
            {
                Debug.WriteLine(error);
                cache = null;
            }
        });
    }

    private static UserRecord? CopyPublicUser(UserRecord? record)
    {
        if (record == null) return null;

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
            throw new ArgumentException(
                "Username cannot be empty.");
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

    private void AssertUnlocked()
    {
        Debug.Assert(!cacheLock.IsHeldByCurrentThread);
    }
}
