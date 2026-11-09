using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using TvProgrammeSchedule.Core;
using TvProgrammeSchedule.Core.Data;
using TvProgrammeSchedule.Core.Models;

namespace TvProgrammeSchedule.WinForms.Forms
{
    // Task 22: Admin-only accounts page. The data service checks permissions as well.
    public partial class AdminManagementForm : Form
    {
        private readonly SessionContext user;
        private readonly IChannelGuruData data;
        private readonly DataGridView grid = Ui.Grid();
        private readonly TextBox search = Ui.TextBox("Search by name, username or email...");
        private readonly ComboBox roleFilter = Ui.Combo("All Roles", "Admin", "Scheduler", "Viewer");
        private readonly ComboBox statusFilter = Ui.Combo("All Statuses", "Active", "Disabled");
        private readonly Label totalCount = Ui.Label("0", 20, true);
        private readonly Label activeCount = Ui.Label("0", 20, true);
        private readonly Label disabledCount = Ui.Label("0", 20, true);
        private readonly Label emptyMessage = Ui.Label("No users match your search or filters.", 10, false);
        private readonly Panel scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        private readonly TableLayoutPanel layout = new TableLayoutPanel();

        public AdminManagementForm(SessionContext currentUser, IChannelGuruData repository)
        {
            InitializeComponent();
            Permissions.Require(Permissions.CanManageUsers(currentUser));
            user = currentUser;
            data = repository;
            BackColor = Ui.Background;
            Dock = DockStyle.Fill;
            Controls.Add(scroll);
            BuildPage();
            search.TextChanged += delegate { RefreshGrid(); };
            roleFilter.SelectedIndexChanged += delegate { RefreshGrid(); };
            statusFilter.SelectedIndexChanged += delegate { RefreshGrid(); };
            RefreshGrid();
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
            Label description = Ui.Label("Manage users, roles and account access", 9, false);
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
            Ui.AddTextColumn(grid, "Name", "Name", 18);
            Ui.AddTextColumn(grid, "Username", "Username", 17);
            Ui.AddTextColumn(grid, "Email", "Email", 23);
            Ui.AddTextColumn(grid, "Role", "Role", 11);
            Ui.AddTextColumn(grid, "Status", "Status", 12);
            Ui.AddTextColumn(grid, "Login", "Last login", 10);
            Ui.AddActionColumn(grid, "Edit", "Edit");
            Ui.AddActionColumn(grid, "Account", "Disable");
            grid.CellClick += GridAction;
            grid.CellPainting += PaintSpecialCell;
            grid.CellToolTipTextNeeded += (sender, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && grid.Columns[e.ColumnIndex].Name == "Account")
                    e.ToolTipText = "Enable or disable this user account";
            };
            layout.Controls.Add(listCard, 0, 3);
            layout.Controls.Add(BuildPermissions(), 0, 4);
        }

