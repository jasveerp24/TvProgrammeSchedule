using System;
using System.Drawing;
using System.Windows.Forms;
using TvProgrammeSchedule.Core.Preview;
using TvProgrammeSchedule.Core.Preview.Data;
using TvProgrammeSchedule.Core.Preview.Models;

namespace TvProgrammeSchedule.WinForms.Forms
{
    // Task 21: A signed-in user may see their own account and edit name/email only.
    public partial class MyProfileForm : Form
    {
        private readonly SessionContext session;
        private readonly IChannelGuruData data;
        private readonly Action profileChanged;
        private readonly TextBox nameBox = new TextBox();
        private readonly TextBox emailBox = new TextBox();
        private readonly TextBox usernameBox = new TextBox();
        private readonly TextBox roleBox = new TextBox();
        private readonly Label profileName = Ui.Label("", 15, true);
        private readonly Label profileRole = Ui.Label("", 10, false);
        private readonly Label message = Ui.Label("", 9, false);
        private User current;

        public MyProfileForm(SessionContext user, IChannelGuruData repository, Action onUpdated)
        {
            InitializeComponent();
            Permissions.Require(Permissions.CanView(user));
            session = user;
            data = repository;
            profileChanged = onUpdated;
            BackColor = Ui.Background;
            AutoScroll = true;
            BuildPage();
            LoadMyProfile();
            Text = "ChannelGuru Profile - profile changes are session-only";
        }

