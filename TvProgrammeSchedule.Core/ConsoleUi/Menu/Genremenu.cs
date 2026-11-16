using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Helpers;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedulingSystem.UI;

public class GenreMenu
{
    private readonly GenreService _genreService;

    public GenreMenu(GenreService genreService)
    {
        _genreService = genreService;
    }

    public async Task RunAsync()
    {
        bool running = true;

        while (running)
        {
            Console.WriteLine("\n=== Genres ===");
            Console.WriteLine("1. View genres");
            Console.WriteLine("2. Add a genre");
            Console.WriteLine("3. Update a genre");
            Console.WriteLine("4. Delete a genre");
            Console.WriteLine("0. Back");
            Console.Write("Choose an option: ");

            string? choice = Console.ReadLine();

            try
            {
                switch (choice)
                {
                    case "1":
                        await ViewGenresAsync();
                        break;
                    case "2":
                        await AddGenreAsync();
                        break;
                    case "3":
                        await UpdateGenreAsync();
                        break;
                    case "4":
                        await DeleteGenreAsync();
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

        private async Task ViewGenresAsync()
    {
        List<Genre> genres = await _genreService.GetAllAsync();

        if (genres.Count == 0)
        {
            Console.WriteLine("No genres found.");
            return;
        }

        foreach (Genre g in genres)
        {
            string description = "-";

            if (g.Description != null)
            {
                description = g.Description;
            }

            Console.WriteLine($"{g.GenreId}: {g.Name} | {description}");
        }
    }

    private async Task AddGenreAsync()
    {
        string name = ConsoleInput.ReadText("Genre name: ");
        string? description = ConsoleInput.ReadOptionalText("Description");

        Genre genre = await _genreService.AddAsync(name, description);

        Console.WriteLine($"Genre added successfully. New ID: {genre.GenreId}");
    }

    private async Task UpdateGenreAsync()
    {
        int id = ConsoleInput.ReadInteger("Genre ID to update: ");
        string name = ConsoleInput.ReadText("New genre name: ");
        string? description = ConsoleInput.ReadOptionalText("New description");

        bool updated = await _genreService.UpdateAsync(id, name, description);

        if (updated)
        {
            Console.WriteLine("Genre updated successfully.");
        }
        else
        {
            Console.WriteLine("Genre not found.");
        }
    }

    private async Task DeleteGenreAsync()
    {
        int id = ConsoleInput.ReadInteger("Genre ID to delete: ");

        Genre? genre = await _genreService.GetByIdAsync(id);

        if (genre == null)
        {
            Console.WriteLine("Genre not found.");
            return;
        }

        string answer = ConsoleInput.ReadText(
            $"Delete '{genre.Name}'? Type YES to confirm: ");

        if (answer != "YES")
        {
            Console.WriteLine("Deletion cancelled.");
            return;
        }

        bool deleted = await _genreService.DeleteAsync(id);

        if (deleted)
        {
            Console.WriteLine("Genre deleted successfully.");
        }
        else
        {
            Console.WriteLine("Genre not found.");
        }
    }
}