global using TvProgrammeSchedule.WinForms.Preferences;

namespace TvProgrammeSchedule.WinForms.Preferences;

internal sealed record devicePreferences
{
    public devicePreferences() { }
    public bool enableAnimations { get; init; } = true;
    public bool animatedLoginBackground { get; init; } = true;
    public bool logoGlow { get; init; } = true;
}

internal sealed record accountPreferences
{
    public accountPreferences() { }
    public bool showCurrentTimeMarker { get; init; } = true;
    public bool highlightLiveBroadcasts { get; init; } = true;
    public bool jumpToCurrentTime { get; init; } = true;
    public string defaultLandingPage { get; init; } = "welcome";
    public string timeFormat { get; init; } = "24";
    public bool showTooltips { get; init; } = true;
    public bool programmeCards { get; init; } = true;
    public bool seriesCards { get; init; } = true;
}

internal sealed record applicationPreferences
{
    public applicationPreferences() { }
    public devicePreferences device { get; init; } = new();
    public Dictionary<string, accountPreferences> accounts { get; init; } = new();
}
