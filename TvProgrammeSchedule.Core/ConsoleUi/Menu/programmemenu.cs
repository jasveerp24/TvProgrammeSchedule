using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Helpers;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedulingSystem.UI;

public class ProgrammeMenu
{
    private readonly ProgrammeService _programmeService;

    public ProgrammeMenu(ProgrammeService programmeService)
    {
        _programmeService = programmeService;
    }

    public async Task RunAsync()
    {
        bool running = true;

        while (running)
        {
            Console.WriteLine("\n=== Programmes ===");
            Console.WriteLine("1. View all programmes");
            Console.WriteLine("2. View programmes for a genre");
            Console.WriteLine("3. View programmes for a series");
            Console.WriteLine("4. Add a programme");
            Console.WriteLine("5. Update a programme");
            Console.WriteLine("6. Delete a programme");
            Console.WriteLine("0. Back");
            Console.Write("Choose an option: ");

            string? choice = Console.ReadLine();

            try
            {
                switch (choice)
                {
                    case "1":
                        await ViewProgrammesAsync();
                        break;
                    case "2":
                        await ViewProgrammesByGenreAsync();
                        break;
                    case "3":
                        await ViewProgrammesBySeriesAsync();
                        break;
                    case "4":
                        await AddProgrammeAsync();
                        break;
                    case "5":
                        await UpdateProgrammeAsync();
                        break;
                    case "6":
                        await DeleteProgrammeAsync();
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

    private async Task ViewProgrammesAsync()
    {
        List<Programme> programmes = await _programmeService.GetAllAsync();
        PrintProgrammes(programmes);
    }

    private async Task ViewProgrammesByGenreAsync()
    {
        int genreId = ConsoleInput.ReadInteger("Genre ID: ");

        List<Programme> programmes = await _programmeService.GetByGenreAsync(genreId);
        PrintProgrammes(programmes);
    }

    private async Task ViewProgrammesBySeriesAsync()
    {
        int seriesId = ConsoleInput.ReadInteger("Series ID: ");

        List<Programme> programmes = await _programmeService.GetBySeriesAsync(seriesId);
        PrintProgrammes(programmes);
    }

    private Programme ReadProgrammeDetails(string prefix)
    {
        return new Programme
        {
            Title = ConsoleInput.ReadText(prefix + "title: "),
            Description = ConsoleInput.ReadOptionalText(prefix + "description"),
            GenreId = ConsoleInput.ReadInteger(prefix + "genre ID: "),
            SeriesId = ConsoleInput.ReadOptionalInteger(prefix + "series ID"),
            EpisodeNumber = ConsoleInput.ReadOptionalInteger(prefix + "episode number"),
            SeasonNumber = ConsoleInput.ReadOptionalInteger(prefix + "season number"),
            DurationMinutes = ConsoleInput.ReadInteger(prefix + "duration in minutes: ")
        };
    }

    private async Task AddProgrammeAsync()
    {
        Programme programme = ReadProgrammeDetails("");

        Programme added = await _programmeService.AddAsync(programme);

        Console.WriteLine(
            $"Programme added successfully. New ID: {added.ProgrammeId}");
    }

    private async Task UpdateProgrammeAsync()
    {
        int id = ConsoleInput.ReadInteger("Programme ID to update: ");
        Programme changes = ReadProgrammeDetails("New ");

        bool updated = await _programmeService.UpdateAsync(id, changes);

        if (updated)
        {
            Console.WriteLine("Programme updated successfully.");
        }
        else
        {
            Console.WriteLine("Programme not found.");
        }
    }

    private async Task DeleteProgrammeAsync()
    {
        int id = ConsoleInput.ReadInteger("Programme ID to delete: ");

        Programme? programme = await _programmeService.GetByIdAsync(id);

        if (programme == null)
        {
            Console.WriteLine("Programme not found.");
            return;
        }

        string answer = ConsoleInput.ReadText(
            $"Delete '{programme.Title}'? Type YES to confirm: ");

        if (answer != "YES")
        {
            Console.WriteLine("Deletion cancelled.");
            return;
        }

        bool deleted = await _programmeService.DeleteAsync(id);

        if (deleted)
        {
            Console.WriteLine("Programme deleted successfully.");
        }
        else
        {
            Console.WriteLine("Programme not found.");
        }
    }

        private static void PrintProgrammes(List<Programme> programmes)
    {
        if (programmes.Count == 0)
        {
            Console.WriteLine("No programmes found.");
            return;
        }

        foreach (Programme p in programmes)
        {
            string genreName = "Unknown";
            string seriesText = "No series";
            string rating = "-";

           
            if (p.Genre != null)
            {
                genreName = p.Genre.Name;
            }

            if (p.Series != null)
            {
                seriesText = $"{p.Series.SeriesName} S{p.SeasonNumber}E{p.EpisodeNumber}";
            }

            if (p.AudienceRating.HasValue)
            {
                rating = $"{p.AudienceRating:0.00}/10 ({p.VoteCount} votes)";
            }
            else
            {
                rating = "Not rated";
            }

            Console.WriteLine(
                $"{p.ProgrammeId}: {p.Title} | Genre: {genreName} | {seriesText} | " +
                $"Rating: {rating}");
        }
    }
}