        private void AddStat(TableLayoutPanel stats, int index, string caption, string icon, Label value)
        {
            Panel card = Ui.Card();
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(index == 0 ? 0 : 6, 0, index == 2 ? 0 : 6, 10);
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
            for (int r = 0; r < 5; r++)
                for (int c = 0; c < 4; c++)
                {
                    Label label = Ui.Label(r == 0 || c == 0 ? rows[r, c] : rows[r, c] == "yes" ? "✓" : "–", 9, r == 0);
                    label.AutoSize = false;
                    label.Dock = DockStyle.Fill;
                    label.TextAlign = c == 0 ? ContentAlignment.MiddleLeft : ContentAlignment.MiddleCenter;
                    label.Padding = new Padding(c == 0 ? 16 : 0, 0, 0, 0);
                    label.BackColor = r == 0 ? Ui.PaleBlue : r % 2 == 0 ? Ui.Background : Color.White;
                    if (r > 0 && c > 0) label.ForeColor = rows[r, c] == "yes" ? Ui.Green : Ui.Muted;
                    matrix.Controls.Add(label, c, r);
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
            Label note = Ui.Label("Access checks are also enforced by the data service, not only hidden in the interface.", 8, false);
            note.ForeColor = Ui.Muted;
            note.Location = new Point(17, 212);
            panel.Controls.Add(note);
            return panel;
        }

        private void RefreshGrid()
        {
            try
            {
                List<User> all = data.GetUsers(user);
                totalCount.Text = all.Count.ToString();
                activeCount.Text = all.Count(x => x.Active).ToString();
                disabledCount.Text = all.Count(x => !x.Active).ToString();
                string query = search.Text.Trim();
                IEnumerable<User> selected = all.Where(a =>
                    (query.Length == 0 || a.DisplayName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                     a.Username.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                     a.Email.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) &&
                    (roleFilter.Text == "All Roles" || a.Role.ToString() == roleFilter.Text) &&
                    (statusFilter.Text == "All Statuses" || (a.Active ? "Active" : "Disabled") == statusFilter.Text));
                grid.Rows.Clear();
                foreach (User a in selected.OrderBy(a => a.DisplayName))
                {
                    int n = grid.Rows.Add(a.DisplayName, a.Username, a.Email, a.Role.ToString(),
                        a.Active ? "Active" : "Disabled", a.LastLogin);
                    grid.Rows[n].Tag = a;
                }
                emptyMessage.Visible = grid.Rows.Count == 0;
            }
            catch (Exception error) { Feedback.Error(error); }
        }

        private void PaintSpecialCell(object sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            string column = grid.Columns[e.ColumnIndex].Name;
            if (column != "Status" && column != "Edit" && column != "Account") return;
            User account = grid.Rows[e.RowIndex].Tag as User;
            if (account == null) return;
            e.PaintBackground(e.CellBounds, true);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            string text;
            Color fill;
            Color foreground;
            string glyph = null;
            if (column == "Status")
            {
                text = account.Active ? "●  Active" : "●  Disabled";
                fill = account.Active ? Ui.LightGreen : Ui.LightRed;
                foreground = account.Active ? Ui.Green : Ui.Red;
            }
            else
            {
                bool currentAdmin = String.Equals(account.Username, user.Username, StringComparison.OrdinalIgnoreCase);
                text = column == "Edit" ? "Edit" : currentAdmin ? "Locked" : account.Active ? "Disable" : "Enable";
                glyph = column == "Edit" ? "edit" : currentAdmin ? "shield-check" : account.Active ? "user-x" : "user-check";
                fill = column == "Edit" ? Ui.RowHover : currentAdmin ? Ui.Background : account.Active ? ColorTranslator.FromHtml("#FFF1F2") : Ui.LightGreen;
                foreground = column == "Edit" ? Ui.Blue : currentAdmin ? Ui.Muted : account.Active ? Ui.Red : Ui.Green;
            }
            int w = column == "Status" ? Math.Min(e.CellBounds.Width - 8, 90) : Math.Min(e.CellBounds.Width - 8, 90);
            Rectangle rect = new Rectangle(e.CellBounds.X + (e.CellBounds.Width - w) / 2,
                e.CellBounds.Y + 10, w, e.CellBounds.Height - 20);
            if (rect.Width < 10 || rect.Height < 5) { e.Handled = true; return; }
            using (SolidBrush brush = new SolidBrush(fill))
            using (GraphicsPath path = Ui.RoundedPath(rect, 7))
                e.Graphics.FillPath(brush, path);
            if (glyph != null)
            {
                Image icon = Ui.Icon(glyph, column == "Edit" ? "blue" : glyph == "shield-check" ? "muted" : account.Active ? "red" : "green");
                if (icon != null) e.Graphics.DrawImage(icon, rect.X + 6, rect.Y + 5, 15, 15);
            }
            using (Font font = new Font("Segoe UI", 8, FontStyle.Bold))
            using (SolidBrush pen = new SolidBrush(foreground))
            using (StringFormat sf = new StringFormat { Alignment = glyph == null ? StringAlignment.Center : StringAlignment.Far,
                LineAlignment = StringAlignment.Center })
            {
                RectangleF target = new RectangleF(rect.X + (glyph == null ? 0 : 19), rect.Y,
                    rect.Width - (glyph == null ? 0 : 25), rect.Height);
                e.Graphics.DrawString(text, font, pen, target, sf);
            }
            e.Handled = true;
        }

        private void AddUser()
        {
            try
            {
                Permissions.Require(Permissions.CanManageUsers(user));
                using (UserEditorDialog dialog = new UserEditorDialog(null))
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    data.CreateAccount(user, dialog.ResultAccount, dialog.NewPassword);
                }
                RefreshGrid();
                Feedback.Success("User account created successfully.");
            }
            catch (Exception error) { Feedback.Error(error); }
        }

