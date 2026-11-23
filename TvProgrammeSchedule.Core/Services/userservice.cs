using System.Threading;
using TvProgrammeSchedule.Core.DataStructures;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Security;
using TvProgrammeSchedule.Core.Security;

namespace TvProgrammeSchedulingSystem.Services;

public class UserService
{

    private readonly SemaphoreSlim cacheGate = new(1, 1);
    private UserHashTable? cache;

    private readonly DbContextOptions<TvScheduleContext> _options;

    public UserService(DbContextOptions<TvScheduleContext> options)
    {
        _options = options;
    }

    // Password hashes are blanked before users leave this service (TC_APP_018)
    private async Task<List<UserRecord>> GetAllCoreAsync()
    {
        await EnsureLoadedAsync();
        return cache!.ToArray().Select(c => CopyPublicUser(c)!).ToArray().OrderBy(c => c.Username).ToList();
    }

    private async Task<UserRecord?> GetByIdCoreAsync(int id)
    {
        if (id <= 0) return null;
        await EnsureLoadedAsync();
        return CopyPublicUser(cache!.FindById(id));
    }

    private async Task<UserRecord> AddCoreAsync(string username, string password, UserRole role)
    {
        username = ValidateUsername(username);
        PasswordValidator.validatePassword(password);
        ValidateRole(role);

        await using var db = new TvScheduleContext(_options);

        bool exists = await db.Users.AnyAsync(u => u.Username == username);

        if (exists)
        {
            throw new ArgumentException("That username is already taken.");
        }

        var user = new UserRecord
        {
            Username = username,
            // Store a PBKDF2 hash so AuthenticationService can verify it at sign-in
            Password = PasswordHasher.HashPassword(password),
            Role = role.ToString(),
            Active = true,
            CreationDate = DateTime.Now
        };

        db.Users.Add(user);
        await db.SaveChangesAsync();
        UpdateCache(user);

        HidePassword(user);

        return user;
    }

    // actingUserId is the signed-in admin. They cannot change their own username or role.
    private async Task<bool> UpdateCoreAsync(int actingUserId, int id, string username, UserRole role)
    {
        username = ValidateUsername(username);
        ValidateRole(role);

        await using var db = new TvScheduleContext(_options);

        UserRecord? user = await db.Users.FindAsync(id);

        if (user == null)
        {
            if (id > 0) cache?.Delete(id);
            return false;
        }

        bool changingSelf = user.UserId == actingUserId;
        bool roleChanged = !string.Equals(user.Role, role.ToString(), StringComparison.OrdinalIgnoreCase);
        bool nameChanged = !string.Equals(user.Username, username, StringComparison.Ordinal);

        if (changingSelf && (roleChanged || nameChanged))
        {
            throw new ArgumentException("You cannot change your own username or role while signed in.");
        }

        bool taken = await db.Users.AnyAsync(u => u.UserId != id && u.Username == username);

        if (taken)
        {
            throw new ArgumentException("That username is already taken.");
        }

        user.Username = username;
        user.Role = role.ToString();

        await db.SaveChangesAsync();
        UpdateCache(user);

        return true;
    }

    // Enables or disables an account. Admins cannot disable themselves.
    private async Task<bool> SetActiveCoreAsync(int actingUserId, int id, bool active)
    {
        if (!active && id == actingUserId)
        {
            throw new ArgumentException("You cannot disable your own account.");
        }

        await using var db = new TvScheduleContext(_options);

        UserRecord? user = await db.Users.FindAsync(id);

        if (user == null)
        {
            if (id > 0) cache?.Delete(id);
            return false;
        }

        user.Active = active;

        await db.SaveChangesAsync();
        UpdateCache(user);

        return true;
    }

    // Deletes an account (TC_APP_025 to TC_APP_028).
    // Returns false when the user does not exist.
    private async Task<bool> DeleteCoreAsync(int actingUserId, int id)
    {
        if (id == actingUserId)
        {
            throw new ArgumentException("You cannot delete your own account while signed in.");
        }

        await using var db = new TvScheduleContext(_options);

        UserRecord? user = await db.Users.FindAsync(id);

        if (user == null)
        {
            if (id > 0) cache?.Delete(id);
            return false;
        }

        // schedule.created_by points at this user, so the database would reject the delete
        bool createdSchedules = await db.Schedules.AnyAsync(s => s.CreatedBy == id);

        if (createdSchedules)
        {
            throw new ArgumentException(
                "This user created schedule entries, so the account cannot be deleted. " +
                "Disable the account instead.");
        }

        db.Users.Remove(user);
        await db.SaveChangesAsync();
        cache?.Delete(id);

        return true;
    }

    private async Task ChangePasswordCoreAsync(int userId, string currentPassword, string newPassword)
    {
        PasswordValidator.validatePassword(newPassword);

        await using var db = new TvScheduleContext(_options);

        UserRecord? user = await db.Users.FindAsync(userId);

        if (user == null || !user.Active)
        {
            throw new ArgumentException("Your account could not be found.");
        }

        if (!PasswordHasher.VerifyPassword(currentPassword, user.Password))
        {
            throw new ArgumentException("The current password is incorrect.");
        }

        user.Password = PasswordHasher.HashPassword(newPassword);

        await db.SaveChangesAsync();
        UpdateCache(user);
    }

