using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.WinForms.Forms
{
    // Entry page after login (Task 17). The broadcast schedule remains a separate page (Task 18).
    public class WelcomePage : Form
    {
        private static readonly Color NavyRaised = Color.FromArgb(24, 48, 81);
        private static readonly Color NavyText = Color.FromArgb(163, 185, 215);
        private readonly Panel onAir = new Panel();
        private readonly Label onAirTime = Ui.Label("", 9, false);
        private readonly TableLayoutPanel nowTiles = new TableLayoutPanel();
        private readonly Label nowEmpty = Ui.Label("Loading today's schedule...", 10, false);
        private readonly Label onAirSummary = Ui.Label("", 9, false);
        private readonly DayStrip dayStrip = new DayStrip();
        private readonly ToolTip hints = new ToolTip();
        private readonly DbContextOptions<TvScheduleContext> options;
        private bool loadingOnAir;

        public WelcomePage(AuthenticationService authentication, Action openSchedule, string displayName,
            DbContextOptions<TvScheduleContext> options)
        {
            Permissions.Require(Permissions.CanView(authentication));
            this.options = options;
            Disposed += delegate { hints.Dispose(); };
            var user = authentication.CurrentUser!;
            BackColor = Ui.Background;
            AutoScroll = true;
            TableLayoutPanel layout = new TableLayoutPanel
            {
                Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1, RowCount = 4, Padding = new Padding(26, 10, 26, 12)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            // Sized to fit the page area of a maximised 1280x720 (150%) screen without scrolling.
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 200));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 200));
            Controls.Add(layout);
            Resize += delegate { layout.Width = Math.Max(650, ClientSize.Width - 18); };
            layout.Width = Math.Max(650, ClientSize.Width - 18);

            Panel heading = new Panel { Dock = DockStyle.Fill };
            Label title = Ui.Label(Greeting() + ", " + displayName, 22, true);
            title.Font = Ui.DisplayFont(22);
            title.Location = new Point(-2, 4);
            heading.Controls.Add(title);
            Label intro = Ui.Label("Here's what's broadcasting on your channels and what your account can do.", 10, false);
            intro.ForeColor = Ui.Muted;
            intro.Location = new Point(0, 46);
            heading.Controls.Add(intro);
            Label today = Ui.Label(DateTime.Now.ToString("dddd d MMMM yyyy"), 10, true);
            today.ForeColor = Ui.Muted;
            today.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            heading.Controls.Add(today);
            heading.Resize += delegate { today.Location = new Point(heading.ClientSize.Width - today.Width - 2, 14); };
            layout.Controls.Add(heading, 0, 0);

            layout.Controls.Add(BuildOnAir(openSchedule), 0, 1);
            Load += async delegate { await LoadOnAirAsync(); };

            Label section = Ui.Label("Your access", 12, true);
            section.Dock = DockStyle.Fill;
            section.TextAlign = ContentAlignment.MiddleLeft;
            section.AutoSize = false;
            layout.Controls.Add(section, 0, 2);

            // Each row reads the same Permissions checks the pages use, so Home never disagrees with them.
            (string Text, bool Allowed)[] rules =
            {
                ("View schedule, programmes & channels", Permissions.CanView(authentication)),
                ("Edit the TV schedule", Permissions.CanManageSchedule(authentication)),
                ("Manage programmes, genres & series", Permissions.CanManageProgrammes(authentication)),
                ("Manage channels", Permissions.CanManageChannels(authentication)),
                ("Manage user accounts", Permissions.CanManageUsers(authentication)),
                ("Update your own profile", Permissions.CanView(authentication))
            };
            int granted = 0;
            foreach (var rule in rules) if (rule.Allowed) granted++;

            TableLayoutPanel columns = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68));
            columns.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Panel roleCard = Ui.Card();
            roleCard.Dock = DockStyle.Fill;
            roleCard.Margin = new Padding(0, 0, 10, 0);
            Label roleTitle = Ui.Label("Assigned role", 9, true);
            roleTitle.ForeColor = Ui.Muted;
            roleTitle.Location = new Point(17, 14);
            roleCard.Controls.Add(roleTitle);
            string roleDescription = user.Role.ToString();
            if (user.Role == UserRole.Admin)
            {
                roleDescription = "Administrator";
            }
            Label roleValue = Ui.Label(roleDescription, 19, true);
            roleValue.ForeColor = Ui.Blue;
            roleValue.Location = new Point(17, 36);
            roleCard.Controls.Add(roleValue);
            Label summary = Ui.Label(granted + " of " + rules.Length + " permissions granted", 9, true);
            summary.ForeColor = Ui.Ink;
            summary.Location = new Point(17, 82);
            roleCard.Controls.Add(summary);
            ProgressMeter meter = new ProgressMeter((float)granted / rules.Length, Ui.Border, Ui.Blue) {
                Location = new Point(19, 106), Size = new Size(200, 8),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            roleCard.Controls.Add(meter);
            roleCard.Resize += delegate { meter.Width = Math.Max(80, roleCard.ClientSize.Width - 38); };
            Label roleHelp = Ui.Label("Your access is determined by your authenticated account, not by the interface.", 9, false);
            roleHelp.ForeColor = Ui.Muted;
            roleHelp.Location = new Point(17, 124);
            roleHelp.MaximumSize = new Size(270, 0);
            roleCard.Controls.Add(roleHelp);
            columns.Controls.Add(roleCard, 0, 0);

            Panel permissions = Ui.Card();
            permissions.Dock = DockStyle.Fill;
            permissions.Margin = new Padding(10, 0, 0, 0);
            PictureBox shield = new PictureBox { Image = Ui.SmallIcon("shield-check", "blue", 20), SizeMode = PictureBoxSizeMode.CenterImage,
                Size = new Size(22, 22), Location = new Point(17, 14) };
            permissions.Controls.Add(shield);
            Label allowedTitle = Ui.Label("What your role can do", 12, true);
            allowedTitle.Location = new Point(44, 11);
            permissions.Controls.Add(allowedTitle);
            Label legend = Ui.Label("Green = permitted   ·   Grey = not permitted", 8, false);
            legend.ForeColor = Ui.Muted;
            legend.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            permissions.Controls.Add(legend);

            TableLayoutPanel grid = new TableLayoutPanel { ColumnCount = 2, RowCount = 3, Location = new Point(14, 46),
                Height = 138, Margin = Padding.Empty, BackColor = Color.White,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            for (int row = 0; row < 3; row++) grid.RowStyles.Add(new RowStyle(SizeType.Percent, 33.33f));
            for (int i = 0; i < rules.Length; i++)
                grid.Controls.Add(PermissionChip(rules[i].Text, rules[i].Allowed), i % 2, i / 2);
            permissions.Controls.Add(grid);
            permissions.Resize += delegate
            {
                grid.Width = Math.Max(300, permissions.ClientSize.Width - 28);
                legend.Location = new Point(permissions.ClientSize.Width - legend.Width - 18, 17);
            };
            columns.Controls.Add(permissions, 1, 0);
            layout.Controls.Add(columns, 0, 3);
        }

        private static string Greeting()
        {
            int hour = DateTime.Now.Hour;
            if (hour < 12) return "Good morning";
            if (hour < 18) return "Good afternoon";
            return "Good evening";
        }

        private Control PermissionChip(string text, bool allowed)
        {
            Panel chip = new Panel { Dock = DockStyle.Fill, Margin = new Padding(3), BackColor = allowed ? Ui.LightGreen : Ui.Background };
            Ui.RoundCorners(chip, 8);
            PictureBox mark = new PictureBox
            {
                Image = allowed ? Ui.SmallIcon("check", "green", 16) : Ui.SmallIcon("lock", "muted", 15),
                SizeMode = PictureBoxSizeMode.CenterImage, Size = new Size(20, 20),
                Anchor = AnchorStyles.Left, BackColor = Color.Transparent
            };
            Label caption = Ui.Label(text, 9, allowed);
            caption.ForeColor = allowed ? Ui.Green : Ui.Muted;
            caption.Anchor = AnchorStyles.Left;
            chip.Controls.Add(mark);
            chip.Controls.Add(caption);
            chip.Resize += delegate
            {
                mark.Location = new Point(10, (chip.Height - mark.Height) / 2);
                caption.Location = new Point(36, (chip.Height - caption.Height) / 2);
            };
            hints.SetToolTip(caption, allowed ? "Your role allows this." : "Your role does not allow this.");
            return chip;
        }

        // Navy "on air" band: the sidebar colour carried into the page, like a TV guide's now-showing strip.
        // Rows: header (live dot, clock, today's totals), up to three programme tiles, then a 24-hour strip of the day.
        private Control BuildOnAir(Action openSchedule)
        {
            onAir.Dock = DockStyle.Fill;
            onAir.Margin = new Padding(0, 0, 0, 14);
            onAir.BackColor = Ui.Navy;
            Ui.RoundCorners(onAir, 12);

            Panel liveDot = new Panel { BackColor = Ui.Red, Size = new Size(10, 10), Location = new Point(24, 23) };
            Ui.RoundCorners(liveDot, 5);
            onAir.Controls.Add(liveDot);
            Label heading = Ui.Label("On air now", 13, true);
            heading.ForeColor = Color.White;
            heading.Location = new Point(40, 13);
            onAir.Controls.Add(heading);
            onAirTime.Font = Ui.SharedFont("Segoe UI", 10, FontStyle.Bold);
            onAirTime.ForeColor = Color.White;
            onAirTime.Location = new Point(160, 18);
            onAir.Controls.Add(onAirTime);
            onAirSummary.ForeColor = NavyText;
            onAirSummary.Location = new Point(212, 19);
            onAir.Controls.Add(onAirSummary);

            Button go = Ui.IconButton("Open TV Schedule", "arrow-right", true, "white");
            go.Size = new Size(190, 36);
            go.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            go.Click += delegate { openSchedule(); };
            onAir.Controls.Add(go);

            // Added first so it sits above the tile row (WinForms puts earlier-added controls in front).
            nowEmpty.ForeColor = NavyText;
            nowEmpty.Location = new Point(24, 80);
            nowEmpty.MaximumSize = new Size(760, 0);
            onAir.Controls.Add(nowEmpty);

            nowTiles.ColumnCount = 3;
            nowTiles.RowCount = 1;
            nowTiles.Location = new Point(16, 56);
            nowTiles.Height = 82;
            nowTiles.BackColor = Ui.Navy;
            nowTiles.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            for (int i = 0; i < 3; i++) nowTiles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
            nowTiles.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            onAir.Controls.Add(nowTiles);

            dayStrip.Location = new Point(20, 148);
            dayStrip.Height = 30;
            dayStrip.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            onAir.Controls.Add(dayStrip);

            onAir.Resize += delegate
            {
                go.Location = new Point(onAir.ClientSize.Width - go.Width - 18, 12);
                nowTiles.Width = Math.Max(300, onAir.ClientSize.Width - 20);
                dayStrip.Width = Math.Max(300, onAir.ClientSize.Width - 40);
            };
            System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 30000 };
            // Reload the tiles too, so "min left" and Live/Next stay in step with the clock
            clock.Tick += async delegate { onAirTime.Text = DateTime.Now.ToString("HH:mm"); dayStrip.Invalidate(); await LoadOnAirAsync(); };
            onAirTime.Text = DateTime.Now.ToString("HH:mm");
            clock.Start();
            Disposed += delegate { clock.Dispose(); };
            return onAir;
        }

        private async System.Threading.Tasks.Task LoadOnAirAsync()
        {
            if (loadingOnAir) return;
            loadingOnAir = true;
            try
            {
                // Includes broadcasts that started yesterday and run past midnight into today
                List<Schedule> todays = await new ScheduleService(options).GetByDateAsync(DateTime.Today);
                if (IsDisposed) return;
                while (nowTiles.Controls.Count > 0) nowTiles.Controls[0].Dispose();
                nowTiles.Visible = true;
                nowEmpty.Visible = true;
                DateTime now = DateTime.Now;
                int channels = todays.Select(s => s.ChannelId).Distinct().Count();
                onAirSummary.Text = todays.Count == 0 ? "No broadcasts today"
                    : todays.Count + (todays.Count == 1 ? " broadcast" : " broadcasts") + " today on " +
                      channels + (channels == 1 ? " channel" : " channels");
                dayStrip.SetSlots(todays.Select(s => (s.StartsAt - DateTime.Today, s.EndsAt - DateTime.Today)));

                List<Schedule> live = todays.Where(s => s.StartsAt <= now && now < s.EndsAt).Take(3).ToList();
                // Fill any spare tiles with what starts next, so the band reads like a guide rather than an empty box.
                List<Schedule> upcoming = todays.Where(s => s.StartsAt > now).Take(3 - live.Count).ToList();
                int column = 0;
                foreach (Schedule s in live) nowTiles.Controls.Add(NowTile(s, now, true), column++, 0);
                foreach (Schedule s in upcoming) nowTiles.Controls.Add(NowTile(s, now, false), column++, 0);
                if (column > 0)
                {
                    nowEmpty.Visible = false;
                    return;
                }
                nowTiles.Visible = false;
                nowEmpty.Text = todays.Count == 0
                    ? "No broadcasts are scheduled for today. Add one from the TV Schedule page."
                    : "Today's broadcasts have finished. Open the TV Schedule to plan tomorrow.";
            }
            catch (Exception)
            {
                nowTiles.Visible = false;
                nowEmpty.Text = "Today's schedule couldn't be loaded. Open the TV Schedule page to try again.";
            }
            finally { loadingOnAir = false; }
        }

        private static Control NowTile(Schedule s, DateTime now, bool live)
        {
            Panel tile = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 10, 0), BackColor = NavyRaised };
            Ui.RoundCorners(tile, 10);
            Label channel = Ui.Label((s.Channel?.ChannelNum.ToString() ?? "") + "  " + (s.Channel?.Name ?? "Channel"), 8, true);
            channel.ForeColor = NavyText;
            channel.Location = new Point(14, 10);
            tile.Controls.Add(channel);

            Badge badge = new Badge(live ? "Live" : "Next", live ? Ui.Red : Color.FromArgb(52, 84, 125))
            {
                Size = new Size(42, 18), Font = Ui.SharedFont("Segoe UI", 7, FontStyle.Bold),
                ForeColor = Color.White, Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            tile.Controls.Add(badge);

            Label programme = Ui.Label(s.Programme?.Title ?? "Untitled programme", 12, true);
            programme.ForeColor = Color.White;
            programme.AutoSize = false;
            programme.AutoEllipsis = true;
            programme.Location = new Point(13, 27);
            programme.Size = new Size(240, 24);
            programme.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            tile.Controls.Add(programme);

            string slot = s.StartTime.ToString(@"hh\:mm") + "–" + s.EndTime.ToString(@"hh\:mm");
            string when = live
                ? slot + ", " + (int)Math.Ceiling((s.EndsAt - now).TotalMinutes) + " min left"
                : slot + ", starts in " + FormatWait(s.StartsAt - now);
            if (s.Programme?.Genre != null) when += "   " + s.Programme.Genre.Name;
            Label times = Ui.Label(when, 8, false);
            times.ForeColor = NavyText;
            times.Location = new Point(14, 52);
            tile.Controls.Add(times);

            ProgressMeter? meter = null;
            if (live)
            {
                double elapsed = (now - s.StartsAt).TotalMinutes / Math.Max(1, (s.EndsAt - s.StartsAt).TotalMinutes);
                meter = new ProgressMeter((float)elapsed, Color.FromArgb(40, 67, 102), Ui.Blue)
                {
                    Location = new Point(15, 71), Size = new Size(200, 5),
                    Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
                };
                tile.Controls.Add(meter);
            }
            tile.Resize += delegate
            {
                badge.Location = new Point(tile.ClientSize.Width - badge.Width - 10, 9);
                programme.Width = Math.Max(60, tile.ClientSize.Width - 26);
                if (meter != null) meter.Width = Math.Max(40, tile.ClientSize.Width - 30);
            };
            return tile;
        }

        private static string FormatWait(TimeSpan wait)
        {
            if (wait.TotalMinutes < 60) return (int)Math.Ceiling(wait.TotalMinutes) + " min";
            return (int)wait.TotalHours + " h " + wait.Minutes + " min";
        }
    }

    // The day from 00:00 to 24:00: blue blocks are today's broadcasts, the red line is now.
    internal class DayStrip : Control
    {
        private static readonly Color Track = Color.FromArgb(24, 48, 81);
        private static readonly Color HourText = Color.FromArgb(163, 185, 215);
        private static readonly Font HourFont = new Font("Segoe UI", 7);
        private List<(TimeSpan Start, TimeSpan End)> slots = new List<(TimeSpan, TimeSpan)>();

        public DayStrip()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Ui.Navy;
        }

        public void SetSlots(IEnumerable<(TimeSpan Start, TimeSpan End)> times)
        {
            slots = times.ToList();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 50) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bar = new Rectangle(0, 2, Width - 1, 10);
            double day = TimeSpan.FromDays(1).TotalMinutes;
            using (GraphicsPath track = Ui.RoundedPath(bar, 5))
            {
                using (SolidBrush back = new SolidBrush(Track))
                    e.Graphics.FillPath(back, track);
                e.Graphics.SetClip(track);
                using (SolidBrush block = new SolidBrush(Color.FromArgb(200, Ui.Blue)))
                    foreach (var slot in slots)
                    {
                        int x1 = bar.X + (int)(bar.Width * slot.Start.TotalMinutes / day);
                        int x2 = bar.X + (int)(bar.Width * Math.Min(day, slot.End.TotalMinutes) / day);
                        e.Graphics.FillRectangle(block, x1, bar.Y, Math.Max(2, x2 - x1 - 1), bar.Height);
                    }
                e.Graphics.ResetClip();
            }
            int now = bar.X + (int)(bar.Width * DateTime.Now.TimeOfDay.TotalMinutes / day);
            using (Pen line = new Pen(Ui.Red, 2))
                e.Graphics.DrawLine(line, now, 0, now, 14);
            using (SolidBrush dot = new SolidBrush(Ui.Red))
                e.Graphics.FillEllipse(dot, now - 3, -1, 7, 7);

            for (int hour = 0; hour <= 24; hour += 3)
            {
                // The strip ends at the last minute of the day, not the next day's 00:00
                string label = hour == 24 ? "23:59" : hour.ToString("00") + ":00";
                int x = bar.X + bar.Width * hour / 24;
                TextFormatFlags align = hour == 0 ? TextFormatFlags.Left : hour == 24 ? TextFormatFlags.Right : TextFormatFlags.HorizontalCenter;
                Rectangle area = hour == 0 ? new Rectangle(x, 15, 60, 14)
                    : hour == 24 ? new Rectangle(x - 60, 15, 60, 14) : new Rectangle(x - 30, 15, 60, 14);
                TextRenderer.DrawText(e.Graphics, label, HourFont, area, HourText, align | TextFormatFlags.NoPrefix);
            }
        }
    }

    // Small rounded "Live"/"Next" pill, drawn with anti-aliasing; clipping a Label with a Region leaves jagged corners
    internal class Badge : Control
    {
        private readonly Color fill;

        public Badge(string text, Color fillColour)
        {
            Text = text;
            fill = fillColour;
            DoubleBuffered = true;
            ResizeRedraw = true;
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush brush = new SolidBrush(fill))
            using (GraphicsPath path = Ui.RoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), Height / 2))
                e.Graphics.FillPath(brush, path);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    // Thin rounded bar showing how much of the permission set the role has.
    internal class ProgressMeter : Control
    {
        private readonly float value;
        private readonly Color track;
        private readonly Color fill;

        public ProgressMeter(float fraction, Color trackColour, Color fillColour)
        {
            value = fraction;
            track = trackColour;
            fill = fillColour;
            DoubleBuffered = true;
            ResizeRedraw = true;
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle area = new Rectangle(0, 0, Width - 1, Height - 1);
            using (SolidBrush back = new SolidBrush(track))
            using (GraphicsPath path = Ui.RoundedPath(area, Height / 2))
                e.Graphics.FillPath(back, path);
            int filled = (int)(area.Width * Math.Clamp(value, 0f, 1f));
            if (filled < Height) return;
            using (SolidBrush bar = new SolidBrush(fill))
            using (GraphicsPath path = Ui.RoundedPath(new Rectangle(0, 0, filled, Height - 1), Height / 2))
                e.Graphics.FillPath(bar, path);
        }
    }
}
