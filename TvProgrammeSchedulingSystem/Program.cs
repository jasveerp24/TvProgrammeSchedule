using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Services;
using TvProgrammeSchedulingSystem.UI;


IConfigurationRoot configuration = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: false)
    .AddJsonFile("appsettings.Local.json", optional: true)
    .Build();

string? connectionString = configuration.GetConnectionString("TvScheduleDatabase");

if (string.IsNullOrWhiteSpace(connectionString))
{
    Console.WriteLine("Connection string 'TvScheduleDatabase' was not found in appsettings.json.");
    return;
}

DbContextOptions<TvScheduleContext> options = new DbContextOptionsBuilder<TvScheduleContext>()
    .UseSqlServer(connectionString)
    .Options;


var checker = new DatabaseConnectionChecker(connectionString);
bool connected = await checker.CanConnectAsync();

Console.WriteLine(checker.LastMessage);

if (!connected)
{
    return;
}

// build  services and  menus to use them
// Build the services, then the menus that use them
var genreService = new GenreService(options);
var channelService = new ChannelService(options);
var seriesService = new SeriesService(options);
var programmeService = new ProgrammeService(options);
var userService = new UserService(options);
var scheduleService = new ScheduleService(options);

var genreMenu = new GenreMenu(genreService);
var channelMenu = new ChannelMenu(channelService);
var seriesMenu = new SeriesMenu(seriesService);
var programmeMenu = new ProgrammeMenu(programmeService);
var userMenu = new UserMenu(userService);
var scheduleMenu = new ScheduleMenu(scheduleService);

var mainMenu = new MainMenu(
    genreMenu,
    channelMenu,
    seriesMenu,
    programmeMenu,
    userMenu,
    scheduleMenu);

await mainMenu.RunAsync();