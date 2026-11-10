using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Services;

public class UserService
{
    private readonly DbContextOptions<TvScheduleContext> _options;

    public UserService(DbContextOptions<TvScheduleContext> options)
    {
        _options = options;
    }

    public async Task<List<UserRecord>> GetAllAsync()
    {
        await using var db = new TvScheduleContext(_options);

        List<UserRecord> users = await db.Users
            .AsNoTracking()
            .OrderBy(u => u.Username)
            .ToListAsync();

        return users;
    }

    public async Task<UserRecord> AddAsync(string username, string password, UserRole role)
    {
        ValidateNewUser(username, password, role);

        await using var db = new TvScheduleContext(_options);

        bool exists = await db.Users.AnyAsync(u => u.Username == username);

        if (exists)
        {
            throw new ArgumentException("That username is already taken.");
        }

        var user = new UserRecord
        {
            Username = username,
            Password = password,
            Role = role.ToString(),
            Active = true,
            CreationDate = DateTime.Now
        };

        db.Users.Add(user);
        await db.SaveChangesAsync();

        return user;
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

        if (!Enum.TryParse(record.Role, true, out UserRole role))
        {
            return null;
        }

        return new User(record.UserId, record.Username, record.Password, role);
    }

    private static void ValidateNewUser(string username, string password, UserRole role)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            throw new ArgumentException("Username cannot be empty.");
        }

        if (password.Length < 6)
        {
            throw new ArgumentException("Password must contain at least 6 characters.");
        }

        if (!Enum.IsDefined(typeof(UserRole), role))
        {
            throw new ArgumentException("The selected role is invalid.");
        }
    }
}