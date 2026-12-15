using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.WinForms.Forms
{
    // The sign-in window.
    public partial class LoginForm : Form
    {
        // The database options used to open the dashboard.
        private readonly DbContextOptions<TvScheduleContext> options;

        // Checks the username and password.
        private readonly AuthenticationService authentication;

        // The username box.
        private readonly TextBox txtUsername = new();

        // The password box.
        private readonly TextBox txtPassword = new();

        // The sign-in button.
        private readonly Button btnLogin = new RoundedButton();

        // The button that shows or hides the password.
        private readonly Button btnShowPassword = new();

        // The label that shows a sign-in error.
        private readonly Label lblError = new();

        // The outline around the username box.
        private Panel usernameBorder = null!;
        
        // The outline around the password box.
        private Panel passwordBorder = null!;

        // True while a sign-in is in progress, so a second click is ignored.
        private bool signingIn;

        // Ticks once a second while a username is timed out, to show the countdown
        private readonly System.Windows.Forms.Timer lockoutTimer = new() { Interval = 1000 };

        // The startup password upgrade, still running in the background when the form opens
        private readonly Task passwordUpgrade;

        // Creates the window. The sign-in button waits until the background password upgrade has finished.
        public LoginForm(DbContextOptions<TvScheduleContext> options, Task? passwordUpgrade = null)
        {
            this.options = options ?? throw new ArgumentNullException(nameof(options));
            authentication = new AuthenticationService(new UserRepository(options));

            if (passwordUpgrade == null)
            {
                this.passwordUpgrade = Task.CompletedTask;
            }
            else
            {
                this.passwordUpgrade = passwordUpgrade;
            }

            InitializeComponent();
            ApplicationIcon.apply(this);
            BuildLoginScreen();
        }

        // Builds the sign-in screen: the form on one side and the feature list on the other.
        private void BuildLoginScreen()
        {
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = true;
            MinimumSize = Size.Empty;
            ClientSize = new Size(980, 640);
            StartPosition = FormStartPosition.CenterScreen;
            Font = Ui.SharedFont("Segoe UI", 10);
            BackColor = Ui.Background;
            DoubleBuffered = true;

            TableLayoutPanel layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
                Margin = Padding.Empty, BackColor = Ui.Background
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 370));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            LoginSignalBackground branding = new LoginSignalBackground
            {
                Dock = DockStyle.Fill, BackColor = Ui.Navy, Margin = Padding.Empty,
                FlowDirection = FlowDirection.TopDown, WrapContents = false,
                AutoScroll = true, Padding = new Padding(27, 30, 12, 16), TabStop = false
            };
            GlowAnimation logo = new GlowAnimation(Ui.SmallIcon("tv", "white", 44), Ui.Blue,
                ColorTranslator.FromHtml("#BFE8FF"), 64, 3600, 0, iconOnly: true)
            {
                BackColor = Ui.Navy, Margin = new Padding(0, 0, 0, 10),
                AccessibleName = "ChannelGuru television logo"
            };
            branding.Controls.Add(logo);
            bool wasMinimized = WindowState == FormWindowState.Minimized;
            VisibleChanged += delegate
            {
                if (Visible && WindowState != FormWindowState.Minimized)
                {
                    logo.start();
                    branding.start();
                }
                else
                {
                    logo.stop();
                    branding.stop();
                }
            };
            Resize += delegate
            {
                bool minimized = WindowState == FormWindowState.Minimized;
                if (minimized != wasMinimized)
                {
                    wasMinimized = minimized;
                    if (minimized || !Visible)
                    {
                        logo.stop();
                        branding.stop();
                    }
                    else
                    {
                        logo.start();
                        branding.start();
                    }
                }
            };
            Shown += delegate
            {
                if (WindowState != FormWindowState.Minimized)
                {
                    logo.start();
                    branding.start();
                }
            };

            FlowLayoutPanel wordmark = new FlowLayoutPanel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight, WrapContents = false,
                Margin = new Padding(0, 0, 0, 12), BackColor = Ui.Navy
            };
            Label name = Ui.Label("ChannelGuru", 27, true);
            name.Font = Ui.DisplayFont(27);
            name.ForeColor = Color.White;
            name.Margin = Padding.Empty;
            Label dot = Ui.Label(".", 27, true);
            dot.Font = name.Font;
            dot.ForeColor = ColorTranslator.FromHtml("#60A5FA");
            dot.Margin = new Padding(-3, 0, 0, 0);
            wordmark.Controls.AddRange(new Control[] { name, dot });
            branding.Controls.Add(wordmark);

            Label tagline = Ui.Label("Smarter scheduling.\nSmoother broadcasting.", 12, false);
            tagline.ForeColor = ColorTranslator.FromHtml("#CBD5E1");
            tagline.Margin = new Padding(0, 0, 0, 35);
            branding.Controls.Add(tagline);
            branding.Controls.Add(createHighlights());
            Label footer = Ui.Label("PLAN · ORGANISE · BROADCAST", 9, false);
            footer.ForeColor = ColorTranslator.FromHtml("#CBD5E1");
            footer.AutoSize = false;
            footer.Size = new Size(316, 30);
            footer.TextAlign = ContentAlignment.MiddleCenter;
            footer.Margin = new Padding(0, 22, 0, 0);
            branding.Controls.Add(footer);

            TableLayoutPanel right = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 1,
                BackColor = Ui.Background, Margin = Padding.Empty, Padding = new Padding(20),
                AutoScroll = true
            };
            right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            FlowLayoutPanel fields = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown, WrapContents = false,
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Anchor = AnchorStyles.None, Margin = Padding.Empty, TabIndex = 0,
                BackColor = Ui.Background
            };
            const int fieldWidth = 400;
            Label welcome = Ui.Label("WELCOME TO CHANNELGURU", 9, true);
            welcome.ForeColor = Ui.Blue;
            welcome.Margin = new Padding(0, 0, 0, 10);
            fields.Controls.Add(welcome);
            Label heading = Ui.Label("Welcome back", 28, true);
            heading.Font = Ui.DisplayFont(28);
            heading.ForeColor = Ui.Navy;
            heading.Margin = new Padding(0, 0, 0, 5);
            fields.Controls.Add(heading);
            Label subtitle = Ui.Label("Sign in to access your scheduling workspace.", 10, false);
            subtitle.ForeColor = Ui.Muted;
            subtitle.Margin = new Padding(0, 0, 0, 30);
            fields.Controls.Add(subtitle);

            fields.Controls.Add(createFieldLabel("Username"));
            txtUsername.MaxLength = 50;
            txtUsername.PlaceholderText = "Enter username";
            txtUsername.AccessibleName = "Username";
            usernameBorder = new AuthInputStyle(txtUsername, "user")
            {
                Width = fieldWidth, TabIndex = 0
            };
            fields.Controls.Add(usernameBorder);

            fields.Controls.Add(createFieldLabel("Password"));
            txtPassword.PlaceholderText = "Enter password";
            txtPassword.UseSystemPasswordChar = true;
            txtPassword.AccessibleName = "Password";
            btnShowPassword.FlatStyle = FlatStyle.Flat;
            btnShowPassword.FlatAppearance.BorderSize = 0;
            btnShowPassword.BackColor = Color.White;
            btnShowPassword.UseVisualStyleBackColor = false;
            btnShowPassword.Cursor = Cursors.Hand;
            btnShowPassword.TabStop = true;
            btnShowPassword.AccessibleName = "Show password";
            btnShowPassword.Image = Ui.SmallIcon("eye", "muted", 20);
            btnShowPassword.Click += TogglePasswordVisibility;
            passwordBorder = new AuthInputStyle(txtPassword, "lock", btnShowPassword)
            {
                Width = fieldWidth, TabIndex = 1, Margin = Padding.Empty
            };
            fields.Controls.Add(passwordBorder);

            lblError.Size = new Size(fieldWidth, 40);
            lblError.ForeColor = Ui.Red;
            lblError.Font = Ui.SharedFont("Segoe UI", 9);
            lblError.Margin = new Padding(0, 0, 0, 4);
            lblError.TextAlign = ContentAlignment.MiddleLeft;
            lblError.AccessibleName = "Sign-in feedback";
            fields.Controls.Add(lblError);

            btnLogin.Text = "Sign in";
            btnLogin.Size = new Size(fieldWidth, 48);
            btnLogin.Font = Ui.SharedFont("Segoe UI", 11, FontStyle.Bold);
            btnLogin.BackColor = Ui.Blue;
            btnLogin.FlatAppearance.MouseOverBackColor = Ui.HoverBlue;
            btnLogin.FlatAppearance.MouseDownBackColor = ColorTranslator.FromHtml("#1E40AF");
            btnLogin.ForeColor = Color.White;
            btnLogin.FlatStyle = FlatStyle.Flat;
            btnLogin.FlatAppearance.BorderSize = 0;
            btnLogin.UseVisualStyleBackColor = false;
            btnLogin.Cursor = Cursors.Hand;
            btnLogin.TabIndex = 2;
            btnLogin.Margin = Padding.Empty;
            btnLogin.Image = Ui.SmallIcon("arrow-right", "white", 18);
            btnLogin.TextImageRelation = TextImageRelation.TextBeforeImage;
            btnLogin.Click += btnLogin_Click;
            fields.Controls.Add(btnLogin);

            Panel security = new Panel { Size = new Size(fieldWidth, 44), Margin = Padding.Empty };
            PictureBox shield = new PictureBox
            {
                Image = Ui.SmallIcon("shield-check", "muted", 15), Size = new Size(17, 17),
                Location = new Point(111, 16), SizeMode = PictureBoxSizeMode.CenterImage, TabStop = false
            };
            Label secure = Ui.Label("Secure, role-based access", 9, false);
            secure.ForeColor = Ui.Muted;
            secure.Location = new Point(133, 15);
            security.Controls.AddRange(new Control[] { shield, secure });
            fields.Controls.Add(security);

            txtUsername.TextChanged += ClearLoginError;
            txtPassword.TextChanged += ClearLoginError;
            right.Controls.Add(fields, 0, 0);
            layout.Controls.Add(branding, 0, 0);
            layout.Controls.Add(right, 1, 0);
            Controls.Add(layout);
            AcceptButton = btnLogin;

            lockoutTimer.Tick += LockoutTimer_Tick;
        }

        // Creates the bold label above an input field.
        private static Label createFieldLabel(string text)
        {
            Label label = Ui.Label(text, 10, true);
            label.Margin = new Padding(0, 0, 0, 6);
            return label;
        }

        // Creates the card that lists ChannelGuru's features.
        private static Panel createHighlights()
        {
            RoundedSurfacePanel card = new RoundedSurfacePanel
            {
                Size = new Size(316, 252), BackColor = ColorTranslator.FromHtml("#1D304D"),
                Margin = Padding.Empty, TabStop = false
            };
            Ui.RoundCorners(card, 12);
            card.cornerBorder = ColorTranslator.FromHtml("#405572");
            card.Paint += delegate(object? sender, PaintEventArgs args)
            {
                args.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using Pen pen = new Pen(ColorTranslator.FromHtml("#405572"));
                args.Graphics.DrawLine(pen, 16, 113, card.Width - 16, 113);
                args.Graphics.DrawLine(pen, 16, 178, card.Width - 16, 178);
            };
            Label title = Ui.Label("Why ChannelGuru?", 14, true);
            title.ForeColor = Color.White;
            title.Location = new Point(16, 15);
            card.Controls.Add(title);
            addHighlight(card, 51, "calendar-days", "Plan schedules", "Build and manage TV schedules with ease.");
            addHighlight(card, 121, "layers", "Manage catalogue", "Keep programmes, series and genres organised.");
            addHighlight(card, 186, "shield-check", "Secure access", "Role-based access for your team and workspace.");
            return card;
        }

        // Adds one feature row to the card.
        private static void addHighlight(Panel card, int top, string iconName, string title, string description)
        {
            LoginFeatureRow feature = new LoginFeatureRow(iconName, title, description)
            {
                Location = new Point(10, top),
                Size = new Size(card.Width - 20, 61),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            if (top == 121) feature.Height = 57;
            card.Controls.Add(feature);
        }

        // Shows or hides the characters of the password.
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

        // Clears the error message and the red outlines when the user starts typing.
        private void ClearLoginError(object? sender, EventArgs e)
        {
            lblError.Text = "";

            usernameBorder.Tag = false;
            passwordBorder.Tag = false;

            usernameBorder.Invalidate();
            passwordBorder.Invalidate();
        }

        // Shows an error message. A wrong username or password also shakes the boxes.
        private void ShowLoginError(
            string message, bool invalidCredentials)
        {
            lblError.Text = message;

            usernameBorder.Tag = invalidCredentials;
            passwordBorder.Tag = invalidCredentials;

            usernameBorder.Invalidate();
            passwordBorder.Invalidate();
        }

        // Signs the user in on a background thread, so the window does not freeze, then opens the dashboard. Shows a
        // message when the sign-in fails or the username is timed out.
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
                if (string.IsNullOrWhiteSpace(txtUsername.Text) && usernameBorder is AuthInputStyle usernameShell)
                {
                    usernameShell.shakeInvalid();
                }
                if (string.IsNullOrWhiteSpace(txtPassword.Text) && passwordBorder is AuthInputStyle passwordShell)
                {
                    passwordShell.shakeInvalid();
                }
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
                // A password still in plain text only works once the startup upgrade has hashed it.
                // An upgrade failure is not fatal: users already hashed can still sign in.
                try
                {
                    await passwordUpgrade;
                }
                catch (Exception error)
                {
                    System.Diagnostics.Debug.WriteLine("Password upgrade skipped: " + error.GetType().Name);
                }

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
                PreferencesService.selectAccount(authentication.CurrentUser!.UserId);
                try
                {
                    using var dashboard = new DashboardForm(authentication, options);
                    Hide();
                    dashboard.ShowDialog();
                }
                finally
                {
                    authentication.Logout();
                    PreferencesService.clearAccount();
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
                // Start after the fields are enabled and error text is restored.
                if (invalidCredentials && !string.IsNullOrEmpty(errorMessage))
                {
                    if (usernameBorder is AuthInputStyle usernameShell) usernameShell.shakeInvalid();
                    if (passwordBorder is AuthInputStyle passwordShell) passwordShell.shakeInvalid();
                }

                // Keep the button disabled and count down while this username is timed out
                if (authentication.GetLockoutRemaining(username) > TimeSpan.Zero)
                {
                    StartLockoutCountdown();
                }
            }
        }

        // Returns the "Try again in N seconds" message for a lockout.
        private static string LockoutMessage(TimeSpan wait)
        {
            int seconds = (int)Math.Ceiling(wait.TotalSeconds);
            return "Too many failed attempts. Try again in " + seconds + " seconds.";
        }

        // Disables the sign-in button and starts the countdown.
        private void StartLockoutCountdown()
        {
            btnLogin.Enabled = false;
            lockoutTimer.Start();
        }

        // Updates the countdown every second and enables the button again when the lockout ends.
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

        // Clears the password box and hides the password again.
        private void ResetPasswordField()
        {
            txtPassword.Clear();
            txtPassword.UseSystemPasswordChar = true;
            btnShowPassword.Text = "";
            btnShowPassword.AccessibleName = "Show password";
            btnShowPassword.Image = Ui.SmallIcon("eye", "muted", 20);
        }

        // Stops the window closing while a sign-in is in progress.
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

        // Puts the cursor in the username box when the window opens.
        private void LoginForm_Load(object sender, EventArgs e)
        {
            ActiveControl = txtUsername;
        }
    }
}
