using System;
using System.Drawing;
using System.Windows.Forms;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;
using TvProgrammeSchedule.WinForms.Forms;

namespace TvProgrammeSchedule.WinForms.Forms
{
    // Entry page after login (Task 17). The broadcast schedule remains a separate page (Task 18).
    public class WelcomePage : Form
    {
        public WelcomePage(AuthenticationService authentication, Action openSchedule, string displayName)
        {
            Permissions.Require(Permissions.CanView(authentication));
            var user = authentication.CurrentUser!;
            BackColor = Ui.Background;
            AutoScroll = true;
            TableLayoutPanel layout = new TableLayoutPanel
            {
                Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1, RowCount = 4, Padding = new Padding(26, 15, 26, 25)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 79));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 276));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 200));
            Controls.Add(layout);
            Resize += delegate { layout.Width = Math.Max(650, ClientSize.Width - 18); };
            layout.Width = Math.Max(650, ClientSize.Width - 18);

            Panel heading = new Panel { Dock = DockStyle.Fill };
            Label breadcrumb = Ui.Label("CHANNELGURU  /  OVERVIEW", 8, true);
            breadcrumb.ForeColor = Ui.Muted;
            breadcrumb.Location = new Point(0, 2);
            heading.Controls.Add(breadcrumb);
            Label title = Ui.Label("Welcome to ChannelGuru", 21, true);
            title.Location = new Point(0, 27);
            heading.Controls.Add(title);
            layout.Controls.Add(heading, 0, 0);

            Panel hero = Ui.Card();
            hero.Dock = DockStyle.Fill;
            hero.Margin = new Padding(0, 0, 0, 16);
            Panel iconBack = new Panel { BackColor = Ui.PaleBlue, Location = new Point(22, 20), Size = new Size(48, 48) };
            Ui.RoundCorners(iconBack, 12);
            PictureBox picture = new PictureBox { Dock = DockStyle.Fill, Image = Ui.SmallIcon("tv", "blue", 30), SizeMode = PictureBoxSizeMode.CenterImage };
            iconBack.Controls.Add(picture);
            hero.Controls.Add(iconBack);
            Label welcome = Ui.Label("Hello, " + displayName + "!", 17, true);
            welcome.Location = new Point(86, 25);
            hero.Controls.Add(welcome);
            Label about = Ui.Label("ChannelGuru helps you explore television programmes, channels and scheduled broadcasts.\n" +
                "Your login is verified against SQL. Programme, channel and schedule records are demonstration data until team integration.", 10, false);
            about.ForeColor = Ui.Muted;
            about.Location = new Point(23, 87);
            about.MaximumSize = new Size(740, 0);
            hero.Controls.Add(about);
            Button go = Ui.IconButton("Open TV Schedule", "arrow-right", true, "white");
            go.Location = new Point(23, 177);
            go.Size = new Size(202, 41);
            go.Click += delegate { openSchedule(); };
            hero.Controls.Add(go);
            layout.Controls.Add(hero, 0, 1);

            Label section = Ui.Label("YOUR ACCESS & CAPABILITIES", 10, true);
            section.ForeColor = Ui.Muted;
            section.Dock = DockStyle.Fill;
            section.TextAlign = ContentAlignment.MiddleLeft;
            section.AutoSize = false;
            layout.Controls.Add(section, 0, 2);

            TableLayoutPanel columns = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
            columns.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Panel roleCard = Ui.Card();
            roleCard.Dock = DockStyle.Fill;
            roleCard.Margin = new Padding(0, 0, 10, 0);
            Label roleTitle = Ui.Label("Assigned role", 9, true);
            roleTitle.ForeColor = Ui.Muted;
            roleTitle.Location = new Point(17, 17);
            roleCard.Controls.Add(roleTitle);
            string roleDescription = user.Role.ToString();
            if (user.Role == UserRole.Admin)
            {
                roleDescription = "Administrator";
            }
            Label roleValue = Ui.Label(roleDescription, 19, true);
            roleValue.ForeColor = Ui.Blue;
            roleValue.Location = new Point(17, 45);
            roleCard.Controls.Add(roleValue);
            Label roleHelp = Ui.Label("Your access is determined by your authenticated account, not by the interface.", 9, false);
            roleHelp.ForeColor = Ui.Muted;
            roleHelp.Location = new Point(17, 101);
            roleHelp.MaximumSize = new Size(295, 0);
            roleCard.Controls.Add(roleHelp);
            columns.Controls.Add(roleCard, 0, 0);

            Panel permissions = Ui.Card();
            permissions.Dock = DockStyle.Fill;
            permissions.Margin = new Padding(10, 0, 0, 0);
            Label allowedTitle = Ui.Label("Role permissions", 12, true);
            allowedTitle.Location = new Point(17, 16);
            permissions.Controls.Add(allowedTitle);
            string capability;
            if (user.Role == UserRole.Admin)
            {
                capability = "• Browse TV schedules and catalogues\n• Preview programme and channel management\n• Preview administrative user management";
            }
            else if (user.Role == UserRole.Scheduler)
            {
                capability = "• Browse programmes, channels and schedules\n• Preview programme management\n• Manage scheduling after team integration";
            }
            else
            {
                capability = "• Browse TV schedules and catalogues\n• View your own profile\n• Editing controls are restricted";
            }
            Label allowed = Ui.Label(capability, 10, false);
            allowed.Location = new Point(17, 57);
            allowed.MaximumSize = new Size(520, 0);
            permissions.Controls.Add(allowed);
            columns.Controls.Add(permissions, 1, 0);
            layout.Controls.Add(columns, 0, 3);
        }
    }
}
