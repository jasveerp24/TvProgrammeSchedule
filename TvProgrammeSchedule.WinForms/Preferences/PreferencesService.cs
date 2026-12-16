using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace TvProgrammeSchedule.WinForms.Preferences;

// Loads, saves and applies the user's preferences. They are stored as JSON
internal static class PreferencesService
{
    // The path of the preferences file.
    private static readonly string filePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ChannelGuru", "preferences.json");

    // Writes the JSON file indented so it is easy to read.
    private static readonly JsonSerializerOptions jsonOptions = new() { WriteIndented = true };

    // The settings currently held in memory.
    private static ApplicationPreferences stored = new();

    // The settings used when no account is selected.
    private static readonly AccountPreferences defaultAccount = new();

    // Identifies the database, so the same user ID in another database gets its own settings.
    private static string databaseScope = string.Empty;

    // The key of the signed-in account's settings, or null when nobody is signed in.
    private static string? activeAccount;

    // The page names the default landing page may be.
    private static readonly HashSet<string> landingPages = new(StringComparer.Ordinal)
    {
        "welcome", "schedule", "programmes", "series", "genres", "channels"
    };

    // The settings that apply to this computer.
    internal static DevicePreferences device => stored.device;

    // The settings of the signed-in account, or the defaults when nobody is signed in.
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
    // A message about a problem reading the file, or null when it loaded fine.
    internal static string? loadNotice { get; private set; }

    // True when animations are switched on here and Windows has not turned them off (menu animations off or high
    // contrast on).
    internal static bool animationsEnabled => device.enableAnimations && SystemInformation.IsMenuAnimationEnabled && !SystemInformation.HighContrast;
    
    // The time format pattern for the chosen 12-hour or 24-hour setting.
    internal static string timePattern
    {
        get
        {
            if (account.timeFormat == "12") return "h:mm tt";
            return "HH:mm";
        }
    }

    // Sets up the service for a database and loads the saved file. Accounts are tied to the database, not to
    // usernames or passwords.
    internal static void initialize(string connectionString)
    {
        SqlConnectionStringBuilder builder = new(connectionString);
        // Scope accounts by database identity, not credentials or usernames.
        databaseScope = builder.DataSource.Trim().ToUpperInvariant() + "\n" + builder.InitialCatalog.Trim().ToUpperInvariant()
            + "\n" + builder.AttachDBFilename.Trim().ToUpperInvariant();
        stored = readFile();
    }

    // Selects the signed-in user's settings. The key is a hash of the database and the user ID.
    internal static void selectAccount(int userId)
    {
        string identity = databaseScope + "\n" + userId.ToString(CultureInfo.InvariantCulture);
        activeAccount = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
    }

    // Forgets the selected account, for example after signing out.
    internal static void clearAccount()
    {
        activeAccount = null;
    }

    // Formats a time using the chosen 12-hour or 24-hour pattern, optionally with seconds.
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

    // Formats a date and time, such as "05 Dec 14:30", using the chosen time pattern.
    internal static string formatDateTime(DateTime value, string datePattern = "dd MMM")
    {
        return value.ToString(datePattern, CultureInfo.CurrentCulture) + " " + formatTime(value);
    }

    // Fixes values that are not allowed, for example an unknown landing page becomes "welcome".
    private static AccountPreferences validate(AccountPreferences value)
    {
        if (!landingPages.Contains(value.defaultLandingPage)) value = value with { defaultLandingPage = "welcome" };
        if (value.timeFormat != "12" && value.timeFormat != "24") value = value with { timeFormat = "24" };
        return value;
    }

    // Reads the preferences file. A missing or broken file gives default settings.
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

    // Saves the device and account settings. Writes a temporary file first and then swaps it in, so a crash never
    // leaves a half-written file. Returns false and a message on failure.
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

    // Creates a tooltip that is switched on or off by the user's preference.
    internal static ToolTip createToolTip()
    {
        return new ToolTip { Active = account.showTooltips };
    }
}
