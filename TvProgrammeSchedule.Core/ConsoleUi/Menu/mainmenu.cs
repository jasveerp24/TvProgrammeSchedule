namespace TvProgrammeSchedulingSystem.UI;

public class MainMenu
{
    private readonly GenreMenu _genreMenu;
    private readonly ChannelMenu _channelMenu;
    private readonly SeriesMenu _seriesMenu;
    private readonly ProgrammeMenu _programmeMenu;
    private readonly UserMenu _userMenu;
    private readonly ScheduleMenu _scheduleMenu;

    public MainMenu(
        GenreMenu genreMenu,
        ChannelMenu channelMenu,
        SeriesMenu seriesMenu,
        ProgrammeMenu programmeMenu,
        UserMenu userMenu,
        ScheduleMenu scheduleMenu)
    {
        _genreMenu = genreMenu;
        _channelMenu = channelMenu;
        _seriesMenu = seriesMenu;
        _programmeMenu = programmeMenu;
        _userMenu = userMenu;
        _scheduleMenu = scheduleMenu;
    }

    public async Task RunAsync()
    {
        bool running = true;

        while (running)
        {
            Console.WriteLine("\n=== TV Schedule Management ===");
            Console.WriteLine("1. Genres");
            Console.WriteLine("2. Channels");
            Console.WriteLine("3. Series");
            Console.WriteLine("4. Programmes");
            Console.WriteLine("5. Users");
            Console.WriteLine("6. Schedule");
            Console.WriteLine("0. Exit");
            Console.Write("Choose an option: ");

            string? choice = Console.ReadLine();

            switch (choice)
            {
                case "1":
                    await _genreMenu.RunAsync();
                    break;
                case "2":
                    await _channelMenu.RunAsync();
                    break;
                case "3":
                    await _seriesMenu.RunAsync();
                    break;
                case "4":
                    await _programmeMenu.RunAsync();
                    break;
                case "5":
                    await _userMenu.RunAsync();
                    break;
                case "6":
                    await _scheduleMenu.RunAsync();
                    break;
                case "0":
                    running = false;
                    Console.WriteLine("Goodbye!");
                    break;
                default:
                    Console.WriteLine("Invalid menu option.");
                    break;
            }
        }
    }
}