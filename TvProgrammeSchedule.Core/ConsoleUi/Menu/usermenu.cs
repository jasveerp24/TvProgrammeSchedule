using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Helpers;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedulingSystem.UI;

// Console version of User Management, using the same UserService as the WinForms app.
public class UserMenu
{
    // The console has no signed-in user, so no account counts as "yourself".
    // (User IDs start at 1, so 0 never matches a real user.)
    private const int NoSignedInUser = 0;

    private readonly UserService _userService;

    public UserMenu(UserService userService)
    {
        _userService = userService;
    }

    public async Task RunAsync()
    {
        bool running = true;

        while (running)
        {
            Console.WriteLine("\n=== Users ===");
            Console.WriteLine("1. View users");
            Console.WriteLine("2. Add a user");
            Console.WriteLine("3. Find a user by username");
            Console.WriteLine("4. Update a user");
            Console.WriteLine("5. Delete a user");
            Console.WriteLine("6. Block a user");
            Console.WriteLine("7. Unblock a user");
            Console.WriteLine("0. Back");
            Console.Write("Choose an option: ");

            string? choice = Console.ReadLine();

            try
            {
                switch (choice)
                {
                    case "1":
                        await ViewUsersAsync();
                        break;
                    case "2":
                        await AddUserAsync();
                        break;
                    case "3":
                        await FindUserAsync();
                        break;
                    case "4":
                        await UpdateUserAsync();
                        break;
                    case "5":
                        await DeleteUserAsync();
                        break;
                    case "6":
                        await SetBlockedAsync(true);
                        break;
                    case "7":
                        await SetBlockedAsync(false);
                        break;
                    case "0":
                        running = false;
                        break;
                    default:
                        Console.WriteLine("Invalid menu option.");
                        break;
                }
            }
            catch (ArgumentException exception)
            {
                Console.WriteLine(exception.Message);
            }
            catch (DbUpdateException)
            {
                Console.WriteLine(
                    "The database rejected the change. " +
                    "Check the values and database constraints.");
            }
            catch (Exception exception)
            {
                Console.WriteLine($"Error: {exception.Message}");
            }
        }
    }

    private static void PrintUser(UserRecord user)
    {
        string status = user.Active ? "Active" : "Blocked";

        // The password is never printed (UserService blanks it anyway)
        Console.WriteLine(
            $"{user.UserId}: {user.Username} | Role: {user.Role} | {status} | " +
            $"Created: {user.CreationDate:yyyy-MM-dd}");
    }

    private static UserRole ReadRole()
    {
        UserRole[] roles = Enum.GetValues<UserRole>();

        for (int index = 0; index < roles.Length; index++)
        {
            Console.WriteLine($"{index + 1}. {roles[index]}");
        }

        while (true)
        {
            int number = ConsoleInput.ReadInteger("Role number: ");

            if (number >= 1 && number <= roles.Length)
            {
                return roles[number - 1];
            }

            Console.WriteLine("Choose a number from the list.");
        }
    }

    private async Task ViewUsersAsync()
    {
        List<UserRecord> users = await _userService.GetAllAsync();

        if (users.Count == 0)
        {
            Console.WriteLine("No users found.");
            return;
        }

        foreach (UserRecord user in users)
        {
            PrintUser(user);
        }
    }

    private async Task AddUserAsync()
    {
        string username = ConsoleInput.ReadText("Username: ");
        string password = ConsoleInput.ReadPassword("Password: ");
        string confirmPassword = ConsoleInput.ReadPassword("Confirm password: ");

        if (password != confirmPassword)
        {
            Console.WriteLine("Passwords do not match.");
            return;
        }

        UserRole role = ReadRole();

        UserRecord added = await _userService.AddAsync(username, password, role);

        Console.WriteLine($"User added successfully. New ID: {added.UserId}");
    }

    private async Task FindUserAsync()
    {
        string username = ConsoleInput.ReadText("Username to find: ");

        List<UserRecord> users = await _userService.GetAllAsync();
        UserRecord? user = users.FirstOrDefault(u =>
            string.Equals(u.Username, username, StringComparison.OrdinalIgnoreCase));

        if (user == null)
        {
            Console.WriteLine("User not found.");
            return;
        }

        PrintUser(user);
    }

    private async Task UpdateUserAsync()
    {
        int userId = ConsoleInput.ReadInteger("User ID to update: ");

        UserRecord? existing = await _userService.GetByIdAsync(userId);

        if (existing == null)
        {
            Console.WriteLine("User not found.");
            return;
        }

        PrintUser(existing);

        string username = ConsoleInput.ReadText("New username: ");
        UserRole role = ReadRole();

        bool updated = await _userService.UpdateAsync(NoSignedInUser, userId, username, role);

        Console.WriteLine(updated ? "User updated successfully." : "User not found.");
    }

    private async Task DeleteUserAsync()
    {
        int userId = ConsoleInput.ReadInteger("User ID to delete: ");

        UserRecord? user = await _userService.GetByIdAsync(userId);

        if (user == null)
        {
            Console.WriteLine("User not found.");
            return;
        }

        string answer = ConsoleInput.ReadText(
            $"Delete '{user.Username}'? Type YES to confirm: ");

        if (answer != "YES")
        {
            Console.WriteLine("Deletion cancelled.");
            return;
        }

        bool deleted = await _userService.DeleteAsync(NoSignedInUser, userId);

        Console.WriteLine(deleted ? "User deleted successfully." : "User not found.");
    }

    private async Task SetBlockedAsync(bool blocked)
    {
        int userId = ConsoleInput.ReadInteger("User ID: ");

        bool found = await _userService.SetActiveAsync(NoSignedInUser, userId, !blocked);

        if (!found)
        {
            Console.WriteLine("User not found.");
            return;
        }

        Console.WriteLine(blocked ? "User blocked successfully." : "User unblocked successfully.");
    }
}