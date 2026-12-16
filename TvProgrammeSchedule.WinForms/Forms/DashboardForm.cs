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
    // One dashboard and one persistent sidebar for every signed-in user.
    // Sign-out and consistent feedback.
    public partial class DashboardForm : Form
    {
        // The signed-in session.
        private readonly AuthenticationService session;

        // The database options passed to every page.
        private readonly DbContextOptions<TvScheduleContext> options;

        // The name shown in the account menu.
        private readonly string displayName;

        // The area where the current page is shown.
        private readonly Panel pageHost = new Panel();

        // The buttons in the left menu.
        private readonly List<Button> menuButtons = new List<Button>();

        // The status bar text on the left.
        private readonly ToolStripStatusLabel statusText = new ToolStripStatusLabel("Workspace ready");

        // The clock text on the right of the status bar.
        private readonly ToolStripStatusLabel clockText = new ToolStripStatusLabel();

        // Ticks every second to update the clock.
        private readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 1000 };

        // The tooltips for the menu buttons.
        private readonly ToolTip hints = PreferencesService.createToolTip();

        // The status bar at the bottom.
        private StatusStrip? statusBar;

        // The account button in the top corner.
        private AccountMenu? accountButton;

        // The width of the left menu, in pixels.
        private const int sidebarWidth = 218;
        
        // The panel that holds the logo at the top of the left menu.
        private Panel brandPanel = null!;

        // Creates the dashboard for the signed-in user.
        public DashboardForm(AuthenticationService currentUser, DbContextOptions<TvScheduleContext> databaseOptions)
        {
            InitializeComponent();
            ApplicationIcon.apply(this);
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
            ShowPage(PreferencesService.account.defaultLandingPage);
            clock.Tick += delegate { clockText.Text = PreferencesService.formatDateTime(DateTime.Now, "ddd d MMM yyyy"); };
            clockText.Text = PreferencesService.formatDateTime(DateTime.Now, "ddd d MMM yyyy");
            clock.Start();
            // LoginForm signs the session out when this dialog closes, however it was closed
            FormClosed += delegate
            {
                clock.Dispose();
                hints.Dispose();
            };
        }

        // Builds the layout: the left menu, the top bar, the page area and the status bar.
        private void BuildLayout()
        {
            TableLayoutPanel outer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            Controls.Add(outer);

            TableLayoutPanel shell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, sidebarWidth));
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            outer.Controls.Add(shell, 0, 0);

            Panel sidebar = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Navy, Margin = Padding.Empty };
            shell.Controls.Add(sidebar, 0, 0);
            TableLayoutPanel sidebarRows = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty };
            sidebarRows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            sidebarRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));
            sidebarRows.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            sidebarRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 99));
            sidebar.Controls.Add(sidebarRows);

            brandPanel = new Panel { Dock = DockStyle.Fill, Cursor = Cursors.Hand, BackColor = Ui.Navy };
            PictureBox logo = new RoundedSurfacePictureBox { Image = Ui.SmallIcon("tv", "white", 26), SizeMode = PictureBoxSizeMode.CenterImage,
                BackColor = Ui.Blue, Size = new Size(40, 40), Location = new Point(14, 20) };
            Ui.RoundCorners(logo, 9);
            Label brand = Ui.Label("ChannelGuru", 12, true);
            brand.ForeColor = Color.White;
            brand.Location = new Point(62, 19);
            Label tagline = Ui.Label(session.CurrentUser!.Role + " Dashboard", 9, false);
            tagline.ForeColor = Color.FromArgb(163, 185, 215);
            tagline.Location = new Point(62, 47);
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
            Panel navArea = new Panel { Location = Point.Empty, AutoScroll = true, Padding = new Padding(11, 4, 11, 0), BackColor = Ui.Navy };
            navHost.Controls.Add(navArea);
            void fitNavigation()
            {
                navArea.Size = new Size(navHost.ClientSize.Width + SystemInformation.VerticalScrollBarWidth, navHost.ClientSize.Height);
            }
            navHost.Resize += delegate { fitNavigation(); };
            fitNavigation();
            int y = 4;
            Label mainLabel = Ui.Label("WORKSPACE", 8, true);
            mainLabel.ForeColor = Color.FromArgb(145, 166, 194);
            mainLabel.Location = new Point(9, y);
            navArea.Controls.Add(mainLabel);
            y += 26;
            AddNav(navArea, "Home", "house", "welcome", ref y);
            AddNav(navArea, "TV Schedule", "calendar-days", "schedule", ref y);
            y += 8;
            Label catalogueLabel = Ui.Label("CATALOGUE", 8, true);
            catalogueLabel.ForeColor = Color.FromArgb(145, 166, 194);
            catalogueLabel.Location = new Point(9, y);
            navArea.Controls.Add(catalogueLabel);
            y += 23;
            AddNav(navArea, "Programmes", "clapperboard", "programmes", ref y);
            AddNav(navArea, "Series", "list-video", "series", ref y);
            AddNav(navArea, "Genres", "tags", "genres", ref y);
            AddNav(navArea, "Channels", "radio-tower", "channels", ref y);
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
                    Location = new Point(sidebarWidth - 28, usersButtonTop + 11),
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
            navArea.AutoScrollMinSize = new Size(0, y + 8);

            Panel footer = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Ui.Navy };
            sidebarRows.Controls.Add(footer, 0, 2);
            Panel separator = new Panel { BackColor = Color.FromArgb(58, 79, 108), Height = 1, Left = 10, Top = 3, Width = sidebarWidth - 20 };
            footer.Controls.Add(separator);
            int footerY = 9;
            AddNav(footer, "Settings", "settings", "settings", ref footerY);
            AddNav(footer, "About / Credits", "info", "credits", ref footerY);

            TableLayoutPanel workspace = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
            workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            workspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
            workspace.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            shell.Controls.Add(workspace, 1, 0);
            Panel topBar = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Ui.Background };
            AccountMenu account = new AccountMenu(displayName, FormatRole(session.CurrentUser!.Role),
                delegate { ShowPage("profile"); }, delegate { ShowPage("settings"); }, Logout);
            accountButton = account;
            account.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            topBar.Controls.Add(account);
            topBar.Resize += delegate { account.Location = new Point(Math.Max(0, topBar.ClientSize.Width - account.Width - 20), 5); };
            account.Location = new Point(Math.Max(0, topBar.ClientSize.Width - account.Width - 20), 5);
            workspace.Controls.Add(topBar, 0, 0);
            pageHost.Dock = DockStyle.Fill;
            pageHost.BackColor = Ui.Background;
            pageHost.Margin = Padding.Empty;
            pageHost.Padding = Padding.Empty;
            workspace.Controls.Add(pageHost, 0, 1);

            StatusStrip status = new StatusStrip { Dock = DockStyle.Fill, SizingGrip = false, BackColor = Color.White };
            status.Padding = new Padding(12, 0, 12, 0);
            status.Font = Ui.SharedFont("Segoe UI", 9);
            statusText.ForeColor = Ui.Muted;
            statusText.Image = Ui.SmallIcon("info", "muted", 15);
            statusText.ToolTipText = "Signed-in workspace. This indicator does not monitor the database connection.";
            status.ShowItemToolTips = PreferencesService.account.showTooltips;
            statusBar = status;
            status.Items.Add(statusText);
            status.Items.Add(new ToolStripStatusLabel { Spring = true });
            status.Items.Add(new ToolStripStatusLabel("Role: " + FormatRole(session.CurrentUser!.Role)) { ForeColor = Ui.Muted, Image = Ui.SmallIcon("shield-check", "muted", 15) });
            status.Items.Add(new ToolStripSeparator());
            clockText.ForeColor = Ui.Muted;
            status.Items.Add(clockText);
            outer.Controls.Add(status, 0, 1);
        }

        // Adds a menu button for a page. Pages the user may not open are shown locked or left out.
        private void AddNav(Panel area, string caption, string icon, string page, ref int y)
        {
            Button button = new PageNavigationButton();
            button.Text = "  " + caption;
            button.AccessibleName = caption;
            button.Image = Ui.SmallIcon(icon, "white", 21);
            button.ImageAlign = ContentAlignment.MiddleLeft;
            button.TextImageRelation = TextImageRelation.ImageBeforeText;
            button.Size = new Size(sidebarWidth - 20, 38);
            button.Location = new Point(10, y);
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
            // The normal navigation control draws its own rounded focus and selection indicators.
            button.Click += delegate
            {
                // Non-admin users can hover/click the locked item, but it opens nothing.
                if (page == "users" && !Permissions.CanManageUsers(session)) return;
                ShowPage(page);
            };
            menuButtons.Add(button);
            area.Controls.Add(button);
            y += 42;
        }

        // programmeId: for "programmes", a programme to select once the page has loaded
        private void ShowPage(string page, int programmeId = 0)
        {
            Permissions.Require(Permissions.CanView(session));
            // The page remains protected even if a caller bypasses the sidebar.
            if (page == "users" && !Permissions.CanManageUsers(session)) return;

            if (page == "catalogue" && !Permissions.CanManageUsers(session)) return;
            if (pageHost.Controls.Count > 0 && pageHost.Controls[0] is CatalogueManagerForm manager)
            {
                if (page == "catalogue" || !manager.tryLeave(this))
                {
                    return;
                }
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
                case "credits": control = new AboutCreditsForm(); break;
                case "settings": control = new SettingsForm(applyPreferences); break;
                case "users": control = new AdminManagementForm(session, options); break;
                case "catalogue": control = new CatalogueManagerForm(session, options); break;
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
            Ui.PaintPromptlyWhenScrolled(control);
            foreach (Button button in menuButtons)
            {
                if (button is PageNavigationButton navigation)
                {
                    navigation.setSelected((button.Tag as string) == page);
                }
            }
            string pageTitle = "Workspace";
            if (page == "welcome") pageTitle = "Home";
            else if (page == "schedule") pageTitle = "TV Schedule";
            else if (page == "programmes") pageTitle = "Programmes";
            else if (page == "genres") pageTitle = "Genres";
            else if (page == "series") pageTitle = "Series";
            else if (page == "channels") pageTitle = "Channels";
            else if (page == "profile") pageTitle = "My Profile";
            else if (page == "credits") pageTitle = "About / Credits";
            else if (page == "users") pageTitle = "User Management";
            else if (page == "settings") pageTitle = "Settings";
            else if (page == "catalogue") pageTitle = "Catalogue Manager";
            accountButton?.setProfileSelected(page == "profile");
            statusText.Text = pageTitle + " workspace";
            if (page == "welcome") statusText.Text = "Welcome to ChannelGuru";
        }

        // Applies the user's preferences, such as tooltips, to the dashboard.
        private void applyPreferences()
        {
            hints.Active = PreferencesService.account.showTooltips;
            if (statusBar != null) statusBar.ShowItemToolTips = PreferencesService.account.showTooltips;
            clockText.Text = PreferencesService.formatDateTime(DateTime.Now, "ddd d MMM yyyy");
            foreach (Button button in menuButtons) button.Invalidate();
            statusText.Text = "Preferences saved on this computer";
        }

        // Used by the Series page: opens Programmes with one of the series' episodes already selected
        private void OpenProgramme(int programmeId)
        {
            ShowPage("programmes", programmeId);
        }

        // Returns the role's name as shown to the user. Admin becomes "Administrator".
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

        // Signs the user out by closing the dashboard.
        private void Logout()
        {
            Close();
        }

        // Handles closing the dashboard. Asks for confirmation first and stops the close when the Catalogue Manager
        // is still busy or the user says no.
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);

            if (e.Cancel || e.CloseReason != CloseReason.UserClosing)
            {
                return;
            }

            if (pageHost.Controls.Count > 0 && pageHost.Controls[0] is CatalogueManagerForm activeManager && activeManager.isBusy)
            {
                activeManager.tryLeave(this);
                e.Cancel = true;
                return;
            }

            // Use the same confirmation for the window close button and Log Out.
            if (!Feedback.ConfirmLogout(this))
            {
                e.Cancel = true;
                DialogResult = DialogResult.None;
                return;
            }
            if (pageHost.Controls.Count > 0 && pageHost.Controls[0] is CatalogueManagerForm manager && !manager.tryLeave(this))
            {
                e.Cancel = true;
                DialogResult = DialogResult.None;
            }
        }
    }
}
