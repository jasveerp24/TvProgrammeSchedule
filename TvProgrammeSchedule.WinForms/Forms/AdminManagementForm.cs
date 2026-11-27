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
    // Task 22: Admin-only accounts page, backed by dbo.users through UserService.
    public partial class AdminManagementForm : Form
    {
        private readonly AuthenticationService session;
        private readonly UserService userService;
        private readonly DataGridView grid = Ui.Grid();
        private readonly TextBox search = Ui.TextBox("Search by username...");
        private readonly ComboBox roleFilter = Ui.Combo("All Roles", "Admin", "Scheduler", "Viewer");
        private readonly ComboBox statusFilter = Ui.Combo("All Statuses", "Active", "Disabled");
        private readonly Label totalCount = Ui.Label("0", 20, true);
        private readonly Label activeCount = Ui.Label("0", 20, true);
        private readonly Label disabledCount = Ui.Label("0", 20, true);
        private readonly Label emptyMessage = Ui.Label("No users match your search or filters.", 10, false);
        // Scrolls only if the window is shrunk below the usable minimum; the grid scrolls its own rows.
        private readonly Panel scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, AutoScrollMinSize = new Size(700, 480) };
        private readonly TableLayoutPanel layout = new TableLayoutPanel();

        private List<UserRecord> allUsers = new List<UserRecord>();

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
            Button refresh = Ui.Button("Refresh", false);
            refresh.Size = new Size(95, 42);
            refresh.Click += async delegate { await LoadUsersAsync(true); };
            header.Controls.Add(refresh);
            header.Resize += delegate { refresh.Left = header.ClientSize.Width - add.Width - refresh.Width - 12; refresh.Top = 25; };
            header.Resize += delegate { add.Left = header.ClientSize.Width - add.Width - 2; };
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
            listCard.Padding = new Padding(1);
            listCard.Controls.Add(grid);
            emptyMessage.ForeColor = Ui.Muted;
            emptyMessage.Location = new Point(24, 72);
            listCard.Controls.Add(emptyMessage);
            emptyMessage.BringToFront();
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
            string tint = index == 1 ? "green" : index == 2 ? "red" : "blue";
            Color tile = index == 1 ? Ui.LightGreen : index == 2 ? Ui.LightRed : Ui.PaleBlue;
            PictureBox image = new PictureBox { Image = Ui.SmallIcon(icon, tint, 20), SizeMode = PictureBoxSizeMode.CenterImage,
                BackColor = tile, Size = new Size(36, 36), Anchor = AnchorStyles.Top | AnchorStyles.Right };
            Ui.RoundCorners(image, 9);
            card.Controls.Add(image);
            card.Resize += delegate { image.Location = new Point(card.ClientSize.Width - image.Width - 16, 16); };
            value.Location = new Point(16, 41);
            value.ForeColor = index == 1 ? Ui.Green : index == 2 ? Ui.Red : Ui.Ink;
            card.Controls.Add(value);
            Label label = Ui.Label(caption, 9, false);
            label.Location = new Point(16, 16);
            label.ForeColor = Ui.Muted;
            card.Controls.Add(label);
            stats.Controls.Add(card, index, 0);
        }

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

        private async Task LoadUsersAsync(bool refresh = false)
        {
            try
            {
                Permissions.Require(Permissions.CanManageUsers(session));
                if (refresh) await userService.RefreshAsync();
                allUsers = await userService.GetAllAsync();
                RefreshGrid();
            }
            catch (Exception error) { Feedback.Error(error); }
        }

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
            emptyMessage.Visible = grid.Rows.Count == 0;
        }

        private void PaintSpecialCell(object? sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.Graphics == null) return;
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            string column = grid.Columns[e.ColumnIndex].Name;
            if (column != "Status" && column != "Edit" && column != "Account" && column != "Delete") return;
            if (grid.Rows[e.RowIndex].Tag is not UserRecord account) return;
            e.PaintBackground(e.CellBounds, true);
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
                    glyph = "minus";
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
                if (icon != null) e.Graphics.DrawImage(icon, rect.X + 6, rect.Y + 5, 15, 15);
            }
            int textLeftOffset = 0;
            int textWidthOffset = 0;
            StringAlignment horizontalAlignment = StringAlignment.Center;
            if (glyph != null)
            {
                textLeftOffset = 19;
                textWidthOffset = 25;
                horizontalAlignment = StringAlignment.Far;
            }
            using (Font font = new Font("Segoe UI", 8, FontStyle.Bold))
            using (SolidBrush brush = new SolidBrush(foreground))
            using (StringFormat format = new StringFormat
            {
                Alignment = horizontalAlignment,
                LineAlignment = StringAlignment.Center
            })
            {
                RectangleF target = new RectangleF(rect.X + textLeftOffset, rect.Y,
                    rect.Width - textWidthOffset, rect.Height);
                e.Graphics.DrawString(text, font, brush, target, format);
            }
            e.Handled = true;
        }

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
                try { await Task.Run(() => userService.AddAsync(username, password, role)); }
                finally { UseWaitCursor = false; }
                await LoadUsersAsync();
                Feedback.Success("User '" + username + "' created.");
            }
            catch (Exception error) { Feedback.Error(error); }
        }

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
            catch (Exception error) { Feedback.Error(error); }
        }
    }


    // Add/edit dialog for Task 22. The password is only asked for when creating an account.
    public class UserEditorDialog : Form
    {
        private readonly TextBox username = Ui.TextBox("Username");
        private readonly TextBox password = Ui.TextBox("Password");
        private readonly TextBox confirmPassword = Ui.TextBox("Confirm password");
        private readonly ComboBox role = Ui.Combo("Admin", "Scheduler", "Viewer");
        private readonly bool creating;

        public string ResultUsername { get; private set; } = string.Empty;
        public UserRole ResultRole { get; private set; } = UserRole.Viewer;
        public string NewPassword { get { return password.Text; } }

        public UserEditorDialog(UserRecord? existing)
        {
            creating = existing == null;
            Text = creating ? "ChannelGuru - Add User" : "ChannelGuru - Edit User";
            BackColor = Ui.Background;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            int dialogHeight = creating ? 345 : 235;
            ClientSize = new Size(410, dialogHeight);
            Font = new Font("Segoe UI", 9);

            Panel card = Ui.Card();
            card.Location = new Point(15, 15);
            card.Size = new Size(380, dialogHeight - 30);
            Controls.Add(card);

            Label header = Ui.Label(creating ? "Create user" : "Edit user", 14, true);
            header.Location = new Point(15, 10);
            card.Controls.Add(header);
            Ui.FieldLabel(card, "Username", 57);
            Ui.Field(card, username, 76);
            username.MaxLength = UserValidator.maxUsernameLength;
            Ui.FieldLabel(card, "Role", 111);
            Ui.Field(card, role, 130);

            int buttonTop;
            if (creating)
            {
                Ui.FieldLabel(card, "Password (" + PasswordValidator.RulesSummary + ")", 165);
                Ui.Field(card, password, 184);
                password.UseSystemPasswordChar = true;
                Ui.FieldLabel(card, "Confirm password", 219);
                Ui.Field(card, confirmPassword, 238);
                confirmPassword.UseSystemPasswordChar = true;
                buttonTop = 275;
            }
            else
            {
                username.Text = existing!.Username;
                string currentRole = Enum.TryParse(existing.Role, true, out UserRole parsed) ? parsed.ToString() : "Viewer";
                role.SelectedItem = currentRole;
                buttonTop = 167;
            }

            Button save = Ui.Button("Save", true);
            save.Location = new Point(15, buttonTop);
            save.Size = new Size(135, 31);
            save.Click += Save;
            card.Controls.Add(save);
            Button cancel = Ui.Button("Cancel", false);
            cancel.Location = new Point(164, buttonTop);
            cancel.Size = new Size(120, 31);
            cancel.DialogResult = DialogResult.Cancel;
            card.Controls.Add(cancel);
            AcceptButton = save;
            CancelButton = cancel;
        }

        private void Save(object? sender, EventArgs e)
        {
            try
            {
                UserValidator.validateUsername(username.Text);
            }
            catch (ArgumentException ex)
            {
                Feedback.Warning(ex.Message);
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
                    return;
                }
            }
            if (creating && password.Text != confirmPassword.Text)
            {
                Feedback.Warning("The passwords do not match.");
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
