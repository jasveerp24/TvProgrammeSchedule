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
        private readonly ToolStripStatusLabel statusText = new ToolStripStatusLabel("Ready");
        private readonly ToolStripStatusLabel clockText = new ToolStripStatusLabel();
        private readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 1000 };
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
            AutoScaleMode = AutoScaleMode.Dpi;
            BuildLayout();
            ShowPage("welcome");
            clock.Tick += delegate { clockText.Text = DateTime.Now.ToString("ddd d MMM yyyy   HH:mm"); };
            clockText.Text = DateTime.Now.ToString("ddd d MMM yyyy   HH:mm");
            clock.Start();
            FormClosed += delegate
            {
                clock.Dispose();
                session.Logout();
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
            EventHandler showBrandHover = delegate { brandPanel.BackColor = Color.FromArgb(24, 48, 81); };
            EventHandler leaveBrandHover = delegate
            {
                if (!brandPanel.ClientRectangle.Contains(brandPanel.PointToClient(Cursor.Position)))
                    brandPanel.BackColor = Ui.Navy;
            };
            brandPanel.MouseEnter += showBrandHover;
            brandPanel.MouseLeave += leaveBrandHover;
            foreach (Control child in brandPanel.Controls)
            {
                child.MouseEnter += showBrandHover;
                child.MouseLeave += leaveBrandHover;
            }
            sidebarRows.Controls.Add(brandPanel, 0, 0);

            Panel navArea = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(11, 4, 11, 0) };
            sidebarRows.Controls.Add(navArea, 0, 1);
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
                ToolTip hint = new ToolTip();
                hint.SetToolTip(locked, "Admin access required");
                hint.SetToolTip(menuButtons[menuButtons.Count - 1], "Admin access required");
            }

            if (Permissions.CanManageUsers(session))
            {
                AddNav(navArea, "Catalogue Manager", "clapperboard", "catalogue", ref y);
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
            Button logout = Ui.IconButton("Log Out", "log-out", true, "white");
            logout.BackColor = Ui.Red;
            logout.FlatAppearance.MouseOverBackColor = Color.FromArgb(185, 28, 28);
            logout.FlatAppearance.MouseDownBackColor = Color.FromArgb(153, 27, 27);
            logout.Location = new Point(18, 76);
            logout.Size = new Size(205, 39);
            logout.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            logout.Click += delegate { Logout(); };
            footer.Controls.Add(logout);

            TableLayoutPanel workspace = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Ui.Background,
                ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
            workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            workspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
            workspace.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            shell.Controls.Add(workspace, 1, 0);

            Panel header = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Background };
            workspace.Controls.Add(header, 0, 0);
            Panel account = new Panel { Dock = DockStyle.Right, Width = 228, Height = 60,
                BackColor = Ui.Background, Cursor = Cursors.Hand };
            PictureBox topAvatar = new PictureBox { Image = Ui.SmallIcon("user", "blue", 22), BackColor = Ui.PaleBlue,
                SizeMode = PictureBoxSizeMode.CenterImage, Location = new Point(7, 12), Size = new Size(38, 38) };
            Ui.RoundCorners(topAvatar, 19);
            account.Controls.Add(topAvatar);
            Label userName = Ui.Label(displayName, 9, true);
            userName.AutoSize = false;
            userName.Location = new Point(54, 9);
            userName.Size = new Size(168, 23);
            userName.TextAlign = ContentAlignment.MiddleLeft;
            account.Controls.Add(userName);
            Label role = Ui.Label(FormatRole(session.CurrentUser!.Role), 9, false);
            role.ForeColor = Ui.Muted;
            role.AutoSize = false;
            role.Location = new Point(54, 33);
            role.Size = new Size(168, 21);
            account.Controls.Add(role);
            // Account area behaves as a shortcut to the user's Profile page.
            account.Click += delegate { ShowPage("profile"); };
            topAvatar.Click += delegate { ShowPage("profile"); };
            userName.Click += delegate { ShowPage("profile"); };
            role.Click += delegate { ShowPage("profile"); };
            topAvatar.Cursor = userName.Cursor = role.Cursor = Cursors.Hand;
            EventHandler highlightAccount = delegate { account.BackColor = Ui.RowHover; };
            EventHandler resetAccount = delegate { account.BackColor = Ui.Background; };
            account.MouseEnter += highlightAccount;
            account.MouseLeave += resetAccount;
            // Other controls cover portions of the panel: highlight those too.
            topAvatar.MouseEnter += highlightAccount;
            userName.MouseEnter += highlightAccount;
            role.MouseEnter += highlightAccount;
            header.Controls.Add(account);

            pageHost.Dock = DockStyle.Fill;
            pageHost.BackColor = Ui.Background;
            workspace.Controls.Add(pageHost, 0, 1);

            StatusStrip status = new StatusStrip { Dock = DockStyle.Fill, SizingGrip = false, BackColor = Color.White };
            status.Items.Add(statusText);
            status.Items.Add(new ToolStripStatusLabel { Spring = true });
            status.Items.Add(new ToolStripStatusLabel("Role: " + FormatRole(session.CurrentUser!.Role)));
            status.Items.Add(new ToolStripSeparator());
            status.Items.Add(clockText);
            outer.Controls.Add(status, 0, 1);
        }

        private void AddNav(Panel area, string caption, string icon, string page, ref int y)
        {
            Button button = new Button
            {
                Text = "  " + caption,
                Image = Ui.SmallIcon(icon, "white", 21),
                ImageAlign = ContentAlignment.MiddleLeft,
                TextImageRelation = TextImageRelation.ImageBeforeText,
                Size = new Size(205, 40),
                Location = new Point(0, y),
                Padding = new Padding(11, 0, 0, 0),
                TextAlign = ContentAlignment.MiddleLeft,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 10),
                ForeColor = Color.FromArgb(214, 226, 242),
                BackColor = Ui.Navy,
                Cursor = Cursors.Hand,
                Tag = page,
                UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(26, 60, 102);
            Ui.RoundCorners(button, 8);
            // White accent bar marks the page that is open.
            button.Paint += (sender, e) =>
            {
                if (button.BackColor != Ui.Blue) return;
                using (SolidBrush accent = new SolidBrush(Color.White))
                    e.Graphics.FillRectangle(accent, 0, 9, 4, button.Height - 18);
            };
            button.Click += delegate
            {
                // Non-admin users can hover/click the locked item, but it opens nothing.
                if (page == "users" && !Permissions.CanManageUsers(session)) return;
                ShowPage(page);
            };
            menuButtons.Add(button);
            area.Controls.Add(button);
            y += 46;
        }

        private void ShowPage(string page)
        {
            Permissions.Require(Permissions.CanView(session));
            // The page remains protected even if a caller bypasses the sidebar.
            if (page == "users" && !Permissions.CanManageUsers(session)) return;

            if (page == "catalogue")
            {
                if (!Permissions.CanManageUsers(session)) return;
                using catalogueManagerForm manager = new catalogueManagerForm(session, options);
                manager.ShowDialog(this);
                if (manager.catalogueChanged)
                {
                    // Recreate the active page so its services read the committed catalogue.
                    ShowPage("programmes");
                }
                return;
            }
            if (page == "credits")
            {
                MessageBox.Show(this,
                    "ChannelGuru - TV Programme Scheduling System\n\nCatalogue data and audience ratings provided by The Movie Database (TMDB).\n\nThis product uses the TMDB API but is not endorsed or certified by TMDB.\n\nhttps://www.themoviedb.org",
                    "About / Credits", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            Form control;
            switch (page)
            {
                case "welcome": control = new WelcomePage(session, delegate { ShowPage("schedule"); }, displayName, options); break;
                case "schedule": control = new ScheduleForm(session, options); break;
                case "programmes": control = new ProgrammeForm(session, options); break;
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
            foreach (Button button in menuButtons)
            {
                bool selected = (button.Tag as string) == page;
                if (selected)
                {
                    button.BackColor = Ui.Blue;
                }
                else
                {
                    button.BackColor = Ui.Navy;
                }
                button.ForeColor = Color.White;
            }
            if (page == "welcome")
            {
                statusText.Text = "Welcome to ChannelGuru";
            }
            else
            {
                statusText.Text = "Connected to the TV schedule database";
            }
        }

        // Used by the Series page: opens Programmes with one of the series' episodes already selected
        private void OpenProgramme(int programmeId)
        {
            ShowPage("programmes");
            if (pageHost.Controls.Count > 0 && pageHost.Controls[0] is ProgrammeForm programmes)
            {
                programmes.SelectWhenLoaded(programmeId);
            }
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
            if (!Feedback.ConfirmLogout(this)) return;
            session.Logout();
            Close();
            // The login form becomes visible when this dialog closes.
        }
    }
}