namespace TvProgrammeSchedule.WinForms.Forms;

// Gives every window the ChannelGuru icon.
internal static class ApplicationIcon
{
    // The icon, loaded once and shared by all windows.
    private static readonly Icon sharedIcon = loadIcon();

    // Sets the shared icon on a window.
    internal static void apply(Form form)
    {
        form.Icon = sharedIcon;
    }

    // Loads the icon from the embedded resources. Falls back to the standard application icon when it is missing.
    private static Icon loadIcon()
    {
        using Stream? stream = typeof(ApplicationIcon).Assembly.GetManifestResourceStream(
            "TvProgrammeSchedule.WinForms.Assets.ChannelGuru.ico");
        if (stream == null) return SystemIcons.Application;
        using Icon icon = new(stream);
        return (Icon)icon.Clone();
    }
}