    // Hashes any password still saved as plain text (for example a row inserted by hand in SSMS).
    // Rows already hashed in either format are skipped, so this is safe to run on every start.
    // Returns how many users were upgraded.
    private async Task<int> UpgradeLegacyPasswordsCoreAsync()
    {
        await using var db = new TvScheduleContext(_options);

        // Tracking is needed here because the rows are changed and saved
        List<UserRecord> users = await db.Users.ToListAsync();

        int upgradedCount = 0;

        foreach (UserRecord user in users)
        {
            if (!string.IsNullOrWhiteSpace(user.Password) && !PasswordHasher.IsHash(user.Password))
            {
                user.Password = PasswordHasher.HashPassword(user.Password);
                upgradedCount++;
            }
        }

        if (upgradedCount > 0)
        {
            await db.SaveChangesAsync();
        }

        return upgradedCount;
    }

    private async Task<User?> GetActiveUserByUsernameCoreAsync(string username)
    {
        await using var db = new TvScheduleContext(_options);

        UserRecord? record = await db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Username == username && u.Active);

        if (record == null)
        {
            return null;
        }

        if (!Enum.TryParse(record.Role, true, out UserRole role) || !Enum.IsDefined(role))
        {
            return null;
        }

        return new User(record.UserId, record.Username, record.Password, role);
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
            throw new ArgumentException("Username cannot be longer than 50 characters.");
        }

        return username;
    }

    private static void ValidateRole(UserRole role)
    {
        if (!Enum.IsDefined(role))
        {
            throw new ArgumentException("The selected role is invalid.");
        }
    }

    // Keeps the password hash from leaving the service
    private static void HidePassword(UserRecord? user)
    {
        if (user != null)
        {
            user.Password = string.Empty;
        }
    }

    // Explicit refresh is required for changes from another service instance or application.
    public async Task RefreshAsync()
    {
        await cacheGate.WaitAsync();
        try { await LoadSnapshotAsync(); }
        finally { cacheGate.Release(); }
    }

    private async Task EnsureLoadedAsync()
    {
        if (cache == null) await LoadSnapshotAsync();
    }

    private async Task LoadSnapshotAsync()
    {
        await using var db = new TvScheduleContext(_options);
        var records = await db.Users.AsNoTracking().ToListAsync();
        var loaded = new UserHashTable();
        foreach (var record in records) loaded.Put(record.UserId, CopyPublicUser(record)!);
        // Publish only a complete load. A failed refresh retains the previous snapshot.
        cache = loaded;
    }

    private void UpdateCache(UserRecord record)
    {
        if (cache == null) return;
        try { cache.Put(record.UserId, CopyPublicUser(record)!); }
        catch { cache = null; }
    }

    private static UserRecord? CopyPublicUser(UserRecord? record)
    {
        if (record == null) return null;
        return new UserRecord
        {
            UserId = record.UserId, Username = record.Username,
            Password = record.Password, Role = record.Role,
            Active = record.Active, CreationDate = record.CreationDate
        };
    }

    public async Task<List<UserRecord>> GetAllAsync()
    {
        await cacheGate.WaitAsync();
        try { return await GetAllCoreAsync(); }
        catch { cache = null; throw; }
        finally { cacheGate.Release(); }
    }

    public async Task<UserRecord?> GetByIdAsync(int id)
    {
        await cacheGate.WaitAsync();
        try { return await GetByIdCoreAsync(id); }
        catch { cache = null; throw; }
        finally { cacheGate.Release(); }
    }

    public async Task<UserRecord> AddAsync(string username, string password, UserRole role)
    {
        await cacheGate.WaitAsync();
        try { return await AddCoreAsync(username, password, role); }
        catch { cache = null; throw; }
        finally { cacheGate.Release(); }
    }

    public async Task<bool> UpdateAsync(int actingUserId, int id, string username, UserRole role)
    {
        await cacheGate.WaitAsync();
        try { return await UpdateCoreAsync(actingUserId, id, username, role); }
        catch { cache = null; throw; }
        finally { cacheGate.Release(); }
    }

    public async Task<bool> SetActiveAsync(int actingUserId, int id, bool active)
    {
        await cacheGate.WaitAsync();
        try { return await SetActiveCoreAsync(actingUserId, id, active); }
        catch { cache = null; throw; }
        finally { cacheGate.Release(); }
    }

    public async Task<bool> DeleteAsync(int actingUserId, int id)
    {
        await cacheGate.WaitAsync();
        try { return await DeleteCoreAsync(actingUserId, id); }
        catch { cache = null; throw; }
        finally { cacheGate.Release(); }
    }

    public async Task ChangePasswordAsync(int userId, string currentPassword, string newPassword)
    {
        await cacheGate.WaitAsync();
        try { await ChangePasswordCoreAsync(userId, currentPassword, newPassword); }
        catch { cache = null; throw; }
        finally { cacheGate.Release(); }
    }

    public async Task<int> UpgradeLegacyPasswordsAsync()
    {
        await cacheGate.WaitAsync();
        try { return await UpgradeLegacyPasswordsCoreAsync(); }
        catch { cache = null; throw; }
        finally { cacheGate.Release(); }
    }

    public async Task<User?> GetActiveUserByUsernameAsync(string username)
    {
        await cacheGate.WaitAsync();
        try { return await GetActiveUserByUsernameCoreAsync(username); }
        catch { cache = null; throw; }
        finally { cacheGate.Release(); }
    }
}
