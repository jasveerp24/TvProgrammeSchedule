using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedule.Core.Security;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.WinForms.Forms
{
    // Admin-only accounts page, backed by dbo.users through UserService.
    public partial class AdminManagementForm : Form
    {
        // The signed-in session.
        private readonly AuthenticationService session;

        // The service that reads and changes user accounts.
        private readonly UserService userService;

        // The table of users.
        private readonly DataGridView grid = Ui.Grid();

        // The search box above the table.
        private readonly TextBox search = Ui.TextBox("Search users");
        
        // The filter that shows only one role.
        private readonly ComboBox roleFilter = Ui.Combo("All Roles", "Admin", "Scheduler", "Viewer");

        // The filter that shows only active or only disabled accounts.
        private readonly ComboBox statusFilter = Ui.Combo("All Statuses", "Active", "Disabled");

        // The count of all users, shown in the first summary card.
        private readonly Label totalCount = Ui.Label("0", 20, true);

        // The count of active users, shown in the second summary card.
        private readonly Label activeCount = Ui.Label("0", 20, true);

        // The count of disabled users, shown in the third summary card.
        private readonly Label disabledCount = Ui.Label("0", 20, true);

        // Scrolls only if the window is shrunk below the usable minimum; the grid scrolls its own rows.
        private readonly Panel scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, AutoScrollMinSize = new Size(700, 480) };

        // The layout that holds the summary cards, the filter bar and the table.
        private readonly TableLayoutPanel layout = new TableLayoutPanel();

        // Every user loaded from the service.
        private List<UserRecord> allUsers = new List<UserRecord>();

        // Creates the page for the signed-in user. Requires permission to manage users.
        public AdminManagementForm(AuthenticationService currentUser, DbContextOptions<TvScheduleContext> options)
        {
            InitializeComponent();
            Permissions.Require(Permissions.CanManageUsers(currentUser));
            session = currentUser;
            userService = new UserService(options);
            BackColor = Ui.Background;
            Dock = DockStyle.Fill;
            Controls.Add(scroll);
            BuildPage();
            search.TextChanged += delegate { RefreshGrid(); };
            roleFilter.SelectedIndexChanged += delegate { RefreshGrid(); };
            statusFilter.SelectedIndexChanged += delegate { RefreshGrid(); };
            Load += async delegate { await LoadUsersAsync(); };
        }

        private int SignedInUserId
        {
            get { return session.CurrentUser!.UserId; }
        }

        // Builds the page: the three summary cards, the filter bar and the user table.
        private void BuildPage()
        {
            layout.ColumnCount = 1;
            layout.RowCount = 4;
            layout.Dock = DockStyle.Fill;
            layout.Padding = new Padding(24, 2, 24, 20);
            layout.Margin = Padding.Empty;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 95));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            scroll.Controls.Add(layout);

            Panel header = new Panel { Dock = DockStyle.Fill };
            Label breadcrumb = Ui.Label("Administration  /  User Management", 8, false);
            breadcrumb.ForeColor = Ui.Muted;
            breadcrumb.Location = new Point(0, 0);
            header.Controls.Add(breadcrumb);
            Label title = Ui.Label("User Management", 19, true);
            title.Location = new Point(0, 26);
            header.Controls.Add(title);
            Label description = Ui.Label("Create accounts, change roles and enable or disable sign-in", 9, false);
            description.ForeColor = Ui.Muted;
            description.Location = new Point(0, 67);
            header.Controls.Add(description);
            Button add = Ui.IconButton("Add User", "user-plus", true, "white");
            add.Size = new Size(130, 42);
            add.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            add.Location = new Point(700, 25);
            add.Click += delegate { AddUser(); };
            header.Controls.Add(add);
            Button refresh = Ui.RefreshButton(() => LoadUsersAsync(true));
            refresh.Size = new Size(42, 42);
            header.Controls.Add(refresh);
            void positionActions()
            {
                add.Left = Math.Max(0, header.ClientSize.Width - add.Width - 2);
                refresh.Location = new Point(add.Left - refresh.Width - 10, 25);
            }
            header.Resize += delegate { positionActions(); };
            positionActions();
            layout.Controls.Add(header, 0, 0);

            TableLayoutPanel stats = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1 };
            stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3333f));
            stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3333f));
            stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3334f));
            stats.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            AddStat(stats, 0, "Total Users", "users", totalCount);
            AddStat(stats, 1, "Active Users", "user-check", activeCount);
            AddStat(stats, 2, "Disabled", "user-x", disabledCount);
            layout.Controls.Add(stats, 0, 1);

            Panel filters = Ui.Card();
            filters.Dock = DockStyle.Fill;
            filters.Margin = new Padding(0, 6, 0, 10);
            Panel searchField = Ui.SearchBox(search, 350);
            searchField.Location = new Point(12, 8);
            filters.Controls.Add(searchField);
            // Native themed arrows remain visible on these unwrapped filter controls.
            roleFilter.FlatStyle = FlatStyle.Standard;
            statusFilter.FlatStyle = FlatStyle.Standard;
            roleFilter.Location = new Point(377, 9);
            roleFilter.Width = 145;
            filters.Controls.Add(roleFilter);
            statusFilter.Location = new Point(534, 9);
            statusFilter.Width = 145;
            filters.Controls.Add(statusFilter);
            layout.Controls.Add(filters, 0, 2);

            Panel listCard = Ui.Card();
            listCard.Dock = DockStyle.Fill;
            listCard.Margin = new Padding(0);
            listCard.Padding = new Padding(5);
            listCard.Controls.Add(grid);
            Ui.setEmptyText(grid, "No users match your search or filters.");
            Ui.AddTextColumn(grid, "Username", "Username", 34);
            Ui.AddTextColumn(grid, "Role", "Role", 16);
            Ui.AddTextColumn(grid, "Status", "Status", 16);
            Ui.AddTextColumn(grid, "Created", "Created", 16);
            Ui.AddActionColumn(grid, "Edit", "Edit");
            Ui.AddActionColumn(grid, "Account", "Disable");
            Ui.AddActionColumn(grid, "Delete", "Delete");
            grid.CellClick += GridAction;
            // This page paints its own Status and action cells, so drop the shared painter instead of painting twice
            grid.CellPainting -= Ui.PaintPillCell;
            grid.CellPainting += PaintSpecialCell;
            grid.CellToolTipTextNeeded += (sender, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
                if (grid.Columns[e.ColumnIndex].Name == "Account")
                    e.ToolTipText = "Enable or disable this user account";
                else if (grid.Columns[e.ColumnIndex].Name == "Delete")
                    e.ToolTipText = "Permanently delete this user account";
            };
            layout.Controls.Add(listCard, 0, 3);
        }

        // Adds one summary card with an icon, a caption and a number.
        private void AddStat(TableLayoutPanel stats, int index, string caption, string icon, Label value)
        {
            Panel card = Ui.Card();
            card.Dock = DockStyle.Fill;
            int leftMargin = 6;
            int rightMargin = 6;
            if (index == 0)
            {
                leftMargin = 0;
            }
            if (index == 2)
            {
                rightMargin = 0;
            }
            card.Margin = new Padding(leftMargin, 0, rightMargin, 10);
            // Icon sits on a tinted tile matching the stat's meaning (neutral / active / disabled).
            string tint = "blue";
            Color tile = Ui.PaleBlue;
            Color valueColour = Ui.Ink;
            if (index == 1)
            {
                tint = "green";
                tile = Ui.LightGreen;
                valueColour = Ui.Green;
            }
            else if (index == 2)
            {
                tint = "red";
                tile = Ui.LightRed;
                valueColour = Ui.Red;
            }
            PictureBox image = new RoundedSurfacePictureBox { Image = Ui.SmallIcon(icon, tint, 20), SizeMode = PictureBoxSizeMode.CenterImage,
                BackColor = tile, Size = new Size(36, 36), Anchor = AnchorStyles.Top | AnchorStyles.Right };
            Ui.RoundCorners(image, 9);
            card.Controls.Add(image);
            card.Resize += delegate { image.Location = new Point(card.ClientSize.Width - image.Width - 16, 16); };
            value.Location = new Point(16, 41);
            value.ForeColor = valueColour;
            card.Controls.Add(value);
            Label label = Ui.Label(caption, 9, false);
            label.Location = new Point(16, 16);
            label.ForeColor = Ui.Muted;
            card.Controls.Add(label);
            Ui.animateCardHover(card, Color.White, ColorTranslator.FromHtml("#F8FBFF"));
            stats.Controls.Add(new HoverCardHost(card, 4, 320, Ui.Background), index, 0);
        }

        // Returns "Active" or "Disabled" for an account.
        private static string GetUserStatus(UserRecord account)
        {
            if (account.Active)
            {
                return "Active";
            }
            else
            {
                return "Disabled";
            }
        }

        // Loads the users in the background and refreshes the table. A refresh reloads them from the database first.
        private async Task LoadUsersAsync(bool refresh = false)
        {
            using IDisposable loading = Ui.beginGridLoad(grid);
            try
            {
                Permissions.Require(Permissions.CanManageUsers(session));
                if (refresh) await userService.RefreshAsync();
                allUsers = await userService.GetAllAsync();
                RefreshGrid();
            }
            catch (Exception error)
            {
                Feedback.Error(error);
            }
        }

        // Fills the table with the users that match the search and the filters, and updates the three counts.
        private void RefreshGrid()
        {
            List<UserRecord> all = allUsers;
            totalCount.Text = all.Count.ToString();
            activeCount.Text = all.Count(x => x.Active).ToString();
            disabledCount.Text = all.Count(x => !x.Active).ToString();
            string query = search.Text.Trim();
            IEnumerable<UserRecord> selected = all.Where(a =>
                (query.Length == 0 || a.Username.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) &&
                (roleFilter.Text == "All Roles" || string.Equals(a.Role, roleFilter.Text, StringComparison.OrdinalIgnoreCase)) &&
                (statusFilter.Text == "All Statuses" || GetUserStatus(a) == statusFilter.Text));
            grid.Rows.Clear();
            foreach (UserRecord a in selected.OrderBy(a => a.Username))
            {
                int n = grid.Rows.Add(a.Username, a.Role, GetUserStatus(a), a.CreationDate.ToString("dd MMM yyyy"));
                grid.Rows[n].Tag = a;
            }
        }

        // Draws the role badge and the status badge in the table cells.
        private void PaintSpecialCell(object? sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.Graphics == null) return;
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            string column = grid.Columns[e.ColumnIndex].Name;
            if (column == "Role")
            {
                Ui.PaintPillCell(sender, e);
                return;
            }
            if (column != "Status" && column != "Edit" && column != "Account" && column != "Delete") return;
            if (grid.Rows[e.RowIndex].Tag is not UserRecord account) return;
            Ui.paintGridCellBackground(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            string text;
            Color fill;
            Color foreground;
            string? glyph = null;
            if (column == "Status")
            {
                text = "●  Disabled";
                fill = Ui.LightRed;
                foreground = Ui.Red;
                if (account.Active)
                {
                    text = "●  Active";
                    fill = Ui.LightGreen;
                    foreground = Ui.Green;
                }
            }
            else if (column == "Edit")
            {
                text = "Edit";
                glyph = "edit";
                fill = Ui.RowHover;
                foreground = Ui.Blue;
            }
            else if (column == "Delete")
            {
                if (account.UserId == SignedInUserId)
                {
                    text = "Locked";
                    glyph = "shield-check";
                    fill = Ui.Background;
                    foreground = Ui.Muted;
                }
                else
                {
                    text = "Delete";
                    glyph = "trash-2";
                    fill = ColorTranslator.FromHtml("#FFF1F2");
                    foreground = Ui.Red;
                }
            }
            else
            {
                bool editingOwnAccount = account.UserId == SignedInUserId;
                if (editingOwnAccount)
                {
                    text = "Locked";
                    glyph = "shield-check";
                    fill = Ui.Background;
                    foreground = Ui.Muted;
                }
                else if (account.Active)
                {
                    text = "Disable";
                    glyph = "user-x";
                    fill = ColorTranslator.FromHtml("#FFF1F2");
                    foreground = Ui.Red;
                }
                else
                {
                    text = "Enable";
                    glyph = "user-check";
                    fill = Ui.LightGreen;
                    foreground = Ui.Green;
                }
            }

            if (column != "Status" && text != "Locked" && Ui.isCellHovered(grid, e))
            {
                if (foreground == Ui.Red) fill = ColorTranslator.FromHtml("#FECACA");
                else if (foreground == Ui.Blue) fill = ColorTranslator.FromHtml("#BFDBFE");
                else if (foreground == Ui.Green) fill = ColorTranslator.FromHtml("#BBF7D0");
            }
            int width = Math.Min(e.CellBounds.Width - 8, 90);
            Rectangle rect = new Rectangle(e.CellBounds.X + (e.CellBounds.Width - width) / 2,
                e.CellBounds.Y + 10, width, e.CellBounds.Height - 20);
            if (rect.Width < 10 || rect.Height < 5) { e.Handled = true; return; }
            using (SolidBrush brush = new SolidBrush(fill))
            using (GraphicsPath path = Ui.RoundedPath(rect, 7))
                e.Graphics.FillPath(brush, path);
            if (glyph != null)
            {
                string iconColour = "green";
                if (column == "Edit")
                {
                    iconColour = "blue";
                }
                else if (glyph == "shield-check")
                {
                    iconColour = "muted";
                }
                else if (column == "Delete")
                {
                    iconColour = "red";
                }
                else if (account.Active)
                {
                    iconColour = "red";
                }
                Image? icon = Ui.Icon(glyph, iconColour);
                if (icon != null) e.Graphics.DrawImage(icon, rect.X + 6, rect.Y + (rect.Height - 15) / 2, 15, 15);
            }
            Rectangle textArea = rect;
            if (glyph != null) textArea = new Rectangle(rect.X + 23, rect.Y, Math.Max(1, rect.Width - 25), rect.Height);
            TextRenderer.DrawText(e.Graphics, text, Ui.SharedFont("Segoe UI", 8, FontStyle.Bold), textArea, foreground,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis |
                TextFormatFlags.PreserveGraphicsClipping);
            e.Handled = true;
        }

        // Opens the add-user dialog and creates the user. Shows a message when something is wrong.
        private async void AddUser()
        {
            try
            {
                Permissions.Require(Permissions.CanManageUsers(session));
                string username;
                string password;
                UserRole role;
                using (UserEditorDialog dialog = new UserEditorDialog(null))
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    username = dialog.ResultUsername;
                    password = dialog.NewPassword;
                    role = dialog.ResultRole;
                }
                // Hashing is slow on purpose; run it off the UI thread so the window keeps responding
                UseWaitCursor = true;
                try
                {
                    await Task.Run(() => userService.AddAsync(username, password, role));
                }
                finally
                {
                    UseWaitCursor = false;
                }
                await LoadUsersAsync();
                Feedback.Success("User '" + username + "' created.");
            }
            catch (Exception error)
            {
                Feedback.Error(error);
            }
        }

        // Handles a click on the Edit, Disable or Delete button in a table row.
        private async void GridAction(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            if (grid.Rows[e.RowIndex].Tag is not UserRecord account) return;
            string action = grid.Columns[e.ColumnIndex].Name;
            try
            {
                Permissions.Require(Permissions.CanManageUsers(session));
                if (action == "Edit")
                {
                    string username;
                    UserRole role;
                    using (UserEditorDialog dialog = new UserEditorDialog(account))
                    {
                        if (dialog.ShowDialog(this) != DialogResult.OK) return;
                        username = dialog.ResultUsername;
                        role = dialog.ResultRole;
                    }
                    if (!await userService.UpdateAsync(SignedInUserId, account.UserId, username, role))
                        throw new ArgumentException("This account no longer exists.");
                    await LoadUsersAsync();
                    Feedback.Success("User updated.");
                }
                else if (action == "Account")
                {
                    if (account.Active)
                    {
                        if (account.UserId == SignedInUserId)
                            throw new ArgumentException("You cannot disable your own account.");
                        if (!Feedback.Confirm(this, "Disable user?", "Disable account '" + account.Username + "'?",
                            "Disable", true)) return;
                        if (!await userService.SetActiveAsync(SignedInUserId, account.UserId, false))
                            throw new ArgumentException("This account no longer exists.");
                        Feedback.Success("User disabled. They can no longer sign in.");
                    }
                    else
                    {
                        if (!Feedback.Confirm(this, "Enable user?", "Enable account '" + account.Username + "'?",
                            "Enable", false)) return;
                        if (!await userService.SetActiveAsync(SignedInUserId, account.UserId, true))
                            throw new ArgumentException("This account no longer exists.");
                        Feedback.Success("User enabled.");
                    }
                    await LoadUsersAsync();
                }
                else if (action == "Delete")
                {
                    if (account.UserId == SignedInUserId)
                        throw new ArgumentException("You cannot delete your own account while signed in.");
                    if (!Feedback.Confirm(this, "Delete user?",
                        "Permanently delete account '" + account.Username + "'? This cannot be undone.",
                        "Delete", true)) return;
                    if (!await userService.DeleteAsync(SignedInUserId, account.UserId))
                        throw new ArgumentException("User not found.");
                    await LoadUsersAsync();
                    Feedback.Success("User '" + account.Username + "' deleted.");
                }
            }
            catch (Exception error)
            {
                Feedback.Error(error);
            }
        }
    }


    // Add/edit dialog for Task 22. The password is only asked for when creating an account.
    public class UserEditorDialog : Form
    {
        // The username box.
        private readonly TextBox username = Ui.TextBox("Username");

        // The password box.
        private readonly TextBox password = Ui.TextBox("Password");

        // The box to type the password again.
        private readonly TextBox confirmPassword = Ui.TextBox("Confirm password");

        // The drop-down that chooses the role.
        private readonly ComboBox role = Ui.Combo("Admin", "Scheduler", "Viewer");

        // True when a new user is being created, false when an existing user is being edited.
        private readonly bool creating;

        // The username the user typed, after the dialog is saved.
        public string ResultUsername { get; private set; } = string.Empty;

        // The role the user chose, after the dialog is saved.
        public UserRole ResultRole { get; private set; } = UserRole.Viewer;
        
        // The password the user typed. Empty when an existing user's password is not being changed.
        public string NewPassword { get { return password.Text; } }

        // Creates the dialog for a new user, or for an existing user when one is given.
        public UserEditorDialog(UserRecord? existing)
        {
            creating = existing == null;
            string title = "Edit user";
            string subtitle = "Update account details and access level.";
            string headerIcon = "user-pen";
            int bodyHeight = 280;
            if (creating)
            {
                title = "Create a user";
                subtitle = "Add a team member and assign their access level.";
                headerIcon = "user-plus";
                bodyHeight = 566;
            }
            PopupStyle.configure(this, "ChannelGuru - " + title, new Size(556, bodyHeight + 78));
            BackColor = Ui.Background;
            DoubleBuffered = true;
            TableLayoutPanel layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
                BackColor = Ui.Background, Margin = Padding.Empty
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
            Panel body = new Panel
            {
                Dock = DockStyle.Fill, AutoScroll = true, BackColor = Ui.Background,
                Margin = Padding.Empty, AutoScrollMinSize = new Size(0, bodyHeight + 12), TabIndex = 0
            };
            Panel card = Ui.Card();
            card.Location = new Point(16, 12);
            card.Size = new Size(508, bodyHeight);
            card.TabIndex = 0;
            body.Controls.Add(card);
            layout.Controls.Add(body, 0, 0);

            Panel tile = PopupStyle.createIconTile(headerIcon, "blue", Ui.PaleBlue);
            tile.Location = new Point(18, 18);
            Label header = Ui.Label(title, 19, true);
            header.Font = Ui.DisplayFont(19);
            header.ForeColor = Ui.Navy;
            header.Location = new Point(80, 16);
            Label description = Ui.Label(subtitle, 9, false);
            description.ForeColor = Ui.Muted;
            description.MaximumSize = new Size(406, 0);
            description.Location = new Point(81, 49);
            card.Controls.AddRange(new Control[] { tile, header, description });

            username.PlaceholderText = "e.g. alex.smith";
            username.AccessibleName = "Username";
            username.MaxLength = UserValidator.maxUsernameLength;
            addFieldLabel(card, "Username", 82);
            AuthInputStyle usernameShell = addInput(card, username, "user", 104, 0);
            username.TextChanged += delegate
            {
                usernameShell.Tag = false;
                usernameShell.Invalidate();
            };
            addFieldLabel(card, "User role", 158);
            role.AccessibleName = "User role";
            addInput(card, role, "shield-check", 180, 1);
            Label roleHelp = addHint(card, 232, "info", "muted");
            role.SelectedIndexChanged += delegate { updateRoleHelp(roleHelp); };

            if (creating)
            {
                Panel separator = new Panel
                {
                    BackColor = Ui.Border, Location = new Point(20, 266), Size = new Size(468, 1), TabStop = false
                };
                card.Controls.Add(separator);
                password.PlaceholderText = "Create a password";
                password.AccessibleName = "Password";
                confirmPassword.PlaceholderText = "Repeat password";
                confirmPassword.AccessibleName = "Confirm password";
                addFieldLabel(card, "Password", 280);
                AuthInputStyle passwordShell = addInput(card, password, "lock", 302, 2,
                    AuthInputStyle.createPasswordToggle(password));
                PictureBox ruleIcon = new PictureBox
                {
                    Location = new Point(22, 355), Size = new Size(16, 16), TabStop = false,
                    Image = Ui.SmallIcon("info", "muted", 15), SizeMode = PictureBoxSizeMode.CenterImage
                };
                Label rules = Ui.Label(PasswordValidator.RulesSummary, 9, false);
                rules.AutoSize = false;
                rules.Size = new Size(440, 94);
                rules.Location = new Point(44, 352);
                rules.ForeColor = Ui.Muted;
                card.Controls.AddRange(new Control[] { ruleIcon, rules });
                addFieldLabel(card, "Confirm password", 453);
                AuthInputStyle confirmationShell = addInput(card, confirmPassword, "lock", 475, 3,
                    AuthInputStyle.createPasswordToggle(confirmPassword));
                Label match = Ui.Label("Re-enter the password to confirm it.", 9, false);
                match.ForeColor = Ui.Muted;
                match.Location = new Point(21, 528);
                card.Controls.Add(match);
                password.TextChanged += delegate
                {
                    updatePasswordFeedback(rules, ruleIcon, passwordShell);
                    updateMatchFeedback(match, confirmationShell);
                };
                confirmPassword.TextChanged += delegate { updateMatchFeedback(match, confirmationShell); };
            }
            else
            {
                username.Text = existing!.Username;
                if (Enum.TryParse(existing.Role, true, out UserRole parsed) && role.Items.Contains(parsed.ToString()))
                {
                    role.SelectedItem = parsed.ToString();
                }
                else
                {
                    role.SelectedItem = "Viewer";
                }
            }
            updateRoleHelp(roleHelp);

            FlowLayoutPanel footer = PopupStyle.createFooter();
            footer.TabIndex = 1;
            string action = "Save changes";
            string actionIcon = "check";
            if (creating)
            {
                action = "Create user";
                actionIcon = "user-plus";
            }
            Button save = Ui.IconButton(action, actionIcon, true);
            save.Click += Save;
            PopupStyle.addAction(footer, save, 1);
            save.Width = 156;
            Button cancel = Ui.Button("Cancel", false);
            cancel.DialogResult = DialogResult.Cancel;
            PopupStyle.addAction(footer, cancel, 0);
            layout.Controls.Add(footer, 0, 1);
            Controls.Add(layout);
            AcceptButton = save;
            CancelButton = cancel;
            Shown += delegate { username.Focus(); };
        }

        // Adds a bold label above an input.
        private static void addFieldLabel(Panel card, string text, int top)
        {
            Label label = Ui.Label(text, 10, true);
            label.Location = new Point(20, top);
            card.Controls.Add(label);
        }

        // Adds an input in a styled box with an icon and returns the box.
        private static AuthInputStyle addInput(Panel card, Control input, string icon, int top,
            int tabIndex, Button? toggle = null)
        {
            AuthInputStyle shell = new AuthInputStyle(input, icon, toggle)
            {
                Location = new Point(20, top), Size = new Size(468, 46), TabIndex = tabIndex
            };
            card.Controls.Add(shell);
            return shell;
        }

        // Adds the small icon and the hint text under an input.
        private static Label addHint(Panel card, int top, string icon, string colour)
        {
            PictureBox image = new PictureBox
            {
                Location = new Point(22, top + 2), Size = new Size(16, 16), TabStop = false,
                Image = Ui.SmallIcon(icon, colour, 15), SizeMode = PictureBoxSizeMode.CenterImage
            };
            Label hint = Ui.Label("", 9, false);
            hint.ForeColor = Ui.Muted;
            hint.AutoSize = false;
            hint.Size = new Size(440, 34);
            hint.Location = new Point(44, top);
            card.Controls.AddRange(new Control[] { image, hint });
            return hint;
        }

        // Shows a plain-English description of what the chosen role can do.
        private void updateRoleHelp(Label hint)
        {
            if (role.Text == "Admin")
            {
                hint.Text = "Full administrative access to the system.";
            }
            else if (role.Text == "Scheduler")
            {
                hint.Text = "Manage schedules and programmes; no user or channel administration.";
            }
            else
            {
                hint.Text = "View permitted programme and schedule information.";
            }
        }

        // Shows which password rules are met as the user types.
        private void updatePasswordFeedback(Label rules, PictureBox icon, AuthInputStyle shell)
        {
            if (password.TextLength == 0)
            {
                rules.Text = PasswordValidator.RulesSummary;
                rules.ForeColor = Ui.Muted;
                icon.Image = Ui.SmallIcon("info", "muted", 15);
                shell.Tag = false;
            }
            else
            {
                try
                {
                    PasswordValidator.validatePassword(password.Text);
                    rules.Text = "Password meets all requirements.";
                    rules.ForeColor = Ui.Green;
                    icon.Image = Ui.SmallIcon("check", "green", 15);
                    shell.Tag = false;
                }
                catch (ArgumentException error)
                {
                    // Display the actual validator's messages rather than duplicating the rules.
                    rules.Text = error.Message.Replace("Invalid password: \n", "").Replace(" \n", Environment.NewLine);
                    rules.ForeColor = Ui.Red;
                    icon.Image = Ui.SmallIcon("x", "red", 15);
                    shell.Tag = true;
                }
            }
            shell.Invalidate();
        }

        // Shows whether the two password boxes match.
        private void updateMatchFeedback(Label match, AuthInputStyle shell)
        {
            if (confirmPassword.TextLength == 0)
            {
                match.Text = "Re-enter the password to confirm it.";
                match.ForeColor = Ui.Muted;
                shell.Tag = false;
            }
            else if (password.Text == confirmPassword.Text)
            {
                match.Text = "Passwords match.";
                match.ForeColor = Ui.Green;
                shell.Tag = false;
            }
            else
            {
                match.Text = "Passwords do not match.";
                match.ForeColor = Ui.Red;
                shell.Tag = true;
            }
            shell.Invalidate();
        }

        // Checks the values and closes the dialog with a result. Shows a message when something is wrong.
        private void Save(object? sender, EventArgs e)
        {
            try
            {
                UserValidator.validateUsername(username.Text);
            }
            catch (ArgumentException ex)
            {
                Feedback.Warning(ex.Message);
                if (username.Parent is AuthInputStyle shell) shell.shakeInvalid();
                return;
            }
            if (creating)
            {
                try
                {
                    PasswordValidator.validatePassword(password.Text);
                }
                catch (ArgumentException ex)
                {
                    Feedback.Warning(ex.Message);
                    if (password.Parent is AuthInputStyle shell) shell.shakeInvalid();
                    return;
                }
            }
            if (creating && password.Text != confirmPassword.Text)
            {
                Feedback.Warning("The passwords do not match.");
                if (confirmPassword.Parent is AuthInputStyle shell) shell.shakeInvalid();
                return;
            }

            ResultUsername = username.Text.Trim();
            // Parse by name: the combo order (Admin, Scheduler, Viewer) is not the enum order
            ResultRole = Enum.Parse<UserRole>(role.Text);
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
