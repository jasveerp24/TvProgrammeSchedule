using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;


namespace TvProgrammeSchedule.WinForms.Forms
{
    // Task 17: One dashboard and one persistent sidebar for every signed-in user.
    // Task 23: Sign-out and consistent feedback.
    public partial class DashboardForm : Form
    {
        private readonly AuthenticationService session;
        private readonly DbContextOptions<TvScheduleContext> options;
        private readonly string displayName;
        private readonly Panel pageHost = new Panel();
        private readonly List<Button> menuButtons = new List<Button>();
        private readonly Dictionary<Button, uiMotion> navigationMotion = new();
        private string activeNavigationPage = string.Empty;
        private readonly ToolStripStatusLabel statusText = new ToolStripStatusLabel("Workspace ready");
        private readonly ToolStripStatusLabel clockText = new ToolStripStatusLabel();
        private readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 1000 };
        private readonly ToolTip hints = new ToolTip();
        private Panel brandPanel = null!;

        public DashboardForm(AuthenticationService currentUser, DbContextOptions<TvScheduleContext> databaseOptions)
        {
            InitializeComponent();
            Permissions.Require(Permissions.CanView(currentUser));
            session = currentUser;
            options = databaseOptions ?? throw new ArgumentNullException(nameof(databaseOptions));
            displayName = currentUser.CurrentUser!.Username;
            Text = "ChannelGuru - TV Programme Scheduler";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1240, 700);
            // Never larger than the usable screen, e.g. a 1920x1080 laptop at 150% scaling only has about 1280x672
            Rectangle screen = Screen.FromPoint(Cursor.Position).WorkingArea;
            MinimumSize = new Size(Math.Min(1100, screen.Width), Math.Min(680, screen.Height));
            WindowState = FormWindowState.Maximized;
            BackColor = Ui.Background;
            Font = new Font("Segoe UI", 10);
            BuildLayout();
            ShowPage("welcome");
            clock.Tick += delegate { clockText.Text = DateTime.Now.ToString("ddd d MMM yyyy   HH:mm"); };
            clockText.Text = DateTime.Now.ToString("ddd d MMM yyyy   HH:mm");
            clock.Start();
            // LoginForm signs the session out when this dialog closes, however it was closed
            FormClosed += delegate
            {
                clock.Dispose();
                hints.Dispose();
            };
        }

        private void BuildLayout()
        {
            TableLayoutPanel outer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            Controls.Add(outer);

            TableLayoutPanel shell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 245));
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            outer.Controls.Add(shell, 0, 0);

            Panel sidebar = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Navy, Margin = Padding.Empty };
            shell.Controls.Add(sidebar, 0, 0);
            TableLayoutPanel sidebarRows = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty };
            sidebarRows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            sidebarRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));
            sidebarRows.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            sidebarRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 130));
            sidebar.Controls.Add(sidebarRows);

            brandPanel = new Panel { Dock = DockStyle.Fill, Cursor = Cursors.Hand, BackColor = Ui.Navy };
            PictureBox logo = new PictureBox { Image = Ui.SmallIcon("tv", "white", 26), SizeMode = PictureBoxSizeMode.CenterImage,
                BackColor = Ui.Blue, Size = new Size(40, 40), Location = new Point(19, 20) };
            Ui.RoundCorners(logo, 9);
            Label brand = Ui.Label("ChannelGuru", 13, true);
            brand.ForeColor = Color.White;
            brand.Location = new Point(69, 19);
            Label tagline = Ui.Label(session.CurrentUser!.Role + " Dashboard", 9, false);
            tagline.ForeColor = Color.FromArgb(163, 185, 215);
            tagline.Location = new Point(69, 47);
            brandPanel.Controls.Add(logo);
            brandPanel.Controls.Add(brand);
            brandPanel.Controls.Add(tagline);
            brandPanel.Click += delegate { ShowPage("welcome"); };
            logo.Click += delegate { ShowPage("welcome"); };
            brand.Click += delegate { ShowPage("welcome"); };
            tagline.Click += delegate { ShowPage("welcome"); };
            Ui.animateCardHover(brandPanel, Ui.Navy, Color.FromArgb(34, 67, 107));
            sidebarRows.Controls.Add(brandPanel, 0, 0);

            // The scrolling panel is wider than its host by one scrollbar, so the bar is clipped off-screen; mouse wheel still scrolls.
            Panel navHost = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Ui.Navy };
            sidebarRows.Controls.Add(navHost, 0, 1);
            Panel navArea = new Panel { Location = Point.Empty, AutoScroll = true, Padding = new Padding(11, 4, 11, 0) };
            navHost.Controls.Add(navArea);
            navHost.Resize += delegate
            {
                navArea.Size = new Size(navHost.ClientSize.Width + SystemInformation.VerticalScrollBarWidth, navHost.ClientSize.Height);
            };
            int y = 4;
            Label mainLabel = Ui.Label("MAIN MENU", 8, true);
            mainLabel.ForeColor = Color.FromArgb(145, 166, 194);
            mainLabel.Location = new Point(9, y);
            navArea.Controls.Add(mainLabel);
            y += 26;
            AddNav(navArea, "Home", "house", "welcome", ref y);
            AddNav(navArea, "TV Schedule", "calendar", "schedule", ref y);
            AddNav(navArea, "Programmes", "clapperboard", "programmes", ref y);
            AddNav(navArea, "Genres", "filter", "genres", ref y);
            AddNav(navArea, "Series", "sparkle", "series", ref y);
            AddNav(navArea, "Channels", "radio", "channels", ref y);
            AddNav(navArea, "My Profile", "user", "profile", ref y);
            // Keep the menu item visible for everyone, with a lock for non-admin users.
            y += 10;
            Label adminOnly = Ui.Label("ADMINISTRATION", 8, true);
            adminOnly.ForeColor = Color.FromArgb(145, 166, 194);
            adminOnly.Location = new Point(9, y);
            navArea.Controls.Add(adminOnly);
            y += 26;
            int usersButtonTop = y;
            AddNav(navArea, "User Management", "users", "users", ref y);
            if (!Permissions.CanManageUsers(session))
            {
                PictureBox locked = new PictureBox
                {
                    Image = Ui.SmallIcon("lock", "muted", 15),
                    SizeMode = PictureBoxSizeMode.CenterImage,
                    BackColor = Color.Transparent,
                    Location = new Point(182, usersButtonTop + 11),
                    Size = new Size(18, 18)
                };
                navArea.Controls.Add(locked);
                locked.BringToFront();
                hints.SetToolTip(locked, "Admin access required");
                hints.SetToolTip(menuButtons[menuButtons.Count - 1], "Admin access required");
            }

            if (Permissions.CanManageUsers(session))
            {
                AddNav(navArea, "Catalogue Manager", "layers", "catalogue", ref y);
            }
            AddNav(navArea, "About / Credits", "info", "credits", ref y);

            Panel footer = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Navy, Padding = new Padding(15, 0, 15, 12) };
            sidebarRows.Controls.Add(footer, 0, 2);
            Panel separator = new Panel { BackColor = Color.FromArgb(58, 79, 108), Height = 1, Left = 18, Top = 3, Width = 210 };
            footer.Controls.Add(separator);
            PictureBox avatar = new PictureBox { Location = new Point(22, 22), Size = new Size(39, 39),
                BackColor = Color.FromArgb(40, 67, 102), Image = Ui.SmallIcon("user", "white", 22), SizeMode = PictureBoxSizeMode.CenterImage };
            Ui.RoundCorners(avatar, 19);
            footer.Controls.Add(avatar);
            Label name = Ui.Label(displayName, 9, true);
            name.ForeColor = Color.White;
            name.Location = new Point(69, 22);
            name.MaximumSize = new Size(160, 0);
            footer.Controls.Add(name);
            Label roleText = Ui.Label(FormatRole(session.CurrentUser!.Role), 9, false);
            roleText.ForeColor = Color.FromArgb(163, 185, 215);
            roleText.Location = new Point(69, 44);
            footer.Controls.Add(roleText);
            Panel profileShortcut = new interactiveCard { BackColor = Ui.Navy, Location = new Point(15, 10), Size = new Size(211, 61) };
            footer.Controls.Add(profileShortcut);
            foreach (Control child in new Control[] { avatar, name, roleText })
            {
                Point location = child.Location;
                profileShortcut.Controls.Add(child);
                child.Location = new Point(location.X - profileShortcut.Left, location.Y - profileShortcut.Top);
            }
            profileShortcut.BringToFront();
            Ui.RoundCorners(profileShortcut, 8);
            Ui.makeInteractiveCard(profileShortcut, Ui.Navy, Color.FromArgb(36, 77, 126), delegate { ShowPage("profile"); });
            hints.SetToolTip(profileShortcut, "Open My Profile");
            Button logout = Ui.IconButton("Log Out", "log-out", true, "white");
            logout.BackColor = Ui.Red;
            logout.FlatAppearance.MouseOverBackColor = Color.FromArgb(185, 28, 28);
            logout.FlatAppearance.MouseDownBackColor = Color.FromArgb(153, 27, 27);
            logout.Location = new Point(18, 76);
            logout.Size = new Size(205, 39);
            logout.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            logout.Click += delegate { Logout(); };
            footer.Controls.Add(logout);

            pageHost.Dock = DockStyle.Fill;
            pageHost.BackColor = Ui.Background;
            pageHost.Margin = Padding.Empty;
            pageHost.Padding = new Padding(0, 12, 0, 0);
            shell.Controls.Add(pageHost, 1, 0);

            StatusStrip status = new StatusStrip { Dock = DockStyle.Fill, SizingGrip = false, BackColor = Color.White };
            status.Padding = new Padding(12, 0, 12, 0);
            status.Font = Ui.SharedFont("Segoe UI", 9);
            statusText.ForeColor = Ui.Muted;
            statusText.Image = Ui.SmallIcon("info", "muted", 15);
            statusText.ToolTipText = "Signed-in workspace. This indicator does not monitor the database connection.";
            status.ShowItemToolTips = true;
            status.Items.Add(statusText);
            status.Items.Add(new ToolStripStatusLabel { Spring = true });
            status.Items.Add(new ToolStripStatusLabel("Role: " + FormatRole(session.CurrentUser!.Role)) { ForeColor = Ui.Muted, Image = Ui.SmallIcon("shield-check", "muted", 15) });
            status.Items.Add(new ToolStripSeparator());
            clockText.ForeColor = Ui.Muted;
            status.Items.Add(clockText);
            outer.Controls.Add(status, 0, 1);
        }

        private void AddNav(Panel area, string caption, string icon, string page, ref int y)
        {
            Button button;
            if (page == "catalogue" || page == "credits") button = new popupNavigationButton();
            else button = new Button();
            button.Text = "  " + caption;
            button.AccessibleName = caption;
            button.Image = Ui.SmallIcon(icon, "white", 21);
            button.ImageAlign = ContentAlignment.MiddleLeft;
            button.TextImageRelation = TextImageRelation.ImageBeforeText;
            button.Size = new Size(205, 40);
            button.Location = new Point(0, y);
            button.Padding = new Padding(11, 0, 0, 0);
            button.TextAlign = ContentAlignment.MiddleLeft;
            button.FlatStyle = FlatStyle.Flat;
            button.Font = new Font("Segoe UI", 10);
            button.ForeColor = Color.FromArgb(214, 226, 242);
            button.BackColor = Ui.Navy;
            button.Cursor = Cursors.Hand;
            button.Tag = page;
            button.UseVisualStyleBackColor = false;
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(34, 75, 126);
            uiMotion iconMotion = new uiMotion(button);
            void moveIcon(int target)
            {
                if (!SystemInformation.IsMenuAnimationEnabled || SystemInformation.HighContrast) return;
                int initial = button.Padding.Left;
                iconMotion.start(120, fraction =>
                {
                    button.Padding = new Padding(initial + (int)Math.Round((target - initial) * fraction), 0, 0, 0);
                });
            }
            if (button is not popupNavigationButton)
            {
                button.MouseEnter += delegate { moveIcon(16); };
                button.MouseLeave += delegate { moveIcon(11); };
            }
            else
            {
                hints.SetToolTip(button, "Open " + caption + " dialog");
            }
            if (button is not popupNavigationButton) Ui.RoundCorners(button, 8);
            // White accent bar marks the page that is open.
            button.Paint += (sender, e) =>
            {
                if (activeNavigationPage != page) return;
                using (SolidBrush halo = new SolidBrush(Color.FromArgb(70, 191, 219, 254)))
                    e.Graphics.FillRectangle(halo, 1, 7, 7, button.Height - 14);
                using (SolidBrush accent = new SolidBrush(Color.FromArgb(219, 234, 254)))
                    e.Graphics.FillRectangle(accent, 2, 9, 3, button.Height - 18);
            };
            button.Click += delegate
            {
                // Non-admin users can hover/click the locked item, but it opens nothing.
                if (page == "users" && !Permissions.CanManageUsers(session)) return;
                ShowPage(page);
            };
            menuButtons.Add(button);
            navigationMotion.Add(button, new uiMotion(button));
            area.Controls.Add(button);
            y += 46;
        }

        // programmeId: for "programmes", a programme to select once the page has loaded
        private void ShowPage(string page, int programmeId = 0)
        {
            Permissions.Require(Permissions.CanView(session));
            // The page remains protected even if a caller bypasses the sidebar.
            if (page == "users" && !Permissions.CanManageUsers(session)) return;

            if (page == "catalogue")
            {
                if (!Permissions.CanManageUsers(session)) return;
                using catalogueManagerForm manager = new catalogueManagerForm(session, options);
                showSidebarPopup(manager, page);
                if (manager.catalogueChanged)
                {
                    // Recreate the active page so its services read the committed catalogue.
                    ShowPage("programmes");
                }
                return;
            }
            if (page == "credits")
            {
                using aboutCreditsForm credits = new aboutCreditsForm();
                showSidebarPopup(credits, page);
                return;
            }

            Form control;
            switch (page)
            {
                case "welcome": control = new WelcomePage(session, delegate { ShowPage("schedule"); }, displayName, options); break;
                case "schedule": control = new ScheduleForm(session, options); break;
                case "programmes": control = new ProgrammeForm(session, options, programmeId); break;
                case "genres": control = new GenreForm(session, options); break;
                case "series": control = new SeriesForm(session, options, OpenProgramme); break;
                case "channels": control = new ChannelForm(session, options); break;
                case "profile": control = new MyProfileForm(session, options); break;
                case "users": control = new AdminManagementForm(session, options); break;
                default: return;
            }

            while (pageHost.Controls.Count > 0)
            {
                Control old = pageHost.Controls[0];
                pageHost.Controls.RemoveAt(0);
                old.Dispose();
            }
            control.TopLevel = false;
            control.FormBorderStyle = FormBorderStyle.None;
            control.Dock = DockStyle.Fill;
            pageHost.Controls.Add(control);
            control.Show();
            activeNavigationPage = page;
            foreach (Button button in menuButtons)
            {
                if (button is popupNavigationButton) continue;
                bool selected = (button.Tag as string) == page;
                Color target = Ui.Navy;
                Color hoverColour = Color.FromArgb(34, 75, 126);
                if (selected)
                {
                    target = Ui.Blue;
                    hoverColour = Ui.Blue;
                }
                Color initial = button.BackColor;
                button.FlatAppearance.MouseOverBackColor = hoverColour;
                button.ForeColor = Color.White;
                navigationMotion[button].start(150, fraction =>
                {
                    button.BackColor = uiMotion.blend(initial, target, fraction);
                    if (selected) button.FlatAppearance.MouseOverBackColor = button.BackColor;
                    button.Invalidate();
                });
            }
            if (page == "welcome")
            {
                statusText.Text = "Welcome to ChannelGuru";
            }
            else
            {
                statusText.Text = "TV schedule workspace";
            }
        }

        private void showSidebarPopup(Form dialog, string page)
        {
            popupNavigationButton? shortcut = null;
            foreach (Button button in menuButtons)
            {
                if (button is popupNavigationButton popup && (string?)popup.Tag == page)
                {
                    shortcut = popup;
                    break;
                }
            }
            shortcut?.setPopupOpen(true);
            try
            {
                dialog.ShowDialog(this);
            }
            finally
            {
                if (shortcut != null && !shortcut.IsDisposed) shortcut.setPopupOpen(false);
            }
        }

        // Used by the Series page: opens Programmes with one of the series' episodes already selected
        private void OpenProgramme(int programmeId)
        {
            ShowPage("programmes", programmeId);
        }

        private static string FormatRole(UserRole role)
        {
            if (role == UserRole.Admin)
            {
                return "Administrator";
            }
            else
            {
                return role.ToString();
            }
        }

        private void Logout()
        {
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);

            if (e.Cancel || e.CloseReason != CloseReason.UserClosing)
            {
                return;
            }

            // Use the same confirmation for the window close button and Log Out.
            if (!Feedback.ConfirmLogout(this))
            {
                e.Cancel = true;
                DialogResult = DialogResult.None;
            }
        }
    }
}