        private void BuildPage()
        {
            TableLayoutPanel layout = new TableLayoutPanel
            {
                Dock = DockStyle.Top, ColumnCount = 1, RowCount = 3,
                Padding = new Padding(26, 12, 26, 24), AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 94));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 363));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 114));
            Controls.Add(layout);
            Resize += delegate { layout.Width = Math.Max(790, ClientSize.Width - 18); };
            layout.Width = Math.Max(790, ClientSize.Width - 18);

            Panel heading = new Panel { Dock = DockStyle.Fill };
            Label crumb = Ui.Label("ACCOUNT  /  MY PROFILE", 8, true);
            crumb.ForeColor = Ui.Muted;
            crumb.Location = new Point(0, 0);
            heading.Controls.Add(crumb);
            Label title = Ui.Label("My Profile", 20, true);
            title.Location = new Point(0, 22);
            heading.Controls.Add(title);
            Label subtitle = Ui.Label("PROFILE PREVIEW: name/email changes last until you log out", 9, false);
            subtitle.ForeColor = Ui.Muted;
            subtitle.Location = new Point(0, 65);
            heading.Controls.Add(subtitle);
            layout.Controls.Add(heading, 0, 0);

            TableLayoutPanel columns = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68));
            columns.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.Controls.Add(columns, 0, 1);

            Panel profileCard = Ui.Card();
            profileCard.Dock = DockStyle.Fill;
            profileCard.Margin = new Padding(0, 0, 14, 0);
            columns.Controls.Add(profileCard, 0, 0);
            Panel portrait = new Panel { BackColor = Ui.PaleBlue, Size = new Size(98, 98), Location = new Point(0, 31) };
            Ui.RoundCorners(portrait, 49);
            PictureBox image = new PictureBox { Dock = DockStyle.Fill, Image = Ui.SmallIcon("user", "blue", 51), SizeMode = PictureBoxSizeMode.CenterImage };
            portrait.Controls.Add(image);
            profileCard.Controls.Add(portrait);
            profileName.AutoSize = false;
            profileName.TextAlign = ContentAlignment.MiddleCenter;
            profileName.SetBounds(0, 149, 200, 35);
            profileCard.Controls.Add(profileName);
            profileRole.AutoSize = false;
            profileRole.ForeColor = Ui.Muted;
            profileRole.TextAlign = ContentAlignment.MiddleCenter;
            profileRole.SetBounds(0, 186, 200, 25);
            profileCard.Controls.Add(profileRole);
            Label roleHint = Ui.Label("Role assigned by administrator", 9, false);
            roleHint.ForeColor = Ui.Muted;
            roleHint.AutoSize = false;
            roleHint.TextAlign = ContentAlignment.MiddleCenter;
            roleHint.SetBounds(0, 242, 200, 27);
            profileCard.Controls.Add(roleHint);
            profileCard.Resize += delegate
            {
                portrait.Left = (profileCard.ClientSize.Width - portrait.Width) / 2;
                profileName.Width = profileCard.ClientSize.Width - 28;
                profileName.Left = 14;
                profileRole.Width = profileCard.ClientSize.Width - 28;
                profileRole.Left = 14;
                roleHint.Width = profileCard.ClientSize.Width - 28;
                roleHint.Left = 14;
            };

            Panel details = Ui.Card();
            details.Dock = DockStyle.Fill;
            details.Margin = Padding.Empty;
            columns.Controls.Add(details, 1, 0);
            Label accountTitle = Ui.Label("Account details", 12, true);
            accountTitle.Location = new Point(19, 17);
            details.Controls.Add(accountTitle);
            Label sub = Ui.Label("You can update your display name and email address.", 9, false);
            sub.ForeColor = Ui.Muted;
            sub.Location = new Point(19, 49);
            details.Controls.Add(sub);

            TableLayoutPanel fields = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, RowCount = 2, Height = 162, Top = 85, Padding = new Padding(19, 0, 19, 0) };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            fields.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            fields.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            details.Controls.Add(fields);
            // Anchor the field area below the heading rather than dock over it.
            fields.Dock = DockStyle.None;
            fields.Location = new Point(0, 88);
            fields.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            details.Resize += delegate { fields.Width = details.ClientSize.Width; };
            fields.Width = details.ClientSize.Width;
            AddField(fields, "Display name", nameBox, 0, 0, false);
            AddField(fields, "Email address", emailBox, 1, 0, false);
            AddField(fields, "Username", usernameBox, 0, 1, true);
            AddField(fields, "Role", roleBox, 1, 1, true);

            Button save = Ui.IconButton("Save changes", "check", true, "white");
            save.Size = new Size(142, 39);
            save.Location = new Point(19, 271);
            save.Click += SaveChanges;
            details.Controls.Add(save);
            Button cancel = Ui.Button("Cancel", false);
            cancel.Size = new Size(104, 39);
            cancel.Location = new Point(172, 271);
            cancel.Click += delegate { LoadMyProfile(); };
            details.Controls.Add(cancel);
            message.Location = new Point(19, 320);
            message.ForeColor = Ui.Muted;
            details.Controls.Add(message);

            Panel notice = Ui.Card();
            notice.Dock = DockStyle.Fill;
            notice.Margin = new Padding(0, 17, 0, 0);
            layout.Controls.Add(notice, 0, 2);
            PictureBox shield = new PictureBox { Image = Ui.SmallIcon("shield-check", "blue", 23),
                Location = new Point(19, 19), Size = new Size(26, 26), SizeMode = PictureBoxSizeMode.CenterImage };
            notice.Controls.Add(shield);
            Label securityTitle = Ui.Label("Account security", 11, true);
            securityTitle.Location = new Point(52, 17);
            notice.Controls.Add(securityTitle);
            Label securityText = Ui.Label("Only your own profile is displayed. Username and permissions are controlled by the administrator. " +
                "Password changes will be connected to the team's authentication service if included in scope.", 9, false);
            securityText.ForeColor = Ui.Muted;
            securityText.Location = new Point(19, 50);
            securityText.MaximumSize = new Size(1050, 0);
            notice.Controls.Add(securityText);
        }

        private static void AddField(TableLayoutPanel parent, string label, TextBox box, int column, int row, bool readOnly)
        {
            Panel cell = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 13, 7) };
            Label caption = Ui.Label(label, 9, false);
            caption.ForeColor = Ui.Muted;
            caption.Location = new Point(0, 2);
            cell.Controls.Add(caption);
            box.Location = new Point(0, 25);
            box.Width = 160;
            box.Font = new Font("Segoe UI", 10);
            box.BorderStyle = BorderStyle.FixedSingle;
            box.ReadOnly = readOnly;
            if (readOnly)
            {
                box.BackColor = Ui.Background;
            }
            else
            {
                box.BackColor = Color.White;
            }
            box.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            cell.Controls.Add(box);
            cell.Resize += delegate { box.Width = Math.Max(70, cell.ClientSize.Width - 2); };
            parent.Controls.Add(cell, column, row);
        }

        private void LoadMyProfile()
        {
            try
            {
                current = data.GetMyProfile(session);
                nameBox.Text = current.DisplayName;
                emailBox.Text = current.Email;
                usernameBox.Text = current.Username;
                roleBox.Text = current.Role.ToString();
                if (current.Role == UserRole.Admin)
                {
                    roleBox.Text = "Administrator";
                }
                profileName.Text = current.DisplayName;
                profileRole.Text = roleBox.Text;
                message.Text = "";
            }
            catch (Exception error) { Feedback.Error(error); }
        }

        private void SaveChanges(object sender, EventArgs e)
        {
            try
            {
                data.UpdateMyProfile(session, nameBox.Text, emailBox.Text);
                LoadMyProfile();
                if (profileChanged != null) profileChanged();
                message.Text = "Profile updated for this session (not saved to SQL).";
                message.ForeColor = Ui.Green;
                Feedback.Success("Profile preview updated for this session. These details are not saved to SQL.");
            }
            catch (Exception error)
            {
                message.Text = "Changes could not be saved. Please check your entries.";
                message.ForeColor = Ui.Red;
                Feedback.Error(error);
            }
        }
    }
}
