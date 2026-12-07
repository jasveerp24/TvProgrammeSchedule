using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace TvProgrammeSchedule.WinForms.Preferences;

internal static class PreferencesService
{
    private static readonly string filePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ChannelGuru", "preferences.json");
    private static readonly JsonSerializerOptions jsonOptions = new() { WriteIndented = true };
    private static ApplicationPreferences stored = new();
    private static readonly AccountPreferences defaultAccount = new();
    private static string databaseScope = string.Empty;
    private static string? activeAccount;
    private static readonly HashSet<string> landingPages = new(StringComparer.Ordinal)
    {
        "welcome", "schedule", "programmes", "series", "genres", "channels"
    };

    internal static DevicePreferences device => stored.device;
    internal static AccountPreferences account
    {
        get
        {
            if (activeAccount != null && stored.accounts.TryGetValue(activeAccount, out AccountPreferences? value))
            {
                return value;
            }
            return defaultAccount;
        }
    }
    internal static string? loadNotice { get; private set; }
    internal static bool animationsEnabled => device.enableAnimations && SystemInformation.IsMenuAnimationEnabled && !SystemInformation.HighContrast;
    internal static string timePattern
    {
        get
        {
            if (account.timeFormat == "12") return "h:mm tt";
            return "HH:mm";
        }
    }

    internal static void initialize(string connectionString)
    {
        SqlConnectionStringBuilder builder = new(connectionString);
        // Scope accounts by database identity, not credentials or usernames.
        databaseScope = builder.DataSource.Trim().ToUpperInvariant() + "\n" + builder.InitialCatalog.Trim().ToUpperInvariant()
            + "\n" + builder.AttachDBFilename.Trim().ToUpperInvariant();
        stored = readFile();
    }

    internal static void selectAccount(int userId)
    {
        string identity = databaseScope + "\n" + userId.ToString(CultureInfo.InvariantCulture);
        activeAccount = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
    }

    internal static void clearAccount()
    {
        activeAccount = null;
    }

    internal static string formatTime(DateTime value, bool seconds = false)
    {
        string pattern = timePattern;
        if (seconds)
        {
            if (account.timeFormat == "12") pattern = "h:mm:ss tt";
            else pattern = "HH:mm:ss";
        }
        return value.ToString(pattern, CultureInfo.InvariantCulture);
    }

    internal static string formatDateTime(DateTime value, string datePattern = "dd MMM")
    {
        return value.ToString(datePattern, CultureInfo.CurrentCulture) + " " + formatTime(value);
    }

    private static AccountPreferences validate(AccountPreferences value)
    {
        if (!landingPages.Contains(value.defaultLandingPage)) value = value with { defaultLandingPage = "welcome" };
        if (value.timeFormat != "12" && value.timeFormat != "24") value = value with { timeFormat = "24" };
        return value;
    }

    private static ApplicationPreferences readFile(bool forSave = false)
    {
        try
        {
            loadNotice = null;
            if (!File.Exists(filePath)) return new ApplicationPreferences();
            ApplicationPreferences? value = JsonSerializer.Deserialize<ApplicationPreferences>(File.ReadAllText(filePath), jsonOptions);
            if (value == null) throw new JsonException();
            Dictionary<string, AccountPreferences> accounts = new();
            if (value.accounts != null)
            {
                foreach (var entry in value.accounts)
                {
                    if (entry.Value != null) accounts[entry.Key] = validate(entry.Value);
                }
            }
            return new ApplicationPreferences { device = value.device ?? new DevicePreferences(), accounts = accounts };
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is JsonException || error is System.Security.SecurityException)
        {
            if (forSave && error is not JsonException) throw;
            loadNotice = "Saved preferences could not be read. Defaults are in use; saving a preference can replace damaged settings.";
            return new ApplicationPreferences();
        }
    }

    internal static bool trySave(DevicePreferences nextDevice, AccountPreferences nextAccount, out string message)
    {
        message = string.Empty;
        if (activeAccount == null)
        {
            message = "Sign in before changing preferences.";
            return false;
        }
        string? temporaryPath = null;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            // A second local instance must not overwrite other accounts' saved preferences.
            using FileStream saveLock = new(filePath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            ApplicationPreferences latest = readFile(true);
            Dictionary<string, AccountPreferences> accounts = new(latest.accounts);
            accounts[activeAccount] = validate(nextAccount);
            ApplicationPreferences next = new() { device = nextDevice, accounts = accounts };
            temporaryPath = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(next, jsonOptions));
            File.Move(temporaryPath, filePath, true);
            stored = next;
            loadNotice = null;
            return true;
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is System.Security.SecurityException)
        {
            message = "Preferences could not be saved. Check access to your local application folder and try again.";
            return false;
        }
        finally
        {
            if (temporaryPath != null)
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException ||
                    error is System.Security.SecurityException)
                {
                    // A leftover temporary file is harmless; the preferences were already handled above.
                }
            }
        }
    }

    internal static ToolTip createToolTip()
    {
        return new ToolTip { Active = account.showTooltips };
    }
}
