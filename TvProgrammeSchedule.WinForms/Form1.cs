using TvProgrammeSchedule.WinForms.Forms;
using Microsoft.Data.SqlClient;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedulingSystem
{
    public partial class Form1 : Form
    {
        private readonly AuthenticationService authentication = new();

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

        public Form1()
        {
            InitializeComponent();
            BuildLoginScreen();
        }

        private void BuildLoginScreen()
        {
            Text = "TV Programme Scheduler - Sign in";
            ClientSize = new Size(900, 520);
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
                new ColumnStyle(SizeType.Percent, 40F));

            layout.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 60F));

            layout.RowStyles.Add(
                new RowStyle(SizeType.Percent, 100F));

            // Left branding panel.
            var branding = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(12, 32, 58),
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

            tvIcon.Paint += DrawTvIcon;
            brandContent.Controls.Add(tvIcon);

            brandContent.Controls.Add(new Label
            {
                Text = "ArcticTV",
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

            // Right sign-in panel.
            var right = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 1,
                BackColor = Color.FromArgb(238, 244, 252),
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
            btnShowPassword.AccessibleName = "Show password";

            btnShowPassword.Paint += DrawEyeIcon;
            btnShowPassword.Click += TogglePasswordVisibility;

            passwordBorder.Controls.Add(txtPassword);
            passwordBorder.Controls.Add(btnShowPassword);

            fields.Controls.Add(passwordBorder);

            // Error message.
            lblError.Width = 330;
            lblError.Height = 55;
            lblError.ForeColor = Color.FromArgb(155, 40, 40);
            lblError.Margin = new Padding(0, 4, 0, 4);
            lblError.TextAlign = ContentAlignment.MiddleLeft;

            fields.Controls.Add(lblError);

            // Sign-in button.
            btnLogin.Text = "Sign in";
            btnLogin.Size = new Size(330, 44);
            btnLogin.BackColor = Color.FromArgb(30, 110, 230);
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
                Color colour = border.Tag is true
                    ? errorBorder
                    : normalBorder;

                using var pen = new Pen(colour);

                e.Graphics.DrawRectangle(
                    pen,
                    0,
                    0,
                    border.Width - 1,
                    border.Height - 1);
            };
        }

        private void DrawTvIcon(object? sender, PaintEventArgs e)
        {
            e.Graphics.SmoothingMode =
                System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

            using var pen = new Pen(
                Color.FromArgb(91, 160, 255), 3F);

            pen.StartCap =
                System.Drawing.Drawing2D.LineCap.Round;

            pen.EndCap =
                System.Drawing.Drawing2D.LineCap.Round;

            pen.LineJoin =
                System.Drawing.Drawing2D.LineJoin.Round;

            // Television screen.
            e.Graphics.DrawRectangle(pen, 5, 15, 32, 23);

            // Antennas.
            e.Graphics.DrawLine(pen, 21, 15, 13, 7);
            e.Graphics.DrawLine(pen, 21, 15, 29, 7);
        }

        private void DrawEyeIcon(object? sender, PaintEventArgs e)
        {
            e.Graphics.SmoothingMode =
                System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

            float centreX =
                btnShowPassword.ClientSize.Width / 2F;

            float centreY =
                btnShowPassword.ClientSize.Height / 2F;

            Color colour = btnShowPassword.Enabled
                ? Color.FromArgb(70, 90, 115)
                : Color.Gray;

            using var pen = new Pen(colour, 1.3F);
            using var brush = new SolidBrush(colour);

            // Upper eye outline.
            e.Graphics.DrawBezier(
                pen,
                centreX - 8, centreY,
                centreX - 4, centreY - 7,
                centreX + 4, centreY - 7,
                centreX + 8, centreY);

            // Lower eye outline.
            e.Graphics.DrawBezier(
                pen,
                centreX - 8, centreY,
                centreX - 4, centreY + 7,
                centreX + 4, centreY + 7,
                centreX + 8, centreY);

            // Pupil.
            e.Graphics.FillEllipse(
                brush,
                centreX - 2,
                centreY - 2,
                4,
                4);
        }

        private void TogglePasswordVisibility(
            object? sender, EventArgs e)
        {
            txtPassword.UseSystemPasswordChar =
                !txtPassword.UseSystemPasswordChar;

            btnShowPassword.AccessibleName =
                txtPassword.UseSystemPasswordChar
                    ? "Show password"
                    : "Hide password";

            btnShowPassword.Invalidate();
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

                ResetPasswordField();

                if (!success)
                {
                    ShowLoginError(
                        "Incorrect username or password.", true);

                    return;
                }

                // Authentication succeeded before the dashboard can be constructed.
                // The dashboard is modal: this login form cannot accept another sign-in.
                using var dashboard = new DashboardForm(authentication);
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

                ResetPasswordField();

                if (!string.IsNullOrEmpty(errorMessage))
                {
                    ShowLoginError(
                        errorMessage, invalidCredentials);
                }

                txtPassword.Focus();
            }
        }

        private void ResetPasswordField()
        {
            txtPassword.Clear();
            txtPassword.UseSystemPasswordChar = true;
            btnShowPassword.Text = "";
            btnShowPassword.AccessibleName = "Show password";
            btnShowPassword.Invalidate();
        }

        protected override void OnFormClosing(
            FormClosingEventArgs e)
        {
            base.OnFormClosing(e);

            if (signingIn)
            {
                e.Cancel = true;
            }
        }

        private void Form1_Load(object sender, EventArgs e)
        {
            ActiveControl = txtUsername;
        }
    }
}