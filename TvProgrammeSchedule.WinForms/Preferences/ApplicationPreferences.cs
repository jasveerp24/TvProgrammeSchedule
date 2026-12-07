global using TvProgrammeSchedule.WinForms.Preferences;

namespace TvProgrammeSchedule.WinForms.Preferences;

internal sealed record DevicePreferences
{
    public DevicePreferences() { }
    public bool enableAnimations { get; init; } = true;
    public bool animatedLoginBackground { get; init; } = true;
    public bool logoGlow { get; init; } = true;
}

internal sealed record AccountPreferences
{
    public AccountPreferences() { }
    public bool showCurrentTimeMarker { get; init; } = true;
    public bool highlightLiveBroadcasts { get; init; } = true;
    public bool jumpToCurrentTime { get; init; } = true;
    public string defaultLandingPage { get; init; } = "welcome";
    public string timeFormat { get; init; } = "24";
    public bool showTooltips { get; init; } = true;
    public bool programmeCards { get; init; } = true;
    public bool seriesCards { get; init; } = true;
}

internal sealed record ApplicationPreferences
{
    public ApplicationPreferences() { }
    public DevicePreferences device { get; init; } = new();
    public Dictionary<string, AccountPreferences> accounts { get; init; } = new();
}
