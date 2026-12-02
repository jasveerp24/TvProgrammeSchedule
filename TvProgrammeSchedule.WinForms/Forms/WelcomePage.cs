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
        // One service for the page, instead of a new one on every 30-second check
        private readonly ScheduleService scheduleService;
        private bool loadingOnAir;
        private bool hasLiveBroadcast;
        private bool scheduleAvailable;
        private DateTime loadedDay;
        private DateTime lastRequestedDay;
        private List<Schedule> todaysSchedules = new List<Schedule>();
        private readonly List<broadcastTile> displayedTiles = new List<broadcastTile>();
        private readonly System.Windows.Forms.Timer badgeTimer = new System.Windows.Forms.Timer { Interval = 50 };
        private readonly System.Diagnostics.Stopwatch badgeClock = new System.Diagnostics.Stopwatch();
        private readonly glowAnimation liveDot = new glowAnimation(null, Color.FromArgb(148, 163, 184),
            ColorTranslator.FromHtml("#EF4444"), 10, 2000, 0, true);
        private readonly Label airHeading = Ui.Label("Checking schedule", 13, true);

        public WelcomePage(AuthenticationService authentication, Action openSchedule, string displayName,
            DbContextOptions<TvScheduleContext> options)
        {
            Permissions.Require(Permissions.CanView(authentication));
            scheduleService = new ScheduleService(options);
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
            // Keep the broadcast panel compact; the page scrolls on smaller displays.
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 238));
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
            today.SizeChanged += delegate { today.Location = new Point(heading.ClientSize.Width - today.Width - 2, 14); };
            onAirTime.TextChanged += delegate
            {
                string dateText = DateTime.Now.ToString("dddd d MMMM yyyy");
                if (today.Text != dateText) today.Text = dateText;
            };
            layout.Controls.Add(heading, 0, 0);

            layout.Controls.Add(BuildOnAir(openSchedule), 0, 1);
            Load += async delegate
            {
                Form? dashboard = TopLevelControl as Form;
                if (dashboard != null && dashboard != this)
                {
                    EventHandler resizeHandler = delegate { updateAirGlow(); };
                    dashboard.Resize += resizeHandler;
                    Disposed += delegate { dashboard.Resize -= resizeHandler; };
                }
                await LoadOnAirAsync();
            };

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

        private Control BuildOnAir(Action openSchedule)
        {
            onAir.Dock = DockStyle.Fill;
            onAir.Margin = new Padding(0, 0, 0, 14);
            onAir.BackColor = Ui.Navy;
            Ui.RoundCorners(onAir, 12);

            liveDot.BackColor = Ui.Navy;
            liveDot.Size = new Size(32, 32);
            liveDot.Location = new Point(13, 10);
            liveDot.AccessibleName = "Broadcast status";
            onAir.Controls.Add(liveDot);
            airHeading.ForeColor = Color.White;
            airHeading.Location = new Point(45, 9);
            onAir.Controls.Add(airHeading);
            onAirTime.Font = Ui.SharedFont("Segoe UI", 10, FontStyle.Bold);
            onAirTime.ForeColor = Color.White;
            onAir.Controls.Add(onAirTime);
            onAirSummary.ForeColor = NavyText;
            onAirSummary.AutoSize = false;
            onAirSummary.AutoEllipsis = true;
            onAirSummary.Location = new Point(46, 33);
            onAirSummary.Height = 17;
            onAir.Controls.Add(onAirSummary);
            airHeading.SizeChanged += delegate { alignAirHeader(); };
            onAirTime.Text = DateTime.Now.ToString("HH:mm:ss");
            alignAirHeader();

            Button go = Ui.IconButton("Open TV Schedule", "arrow-right", true, "white");
            go.Size = new Size(190, 36);
            go.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            go.Click += delegate { openSchedule(); };
            onAir.Controls.Add(go);

            nowEmpty.AutoSize = false;
            nowEmpty.ForeColor = NavyText;
            nowEmpty.BackColor = NavyRaised;
            nowEmpty.TextAlign = ContentAlignment.MiddleCenter;
            nowEmpty.Padding = new Padding(14, 0, 14, 0);
            nowEmpty.Location = new Point(16, 58);
            nowEmpty.Height = 108;
            Ui.RoundCorners(nowEmpty, 10);
            onAir.Controls.Add(nowEmpty);

            nowTiles.ColumnCount = 1;
            nowTiles.RowCount = 1;
            nowTiles.Location = new Point(16, 58);
            nowTiles.Height = 108;
            nowTiles.BackColor = Ui.Navy;
            nowTiles.Margin = Padding.Empty;
            nowTiles.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            nowTiles.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            nowTiles.Visible = false;
            onAir.Controls.Add(nowTiles);

            Label timelineTitle = Ui.Label("Today's broadcast timeline", 8, true);
            timelineTitle.ForeColor = Color.White;
            timelineTitle.Location = new Point(20, 173);
            onAir.Controls.Add(timelineTitle);
            Label timelineLegend = Ui.Label("Blue = Scheduled   ·   Red = Now", 8, false);
            timelineLegend.ForeColor = NavyText;
            onAir.Controls.Add(timelineLegend);
            dayStrip.Location = new Point(20, 191);
            dayStrip.Height = 30;
            dayStrip.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            onAir.Controls.Add(dayStrip);

            void arrangeAir()
            {
                go.Location = new Point(onAir.ClientSize.Width - go.Width - 18, 12);
                nowTiles.Width = Math.Max(0, onAir.ClientSize.Width - 32);
                nowEmpty.Width = nowTiles.Width;
                onAirSummary.Width = Math.Max(0, go.Left - onAirSummary.Left - 12);
                timelineLegend.Location = new Point(onAir.ClientSize.Width - timelineLegend.Width - 20, 173);
                dayStrip.Width = Math.Max(0, onAir.ClientSize.Width - 40);
            }
            onAir.Resize += delegate { arrangeAir(); };
            arrangeAir();

            System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 1000 };
            System.Windows.Forms.Timer scheduleRefresh = new System.Windows.Forms.Timer { Interval = 30000 };
            clock.Tick += async delegate
            {
                DateTime now = DateTime.Now;
                onAirTime.Text = now.ToString("HH:mm:ss");
                dayStrip.Invalidate();
                if (scheduleAvailable && loadedDay == now.Date)
                {
                    updateBroadcastCards(now, false);
                }
                else if (loadedDay != now.Date && scheduleAvailable)
                {
                    clearSchedule("Loading today's schedule...");
                }
                if (lastRequestedDay != now.Date) await LoadOnAirAsync();
            };
            scheduleRefresh.Tick += async delegate { await LoadOnAirAsync(); };
            badgeTimer.Tick += delegate
            {
                float intensity = (float)((1 - Math.Cos(badgeClock.Elapsed.TotalMilliseconds / 2000 * Math.PI * 2)) / 2);
                foreach (broadcastTile tile in displayedTiles) tile.setPulse(intensity);
            };
            VisibleChanged += delegate { updateAirGlow(); };
            clock.Start();
            scheduleRefresh.Start();
            Disposed += delegate
            {
                clock.Dispose();
                scheduleRefresh.Dispose();
                badgeTimer.Dispose();
                badgeClock.Stop();
            };
            return onAir;
        }

        private async System.Threading.Tasks.Task LoadOnAirAsync()
        {
            if (loadingOnAir || IsDisposed || Disposing) return;
            loadingOnAir = true;
            DateTime requestedDay = DateTime.Today;
            lastRequestedDay = requestedDay;
            try
            {
                // Runs on load and every 30 seconds: reload the tree so other users' changes show
                await scheduleService.RefreshAsync();
                List<Schedule> todays = await scheduleService.GetByDateAsync(requestedDay);
                if (IsDisposed || requestedDay != DateTime.Today) return;
                todaysSchedules = todays;
                loadedDay = requestedDay;
                scheduleAvailable = true;
                int channels = todays.Select(s => s.ChannelId).Distinct().Count();
                if (todays.Count == 0)
                {
                    onAirSummary.Text = "No broadcasts today";
                }
                else
                {
                    string broadcastLabel = " broadcasts";
                    string channelLabel = " channels";
                    if (todays.Count == 1) broadcastLabel = " broadcast";
                    if (channels == 1) channelLabel = " channel";
                    onAirSummary.Text = todays.Count + broadcastLabel + " today on " + channels + channelLabel;
                }
                dayStrip.SetSlots(todays, requestedDay);
                updateBroadcastCards(DateTime.Now, true);
            }
            catch (Exception)
            {
                if (IsDisposed || requestedDay != DateTime.Today) return;
                clearSchedule("Today's schedule couldn't be loaded. Open the TV Schedule page to try again.");
                airHeading.Text = "Status unavailable";
                onAirSummary.Text = "Schedule unavailable";
            }
            finally { loadingOnAir = false; }
        }

        private void clearSchedule(string message)
        {
            scheduleAvailable = false;
            todaysSchedules.Clear();
            clearTiles();
            dayStrip.SetSlots(todaysSchedules, DateTime.Today);
            nowEmpty.Text = message;
            nowEmpty.Visible = true;
            nowTiles.Visible = false;
            updateAirStatus(false, false);
            airHeading.Text = "Checking schedule";
            onAirSummary.Text = "Loading schedule...";
        }

        private void clearTiles()
        {
            displayedTiles.Clear();
            while (nowTiles.Controls.Count > 0) nowTiles.Controls[0].Dispose();
        }

        private void updateBroadcastCards(DateTime now, bool forceRebuild)
        {
            List<Schedule> live = todaysSchedules.Where(s => s.StartsAt <= now && now < s.EndsAt).Take(3).ToList();
            List<Schedule> upcoming = todaysSchedules.Where(s => s.StartsAt > now).Take(3 - live.Count).ToList();
            List<Schedule> selected = live.Concat(upcoming).ToList();
            bool rebuild = forceRebuild || selected.Count != displayedTiles.Count;
            if (!rebuild)
            {
                for (int index = 0; index < selected.Count; index++)
                {
                    if (displayedTiles[index].scheduleId != selected[index].ScheduleId ||
                        displayedTiles[index].isLive != (index < live.Count))
                    {
                        rebuild = true;
                        break;
                    }
                }
            }
            if (rebuild)
            {
                nowTiles.SuspendLayout();
                try
                {
                    clearTiles();
                    nowTiles.ColumnStyles.Clear();
                    nowTiles.ColumnCount = Math.Max(1, selected.Count);
                    for (int index = 0; index < selected.Count; index++)
                    {
                        nowTiles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / selected.Count));
                        broadcastTile tile = new broadcastTile(selected[index], index < live.Count);
                        if (index == selected.Count - 1) tile.Margin = Padding.Empty;
                        displayedTiles.Add(tile);
                        nowTiles.Controls.Add(tile, index, 0);
                    }
                }
                finally { nowTiles.ResumeLayout(); }
                nowTiles.Visible = selected.Count > 0;
                nowEmpty.Visible = selected.Count == 0;
                if (selected.Count == 0)
                {
                    if (todaysSchedules.Count == 0)
                    {
                        nowEmpty.Text = "No broadcasts are scheduled for today. Add one from the TV Schedule page.";
                    }
                    else
                    {
                        nowEmpty.Text = "Today's broadcasts have finished. Open the TV Schedule to plan tomorrow.";
                    }
                }
                updateAirStatus(live.Count > 0, upcoming.Count > 0);
            }
            foreach (broadcastTile tile in displayedTiles) tile.updateTime(now);
        }

        private void alignAirHeader()
        {
            onAirTime.Location = new Point(airHeading.Right + 16, 12);
        }

        private void updateAirStatus(bool live, bool upcoming)
        {
            hasLiveBroadcast = live;
            if (live)
            {
                airHeading.Text = "On air now";
                liveDot.setTileColour(ColorTranslator.FromHtml("#EF4444"));
            }
            else if (upcoming)
            {
                airHeading.Text = "Upcoming";
                liveDot.setTileColour(ColorTranslator.FromHtml("#F59E0B"));
            }
            else
            {
                airHeading.Text = "Off air";
                liveDot.setTileColour(ColorTranslator.FromHtml("#94A3B8"));
            }
            updateAirGlow();
        }

        private void updateAirGlow()
        {
            if (IsDisposed || Disposing || liveDot.IsDisposed) return;
            Form? dashboard = TopLevelControl as Form;
            bool minimized = dashboard != null && dashboard.WindowState == FormWindowState.Minimized;
            if (hasLiveBroadcast && Visible && !minimized && SystemInformation.IsMenuAnimationEnabled && !SystemInformation.HighContrast)
            {
                liveDot.start();
                if (!badgeTimer.Enabled)
                {
                    badgeClock.Restart();
                    badgeTimer.Start();
                }
            }
            else
            {
                liveDot.stop();
                badgeTimer.Stop();
                badgeClock.Reset();
                foreach (broadcastTile tile in displayedTiles)
                {
                    if (!tile.IsDisposed) tile.setPulse(0);
                }
            }
        }

        private sealed class broadcastTile : Panel
        {
            private readonly Schedule schedule;
            private readonly PictureBox channelIcon;
            private readonly Label channel;
            private readonly Label programme;
            private readonly Label genre;
            private readonly Label slot;
            private readonly Label remaining;
            private readonly Badge badge;
            private readonly ProgressMeter meter;
            public int scheduleId => schedule.ScheduleId;
            public bool isLive { get; }

            public broadcastTile(Schedule schedule, bool live)
            {
                this.schedule = schedule;
                isLive = live;
                Dock = DockStyle.Fill;
                Margin = new Padding(0, 0, 8, 0);
                BackColor = NavyRaised;
                Ui.RoundCorners(this, 10);
                channelIcon = new PictureBox
                {
                    Image = Ui.SmallIcon("tv", "white", 24),
                    SizeMode = PictureBoxSizeMode.CenterImage,
                    BackColor = Color.FromArgb(40, 67, 102),
                    Size = new Size(36, 36),
                    Location = new Point(12, 34)
                };
                Ui.RoundCorners(channelIcon, 8);
                channel = createLabel((schedule.Channel?.ChannelNum.ToString() ?? "") + "  " + (schedule.Channel?.Name ?? "Channel"), 8, true, NavyText);
                programme = createLabel(schedule.Programme?.Title ?? "Untitled programme", 12, true, Color.White);
                genre = createLabel(schedule.Programme?.Genre?.Name ?? "Genre not specified", 8, false, NavyText);
                slot = createLabel(schedule.StartTime.ToString(@"hh\:mm") + "–" + schedule.EndTime.ToString(@"hh\:mm"), 8, false, NavyText);
                remaining = createLabel("", 9, true, Color.White);
                remaining.TextAlign = ContentAlignment.MiddleRight;
                string badgeText = "Next";
                Color badgeColour = Color.FromArgb(52, 84, 125);
                if (live)
                {
                    badgeText = "Live";
                    badgeColour = Ui.Red;
                }
                badge = new Badge(badgeText, badgeColour, live)
                {
                    Size = new Size(52, 19), Font = Ui.SharedFont("Segoe UI", 7, FontStyle.Bold),
                    ForeColor = Color.White
                };
                meter = new ProgressMeter(0, Color.FromArgb(40, 67, 102), Ui.Blue) { Height = 5, Visible = live };
                Controls.AddRange(new Control[] { channelIcon, channel, programme, genre, slot, remaining, badge, meter });
                Resize += delegate { arrangeTile(); };
                arrangeTile();
            }

            private static Label createLabel(string text, int size, bool bold, Color colour)
            {
                Label label = Ui.Label(text, size, bold);
                label.AutoSize = false;
                label.AutoEllipsis = true;
                label.ForeColor = colour;
                return label;
            }

            private void arrangeTile()
            {
                int width = Math.Max(0, ClientSize.Width - 24);
                badge.Location = new Point(Math.Max(12, ClientSize.Width - badge.Width - 12), 7);
                channel.SetBounds(12, 8, Math.Max(0, badge.Left - 17), 18);
                bool wide = width >= 440;
                channelIcon.Visible = wide;
                if (wide)
                {
                    int detailsWidth = Math.Max(0, width - 212);
                    programme.SetBounds(58, 28, detailsWidth, 24);
                    genre.SetBounds(58, 52, detailsWidth, 18);
                    slot.SetBounds(58, 73, detailsWidth, 19);
                    remaining.Font = Ui.SharedFont("Segoe UI", 15, FontStyle.Bold);
                    remaining.SetBounds(ClientSize.Width - 174, 39, 162, 34);
                }
                else
                {
                    programme.SetBounds(12, 28, width, 24);
                    genre.SetBounds(12, 52, width, 18);
                    int slotWidth = Math.Max(0, width * 44 / 100);
                    slot.SetBounds(12, 73, slotWidth, 19);
                    remaining.Font = Ui.SharedFont("Segoe UI", 8, FontStyle.Bold);
                    remaining.SetBounds(12 + slotWidth, 71, Math.Max(0, width - slotWidth), 22);
                }
                meter.SetBounds(12, 97, width, 5);
            }

            public void updateTime(DateTime now)
            {
                if (isLive)
                {
                    remaining.Text = formatWait(schedule.EndsAt - now) + " left";
                    double totalSeconds = Math.Max(1, (schedule.EndsAt - schedule.StartsAt).TotalSeconds);
                    meter.setFraction((float)((now - schedule.StartsAt).TotalSeconds / totalSeconds));
                }
                else
                {
                    remaining.Text = "In " + formatWait(schedule.StartsAt - now);
                }
            }

            public void setPulse(float intensity)
            {
                if (isLive) badge.setPulse(intensity);
            }

            private static string formatWait(TimeSpan wait)
            {
                TimeSpan remaining = TimeSpan.FromSeconds(Math.Ceiling(Math.Max(0, wait.TotalSeconds)));
                if (remaining.TotalHours >= 1)
                {
                    return (int)remaining.TotalHours + "h " + remaining.Minutes.ToString("00") + "m";
                }
                return remaining.Minutes + "m " + remaining.Seconds.ToString("00") + "s";
            }
        }
    }

    // The day from 00:00 to 24:00: blue blocks are today's broadcasts, the red line is now.
    internal class DayStrip : Control
    {
        private static readonly Color Track = Color.FromArgb(24, 48, 81);
        private static readonly Color HourText = Color.FromArgb(163, 185, 215);
        private static readonly Font HourFont = new Font("Segoe UI", 7);
        private List<Schedule> slots = new List<Schedule>();
        private DateTime day = DateTime.Today;
        private readonly ToolTip slotHint = new ToolTip();
        private string currentHint = "";

        public DayStrip()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Ui.Navy;
        }

        public void SetSlots(IEnumerable<Schedule> schedules, DateTime date)
        {
            slots = schedules.ToList();
            day = date.Date;
            hideHint();
            Invalidate();
        }

        private Rectangle getSlotBounds(Schedule schedule)
        {
            double dayMinutes = TimeSpan.FromDays(1).TotalMinutes;
            double start = Math.Clamp((schedule.StartsAt - day).TotalMinutes, 0, dayMinutes);
            double end = Math.Clamp((schedule.EndsAt - day).TotalMinutes, 0, dayMinutes);
            int x1 = (int)((Width - 1) * start / dayMinutes);
            int x2 = (int)((Width - 1) * end / dayMinutes);
            int length = Math.Min(Width - 1 - x1, Math.Max(2, x2 - x1 - 1));
            if (end <= start || length <= 0) return Rectangle.Empty;
            return new Rectangle(x1, 2, length, 10);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            List<string> matches = new List<string>();
            if (Width >= 50 && e.Y >= 0 && e.Y <= 14)
            {
                foreach (Schedule slot in slots)
                {
                    Rectangle bounds = getSlotBounds(slot);
                    if (bounds.Width > 0 && e.X >= bounds.Left && e.X < bounds.Right)
                    {
                        string title = slot.Programme?.Title ?? "Untitled programme";
                        string channel = slot.Channel?.Name ?? "Channel";
                        string times = slot.StartsAt.ToString("HH:mm") + "–" + slot.EndsAt.ToString("HH:mm");
                        if (slot.StartsAt.Date != slot.EndsAt.Date) times += " (overnight)";
                        matches.Add(title + " · " + channel + " · " + times);
                    }
                }
            }
            string hint = string.Join(Environment.NewLine, matches.Take(8));
            if (matches.Count > 8) hint += Environment.NewLine + "+ " + (matches.Count - 8) + " more broadcasts";
            if (hint == currentHint) return;
            hideHint();
            if (hint.Length > 0)
            {
                currentHint = hint;
                slotHint.Show(hint, this, new Point(e.X, 15), 6000);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hideHint();
            base.OnMouseLeave(e);
        }

        private void hideHint()
        {
            if (currentHint.Length > 0) slotHint.Hide(this);
            currentHint = "";
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                hideHint();
                slotHint.Dispose();
            }
            base.Dispose(disposing);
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
                    foreach (Schedule slot in slots)
                    {
                        Rectangle bounds = getSlotBounds(slot);
                        if (bounds.Width > 0) e.Graphics.FillRectangle(block, bounds);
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
        private readonly bool live;
        private float pulse;

        public Badge(string text, Color fillColour, bool live = false)
        {
            Text = text;
            fill = fillColour;
            this.live = live;
            DoubleBuffered = true;
            ResizeRedraw = true;
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        public void setPulse(float intensity)
        {
            pulse = Math.Clamp(intensity, 0f, 1f);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 2 || Height < 2) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color badgeColour = fill;
            if (live) badgeColour = uiMotion.blend(fill, Color.FromArgb(185, 28, 28), pulse);
            using (SolidBrush brush = new SolidBrush(badgeColour))
            using (GraphicsPath path = Ui.RoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), Height / 2))
                e.Graphics.FillPath(brush, path);
            Rectangle textArea = ClientRectangle;
            if (live)
            {
                using SolidBrush dot = new SolidBrush(uiMotion.blend(Color.FromArgb(230, 180, 180), Color.White, pulse));
                e.Graphics.FillEllipse(dot, 7, (Height - 5) / 2, 5, 5);
                textArea.X += 10;
                textArea.Width = Math.Max(0, textArea.Width - 10);
            }
            TextRenderer.DrawText(e.Graphics, Text, Font, textArea, ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    // Thin rounded bar showing how much of the permission set the role has.
    internal class ProgressMeter : Control
    {
        private float value;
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

        public void setFraction(float fraction)
        {
            float next = Math.Clamp(fraction, 0f, 1f);
            if (value == next) return;
            value = next;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 2 || Height < 2) return;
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
