using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using TvProgrammeSchedule.WinForms.Forms;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Services;
using TvProgrammeSchedulingSystem.Security;

namespace TvProgrammeSchedule.WinForms;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        EnvFile.load(AppContext.BaseDirectory);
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

        try
        {
            if (!ArtworkSchema.isReadyAsync(options).GetAwaiter().GetResult())
            {
                MessageBox.Show("This database needs the Sprint 6 image storage upgrade. Apply Phase9ImageStorageUpgrade.sql in SSMS before starting ChannelGuru.",
                    "Database upgrade required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }
        catch (System.Data.Common.DbException)
        {
            MessageBox.Show("Unable to verify the database schema. Check your database connection and permissions.",
                "Database error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        // Hash any password still saved as plain text (e.g. a user inserted by hand in SSMS).
        // Rows already hashed are skipped, so this is safe on every start.
        // It runs in the background so the login window opens at once; the login button waits for it.
        Task passwordUpgrade = Task.Run(() => new UserService(options).UpgradeLegacyPasswordsAsync());

        PreferencesService.initialize(connectionString);
        Application.Run(new LoginForm(options, passwordUpgrade));
    }
}