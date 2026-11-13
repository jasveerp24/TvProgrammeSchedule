using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using TvProgrammeSchedule.WinForms.Forms;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.WinForms;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        IConfigurationRoot configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false)
            .AddJsonFile("appsettings.Local.json", optional: true)
            .Build();

        string? connectionString = configuration.GetConnectionString("TvScheduleDatabase");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            MessageBox.Show("Connection string 'TvScheduleDatabase' was not found in appsettings.json.",
                "Configuration error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        var checker = new DatabaseConnectionChecker(connectionString);
        bool connected = checker.CanConnectAsync().GetAwaiter().GetResult();

        if (!connected)
        {
            MessageBox.Show(checker.LastMessage, "Database error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        DbContextOptions<TvScheduleContext> options = new DbContextOptionsBuilder<TvScheduleContext>()
            .UseSqlServer(connectionString)
            .Options;

        // Hash any password still saved as plain text (e.g. a user inserted by hand in SSMS).
        // Rows already hashed are skipped, so this is safe on every start.
        try
        {
            new UserService(options).UpgradeLegacyPasswordsAsync().GetAwaiter().GetResult();
        }
        catch (Exception error)
        {
            // Not fatal: sign-in still works for users whose passwords are already hashed
            System.Diagnostics.Debug.WriteLine("Password upgrade skipped: " + error.Message);
        }

        Application.Run(new LoginForm(options));
    }
}