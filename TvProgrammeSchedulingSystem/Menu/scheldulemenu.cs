using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Helpers;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedulingSystem.UI;

public class ScheduleMenu
{
    private readonly ScheduleService _scheduleService;

    public ScheduleMenu(ScheduleService scheduleService)
    {
        _scheduleService = scheduleService;
    }

    public async Task RunAsync()
    {
        bool running = true;

        while (running)
        {
            Console.WriteLine("\n=== Schedule ===");
            Console.WriteLine("1. View the whole schedule");
            Console.WriteLine("2. View a channel's schedule for a date");
            Console.WriteLine("3. Add a schedule slot");
            Console.WriteLine("4. Change the times of a slot");
            Console.WriteLine("5. Delete a slot");
            Console.WriteLine("0. Back");
            Console.Write("Choose an option: ");

            string? choice = Console.ReadLine();

            try
            {
                switch (choice)
                {
                    case "1":
                        await ViewSchedulesAsync();
                        break;
                    case "2":
                        await ViewSchedulesByChannelAsync();
                        break;
                    case "3":
                        await AddScheduleAsync();
                        break;
                    case "4":
                        await UpdateScheduleAsync();
                        break;
                    case "5":
                        await DeleteScheduleAsync();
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
                // Thrown by the service when a rule is broken (bad times, overlap, unknown channel)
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

    private async Task ViewSchedulesAsync()
    {
        List<Schedule> schedules = await _scheduleService.GetAllAsync();
        PrintSchedules(schedules);
    }

    private async Task ViewSchedulesByChannelAsync()
    {
        int channelId = ConsoleInput.ReadInteger("Channel ID: ");
        DateTime date = ConsoleInput.ReadDate("Date");

        List<Schedule> schedules = await _scheduleService.GetByChannelAndDateAsync(channelId, date);
        PrintSchedules(schedules);
    }

    private async Task AddScheduleAsync()
    {
        int channelId = ConsoleInput.ReadInteger("Channel ID: ");
        int programmeId = ConsoleInput.ReadInteger("Programme ID: ");
        DateTime date = ConsoleInput.ReadDate("Broadcast date");
        TimeSpan startTime = ConsoleInput.ReadTime("Start time");
        TimeSpan endTime = ConsoleInput.ReadTime("End time");
        int createdBy = ConsoleInput.ReadInteger("Created by (user ID): ");

        var schedule = new Schedule
        {
            ChannelId = channelId,
            ProgrammeId = programmeId,
            BroadcastDate = date,
            StartTime = startTime,
            EndTime = endTime,
            CreatedBy = createdBy
        };

        Schedule added = await _scheduleService.AddAsync(schedule);

        Console.WriteLine(
            $"Schedule slot added successfully. New ID: {added.ScheduleId}");
    }

    private async Task UpdateScheduleAsync()
    {
        int id = ConsoleInput.ReadInteger("Schedule ID to update: ");
        TimeSpan startTime = ConsoleInput.ReadTime("New start time");
        TimeSpan endTime = ConsoleInput.ReadTime("New end time");

        bool updated = await _scheduleService.UpdateTimesAsync(id, startTime, endTime);

        if (updated)
        {
            Console.WriteLine("Schedule slot updated successfully.");
        }
        else
        {
            Console.WriteLine("Schedule slot not found.");
        }
    }

    private async Task DeleteScheduleAsync()
    {
        int id = ConsoleInput.ReadInteger("Schedule ID to delete: ");

        Schedule? schedule = await _scheduleService.GetByIdAsync(id);

        if (schedule == null)
        {
            Console.WriteLine("Schedule slot not found.");
            return;
        }

        string title = "Unknown";

        if (schedule.Programme != null)
        {
            title = schedule.Programme.Title;
        }

        string answer = ConsoleInput.ReadText(
            $"Delete the slot for '{title}'? Type YES to confirm: ");

        if (answer != "YES")
        {
            Console.WriteLine("Deletion cancelled.");
            return;
        }

        bool deleted = await _scheduleService.DeleteAsync(id);

        if (deleted)
        {
            Console.WriteLine("Schedule slot deleted successfully.");
        }
        else
        {
            Console.WriteLine("Schedule slot not found.");
        }
    }

    private static void PrintSchedules(List<Schedule> schedules)
    {
        if (schedules.Count == 0)
        {
            Console.WriteLine("No schedule slots found.");
            return;
        }

        foreach (Schedule s in schedules)
        {
            string channelName = "Unknown";
            string programmeTitle = "Unknown";
            string creatorName = "Unknown";

            // Channel, Programme and Creator are only filled in because the service used Include
            if (s.Channel != null)
            {
                channelName = s.Channel.Name;
            }

            if (s.Programme != null)
            {
                programmeTitle = s.Programme.Title;
            }

            if (s.Creator != null)
            {
                creatorName = s.Creator.Username;
            }

            Console.WriteLine(
                $"{s.ScheduleId}: {s.BroadcastDate:yyyy-MM-dd} " +
                $"{s.StartTime:hh\\:mm}-{s.EndTime:hh\\:mm} | " +
                $"Channel: {channelName} | Programme: {programmeTitle} | By: {creatorName}");
        }
    }
}