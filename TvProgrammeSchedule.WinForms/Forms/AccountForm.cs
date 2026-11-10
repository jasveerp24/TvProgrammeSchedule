using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.WinForms.Forms;

public class AccountForm : Form
{
    public AccountForm(AuthenticationService authentication)
    {
        Permissions.Require(Permissions.CanView(authentication));
        var user = authentication.CurrentUser!;
        BackColor = Ui.Background;
        Controls.Add(new Label
        {
            Dock = DockStyle.Fill, Padding = new Padding(30), ForeColor = Ui.Ink,
            Text = $"My account\n\nUser ID: {user.UserId}\nUsername: {user.Username}\nRole: {user.Role}\n\n" +
                "Account details are read-only. Password hashes are never displayed."
        });
    }
}
