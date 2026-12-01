
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Services;
 
namespace TvProgrammeSchedule.WinForms.Forms
{
    public partial class LoginForm : Form
    {
        private readonly DbContextOptions<TvScheduleContext> options;
        private readonly AuthenticationService authentication;
 
        private readonly TextBox txtUsername = new();
        private readonly TextBox txtPassword = new();
 
        private readonly Button btnLogin = new();
        private readonly Button btnShowPassword = new();
 
        private readonly Label lblError = new();
 
        private readonly Panel usernameBorder = new();
        private readonly Panel passwordBorder = new();
 
        private readonly Color normalBorder =
            Color.FromArgb(190, 202, 218);
 
        private readonly Color errorBorder =
            Color.FromArgb(190, 65, 65);
 
        private bool signingIn;
 
        // Ticks once a second while a username is timed out, to show the countdown
        private readonly System.Windows.Forms.Timer lockoutTimer = new() { Interval = 1000 };
 
        public LoginForm(DbContextOptions<TvScheduleContext> options)
        {
            this.options = options ?? throw new ArgumentNullException(nameof(options));
            authentication = new AuthenticationService(new UserRepository(options));
 
            InitializeComponent();
            BuildLoginScreen();
        }
 
        private void BuildLoginScreen()
        {
            MinimumSize = new Size(850, 560);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 10F);
 
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = Padding.Empty
            };
 
