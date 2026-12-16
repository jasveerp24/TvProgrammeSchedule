global using TvProgrammeSchedule.WinForms.Preferences;

namespace TvProgrammeSchedule.WinForms.Preferences;

// Settings that apply to everyone who uses this computer.
internal sealed record DevicePreferences
{
    // Creates the settings with their default values. The empty constructor is also needed to read them from JSON.
    public DevicePreferences() { }

    // True to play interface animations.
    public bool enableAnimations { get; init; } = true;

    // True to animate the sign-in background.
    public bool animatedLoginBackground { get; init; } = true;
    
    // True to show the glow behind the logo.
    public bool logoGlow { get; init; } = true;
}

// Settings saved for each signed-in user on this computer.
internal sealed record AccountPreferences
{
    // Creates the settings with their default values. The empty constructor is also needed to read them from JSON.
    public AccountPreferences() { }

    // True to draw a line at the current time on the schedule.
    public bool showCurrentTimeMarker { get; init; } = true;

    // True to highlight the broadcasts that are on air now.
    public bool highlightLiveBroadcasts { get; init; } = true;

    // True to scroll the schedule to the current time when it opens.
    public bool jumpToCurrentTime { get; init; } = true;

    // The page shown after sign-in: welcome, schedule, programmes, series, genres or channels.
    public string defaultLandingPage { get; init; } = "welcome";

    // "12" for 12-hour time or "24" for 24-hour time.
    public string timeFormat { get; init; } = "24";

    // True to show tooltips when the mouse rests on a control.
    public bool showTooltips { get; init; } = true;

    // True to show programmes as cards. False shows them as a list.
    public bool programmeCards { get; init; } = true;

    // True to show series as cards. False shows them as a list.
    public bool seriesCards { get; init; } = true;
}

// Everything stored in preferences.json: the device settings and the settings of each account.
internal sealed record ApplicationPreferences
{
    // Creates empty preferences. The empty constructor is also needed to read them from JSON.
    public ApplicationPreferences() { }

    // The settings for this computer.
    public DevicePreferences device { get; init; } = new();
    public Dictionary<string, AccountPreferences> accounts { get; init; } = new();
}
