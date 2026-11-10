<<<<<<< HEAD
using System;
using System.Windows.Forms;
using TvProgrammeSchedule.WinForms.Forms;

namespace TvProgrammeSchedule.WinForms
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            ApplicationConfiguration.Initialize();
            // Preview-only login; replace with the team's real LoginForm when integrated.
            Application.Run(new LoginForm());
        }
=======
using TvProgrammeSchedulingSystem;

namespace TvProgrammeSchedule.WinForms;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new Form1());
>>>>>>> origin/feature-preetish
    }
}
