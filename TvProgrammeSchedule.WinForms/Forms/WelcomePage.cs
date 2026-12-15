using System;
using TvProgrammeSchedule.WinForms.Artwork;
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
    // Entry page after login. The broadcast schedule remains a separate page.
    public class WelcomePage : Form
    {
        // The dark blue used for raised cards.
        private static readonly Color NavyRaised = Color.FromArgb(24, 48, 81);

        // The soft blue-grey used for secondary text on dark backgrounds.
        private static readonly Color NavyText = Color.FromArgb(163, 185, 215);

        // The "On air now" panel.
        private readonly Panel onAir = new RoundedSurfacePanel();

        // The text that shows the current time in the panel.
        private readonly Label onAirTime = Ui.Label("", 9, false);

        // The row of tiles for the broadcasts on air now.
        private readonly TableLayoutPanel nowTiles = new TableLayoutPanel();

        // The message shown while there are no tiles.
        private readonly Label nowEmpty = Ui.roundedLabel("Loading today's schedule...", 10, false);

        // The line that summarises what is on air.
        private readonly Label onAirSummary = Ui.Label("", 9, false);

        // The strip that shows today's broadcasts on a 24-hour bar.
        private readonly DayStrip dayStrip = new DayStrip();

        // The tooltips used on this page.
        private readonly ToolTip hints = PreferencesService.createToolTip();

        // One service for the page, instead of a new one on every 30-second check
        private readonly ScheduleService scheduleService;

        // Loads pictures for the tiles.
        private readonly ArtworkImageService imageService;

        // True while today's schedule is being loaded.
        private bool loadingOnAir;

        // True when at least one broadcast is on air now.
        private bool hasLiveBroadcast;

        // True when today's schedule loaded successfully.
        private bool scheduleAvailable;
        
        // The day whose schedule is loaded.
        private DateTime loadedDay;

        // The day that was last asked for.
        private DateTime lastRequestedDay;

        // Today's broadcasts.
        private List<Schedule> todaysSchedules = new List<Schedule>();

        // The tiles on screen now.
        private readonly List<BroadcastTile> displayedTiles = new List<BroadcastTile>();

        // Ticks about every 50 ms to pulse the live badge.
        private readonly System.Windows.Forms.Timer badgeTimer = new System.Windows.Forms.Timer { Interval = 50 };

        // Measures the time for the pulse.
        private readonly System.Diagnostics.Stopwatch badgeClock = new System.Diagnostics.Stopwatch();

        // The pulsing red dot next to "On air now".
        private readonly GlowAnimation liveDot = new GlowAnimation(null, Color.FromArgb(148, 163, 184),
            ColorTranslator.FromHtml("#EF4444"), 10, 2000, 0, true);

        // The heading of the panel, which changes with what is on air.
        private readonly Label airHeading = Ui.Label("Checking schedule", 13, true);

        // Creates the page for the signed-in user. Requires permission to view.
        public WelcomePage(AuthenticationService authentication, Action openSchedule, string displayName,
            DbContextOptions<TvScheduleContext> options)
        {
            Permissions.Require(Permissions.CanView(authentication));
            scheduleService = new ScheduleService(options);
            imageService = new ArtworkImageService(new CustomArtworkService(options, authentication));
            Disposed += delegate { hints.Dispose(); };
            var user = authentication.CurrentUser!;
            BackColor = Ui.Background;
            AutoScroll = true;
            TableLayoutPanel layout = new TableLayoutPanel
            {
                Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1, RowCount = 5, Padding = new Padding(26, 10, 26, 12)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            // Keep the broadcast panel compact; the page scrolls on smaller displays.
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 238));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 266));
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

            // Keep the actual permission checks rather than inferring access from a role name.
            (string title, string explanation, string iconName, bool allowed)[] rules =
            {
                ("TV Schedule", "Edit the TV schedule", "calendar-clock", Permissions.CanManageSchedule(authentication)),
                ("Programmes", "Manage programmes, genres and series", "clapperboard", Permissions.CanManageProgrammes(authentication)),
                ("Channels", "Manage channels", "radio-tower", Permissions.CanManageChannels(authentication)),
                ("User accounts", "Manage user accounts", "users", Permissions.CanManageUsers(authentication)),
                ("Catalogue management", "Manage catalogue imports", "tags", Permissions.CanManageUsers(authentication)),
                ("My Profile", "Update your own profile", "user", Permissions.CanView(authentication))
            };
            int granted = rules.Count(rule => rule.allowed);
            string roleDescription = user.Role.ToString();
            if (user.Role == UserRole.Admin) roleDescription = "Administrator";
            Label roleSummary = Ui.Label(roleDescription + "  •  " + granted + " of " + rules.Length + " actions granted  •  All signed-in roles can view the schedule and catalogue", 10, true);
            roleSummary.ForeColor = Ui.roleColours(roleDescription).ink;
            roleSummary.Dock = DockStyle.Fill;
            roleSummary.AutoSize = false;
            roleSummary.TextAlign = ContentAlignment.MiddleLeft;
            hints.SetToolTip(roleSummary, "Your access is determined by your authenticated account, not by the interface.");
            layout.Controls.Add(roleSummary, 0, 3);

            TableLayoutPanel grid = new TableLayoutPanel { ColumnCount = 3, RowCount = 2, Dock = DockStyle.Fill,
                Margin = Padding.Empty, BackColor = Ui.Background };
            for (int column = 0; column < 3; column++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
            for (int row = 0; row < 2; row++) grid.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            for (int index = 0; index < rules.Length; index++)
            {
                var rule = rules[index];
                string status = "Restricted access";
                if (rule.allowed) status = "Access granted";
                CardHoverAnimation card = new(rule.title, status, rule.iconName, rule.allowed, Color.White);
                card.AccessibleDescription = rule.explanation;
                hints.SetToolTip(card, rule.explanation + " — " + status);
                grid.Controls.Add(card, index % 3, index / 3);
            }
            layout.Controls.Add(grid, 0, 4);
        }

        // Returns "Good morning", "Good afternoon" or "Good evening" for the time of day.
        private static string Greeting()
        {
            int hour = DateTime.Now.Hour;
            if (hour < 12) return "Good morning";
            if (hour < 18) return "Good afternoon";
            return "Good evening";
        }

        // Builds the "On air now" panel.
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
            onAirTime.Text = PreferencesService.formatTime(DateTime.Now, true);
            alignAirHeader();

            Button go = Ui.IconButton("Open TV Schedule", "arrow-right", false, "white");
            go.BackColor = ColorTranslator.FromHtml("#294D7B");
            go.ForeColor = Color.White;
            go.FlatAppearance.BorderColor = ColorTranslator.FromHtml("#60A5FA");
            go.FlatAppearance.MouseOverBackColor = ColorTranslator.FromHtml("#38649C");
            go.FlatAppearance.MouseDownBackColor = ColorTranslator.FromHtml("#1E4782");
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
            nowTiles.Height = 115;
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
            string legendText = "Blue = Scheduled";
            if (PreferencesService.account.showCurrentTimeMarker) legendText += "   ·   Red = Now";
            Label timelineLegend = Ui.Label(legendText, 8, false);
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
                onAirTime.Text = PreferencesService.formatTime(now, true);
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
                foreach (BroadcastTile tile in displayedTiles) tile.setPulse(intensity);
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

        // Loads today's broadcasts in the background and updates the panel. Does nothing when a load is already
        // running.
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
            finally
            {
                loadingOnAir = false;
            }
        }

        // Clears today's broadcasts and shows a message in the panel.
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

        // Removes and frees all the tiles.
        private void clearTiles()
        {
            displayedTiles.Clear();
            while (nowTiles.Controls.Count > 0) nowTiles.Controls[0].Dispose();
        }

        // Shows the broadcasts that are on air now. Rebuilds the tiles only when they changed or forceRebuild is
        // true.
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
                        BroadcastTile tile = new BroadcastTile(selected[index], index < live.Count, imageService);
                        if (index == selected.Count - 1) tile.Margin = Padding.Empty;
                        displayedTiles.Add(tile);
                        nowTiles.Controls.Add(new HoverCardHost(tile, 3, 280, Ui.Navy), index, 0);
                    }
                }
                finally
                {
                    nowTiles.ResumeLayout();
                }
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
            foreach (BroadcastTile tile in displayedTiles) tile.updateTime(now);
        }

        // Places the time label next to the heading.
        private void alignAirHeader()
        {
            onAirTime.Location = new Point(airHeading.Right + 16, 12);
        }

        // Updates the heading and badge to say whether something is live, coming up or nothing is on.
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

        // Starts or stops the red dot's pulse depending on whether the window is visible.
        private void updateAirGlow()
        {
            if (IsDisposed || Disposing || liveDot.IsDisposed) return;
            Form? dashboard = TopLevelControl as Form;
            bool minimized = dashboard != null && dashboard.WindowState == FormWindowState.Minimized;
            if (hasLiveBroadcast && Visible && !minimized && PreferencesService.animationsEnabled)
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
                foreach (BroadcastTile tile in displayedTiles)
                {
                    if (!tile.IsDisposed) tile.setPulse(0);
                }
            }
        }

        // One tile in the "On air now" panel, showing a broadcast that is on air now with its picture, title and
        // progress.
        private sealed class BroadcastTile : RoundedSurfacePanel
        {
            private readonly Schedule schedule;
            private readonly BroadcastArtworkSurface channelIcon;
            private readonly Label channel;
            private readonly Label programme;
            private readonly Label genre;
            private readonly Label slot;
            private readonly Label remaining;
            private readonly Badge badge;
            private readonly ProgressMeter meter;
            public int scheduleId => schedule.ScheduleId;
            public bool isLive { get; }

            public BroadcastTile(Schedule schedule, bool live, ArtworkImageService imageService)
            {
                this.schedule = schedule;
                isLive = live;
                Dock = DockStyle.Fill;
                Margin = new Padding(0, 0, 8, 0);
                BackColor = NavyRaised;
                Ui.RoundCorners(this, 10);
                channelIcon = new BroadcastArtworkSurface(imageService, "clapperboard", "blue")
                {
                    BackColor = Color.Transparent,
                    Size = new Size(88, 54),
                    Location = new Point(12, 34)
                };
                channelIcon.setProgramme(schedule.Programme);
                channel = createLabel((schedule.Channel?.ChannelNum.ToString() ?? "") + "  " + (schedule.Channel?.Name ?? "Channel"), 8, true, NavyText);
                programme = createLabel(schedule.Programme?.Title ?? "Untitled programme", 12, true, Color.White);
                genre = createLabel(schedule.Programme?.Genre?.Name ?? "Genre not specified", 8, false, NavyText);
                slot = createLabel(PreferencesService.formatTime(schedule.StartsAt) + "–" + PreferencesService.formatTime(schedule.EndsAt), 8, false, NavyText);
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
                bool wide = width >= 510;
                bool showArtwork = width >= 275;
                if (PreferencesService.account.timeFormat == "12" && width < 350) showArtwork = false;
                channelIcon.Visible = showArtwork;
                int textLeft = 12;
                if (showArtwork)
                {
                    channelIcon.SetBounds(12, 31, 88, 56);
                    textLeft = 110;
                }
                int textWidth = Math.Max(0, ClientSize.Width - textLeft - 12);
                if (wide)
                {
                    int detailsWidth = Math.Max(0, textWidth - 174);
                    programme.SetBounds(textLeft, 28, detailsWidth, 24);
                    genre.SetBounds(textLeft, 52, detailsWidth, 18);
                    slot.SetBounds(textLeft, 73, detailsWidth, 19);
                    remaining.Font = Ui.SharedFont("Segoe UI", 15, FontStyle.Bold);
                    remaining.SetBounds(ClientSize.Width - 174, 39, 162, 34);
                }
                else
                {
                    programme.SetBounds(textLeft, 28, textWidth, 24);
                    genre.SetBounds(textLeft, 52, textWidth, 18);
                    int slotWidth = Math.Max(0, textWidth * 44 / 100);
                    if (PreferencesService.account.timeFormat == "12") slotWidth = Math.Max(0, textWidth * 60 / 100);
                    slot.SetBounds(textLeft, 73, slotWidth, 19);
                    remaining.Font = Ui.SharedFont("Segoe UI", 8, FontStyle.Bold);
                    remaining.SetBounds(textLeft + slotWidth, 71, Math.Max(0, textWidth - slotWidth), 22);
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
        // The colour of the empty part of the day bar.
        private static readonly Color Track = Color.FromArgb(24, 48, 81);

        // The colour of the hour labels.
        private static readonly Color HourText = Color.FromArgb(163, 185, 215);

        // The font of the hour labels.
        private static readonly Font HourFont = new Font("Segoe UI", 7);

        // The broadcasts shown on the bar.
        private List<Schedule> slots = new List<Schedule>();

        // The day shown on the bar.
        private DateTime day = DateTime.Today;

        // The tooltip that shows a broadcast's details.
        private readonly ToolTip slotHint = PreferencesService.createToolTip();

        // The text of the tooltip now showing.
        private string currentHint = "";

        // Creates the strip with flicker-free painting.
        public DayStrip()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Ui.Navy;
        }

        // Sets the broadcasts and the day the strip shows.
        public void SetSlots(IEnumerable<Schedule> schedules, DateTime date)
        {
            slots = schedules.ToList();
            day = date.Date;
            hideHint();
            Invalidate();
        }

        // Returns the rectangle on the bar that matches a broadcast's start and end time.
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

        // Shows a tooltip for the broadcast under the mouse.
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!PreferencesService.account.showTooltips)
            {
                hideHint();
                return;
            }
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
                        string times = PreferencesService.formatTime(slot.StartsAt) + "–" + PreferencesService.formatTime(slot.EndsAt);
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

        // Hides the tooltip when the mouse leaves.
        protected override void OnMouseLeave(EventArgs e)
        {
            hideHint();
            base.OnMouseLeave(e);
        }

        // Hides the tooltip.
        private void hideHint()
        {
            if (currentHint.Length > 0) slotHint.Hide(this);
            currentHint = "";
        }

        // Hides the tooltip when the control is closed.
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                hideHint();
                slotHint.Dispose();
            }
            base.Dispose(disposing);
        }

        // Draws the 24-hour bar, the hour labels and the broadcasts.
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
            if (PreferencesService.account.showCurrentTimeMarker)
            {
                int now = bar.X + (int)(bar.Width * DateTime.Now.TimeOfDay.TotalMinutes / day);
                using (Pen line = new Pen(Ui.currentTimeRed, 2))
                    e.Graphics.DrawLine(line, now, 0, now, 14);
                using (SolidBrush dot = new SolidBrush(Ui.currentTimeRed))
                    e.Graphics.FillEllipse(dot, now - 3, -1, 7, 7);
            }

            for (int hour = 0; hour <= 24; hour += 3)
            {
                // The strip ends at the last minute of the day, not the next day's 00:00
                DateTime labelTime = DateTime.Today.AddHours(hour);
                if (hour == 24) labelTime = DateTime.Today.AddHours(24).AddMinutes(-1);
                string label = PreferencesService.formatTime(labelTime);
                int x = bar.X + bar.Width * hour / 24;
                // The first and last labels sit inside the bar; the rest are centred on their hour.
                TextFormatFlags align = TextFormatFlags.HorizontalCenter;
                Rectangle area = new Rectangle(x - 30, 15, 60, 14);
                if (hour == 0)
                {
                    align = TextFormatFlags.Left;
                    area = new Rectangle(x, 15, 60, 14);
                }
                else if (hour == 24)
                {
                    align = TextFormatFlags.Right;
                    area = new Rectangle(x - 60, 15, 60, 14);
                }
                TextRenderer.DrawText(e.Graphics, label, HourFont, area, HourText, align | TextFormatFlags.NoPrefix);
            }
        }
    }

    // Small rounded "Live"/"Next" pill, drawn with anti-aliasing; clipping a Label with a Region leaves jagged corners
    internal class Badge : Control
    {
        // The badge's background colour.
        private readonly Color fill;

        // True for the "live" badge, which pulses.
        private readonly bool live;

        // How strong the pulse is now, from 0 to 1.
        private float pulse;

        // Creates the badge with its text, colour and live setting.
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

        // Sets the pulse strength and redraws the badge.
        public void setPulse(float intensity)
        {
            pulse = Math.Clamp(intensity, 0f, 1f);
            Invalidate();
        }

        // Draws the rounded badge and its pulse.
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 2 || Height < 2) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color badgeColour = fill;
            if (live) badgeColour = UiMotion.blend(fill, Color.FromArgb(185, 28, 28), pulse);
            using (SolidBrush brush = new SolidBrush(badgeColour))
            using (GraphicsPath path = Ui.RoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), Height / 2))
                e.Graphics.FillPath(brush, path);
            Rectangle textArea = ClientRectangle;
            if (live)
            {
                using SolidBrush dot = new SolidBrush(UiMotion.blend(Color.FromArgb(230, 180, 180), Color.White, pulse));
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
        // The current progress, from 0 to 1.
        private float value;

        // The colour of the empty track.
        private readonly Color track;
        
        // The colour of the filled part.
        private readonly Color fill;

        // Creates the meter with its progress and colours.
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

        // Sets the progress and redraws the meter when it changed.
        public void setFraction(float fraction)
        {
            float next = Math.Clamp(fraction, 0f, 1f);
            if (value == next) return;
            value = next;
            Invalidate();
        }

        // Draws the track and the filled part.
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
