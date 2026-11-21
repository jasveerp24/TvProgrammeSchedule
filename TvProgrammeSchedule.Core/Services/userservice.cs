using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Security;
using TvProgrammeSchedule.Core.Security;
using TvProgrammeSchedule.Core.DataStructures;


namespace TvProgrammeSchedulingSystem.Services;

public class UserService
{
    private UserHashTable? userTable;
    private readonly DbContextOptions<TvScheduleContext> _options;

    public UserService(DbContextOptions<TvScheduleContext> options)
    {
        _options = options;
    }
    //Build new user hash table from database
    private async Task<UserHashTable> LoadUsersAsync()
    {
        await using var db = new TvScheduleContext(_options);
        
        List<UserRecord> users = await db.Users
            .AsNoTracking()
            .ToListAsync();
        
        UserHashTable newTable = new UserHashTable();
        foreach (UserRecord user in users)
        {
            newTable.Put(user.UserId, user);
        }
        userTable = newTable;
        return newTable;
    }

    // Password hashes are blanked before users leave this service (TC_APP_018)
    public async Task<List<UserRecord>> GetAllAsync()
    {
        await using var db = new TvScheduleContext(_options);

        List<UserRecord> users = await db.Users
            .AsNoTracking()
            .OrderBy(u => u.Username)
            .ToListAsync();

        foreach (UserRecord user in users)
        {
            HidePassword(user);
        }

        return users;
    }

    public async Task<UserRecord?> GetByIdAsync(int id)
    {
        UserHashTable loadedTable = await LoadUsersAsync();

        UserRecord? user;
        try
        {
            user = loadedTable.Get(id);
        }
        catch (KeyNotFoundException)
        {
            user = null;
        }
        HidePassword(user);
        return user;
    }

    public async Task<UserRecord> AddAsync(string username, string password, UserRole role)
    {
        username = UserValidator.validateUsername(username);
        PasswordValidator.validatePassword(password);
        //ValidateRole(role); //why?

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

        HidePassword(user);

        return user;
    }

    // actingUserId is the signed-in admin. They cannot change their own username or role.
    public async Task<bool> UpdateAsync(int actingUserId, int id, string username, UserRole role)
    {
        username = UserValidator.validateUsername(username);
        //ValidateRole(role);

        await using var db = new TvScheduleContext(_options);

        UserRecord? user = await db.Users.FindAsync(id);

        if (user == null)
        {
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

        return true;
    }

    // Enables or disables an account. Admins cannot disable themselves.
    public async Task<bool> SetActiveAsync(int actingUserId, int id, bool active)
    {
        if (!active && id == actingUserId)
        {
            throw new ArgumentException("You cannot disable your own account.");
        }

        await using var db = new TvScheduleContext(_options);

        UserRecord? user = await db.Users.FindAsync(id);

        if (user == null)
        {
            return false;
        }

        user.Active = active;

        await db.SaveChangesAsync();

        return true;
    }

    // Deletes an account (TC_APP_025 to TC_APP_028).
    // Returns false when the user does not exist.
    public async Task<bool> DeleteAsync(int actingUserId, int id)
    {
        if (id == actingUserId)
        {
            throw new ArgumentException("You cannot delete your own account while signed in.");
        }

        await using var db = new TvScheduleContext(_options);

        UserRecord? user = await db.Users.FindAsync(id);

        if (user == null)
        {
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

        return true;
    }

    public async Task ChangePasswordAsync(int userId, string currentPassword, string newPassword)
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
    }

    // Hashes any password still saved as plain text (for example a row inserted by hand in SSMS).
    // Rows already hashed in either format are skipped, so this is safe to run on every start.
    // Returns how many users were upgraded.
    public async Task<int> UpgradeLegacyPasswordsAsync()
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

    public async Task<User?> GetActiveUserByUsernameAsync(string username)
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

    //private static string ValidateUsername(string username)
    //{
    //    if (string.IsNullOrWhiteSpace(username))
    //    {
    //        throw new ArgumentException("Username cannot be empty.");
    //    }

    //    username = username.Trim();

    //    if (username.Length > 50)
    //    {
    //        throw new ArgumentException("Username cannot be longer than 50 characters.");
    //    }

    //    return username;
    //}

    //private static void ValidateRole(UserRole role)
    //{
    //    if (!Enum.IsDefined(role))
    //    {
    //        throw new ArgumentException("The selected role is invalid.");
    //    }
    //}


    // Keeps the password hash from leaving the service
    private static void HidePassword(UserRecord? user)
    {
        if (user != null)
        {
            user.Password = string.Empty;
        }
    }
}