            layout.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 390F));
 
            layout.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 60F));
 
            layout.RowStyles.Add(
                new RowStyle(SizeType.Percent, 100F));
 
            // Branding panel.
            var branding = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Ui.Navy,
                Margin = Padding.Empty
            };
 
            var brandContent = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                Padding = new Padding(30, 135, 20, 20)
            };
 
            var tvIcon = new Panel
            {
                Size = new Size(46, 46),
                Margin = new Padding(0, 0, 0, 12)
            };
 
            tvIcon.BackgroundImage = Ui.SmallIcon("tv", "white", 38);
            tvIcon.BackgroundImageLayout = ImageLayout.Center;
            brandContent.Controls.Add(tvIcon);
 
            brandContent.Controls.Add(new Label
            {
                Text = "ChannelGuru",
                AutoSize = true,
                Font = new Font(
                    "Segoe UI", 23F, FontStyle.Bold),
                ForeColor = Color.White,
                Margin = new Padding(0, 0, 0, 12)
            });
 
            brandContent.Controls.Add(new Label
            {
                Text = "Plan and manage your TV schedule.",
                AutoSize = true,
                MaximumSize = new Size(250, 0),
                ForeColor = Color.FromArgb(205, 220, 240)
            });
 
            branding.Controls.Add(brandContent);
 
            // Sign-in panel.
            var right = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 1,
                BackColor = Ui.Background,
                Margin = Padding.Empty,
                Padding = new Padding(24),
                AutoScroll = true
            };
 
            right.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 100F));
 
            right.RowStyles.Add(
                new RowStyle(SizeType.Percent, 100F));
 
            var fields = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Anchor = AnchorStyles.None,
                Margin = Padding.Empty
            };
 
            // Keep the branding level with the sign-in form at any window size
            fields.LocationChanged += delegate { brandContent.Padding = new Padding(30, fields.Top, 20, 20); };
 
            fields.Controls.Add(new Label
            {
                Text = "Sign in",
                AutoSize = true,
                Font = new Font(
                    "Segoe UI", 22F, FontStyle.Bold),
                ForeColor = Color.FromArgb(20, 40, 65),
                Margin = new Padding(0, 0, 0, 8)
            });
 
            fields.Controls.Add(new Label
            {
                Text = "Enter your username and password.",
                AutoSize = true,
                MaximumSize = new Size(330, 0),
                ForeColor = Color.FromArgb(85, 105, 130),
                Margin = new Padding(0, 0, 0, 20)
            });
 
            // Username field.
            fields.Controls.Add(CreateFieldLabel("Username"));
 
            ConfigureInputBorder(usernameBorder);
            usernameBorder.TabIndex = 0;
 
            txtUsername.BorderStyle = BorderStyle.None;
            txtUsername.Dock = DockStyle.Fill;
            txtUsername.MaxLength = 50;
            txtUsername.TabIndex = 0;
            txtUsername.AccessibleName = "Username";
 
            usernameBorder.Controls.Add(txtUsername);
            fields.Controls.Add(usernameBorder);
 
            // Password field and eye button.
            fields.Controls.Add(CreateFieldLabel("Password"));
 
            ConfigureInputBorder(passwordBorder);
            passwordBorder.TabIndex = 1;
 
            txtPassword.BorderStyle = BorderStyle.None;
            txtPassword.Dock = DockStyle.Fill;
            txtPassword.UseSystemPasswordChar = true;
            txtPassword.TabIndex = 0;
            txtPassword.AccessibleName = "Password";
 
            btnShowPassword.Text = "";
            btnShowPassword.Dock = DockStyle.Right;
            btnShowPassword.Width = 36;
            btnShowPassword.FlatStyle = FlatStyle.Flat;
            btnShowPassword.FlatAppearance.BorderSize = 0;
            btnShowPassword.BackColor = Color.White;
            btnShowPassword.Cursor = Cursors.Hand;
            btnShowPassword.TabIndex = 1;
            btnShowPassword.TabStop = true;
            btnShowPassword.AccessibleName = "Show password";
 
            btnShowPassword.Image = Ui.SmallIcon("eye", "muted", 20);
            btnShowPassword.ImageAlign = ContentAlignment.MiddleCenter;
            btnShowPassword.Click += TogglePasswordVisibility;
 
            passwordBorder.Controls.Add(txtPassword);
            passwordBorder.Controls.Add(btnShowPassword);
 
            fields.Controls.Add(passwordBorder);
 
            // Error message.
            lblError.Width = 330;
            lblError.Height = 36;
            lblError.ForeColor = Color.FromArgb(155, 40, 40);
            lblError.Margin = new Padding(0, 0, 0, 4);
            lblError.TextAlign = ContentAlignment.MiddleLeft;
 
            fields.Controls.Add(lblError);
 
            // Sign-in button.
            btnLogin.Text = "Sign in";
            btnLogin.Size = new Size(330, 44);
            btnLogin.BackColor = Ui.Blue;
            btnLogin.FlatAppearance.MouseOverBackColor = Ui.HoverBlue;
            btnLogin.ForeColor = Color.White;
            btnLogin.FlatStyle = FlatStyle.Flat;
            btnLogin.FlatAppearance.BorderSize = 0;
            btnLogin.Cursor = Cursors.Hand;
            btnLogin.TabIndex = 2;
            btnLogin.Margin = Padding.Empty;
 
            btnLogin.Click += btnLogin_Click;
            fields.Controls.Add(btnLogin);
 
            txtUsername.TextChanged += ClearLoginError;
            txtPassword.TextChanged += ClearLoginError;
 
            right.Controls.Add(fields, 0, 0);
 
            layout.Controls.Add(branding, 0, 0);
            layout.Controls.Add(right, 1, 0);
 
            Controls.Add(layout);
 
            AcceptButton = btnLogin;
 
            lockoutTimer.Tick += LockoutTimer_Tick;
        }
 
        private static Label CreateFieldLabel(string text)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                ForeColor = Color.FromArgb(70, 90, 115),
                Margin = new Padding(0, 0, 0, 5)
            };
        }
 
        private void ConfigureInputBorder(Panel border)
        {
            border.Size = new Size(330, 42);
            border.Padding = new Padding(9, 8, 9, 6);
            border.BackColor = Color.White;
            border.Margin = new Padding(0, 0, 0, 14);
 
            border.Paint += (sender, e) =>
            {
                Color colour = normalBorder;
                if (border.Tag is true)
                {
                    colour = errorBorder;
                }
 
                using var pen = new Pen(colour);
 
                e.Graphics.DrawRectangle(
                    pen,
                    0,
                    0,
                    border.Width - 1,
                    border.Height - 1);
            };
        }
 
        private void TogglePasswordVisibility(
            object? sender, EventArgs e)
        {
            if (txtPassword.UseSystemPasswordChar)
            {
                txtPassword.UseSystemPasswordChar = false;
                btnShowPassword.AccessibleName = "Hide password";
                btnShowPassword.Image = Ui.SmallIcon("eye-off", "blue", 20);
            }
            else
            {
                txtPassword.UseSystemPasswordChar = true;
                btnShowPassword.AccessibleName = "Show password";
                btnShowPassword.Image = Ui.SmallIcon("eye", "muted", 20);
            }
        }
 
        private void ClearLoginError(object? sender, EventArgs e)
        {
            lblError.Text = "";
 
            usernameBorder.Tag = false;
            passwordBorder.Tag = false;
 
            usernameBorder.Invalidate();
            passwordBorder.Invalidate();
        }
 
        private void ShowLoginError(
            string message, bool invalidCredentials)
        {
            lblError.Text = message;
 
            usernameBorder.Tag = invalidCredentials;
            passwordBorder.Tag = invalidCredentials;
 
            usernameBorder.Invalidate();
            passwordBorder.Invalidate();
        }
 
        private async void btnLogin_Click(
            object? sender, EventArgs e)
        {
            if (signingIn)
            {
                return;
            }
 
            ClearLoginError(null, EventArgs.Empty);
 
            if (string.IsNullOrWhiteSpace(txtUsername.Text) ||
                string.IsNullOrWhiteSpace(txtPassword.Text))
            {
                ShowLoginError(
                    "Enter your username and password.", false);
 
                return;
            }
 
            string username = txtUsername.Text;
            string password = txtPassword.Text;
 
            // Stop here if this username is still timed out
            TimeSpan wait = authentication.GetLockoutRemaining(username);
            if (wait > TimeSpan.Zero)
            {
                ResetPasswordField();
                ShowLoginError(LockoutMessage(wait), true);
                StartLockoutCountdown();
                return;
            }
 
            signingIn = true;
            btnLogin.Enabled = false;
            txtUsername.Enabled = false;
            txtPassword.Enabled = false;
            btnShowPassword.Enabled = false;
            btnLogin.Text = "Signing in…";
 
            try
            {
                bool success = await Task.Run(
                    () => authentication.Login(username, password));
 
                // Clear it now, so the password does not sit in the hidden form while the dashboard is open
                ResetPasswordField();
 
                if (!success)
                {
                    TimeSpan lockout = authentication.GetLockoutRemaining(username);
                    if (lockout > TimeSpan.Zero)
                    {
                        ShowLoginError(LockoutMessage(lockout), true);
                    }
                    else
                    {
                        int attemptsLeft = authentication.GetAttemptsLeft(username);
                        ShowLoginError(
                            "Incorrect username or password. Attempts left: " + attemptsLeft + ".", true);
                    }
 
                    return;
                }
 
                // Authentication succeeded before the dashboard can be constructed.
                // The dashboard is modal: this login form cannot accept another sign-in.
                using var dashboard = new DashboardForm(authentication, options);
                Hide();
                try
                {
                    dashboard.ShowDialog();
                }
                finally
                {
                    authentication.Logout();
                    Show();
                    txtUsername.Clear();
                }
            }
            catch (SqlException)
            {
                authentication.Logout();
 
                ShowLoginError(
                    "Cannot access the database. Please try again.",
                    false);
            }
            catch (InvalidOperationException)
            {
                authentication.Logout();
 
                ShowLoginError(
                    "Sign-in is unavailable. Check the configuration.",
                    false);
            }
            catch (Exception error)
            {
                authentication.Logout();
                System.Diagnostics.Debug.WriteLine(error.GetType().Name);
                ShowLoginError("Sign-in failed. Please try again.", false);
            }
            finally
            {
                signingIn = false;
 
                btnLogin.Enabled = true;
                txtUsername.Enabled = true;
                txtPassword.Enabled = true;
                btnShowPassword.Enabled = true;
                btnLogin.Text = "Sign in";
 
                // Clear the password before restoring an error message.
                // TextChanged clears errors whenever the user types.
                string errorMessage = lblError.Text;
                bool invalidCredentials = usernameBorder.Tag is true;
 
                // Only still filled when Login threw before the reset above (inputs are disabled meanwhile)
                if (txtPassword.TextLength > 0) ResetPasswordField();
 
                if (!string.IsNullOrEmpty(errorMessage))
                {
                    ShowLoginError(
                        errorMessage, invalidCredentials);
                }
 
                txtPassword.Focus();
 
                // Keep the button disabled and count down while this username is timed out
                if (authentication.GetLockoutRemaining(username) > TimeSpan.Zero)
                {
                    StartLockoutCountdown();
                }
            }
        }
 
        private static string LockoutMessage(TimeSpan wait)
        {
            int seconds = (int)Math.Ceiling(wait.TotalSeconds);
            return "Too many failed attempts. Try again in " + seconds + " seconds.";
        }
 
        private void StartLockoutCountdown()
        {
            btnLogin.Enabled = false;
            lockoutTimer.Start();
        }
 
        private void LockoutTimer_Tick(object? sender, EventArgs e)
        {
            TimeSpan wait = authentication.GetLockoutRemaining(txtUsername.Text);
 
            if (wait > TimeSpan.Zero)
            {
                btnLogin.Enabled = false;
                ShowLoginError(LockoutMessage(wait), true);
                return;
            }
 
            // Time is up, or a different username was typed
            lockoutTimer.Stop();
            btnLogin.Enabled = true;
            ClearLoginError(null, EventArgs.Empty);
        }
 
        private void ResetPasswordField()
        {
            txtPassword.Clear();
            txtPassword.UseSystemPasswordChar = true;
            btnShowPassword.Text = "";
            btnShowPassword.AccessibleName = "Show password";
            btnShowPassword.Image = Ui.SmallIcon("eye", "muted", 20);
        }
 
        protected override void OnFormClosing(
            FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
 
            if (signingIn)
            {
                e.Cancel = true;
                return;
            }
 
            lockoutTimer.Stop();
        }
 
        private void LoginForm_Load(object sender, EventArgs e)
        {
            ActiveControl = txtUsername;
        }
    }
}