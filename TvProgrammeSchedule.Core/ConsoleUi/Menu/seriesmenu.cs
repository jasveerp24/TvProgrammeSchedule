using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Helpers;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedulingSystem.UI;

public class SeriesMenu
{
    private readonly SeriesService _seriesService;

    public SeriesMenu(SeriesService seriesService)
    {
        _seriesService = seriesService;
    }

    public async Task RunAsync()
    {
        bool running = true;

        while (running)
        {
            Console.WriteLine("\n=== Series ===");
            Console.WriteLine("1. View all series");
            Console.WriteLine("2. Add a series");
            Console.WriteLine("3. Update a series");
            Console.WriteLine("4. Delete a series");
            Console.WriteLine("0. Back");
            Console.Write("Choose an option: ");

            string? choice = Console.ReadLine();

            try
            {
                switch (choice)
                {
                    case "1":
                        await ViewSeriesAsync();
                        break;
                    case "2":
                        await AddSeriesAsync();
                        break;
                    case "3":
                        await UpdateSeriesAsync();
                        break;
                    case "4":
                        await DeleteSeriesAsync();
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
                // Also thrown when deleting a series that programmes still use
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

    private async Task ViewSeriesAsync()
    {
        List<Series> seriesList = await _seriesService.GetAllAsync();

        if (seriesList.Count == 0)
        {
            Console.WriteLine("No series found.");
            return;
        }

        foreach (Series s in seriesList)
        {
            string start = "-";
            string end = "-";
            string status = "Inactive";

            if (s.StartDate != null)
            {
                start = s.StartDate.Value.ToString("yyyy-MM-dd");
            }

            if (s.EndDate != null)
            {
                end = s.EndDate.Value.ToString("yyyy-MM-dd");
            }

            if (s.Status)
            {
                status = "Active";
            }

            Console.WriteLine(
                $"{s.SeriesId}: {s.SeriesName} | {start} to {end} | Status: {status}");
        }
    }

    private Series ReadSeriesDetails(string prefix)
    {
        return new Series
        {
            SeriesName = ConsoleInput.ReadText(prefix + "series name: "),
            Description = ConsoleInput.ReadOptionalText(prefix + "description"),
            StartDate = ConsoleInput.ReadOptionalDate(prefix + "start date"),
            EndDate = ConsoleInput.ReadOptionalDate(prefix + "end date"),
            Status = ConsoleInput.ReadYesNo(prefix + "active")
        };
    }

    private async Task AddSeriesAsync()
    {
        Series series = ReadSeriesDetails("");

        Series added = await _seriesService.AddAsync(series);

        Console.WriteLine($"Series added successfully. New ID: {added.SeriesId}");
    }

    private async Task UpdateSeriesAsync()
    {
        int id = ConsoleInput.ReadInteger("Series ID to update: ");
        Series changes = ReadSeriesDetails("New ");

        bool updated = await _seriesService.UpdateAsync(id, changes);

        if (updated)
        {
            Console.WriteLine("Series updated successfully.");
        }
        else
        {
            Console.WriteLine("Series not found.");
        }
    }

    private async Task DeleteSeriesAsync()
    {
        int id = ConsoleInput.ReadInteger("Series ID to delete: ");

        Series? series = await _seriesService.GetByIdAsync(id);

        if (series == null)
        {
            Console.WriteLine("Series not found.");
            return;
        }

        string answer = ConsoleInput.ReadText(
            $"Delete '{series.SeriesName}'? Type YES to confirm: ");

        if (answer != "YES")
        {
            Console.WriteLine("Deletion cancelled.");
            return;
        }

        bool deleted = await _seriesService.DeleteAsync(id);

        if (deleted)
        {
            Console.WriteLine("Series deleted successfully.");
        }
        else
        {
            Console.WriteLine("Series not found.");
        }
    }
}