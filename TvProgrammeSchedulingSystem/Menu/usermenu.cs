using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Helpers;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedulingSystem.UI;

public class UserMenu
{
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
                    case "0":
                        running = false;
                        break;
                    default:
                        Console.WriteLine("Invalid menu option.");
                        break;
                }
            }
            catch (ArgumentException ex)
            {
                Console.WriteLine(ex.Message);
            }
                        catch (DbUpdateException)
            {
                Console.WriteLine(
                    "The database rejected the change. " +
                    "Check the values and database constraints.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error: {ex.Message}");
            }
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

        foreach (UserRecord u in users)
        {
            string status = "Inactive";

            if (u.Active)
            {
                status = "Active";
            }

            
            Console.WriteLine(
                $"{u.UserId}: {u.Username} | Role: {u.Role} | {status} | " +
                $"Created: {u.CreationDate:yyyy-MM-dd}");
        }
    }

    private async Task AddUserAsync()
    {
        string username = ConsoleInput.ReadText("Username: ");
        string password = ConsoleInput.ReadPassword("Password: ");
        string confirm = ConsoleInput.ReadPassword("Confirm password: ");

        if (password != confirm)
        {
            Console.WriteLine("The passwords do not match.");
            return;
        }

        UserRole[] roles = Enum.GetValues<UserRole>();

        Console.WriteLine("Roles:");

        for (int i = 0; i < roles.Length; i++)
        {
            Console.WriteLine($"{i + 1}. {roles[i]}");
        }

        int number = ConsoleInput.ReadInteger("Choose a role number: ");

        if (number < 1 || number > roles.Length)
        {
            Console.WriteLine("Invalid role number.");
            return;
        }

        UserRecord user = await _userService.AddAsync(username, password, roles[number - 1]);

        Console.WriteLine($"User added successfully. New ID: {user.UserId}");
    }
}