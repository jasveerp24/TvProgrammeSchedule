using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Helpers;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedulingSystem.UI;

public class ChannelMenu
{
    private readonly ChannelService _channelService;

    public ChannelMenu(ChannelService channelService)
    {
        _channelService = channelService;
    }

    public async Task RunAsync()
    {
        bool running = true;

        while (running)
        {
            Console.WriteLine("\n=== Channels ===");
            Console.WriteLine("1. View all channels");
            Console.WriteLine("2. Add a channel");
            Console.WriteLine("3. Update a channel");
            Console.WriteLine("4. Delete a channel");
            Console.WriteLine("0. Back");
            Console.Write("Choose an option: ");

            string? choice = Console.ReadLine();

            try
            {
                switch (choice)
                {
                    case "1":
                        await ViewChannelsAsync();
                        break;
                    case "2":
                        await AddChannelAsync();
                        break;
                    case "3":
                        await UpdateChannelAsync();
                        break;
                    case "4":
                        await DeleteChannelAsync();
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

    private async Task ViewChannelsAsync()
    {
        List<Channel> channels = await _channelService.GetAllAsync();

        if (channels.Count == 0)
        {
            Console.WriteLine("No channels found.");
            return;
        }

        foreach (Channel c in channels)
        {
            Console.WriteLine(
                $"{c.ChannelId}: {c.Name} | Channel no. {c.ChannelNum} | Timezone: {c.Timezone}");
        }
    }

    private async Task AddChannelAsync()
    {
        string name = ConsoleInput.ReadText("Channel name: ");
        int channelNum = ConsoleInput.ReadInteger("Channel number: ");
        string timezone = ConsoleInput.ReadText("Timezone: ");

        Channel channel = await _channelService.AddAsync(name, channelNum, timezone);

        Console.WriteLine($"Channel added successfully. New ID: {channel.ChannelId}");
    }

    private async Task UpdateChannelAsync()
    {
        int id = ConsoleInput.ReadInteger("Channel ID to update: ");
        string name = ConsoleInput.ReadText("New channel name: ");
        int channelNum = ConsoleInput.ReadInteger("New channel number: ");
        string timezone = ConsoleInput.ReadText("New timezone: ");

        bool updated = await _channelService.UpdateAsync(id, name, channelNum, timezone);

        if (updated)
        {
            Console.WriteLine("Channel updated successfully.");
        }
        else
        {
            Console.WriteLine("Channel not found.");
        }
    }

    private async Task DeleteChannelAsync()
    {
        int id = ConsoleInput.ReadInteger("Channel ID to delete: ");

        Channel? channel = await _channelService.GetByIdAsync(id);

        if (channel == null)
        {
            Console.WriteLine("Channel not found.");
            return;
        }

        string answer = ConsoleInput.ReadText(
            $"Delete '{channel.Name}'? Type YES to confirm: ");

        if (answer != "YES")
        {
            Console.WriteLine("Deletion cancelled.");
            return;
        }

        bool deleted = await _channelService.DeleteAsync(id);

        if (deleted)
        {
            Console.WriteLine("Channel deleted successfully.");
        }
        else
        {
            Console.WriteLine("Channel not found.");
        }
    }
}