using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using TvProgrammeSchedule.Core.Preview;
using TvProgrammeSchedule.Core.Preview.Data;
using TvProgrammeSchedule.Core.Preview.Models;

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
            Text = "Preview records: changes are temporary and not saved to SQL.";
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
            Label description = Ui.Label("PREVIEW ACCOUNTS ONLY — changes do not affect SQL sign-in", 9, false);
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
            Label title = Ui.Label("Preview Role Permissions", 12, true);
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
            Label note = Ui.Label("Preview permissions mirror role rules. This page does not update SQL user accounts.", 8, false);
            note.ForeColor = Ui.Muted;
            note.Location = new Point(17, 212);
            panel.Controls.Add(note);
            return panel;
        }

        private static string GetUserStatus(User account)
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
                    (statusFilter.Text == "All Statuses" || GetUserStatus(a) == statusFilter.Text));
                grid.Rows.Clear();
                foreach (User a in selected.OrderBy(a => a.DisplayName))
                {
                    int n = grid.Rows.Add(a.DisplayName, a.Username, a.Email, a.Role.ToString(),
                        GetUserStatus(a), a.LastLogin);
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
            else
            {
                bool editingOwnAccount = string.Equals(
                    account.Username, user.Username, StringComparison.OrdinalIgnoreCase);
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
                else if (account.Active)
                {
                    iconColour = "red";
                }
                Image icon = Ui.Icon(glyph, iconColour);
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
                Feedback.Success("Preview user created (not saved to SQL).");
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
                    Feedback.Success("Preview user updated (not saved to SQL).");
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
                        Feedback.Success("Preview user disabled for this session.");
                    }
                    else
                    {
                        if (!Feedback.Confirm(FindForm(), "Enable user?", "Enable account '" + account.Username + "'?",
                            "Enable", false)) return;
                        data.EnableAccount(user, account.Id);
                        Feedback.Success("Preview user enabled for this session.");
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
            if (creating)
            {
                Text = "ChannelGuru - Add Preview User";
            }
            else
            {
                Text = "ChannelGuru - Edit Preview User";
            }
            BackColor = Ui.Background;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            int dialogHeight = 340;
            int cardHeight = 310;
            string headerText = "Edit preview user";
            if (creating)
            {
                dialogHeight = 400;
                cardHeight = 370;
                headerText = "Create preview user";
            }
            ClientSize = new Size(410, dialogHeight);
            Font = new Font("Segoe UI", 9);

            Panel card = Ui.Card();
            card.Location = new Point(15, 15);
            card.Size = new Size(380, cardHeight);
            Controls.Add(card);

            Label header = Ui.Label(headerText, 14, true);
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
                Ui.FieldLabel(card, "Practice password (8+ characters; preview only)", 273);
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
                String.IsNullOrWhiteSpace(email.Text) ||
                !System.Net.Mail.MailAddress.TryCreate(email.Text.Trim(), out var address) ||
                !string.Equals(address.Address, email.Text.Trim(), StringComparison.OrdinalIgnoreCase))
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
            int accountId = 0;
            string lastLogin = "Never";
            bool active = true;
            if (!creating)
            {
                accountId = original.Id;
                lastLogin = original.LastLogin;
                active = original.Active;
            }

            ResultAccount = new User
            {
                Id = accountId,
                Username = username.Text.Trim(),
                DisplayName = fullName.Text.Trim(),
                Email = email.Text.Trim(),
                Role = (UserRole)role.SelectedIndex,
                Active = active,
                LastLogin = lastLogin
            };
            DialogResult = DialogResult.OK;
            Close();
        }
    }

}
