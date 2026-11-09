using System;
using System.Drawing;
using System.Windows.Forms;
using TvProgrammeSchedule.Core;
using TvProgrammeSchedule.Core.Data;
using TvProgrammeSchedule.WinForms.Forms;

namespace TvProgrammeSchedule.WinForms.Forms
{
    // UI testing ONLY. Your teammate's real login replaces this form on merge.
    // Choosing a role here is NOT authentication.
    public partial class LoginForm : Form
    {
        private readonly ComboBox roleChoice;
        private readonly IChannelGuruData data = new DemoDataStore();

        public LoginForm()
        {
            InitializeComponent();
            Text = "ChannelGuru - UI Preview (not a login)";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(900, 575);
            MinimumSize = new Size(900, 575);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            BackColor = Ui.Background;
            Font = new Font("Segoe UI", 10);
            AutoScaleMode = AutoScaleMode.Dpi;

            TableLayoutPanel columns = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 350));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            columns.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(columns);

            Panel dark = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Navy, Margin = Padding.Empty };
            columns.Controls.Add(dark, 0, 0);
            PictureBox logo = new PictureBox { Image = Ui.SmallIcon("tv", "white", 36), BackColor = Ui.Blue,
                Location = new Point(44, 166), Size = new Size(65, 65), SizeMode = PictureBoxSizeMode.CenterImage };
            Ui.RoundCorners(logo, 13);
            dark.Controls.Add(logo);
            Label brand = Ui.Label("ChannelGuru", 26, true);
            brand.ForeColor = Color.White;
            brand.Location = new Point(44, 251);
            dark.Controls.Add(brand);
            Label tagline = Ui.Label("Plan, explore and manage\nyour TV schedule.", 12, false);
            tagline.ForeColor = Color.FromArgb(192, 207, 228);
            tagline.Location = new Point(44, 316);
            dark.Controls.Add(tagline);

            Panel right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(34) };
            columns.Controls.Add(right, 1, 0);
            Label section = Ui.Label("CHANNELGURU  /  DEVELOPMENT", 8, true);
            section.ForeColor = Ui.Muted;
            section.Location = new Point(30, 73);
            right.Controls.Add(section);
            Label title = Ui.Label("UI Preview", 23, true);
            title.Location = new Point(30, 113);
            right.Controls.Add(title);
            Label description = Ui.Label("Explore your WinForms pages before connecting\nthe team's real login and database.", 10, false);
            description.ForeColor = Ui.Muted;
            description.Location = new Point(30, 166);
            right.Controls.Add(description);
            Label roleLabel = Ui.Label("Choose a test role", 10, true);
            roleLabel.Location = new Point(30, 253);
            right.Controls.Add(roleLabel);
            roleChoice = Ui.Combo("Admin", "Scheduler", "Viewer");
            roleChoice.Location = new Point(30, 286);
            roleChoice.Width = 451;
            right.Controls.Add(roleChoice);
            Button open = Ui.IconButton("Open ChannelGuru Preview", "arrow-right", true, "white");
            open.Location = new Point(30, 354);
            open.Size = new Size(451, 45);
            open.Click += OpenPreview;
            right.Controls.Add(open);
            Label note = Ui.Label("Preview role selection is not real authentication.\nAll demo changes reset when the application closes.", 9, false);
            note.ForeColor = Ui.Muted;
            note.Location = new Point(30, 428);
            right.Controls.Add(note);
        }

        private void OpenPreview(object sender, EventArgs e)
        {
            UserRole role = (UserRole)roleChoice.SelectedIndex;
            string username = role == UserRole.Admin ? "demo.admin" :
                role == UserRole.Scheduler ? "jordan.davies" : "demo.viewer";
            string display = role == UserRole.Admin ? "ChannelGuru Admin" :
                role == UserRole.Scheduler ? "Jordan Davies" : "Demo Viewer";
            SessionContext session = new SessionContext(username, display, role);
            Hide();
            using (DashboardForm dashboard = new DashboardForm(session, data))
                dashboard.ShowDialog(this);
            // Real login will show the teammate's LoginForm here instead.
            Show();
        }
    }
}
