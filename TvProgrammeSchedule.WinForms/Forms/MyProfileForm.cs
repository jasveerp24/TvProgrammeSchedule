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
        // The signed-in session.
        private readonly AuthenticationService session;

        // The service that reads the user and changes the password.
        private readonly UserService userService;

        // Shows the username.
        private readonly TextBox usernameBox = new TextBox();

        // Shows the role.
        private readonly TextBox roleBox = new TextBox();

        // Shows when the account was created.
        private readonly TextBox createdBox = new TextBox();

        // Shows whether the account is active.
        private readonly TextBox statusBox = new TextBox();

        // The box for the current password.
        private readonly TextBox currentPasswordBox = new TextBox();

        // The box for the new password.
        private readonly TextBox newPasswordBox = new TextBox();

        // The box for the new password again.
        private readonly TextBox confirmPasswordBox = new TextBox();

        // The user's name at the top of the page.
        private readonly Label profileName = Ui.Label("", 15, true);

        // The user's role at the top of the page.
        private readonly Label profileRole = Ui.roundedLabel("", 10, false);

        // The message shown after a password change succeeds or fails.
        private readonly Label message = Ui.Label("", 9, false);

        // The hint under the current password box.
        private readonly Label currentHint = Ui.Label("", 9, false);

        // The list of password rules, ticked as they are met.
        private readonly PasswordRequirementDisplay passwordHint = new();
        
        // The hint under the confirmation box.
        private readonly Label confirmationHint = Ui.Label("", 9, false);

        // Creates the page for the signed-in user.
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

        // Builds the page: the profile details and the change-password form.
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
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 224));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 298));
            Controls.Add(layout);

            Panel heading = new Panel { Dock = DockStyle.Fill };
            Button refresh = Ui.RefreshButton(async delegate
            {
                try
                {
                    await userService.RefreshAsync();
                    await LoadMyProfileAsync();
                }
                catch (Exception error)
                {
                    Feedback.Error(error);
                }
            });
            refresh.Size = new Size(36, 36);
            heading.Controls.Add(refresh);
            void positionRefresh()
            {
                refresh.Location = new Point(Math.Max(0, heading.ClientSize.Width - refresh.Width), 25);
            }
            heading.Resize += delegate { positionRefresh(); };
            positionRefresh();
            Label crumb = Ui.Label("ACCOUNT  /  MY PROFILE", 8, true);
            crumb.ForeColor = Ui.Muted;
            crumb.Location = new Point(0, 0);
            heading.Controls.Add(crumb);
            Label title = Ui.Label("My Profile", 20, true);
            title.Location = new Point(0, 22);
            heading.Controls.Add(title);
            Label subtitle = Ui.Label("Your account details and password", 9, false);
            subtitle.ForeColor = Ui.Muted;
            subtitle.Location = new Point(0, 55);
            heading.Controls.Add(subtitle);
            layout.Controls.Add(heading, 0, 0);

            TableLayoutPanel columns = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 29));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 71));
            columns.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.Controls.Add(columns, 0, 1);

            // Left card: avatar, username and role
            Panel profileCard = Ui.Card();
            profileCard.Dock = DockStyle.Fill;
            profileCard.Margin = new Padding(0, 0, 14, 0);
            columns.Controls.Add(profileCard, 0, 0);
            Panel portrait = new RoundedSurfacePanel { BackColor = Ui.PaleBlue, Size = new Size(90, 90), Location = new Point(0, 18) };
            Ui.RoundCorners(portrait, 45);
            PictureBox image = new PictureBox { Size = new Size(51, 51), Image = Ui.SmallIcon("user", "blue", 51), SizeMode = PictureBoxSizeMode.CenterImage };
            portrait.Controls.Add(image);
            Ui.centreChild(portrait, image);
            profileCard.Controls.Add(portrait);
            profileName.AutoSize = false;
            profileName.TextAlign = ContentAlignment.MiddleCenter;
            profileName.SetBounds(0, 113, 200, 32);
            profileCard.Controls.Add(profileName);
            profileRole.AutoSize = false;
            profileRole.ForeColor = Ui.Blue;
            profileRole.BackColor = Ui.PaleBlue;
            Ui.RoundCorners(profileRole, 12);
            profileRole.TextAlign = ContentAlignment.MiddleCenter;
            profileRole.SetBounds(0, 149, 200, 25);
            profileCard.Controls.Add(profileRole);
            Label roleHint = Ui.Label("Role assigned by administrator", 9, false);
            roleHint.ForeColor = Ui.Muted;
            roleHint.AutoSize = false;
            roleHint.TextAlign = ContentAlignment.MiddleCenter;
            roleHint.SetBounds(0, 188, 200, 24);
            profileCard.Controls.Add(roleHint);
            void arrangeProfile()
            {
                portrait.Left = (profileCard.ClientSize.Width - portrait.Width) / 2;
                profileName.Width = Math.Max(20, profileCard.ClientSize.Width - 28);
                profileName.Left = 14;
                profileRole.Width = Math.Max(20, Math.Min(160, profileCard.ClientSize.Width - 28));
                profileRole.Left = (profileCard.ClientSize.Width - profileRole.Width) / 2;
                roleHint.Width = Math.Max(20, profileCard.ClientSize.Width - 28);
                roleHint.Left = 14;
            }
            profileCard.Resize += delegate { arrangeProfile(); };
            arrangeProfile();

            // Right card: read-only account details from dbo.users
            Panel details = Ui.Card();
            details.Dock = DockStyle.Fill;
            details.Margin = Padding.Empty;
            columns.Controls.Add(details, 1, 0);
            Label accountTitle = Ui.Label("Account details", 12, true);
            accountTitle.Location = new Point(19, 17);
            details.Controls.Add(accountTitle);
            Label sub = Ui.Label("Account information managed by your administrator.", 9, false);
            sub.ForeColor = Ui.Muted;
            sub.Location = new Point(19, 49);
            details.Controls.Add(sub);

            TableLayoutPanel fields = new TableLayoutPanel { ColumnCount = 2, RowCount = 2, Height = 145, BackColor = Color.White, Padding = new Padding(19, 0, 19, 0) };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            fields.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            fields.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            // Inset 1px each side so the table does not paint over the card's rounded border.
            fields.Location = new Point(1, 70);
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
            passwordCard.Margin = new Padding(0, 14, 0, 0);
            layout.Controls.Add(passwordCard, 0, 2);
            PictureBox shield = new PictureBox
            {
                Image = Ui.SmallIcon("lock-keyhole", "blue", 23),
                Location = new Point(19, 19),
                Size = new Size(26, 26),
                SizeMode = PictureBoxSizeMode.CenterImage
            };
            passwordCard.Controls.Add(shield);
            Label securityTitle = Ui.Label("Change password", 11, true);
            securityTitle.Location = new Point(52, 17);
            passwordCard.Controls.Add(securityTitle);
            Label securityText = Ui.Label("Enter your current password, then choose and confirm your new password.", 9, false);
            securityText.ForeColor = Ui.Muted;
            securityText.Location = new Point(19, 45);
            securityText.MaximumSize = new Size(1050, 0);
            passwordCard.Controls.Add(securityText);
            passwordCard.Resize += delegate { securityText.MaximumSize = new Size(Math.Max(200, passwordCard.ClientSize.Width - 38), 0); };

            TableLayoutPanel passwordFields = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, Height = 176, BackColor = Color.White, Padding = new Padding(19, 0, 19, 0) };
            passwordFields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3333f));
            passwordFields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3333f));
            passwordFields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3334f));
            passwordFields.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            passwordFields.Location = new Point(1, 75);
            passwordFields.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            passwordCard.Controls.Add(passwordFields);
            passwordCard.Resize += delegate { passwordFields.Width = passwordCard.ClientSize.Width - 2; };
            passwordFields.Width = passwordCard.ClientSize.Width - 2;
            AddField(passwordFields, "Current password", currentPasswordBox, 0, 0, false, true);
            AddField(passwordFields, "New password", newPasswordBox, 1, 0, false, true);
            AddField(passwordFields, "Confirm new password", confirmPasswordBox, 2, 0, false, true);
            addPasswordHint(passwordFields, 0, currentHint);
            addPasswordHint(passwordFields, 1, passwordHint);
            addPasswordHint(passwordFields, 2, confirmationHint);
            currentPasswordBox.TextChanged += delegate { updatePasswordHints(); };
            newPasswordBox.TextChanged += delegate { updatePasswordHints(); };
            confirmPasswordBox.TextChanged += delegate { updatePasswordHints(); };
            updatePasswordHints();

            Button save = Ui.IconButton("Change password", "check", true, "white");
            save.Size = new Size(170, 39);
            save.Location = new Point(0, 240);
            save.Click += ChangePassword;
            passwordCard.Controls.Add(save);
            Button clear = Ui.IconButton("Clear", "rotate-ccw", false, "muted");
            clear.Size = new Size(104, 39);
            clear.Location = new Point(0, 240);
            clear.Click += delegate { ClearPasswords(); message.Text = ""; };
            passwordCard.Controls.Add(clear);
            message.Location = new Point(19, 240);
            message.AutoSize = false;
            message.AutoEllipsis = true;
            message.TextAlign = ContentAlignment.MiddleLeft;
            message.ForeColor = Ui.Muted;
            passwordCard.Controls.Add(message);

            bool arrangingPassword = false;
            void arrangePasswordSection()
            {
                if (arrangingPassword) return;
                arrangingPassword = true;
                try
                {
                    int fieldsTop = Math.Max(75, securityText.Bottom + 13);
                    passwordFields.Top = fieldsTop;
                    // Reserve room for every rule, independent of the text currently displayed.
                    int hintWidth = Math.Max(50, (passwordFields.ClientSize.Width - 38) / 3 - 17);
                    string maximumRules = "At least " + PasswordValidator.MinimumPasswordLength + " characters long." +
                        "\nInclude one uppercase letter.\nInclude one lowercase letter.\nInclude one digit.\nInclude one special character.";
                    Size measured = TextRenderer.MeasureText(maximumRules, passwordHint.Font,
                        new Size(hintWidth, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl);
                    int hintHeight = Math.Max(33 + (passwordHint.Font.Height + 1) * 5, measured.Height + 6);
                    foreach (Label hint in new[] { currentHint, passwordHint, confirmationHint })
                    {
                        hint.Height = hintHeight;
                    }
                    passwordFields.Height = 70 + hintHeight + 2;
                    int buttonTop = passwordFields.Bottom + 8;
                    save.Location = new Point(Math.Max(19, passwordCard.ClientSize.Width - 19 - save.Width), buttonTop);
                    clear.Location = new Point(Math.Max(19, save.Left - 12 - clear.Width), buttonTop);
                    message.SetBounds(19, buttonTop, Math.Max(1, clear.Left - 31), save.Height);
                    int rowHeight = buttonTop + save.Height + 16 + passwordCard.Margin.Top;
                    if (layout.RowStyles[2].Height != rowHeight) layout.RowStyles[2].Height = rowHeight;
                }
                finally
                {
                    arrangingPassword = false;
                }
            }
            passwordFields.Resize += delegate { arrangePasswordSection(); };
            passwordCard.Resize += delegate { arrangePasswordSection(); };
            arrangePasswordSection();
        }

        // Adds a labelled text box to a grid cell.
        private static void AddField(TableLayoutPanel parent, string label, TextBox box, int column, int row, bool readOnly, bool password)
        {
            Panel cell = new Panel { BackColor = Color.White, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 13, 7) };
            Label caption = Ui.Label(label, 9, false);
            caption.ForeColor = Ui.Muted;
            caption.Location = new Point(0, 2);
            cell.Controls.Add(caption);
            box.Location = new Point(0, 25);
            box.Width = 160;
            box.Font = Ui.SharedFont("Segoe UI", 10);
            box.BorderStyle = BorderStyle.FixedSingle;
            box.ReadOnly = readOnly;
            box.UseSystemPasswordChar = password;
            box.BackColor = Color.White;
            if (password)
            {
                // Editable fields get the same rounded frame and focus ring as the editor panels.
                box.AccessibleName = label;
                box.PlaceholderText = label;
                if (label == "Confirm new password") box.PlaceholderText = "Repeat password";
                AuthInputStyle shell = new AuthInputStyle(box, "lock", AuthInputStyle.createPasswordToggle(box))
                {
                    Location = new Point(0, 22), Height = 42
                };
                cell.Controls.Add(shell);
                cell.Resize += delegate { shell.Width = Math.Max(70, cell.ClientSize.Width - 2); };
                shell.Width = Math.Max(70, cell.ClientSize.Width - 2);
                parent.Controls.Add(cell, column, row);
                return;
            }
            box.BorderStyle = BorderStyle.None;
            box.BackColor = Ui.Surface;
            box.Font = Ui.SharedFont("Segoe UI", 10, FontStyle.Bold);
            box.TabStop = false;
            Panel valueCard = new RoundedSurfacePanel { BackColor = Ui.Surface, Location = new Point(0, 23), Height = 39 };
            Ui.RoundCorners(valueCard, 7);
            box.Location = new Point(10, 10);
            valueCard.Controls.Add(box);
            cell.Controls.Add(valueCard);
            void arrangeValue()
            {
                valueCard.Width = Math.Max(70, cell.ClientSize.Width - 2);
                box.Width = Math.Max(45, valueCard.Width - 20);
            }
            cell.Resize += delegate { arrangeValue(); };
            arrangeValue();
            parent.Controls.Add(cell, column, row);
        }

        // Adds a hint label under a password box.
        private static void addPasswordHint(TableLayoutPanel fields, int column, Label hint)
        {
            Control? cell = fields.GetControlFromPosition(column, 0);
            if (cell == null) return;
            hint.AutoSize = false;
            hint.Location = new Point(2, 70);
            hint.Height = 100;
            hint.TextAlign = ContentAlignment.TopLeft;
            hint.UseMnemonic = false;
            cell.Controls.Add(hint);
            void arrange() { hint.Width = Math.Max(50, cell.ClientSize.Width - 4); }
            cell.Resize += delegate { arrange(); };
            arrange();
        }

        // Updates the hints under the password boxes as the user types.
        private void updatePasswordHints()
        {
            currentHint.Text = "Enter your existing password.";
            currentHint.ForeColor = Ui.Muted;
            if (currentPasswordBox.TextLength > 0)
            {
                currentHint.Text = "Current password entered. Will be verified on save.";
                currentHint.ForeColor = Ui.Muted;
            }
            passwordHint.Text = PasswordValidator.RulesSummary;
            passwordHint.ForeColor = Ui.Muted;
            bool invalid = false;
            if (newPasswordBox.TextLength > 0)
            {
                try
                {
                    PasswordValidator.validatePassword(newPasswordBox.Text);
                    passwordHint.Text = "Password meets all requirements.";
                    passwordHint.ForeColor = Ui.Green;
                }
                catch (ArgumentException error)
                {
                    passwordHint.Text = error.Message.Replace("Invalid password: \n", "")
                        .Replace("Password must contain at least ", "Include ")
                        .Replace("Password must be at least ", "At least ")
                        .Replace(" \n", Environment.NewLine);
                    passwordHint.ForeColor = Ui.Red;
                    invalid = true;
                }
            }
            passwordHint.setPassword(newPasswordBox.Text);
            setPasswordBorder(newPasswordBox, invalid);
            confirmationHint.Text = "Re-enter your new password.";
            confirmationHint.ForeColor = Ui.Muted;
            bool mismatch = false;
            if (confirmPasswordBox.TextLength > 0)
            {
                if (confirmPasswordBox.Text == newPasswordBox.Text)
                {
                    confirmationHint.Text = "Passwords match.";
                    confirmationHint.ForeColor = Ui.Green;
                }
                else
                {
                    confirmationHint.Text = "Passwords do not match.";
                    confirmationHint.ForeColor = Ui.Red;
                    mismatch = true;
                }
            }
            setPasswordBorder(confirmPasswordBox, mismatch);
            if (currentPasswordBox.TextLength > 0) setPasswordBorder(currentPasswordBox, false);
        }

        // Shows or hides the red outline on a password box.
        private static void setPasswordBorder(TextBox box, bool invalid)
        {
            if (box.Parent is AuthInputStyle shell)
            {
                shell.Tag = invalid;
                shell.Invalidate();
            }
        }

        // Loads the user's account details and shows them.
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
                string roleText = record.Role;
                if (Enum.TryParse(record.Role, true, out UserRole role))
                {
                    roleText = role.ToString();
                    if (role == UserRole.Admin) roleText = "Administrator";
                }
                usernameBox.Text = record.Username;
                roleBox.Text = roleText;
                createdBox.Text = record.CreationDate.ToString("dd MMM yyyy");
                if (record.Active)
                {
                    statusBox.Text = "Active";
                    statusBox.ForeColor = Ui.Green;
                }
                else
                {
                    statusBox.Text = "Disabled";
                    statusBox.ForeColor = Ui.Red;
                }
                profileName.Text = record.Username;
                profileRole.Text = roleText;
                (profileRole.BackColor, profileRole.ForeColor) = Ui.roleColours(roleText);
            }
            catch (Exception error)
            {
                Feedback.Error(error);
            }
        }

        // Checks the three password boxes and changes the password. Shows a message when something is wrong.
        private async void ChangePassword(object? sender, EventArgs e)
        {
            Control? button = sender as Control;
            if (button != null)
            {
                button.Enabled = false;
                button.Text = "Changing password…";
            }
            message.Text = "Updating account security…";
            message.ForeColor = Ui.Muted;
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
                updatePasswordHints();
                if (string.IsNullOrWhiteSpace(currentPasswordBox.Text) ||
                    (error is ArgumentException && error.Message == "The current password is incorrect."))
                {
                    currentHint.Text = error.Message;
                    if (string.IsNullOrWhiteSpace(currentPasswordBox.Text)) currentHint.Text = "Enter your current password.";
                    currentHint.ForeColor = Ui.Red;
                    setPasswordBorder(currentPasswordBox, true);
                }
                message.Text = "Password not changed.";
                message.ForeColor = Ui.Red;
                Feedback.Error(error);
                if (IsDisposed) return;
                if (currentHint.ForeColor == Ui.Red && currentPasswordBox.Parent is AuthInputStyle currentShell) currentShell.shakeInvalid();
                if (passwordHint.ForeColor == Ui.Red && newPasswordBox.Parent is AuthInputStyle newShell) newShell.shakeInvalid();
                if (confirmationHint.ForeColor == Ui.Red && confirmPasswordBox.Parent is AuthInputStyle confirmationShell) confirmationShell.shakeInvalid();
            }
            finally
            {
                if (button != null && !button.IsDisposed)
                {
                    button.Text = "Change password";
                    button.Enabled = true;
                }
            }
        }

        // Clears the three password boxes.
        private void ClearPasswords()
        {
            currentPasswordBox.Clear();
            newPasswordBox.Clear();
            confirmPasswordBox.Clear();
            foreach (TextBox box in new[] { currentPasswordBox, newPasswordBox, confirmPasswordBox })
            {
                box.UseSystemPasswordChar = true;
                setPasswordBorder(box, false);
            }
        }
    }
}