        private void GridAction(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            User account = grid.Rows[e.RowIndex].Tag as User;
            if (account == null) return;
            string action = grid.Columns[e.ColumnIndex].Name;
            try
            {
                Permissions.Require(Permissions.CanManageUsers(user));
                if (action == "Edit")
                {
                    using (UserEditorDialog dialog = new UserEditorDialog(account))
                    {
                        if (dialog.ShowDialog(this) != DialogResult.OK) return;
                        data.UpdateAccount(user, dialog.ResultAccount);
                    }
                    RefreshGrid();
                    Feedback.Success("User account updated.");
                }
                else if (action == "Account")
                {
                    if (account.Active)
                    {
                        if (String.Equals(account.Username, user.Username, StringComparison.OrdinalIgnoreCase))
                            throw new ArgumentException("You cannot disable your own account.");
                        if (!Feedback.Confirm(FindForm(), "Disable user?", "Disable account '" + account.Username + "'?",
                            "Disable", true)) return;
                        data.DisableAccount(user, account.Id);
                        Feedback.Success("User account disabled.");
                    }
                    else
                    {
                        if (!Feedback.Confirm(FindForm(), "Enable user?", "Enable account '" + account.Username + "'?",
                            "Enable", false)) return;
                        data.EnableAccount(user, account.Id);
                        Feedback.Success("User account enabled.");
                    }
                    RefreshGrid();
                }
            }
            catch (Exception error) { Feedback.Error(error); }
        }
    }


    // Simple add/edit form used by Task 22. No password stored inside this dialog.
    public class UserEditorDialog : Form
    {
        private readonly TextBox username = Ui.TextBox("Username");
        private readonly TextBox fullName = Ui.TextBox("Full name");
        private readonly TextBox email = Ui.TextBox("Email");
        private readonly TextBox password = Ui.TextBox("Password");
        private readonly ComboBox role = Ui.Combo("Admin", "Scheduler", "Viewer");
        private readonly bool creating;
        private readonly User original;

        public User ResultAccount { get; private set; }
        public string NewPassword { get { return password.Text; } }

        public UserEditorDialog(User existing)
        {
            creating = existing == null;
            original = existing;
            Text = creating ? "ChannelGuru - Add User" : "ChannelGuru - Edit User";
            BackColor = Ui.Background;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(410, creating ? 400 : 340);
            Font = new Font("Segoe UI", 9);

            Panel card = Ui.Card();
            card.Location = new Point(15, 15);
            card.Size = new Size(380, creating ? 370 : 310);
            Controls.Add(card);

            Label header = Ui.Label(creating ? "Create user account" : "Edit user account", 14, true);
            header.Location = new Point(15, 10);
            card.Controls.Add(header);
            Ui.FieldLabel(card, "Username", 57);
            Ui.Field(card, username, 76);
            Ui.FieldLabel(card, "Full name", 111);
            Ui.Field(card, fullName, 130);
            Ui.FieldLabel(card, "Email", 165);
            Ui.Field(card, email, 184);
            Ui.FieldLabel(card, "Role", 219);
            Ui.Field(card, role, 238);

            int buttonTop;
            if (creating)
            {
                Ui.FieldLabel(card, "New password (at least 8 characters)", 273);
                Ui.Field(card, password, 292);
                password.UseSystemPasswordChar = true;
                buttonTop = 327;
            }
            else
            {
                username.Text = existing.Username;
                fullName.Text = existing.DisplayName;
                email.Text = existing.Email;
                role.SelectedItem = existing.Role.ToString();
                buttonTop = 274;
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

        private void Save(object sender, EventArgs e)
        {
            if (String.IsNullOrWhiteSpace(username.Text) || String.IsNullOrWhiteSpace(fullName.Text) ||
                String.IsNullOrWhiteSpace(email.Text) || !email.Text.Contains("@"))
            {
                MessageBox.Show("Complete the username, full name and valid email fields.",
                    "Validation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (creating && password.Text.Length < 8)
            {
                MessageBox.Show("Enter a password with at least 8 characters.",
                    "Validation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            ResultAccount = new User
            {
                Id = creating ? 0 : original.Id,
                Username = username.Text.Trim(),
                DisplayName = fullName.Text.Trim(),
                Email = email.Text.Trim(),
                Role = (UserRole)role.SelectedIndex,
                Active = creating || original.Active,
                LastLogin = creating ? "Never" : original.LastLogin
            };
            DialogResult = DialogResult.OK;
            Close();
        }
    }

}
