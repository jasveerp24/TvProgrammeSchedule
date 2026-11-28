using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedule.Core.Security;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.WinForms.Forms
{
    // Task 21: A signed-in user sees their own account and can change their password.
    public partial class MyProfileForm : Form
    {
        private readonly AuthenticationService session;
        private readonly UserService userService;
        private readonly TextBox usernameBox = new TextBox();
        private readonly TextBox roleBox = new TextBox();
        private readonly TextBox createdBox = new TextBox();
        private readonly TextBox statusBox = new TextBox();
        private readonly TextBox currentPasswordBox = new TextBox();
        private readonly TextBox newPasswordBox = new TextBox();
        private readonly TextBox confirmPasswordBox = new TextBox();
        private readonly Label profileName = Ui.Label("", 15, true);
        private readonly Label profileRole = Ui.Label("", 10, false);
        private readonly Label message = Ui.Label("", 9, false);

        public MyProfileForm(AuthenticationService currentUser, DbContextOptions<TvScheduleContext> options)
        {
            InitializeComponent();
            Permissions.Require(Permissions.CanView(currentUser));
            session = currentUser;
            userService = new UserService(options);
            BackColor = Ui.Background;
            AutoScroll = true;
            BuildPage();
            Text = "ChannelGuru Profile";
            Load += async delegate { await LoadMyProfileAsync(); };
        }

        private void BuildPage()
        {
            TableLayoutPanel layout = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding(26, 12, 26, 12),
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 94));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 260));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 230));
            Controls.Add(layout);
            Resize += delegate { layout.Width = Math.Max(790, ClientSize.Width - 18); };
            layout.Width = Math.Max(790, ClientSize.Width - 18);

            Panel heading = new Panel { Dock = DockStyle.Fill };
            Button refresh = Ui.Button("Refresh", false);
            refresh.Size = new Size(95, 36);
            refresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            heading.Controls.Add(refresh);
            heading.Resize += delegate { refresh.Location = new Point(heading.ClientSize.Width - 105, 25); };
            refresh.Click += async delegate
            {
                try { await userService.RefreshAsync(); await LoadMyProfileAsync(); }
                catch (Exception error) { Feedback.Error(error); }
            };
            Label crumb = Ui.Label("ACCOUNT  /  MY PROFILE", 8, true);
            crumb.ForeColor = Ui.Muted;
            crumb.Location = new Point(0, 0);
            heading.Controls.Add(crumb);
            Label title = Ui.Label("My Profile", 20, true);
            title.Location = new Point(0, 22);
            heading.Controls.Add(title);
            Label subtitle = Ui.Label("Your account details and password", 9, false);
            subtitle.ForeColor = Ui.Muted;
            subtitle.Location = new Point(0, 65);
            heading.Controls.Add(subtitle);
            layout.Controls.Add(heading, 0, 0);

            TableLayoutPanel columns = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68));
            columns.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.Controls.Add(columns, 0, 1);

            // Left card: avatar, username and role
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
            roleHint.SetBounds(0, 230, 200, 27);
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

            // Right card: read-only account details from dbo.users
            Panel details = Ui.Card();
            details.Dock = DockStyle.Fill;
            details.Margin = Padding.Empty;
            columns.Controls.Add(details, 1, 0);
            Label accountTitle = Ui.Label("Account details", 12, true);
            accountTitle.Location = new Point(19, 17);
            details.Controls.Add(accountTitle);
            Label sub = Ui.Label("Username and role can only be changed by an administrator.", 9, false);
            sub.ForeColor = Ui.Muted;
            sub.Location = new Point(19, 49);
            details.Controls.Add(sub);

            TableLayoutPanel fields = new TableLayoutPanel { ColumnCount = 2, RowCount = 2, Height = 162, Padding = new Padding(19, 0, 19, 0) };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            fields.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            fields.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            // Inset 1px each side so the table does not paint over the card's rounded border.
            fields.Location = new Point(1, 88);
            fields.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            details.Controls.Add(fields);
            details.Resize += delegate { fields.Width = details.ClientSize.Width - 2; };
            fields.Width = details.ClientSize.Width - 2;
            AddField(fields, "Username", usernameBox, 0, 0, true, false);
            AddField(fields, "Role", roleBox, 1, 0, true, false);
            AddField(fields, "Account created", createdBox, 0, 1, true, false);
            AddField(fields, "Status", statusBox, 1, 1, true, false);

            // Bottom card: change password
            Panel passwordCard = Ui.Card();
            passwordCard.Dock = DockStyle.Fill;
            passwordCard.Margin = new Padding(0, 17, 0, 0);
            layout.Controls.Add(passwordCard, 0, 2);
            PictureBox shield = new PictureBox
            {
                Image = Ui.SmallIcon("shield-check", "blue", 23),
                Location = new Point(19, 19),
                Size = new Size(26, 26),
                SizeMode = PictureBoxSizeMode.CenterImage
            };
            passwordCard.Controls.Add(shield);
            Label securityTitle = Ui.Label("Change password", 11, true);
            securityTitle.Location = new Point(52, 17);
            passwordCard.Controls.Add(securityTitle);
            Label securityText = Ui.Label("Enter your current password, then your new password twice (" +
                PasswordValidator.RulesSummary + ").", 9, false);
            securityText.ForeColor = Ui.Muted;
            securityText.Location = new Point(19, 50);
            securityText.MaximumSize = new Size(1050, 0);
            passwordCard.Controls.Add(securityText);

            TableLayoutPanel passwordFields = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, Height = 66, Padding = new Padding(19, 0, 19, 0) };
            passwordFields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3333f));
            passwordFields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3333f));
            passwordFields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3334f));
            passwordFields.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            // Ends at y=144, clear of the buttons at y=155, and inset 1px to keep the card border visible.
            passwordFields.Location = new Point(1, 78);
            passwordFields.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            passwordCard.Controls.Add(passwordFields);
            passwordCard.Resize += delegate { passwordFields.Width = passwordCard.ClientSize.Width - 2; };
            passwordFields.Width = passwordCard.ClientSize.Width - 2;
            AddField(passwordFields, "Current password", currentPasswordBox, 0, 0, false, true);
            AddField(passwordFields, "New password", newPasswordBox, 1, 0, false, true);
            AddField(passwordFields, "Confirm new password", confirmPasswordBox, 2, 0, false, true);

            Button save = Ui.IconButton("Change password", "check", true, "white");
            save.Size = new Size(170, 39);
            save.Location = new Point(19, 155);
            save.Click += ChangePassword;
            passwordCard.Controls.Add(save);
            Button clear = Ui.Button("Clear", false);
            clear.Size = new Size(104, 39);
            clear.Location = new Point(200, 155);
            clear.Click += delegate { ClearPasswords(); message.Text = ""; };
            passwordCard.Controls.Add(clear);
            message.Location = new Point(320, 166);
            message.ForeColor = Ui.Muted;
            passwordCard.Controls.Add(message);
        }

        private static void AddField(TableLayoutPanel parent, string label, TextBox box, int column, int row, bool readOnly, bool password)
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
            box.UseSystemPasswordChar = password;
            box.BackColor = readOnly ? Ui.Background : Color.White;
            if (password)
            {
                // Editable fields get the same rounded frame and focus ring as the editor panels.
                box.AccessibleName = label;
                InputShell shell = new InputShell(box, showPasswordToggle: true)
                {
                    Location = new Point(0, 22)
                };
                cell.Controls.Add(shell);
                cell.Resize += delegate { shell.Width = Math.Max(70, cell.ClientSize.Width - 2); };
                parent.Controls.Add(cell, column, row);
                return;
            }
            box.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            cell.Controls.Add(box);
            cell.Resize += delegate { box.Width = Math.Max(70, cell.ClientSize.Width - 2); };
            parent.Controls.Add(cell, column, row);
        }

        private async Task LoadMyProfileAsync()
        {
            try
            {
                User signedIn = session.CurrentUser!;
                UserRecord? record = await userService.GetByIdAsync(signedIn.UserId);
                if (record == null)
                {
                    throw new ArgumentException("Your account could not be found.");
                }

                // From the database, not the session, so a role changed by an admin shows straight away
                string roleText = !Enum.TryParse(record.Role, true, out UserRole role) ? record.Role
                    : role == UserRole.Admin ? "Administrator" : role.ToString();
                usernameBox.Text = record.Username;
                roleBox.Text = roleText;
                createdBox.Text = record.CreationDate.ToString("dd MMM yyyy");
                statusBox.Text = record.Active ? "Active" : "Disabled";
                profileName.Text = record.Username;
                profileRole.Text = roleText;
            }
            catch (Exception error) { Feedback.Error(error); }
        }

        private async void ChangePassword(object? sender, EventArgs e)
        {
            Control? button = sender as Control;
            if (button != null) button.Enabled = false;
            try
            {
                if (newPasswordBox.Text != confirmPasswordBox.Text)
                {
                    throw new ArgumentException("The new passwords do not match.");
                }

                int userId = session.CurrentUser!.UserId;
                string currentPassword = currentPasswordBox.Text;
                string newPassword = newPasswordBox.Text;
                // Hashing is slow on purpose; run it off the UI thread so the window keeps responding
                await Task.Run(() => userService.ChangePasswordAsync(userId, currentPassword, newPassword));

                ClearPasswords();
                message.Text = "Password changed.";
                message.ForeColor = Ui.Green;
                Feedback.Success("Your password has been changed. Use the new password next time you sign in.");
            }
            catch (Exception error)
            {
                message.Text = "Password not changed.";
                message.ForeColor = Ui.Red;
                Feedback.Error(error);
            }
            finally
            {
                if (button != null) button.Enabled = true;
            }
        }

        private void ClearPasswords()
        {
            currentPasswordBox.Clear();
            newPasswordBox.Clear();
            confirmPasswordBox.Clear();
            foreach (TextBox box in new[] { currentPasswordBox, newPasswordBox, confirmPasswordBox })
            {
                if (box.Parent is InputShell shell) shell.HidePassword();
            }
        }
    }
}
