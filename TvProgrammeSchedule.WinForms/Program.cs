using TvProgrammeSchedule.WinForms.Forms;

namespace TvProgrammeSchedule.WinForms;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new LoginForm());
    }
}
