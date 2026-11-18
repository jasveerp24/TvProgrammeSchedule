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
        private readonly Panel scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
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
            layout.RowCount = 5;
            layout.Dock = DockStyle.Top;
            layout.AutoSize = true;
            layout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            layout.Padding = new Padding(24, 2, 24, 20);
            layout.Margin = Padding.Empty;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 95));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 348));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 245));
            scroll.Controls.Add(layout);
            scroll.Resize += delegate { layout.Width = Math.Max(700, scroll.ClientSize.Width - 17); };
            layout.Width = Math.Max(700, scroll.ClientSize.Width - 17);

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
            listCard.Margin = new Padding(0, 0, 0, 12);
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
            layout.Controls.Add(BuildPermissions(), 0, 4);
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
            PictureBox image = new PictureBox { Image = Ui.Icon(icon, "blue"), SizeMode = PictureBoxSizeMode.Zoom,
                Size = new Size(24, 24), Location = new Point(15, 14) };
            card.Controls.Add(image);
            value.Location = new Point(16, 41);
            value.ForeColor = Ui.Ink;
            card.Controls.Add(value);
            Label label = Ui.Label(caption, 9, false);
            label.Location = new Point(57, 56);
            label.ForeColor = Ui.Muted;
            card.Controls.Add(label);
            stats.Controls.Add(card, index, 0);
        }

        private Panel BuildPermissions()
        {
            Panel panel = Ui.Card();
            panel.Dock = DockStyle.Fill;
            panel.Margin = new Padding(0);
            PictureBox icon = new PictureBox { Image = Ui.Icon("shield-check", "blue"), SizeMode = PictureBoxSizeMode.Zoom,
                Size = new Size(22, 22), Location = new Point(17, 12) };
            panel.Controls.Add(icon);
            Label title = Ui.Label("Role Permissions", 12, true);
            title.Location = new Point(48, 12);
            panel.Controls.Add(title);

            TableLayoutPanel matrix = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 4, RowCount = 5,
                Height = 155, Padding = new Padding(0), Margin = Padding.Empty, BackColor = Color.White };
            matrix.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
            matrix.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 18));
            matrix.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 18));
            matrix.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 18));
            for (int row = 0; row < 5; row++) matrix.RowStyles.Add(new RowStyle(SizeType.Percent, 20));
            string[,] rows = {
                { "Permission", "Admin", "Scheduler", "Viewer" },
                { "View schedule", "yes", "yes", "yes" },
                { "Edit schedule", "yes", "yes", "no" },
                { "Manage channels", "yes", "no", "no" },
                { "Manage users", "yes", "no", "no" }
            };
            for (int rowIndex = 0; rowIndex < 5; rowIndex++)
            {
                for (int columnIndex = 0; columnIndex < 4; columnIndex++)
                {
                    string cellText = rows[rowIndex, columnIndex];
                    if (rowIndex > 0 && columnIndex > 0)
                    {
                        if (cellText == "yes")
                        {
                            cellText = "✓";
                        }
                        else
                        {
                            cellText = "–";
                        }
                    }

                    Label permissionLabel = Ui.Label(cellText, 9, rowIndex == 0);
                    permissionLabel.AutoSize = false;
                    permissionLabel.Dock = DockStyle.Fill;
                    permissionLabel.TextAlign = ContentAlignment.MiddleCenter;
                    permissionLabel.Padding = new Padding(0);
                    if (columnIndex == 0)
                    {
                        permissionLabel.TextAlign = ContentAlignment.MiddleLeft;
                        permissionLabel.Padding = new Padding(16, 0, 0, 0);
                    }

                    if (rowIndex == 0)
                    {
                        permissionLabel.BackColor = Ui.PaleBlue;
                    }
                    else if (rowIndex % 2 == 0)
                    {
                        permissionLabel.BackColor = Ui.Background;
                    }
                    else
                    {
                        permissionLabel.BackColor = Color.White;
                    }

                    if (rowIndex > 0 && columnIndex > 0)
                    {
                        if (rows[rowIndex, columnIndex] == "yes")
                        {
                            permissionLabel.ForeColor = Ui.Green;
                        }
                        else
                        {
                            permissionLabel.ForeColor = Ui.Muted;
                        }
                    }

                    matrix.Controls.Add(permissionLabel, columnIndex, rowIndex);
                }
            }
            // Dock.Top positioning is applied after the fixed heading.
            matrix.Location = new Point(15, 49);
            matrix.Dock = DockStyle.None;
            matrix.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            matrix.Left = 15;
            matrix.Top = 49;
            panel.Controls.Add(matrix);
            panel.Resize += delegate { matrix.Width = Math.Max(560, panel.ClientSize.Width - 30); };
            matrix.Width = 760;
            Label note = Ui.Label("These rules are enforced by the Permissions class for every signed-in user.", 8, false);
            note.ForeColor = Ui.Muted;
            note.Location = new Point(17, 212);
            panel.Controls.Add(note);
            return panel;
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

        private async Task LoadUsersAsync()
        {
            try
            {
                Permissions.Require(Permissions.CanManageUsers(session));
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
                await userService.AddAsync(username, password, role);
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
                    // Your own row shows "Locked", so clicking it does nothing
                    if (account.UserId == SignedInUserId) return;
                    if (account.Active)
                    {
                        if (!Feedback.Confirm(this, "Disable user?", "Disable account '" + account.Username + "'?",
                            "Disable", true, "user-x")) return;
                        await userService.SetActiveAsync(SignedInUserId, account.UserId, false);
                        Feedback.Success("User disabled. They can no longer sign in.");
                    }
                    else
                    {
                        if (!Feedback.Confirm(this, "Enable user?", "Enable account '" + account.Username + "'?",
                            "Enable", false)) return;
                        await userService.SetActiveAsync(SignedInUserId, account.UserId, true);
                        Feedback.Success("User enabled.");
                    }
                    await LoadUsersAsync();
                }
                else if (action == "Delete")
                {
                    // Your own row shows "Locked", so clicking it does nothing
                    if (account.UserId == SignedInUserId) return;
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
            StartPosition = FormStartPosition.CenterParent;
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
            username.MaxLength = 50;
            Ui.FieldLabel(card, "Role", 111);
            Ui.Field(card, role, 130);

            int buttonTop;
            if (creating)
            {
                Ui.FieldLabel(card, "Password (" + PasswordValidator.MinimumPasswordLength + " or more characters)", 165);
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
            if (string.IsNullOrWhiteSpace(username.Text))
            {
                MessageBox.Show("Enter a username.", "Validation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
                    MessageBox.Show(ex.Message, "Validation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }
            if (creating && password.Text != confirmPassword.Text)
            {
                MessageBox.Show("The passwords do not match.",
                    "Validation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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