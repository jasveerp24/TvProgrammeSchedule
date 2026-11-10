using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.WinForms.Forms;

// No demo rows, fake saves, or replacement for the team's assessed algorithms.
public class ModuleUnavailableForm : Form
{
    public ModuleUnavailableForm(AuthenticationService authentication, string module)
    {
        Permissions.Require(Permissions.CanView(authentication));
        if (module == "User management")
            Permissions.Require(Permissions.CanManageUsers(authentication));

        BackColor = Ui.Background;
        var message = new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(30),
            ForeColor = Ui.Ink,
            Text = module + "\n\nThis module is awaiting integration.\n" +
                "The supplied dashboard used demonstration data. No records are loaded or saved here."
        };
        Controls.Add(message);
    }
}
