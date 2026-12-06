namespace TvProgrammeSchedule.WinForms.Forms;

internal static class applicationIcon
{
    private static readonly Icon sharedIcon = loadIcon();

    internal static void apply(Form form)
    {
        form.Icon = sharedIcon;
    }

    private static Icon loadIcon()
    {
        using Stream? stream = typeof(applicationIcon).Assembly.GetManifestResourceStream(
            "TvProgrammeSchedule.WinForms.Assets.ChannelGuru.ico");
        if (stream == null) return SystemIcons.Application;
        using Icon icon = new(stream);
        return (Icon)icon.Clone();
    }
}
