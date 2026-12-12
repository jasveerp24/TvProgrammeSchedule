using System;
using TvProgrammeSchedule.WinForms.Artwork;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.WinForms.Forms
{
    // Television schedule loaded from the database.
    // Admin and Scheduler can add broadcasts, change their times and delete them.
    public partial class ScheduleForm : Form
    {
        // The signed-in session.
        private readonly AuthenticationService session;

        // The service that reads channels.
        private readonly ChannelService channelService;

        // The service that reads and changes broadcasts.
        private readonly ScheduleService scheduleService;

        // The service that reads programmes.
        private readonly ProgrammeService programmeService;

        // True when the user may add, move and delete broadcasts.
        private readonly bool canManage;

        // Every channel loaded from the service.
        private List<Channel> allChannels = new List<Channel>();

        // A counter that lets the form ignore results of out-of-date timeline requests.
        private int loadVersion;

        // The broadcast that is selected, or null.
        private Schedule? selectedEntry;

        // The button that changes the selected broadcast's start time.
        private readonly Button changeTimes = Ui.IconButton("Change times", "clock", true, "white");

        // The button that deletes the selected broadcast.
        private readonly Button deleteEntry = Ui.IconButton("Delete", "trash-2", false, "red");

        // The scrolling area that holds the timeline.
        private readonly Panel timeline = new Panel();

        // The timeline for the day shown now, or null while it loads.
        private ScheduleTimeline? timelineView;

        // The column of channel names at the left of the timeline.
        private readonly ScheduleChannelColumn channelColumn;

        // The status line in the details panel, for example "On air now".
        private readonly Label detailStatus = Ui.Label("", 9, true);

        // The button that scrolls the timeline to the current time.
        private readonly Button nowButton = Ui.IconButton("Now", "locate-fixed", false, "blue");

        // The duration line in the details panel.
        private readonly Label detailDuration = Ui.Label("", 9, false);

        // The message shown while the timeline is loading.
        private readonly Label loadingTimeline = Ui.Label("Loading schedule…", 10, true);

        // The date picker that chooses the day.
        private readonly DateTimePicker date = new DateTimePicker();

        // The filter that shows only one channel.
        private readonly ComboBox channelFilter = Ui.Combo("All Channels");

        // The search box that highlights matching broadcasts.
        private readonly TextBox search = Ui.TextBox("Search schedule");

        // The programme title in the details panel.
        private readonly Label detailTitle = Ui.Label("Select a programme", 13, true);

        // The programme subtitle in the details panel.
        private readonly Label detailSubtitle = Ui.Label("Choose a scheduled broadcast to view details.", 9, false);

        // The start and end time in the details panel.
        private readonly Label detailTime = Ui.Label("", 9, false);

        // The channel in the details panel.
        private readonly Label detailChannel = Ui.Label("", 9, false);

        // The genre in the details panel.
        private readonly Label detailGenre = Ui.Label("", 9, false);

        // The rating in the details panel.
        private readonly Label detailRating = Ui.Label("", 9, false);

        // The programme description in the details panel.
        private readonly Label detailDescription = Ui.Label("", 9, false);

        // The programme's picture in the details panel.
        private readonly BroadcastArtworkSurface art;

        // Loads the pictures.
        private readonly ArtworkImageService imageService;

        // Creates the page for the signed-in user. Requires permission to view.
        public ScheduleForm(AuthenticationService currentUser, DbContextOptions<TvScheduleContext> options)
        {
            InitializeComponent();
            Permissions.Require(Permissions.CanView(currentUser));
            session = currentUser;
            imageService = new ArtworkImageService(new CustomArtworkService(options, session));
            art = new BroadcastArtworkSurface(imageService, "clapperboard", "blue") { BackColor = Color.White };
            channelService = new ChannelService(options);
            scheduleService = new ScheduleService(options);
            programmeService = new ProgrammeService(options);
            canManage = Permissions.CanManageSchedule(session);
            Dock = DockStyle.Fill;
            BackColor = Ui.Background;

            Panel left = Ui.Card();
            left.Padding = new Padding(5);
            timeline.Dock = DockStyle.Fill;
            timeline.AutoScroll = true;
            timeline.BackColor = Color.White;
            timeline.Scroll += delegate { loadVisibleArtwork(); };
            timeline.Resize += delegate { loadVisibleArtwork(); };
            timeline.MouseWheel += delegate
            {
                if (timeline.IsHandleCreated && !timeline.IsDisposed) timeline.BeginInvoke(new Action(loadVisibleArtwork));
            };
            Panel timelineArea = new() { Dock = DockStyle.Fill, BackColor = Color.White };
            channelColumn = new ScheduleChannelColumn(timeline);
            timelineArea.Controls.Add(timeline);
            timelineArea.Controls.Add(channelColumn);
            left.Controls.Add(timelineArea);
            left.Controls.Add(buildTimelineLegend());
            loadingTimeline.BackColor = Ui.PaleBlue;
            loadingTimeline.ForeColor = Ui.Blue;
            loadingTimeline.AutoSize = false;
            loadingTimeline.TextAlign = ContentAlignment.MiddleCenter;
            loadingTimeline.Size = new Size(170, 32);
            loadingTimeline.Location = new Point(12, 6);
            loadingTimeline.Visible = false;
            left.Controls.Add(loadingTimeline);
            loadingTimeline.BringToFront();
            Panel right = BuildDetails();
            Controls.Add(Ui.PageLayout("Schedule", "Broadcasts for the selected day",
                BuildFilters(), Ui.TwoColumnContent(left, right), "calendar-days", () => FillChannelsAsync(true)));

            date.Value = DateTime.Today;
            date.ValueChanged += async delegate { await RefreshTimelineAsync(); };
            channelFilter.SelectedIndexChanged += async delegate { await RefreshTimelineAsync(); };
            search.TextChanged += async delegate { await RefreshTimelineAsync(); };
            Load += async delegate
            {
                await FillChannelsAsync();
                await RefreshTimelineAsync();
            };
        }

        // Builds the filter bar with the day buttons, the date picker, the channel filter and the search box.
        private Panel BuildFilters()
        {
            Panel panel = Ui.FilterPanel();
            Button previous = Ui.Button("‹", false);
            previous.Size = new Size(30, 30);
            previous.Location = new Point(0, 4);
            previous.Click += delegate { date.Value = date.Value.AddDays(-1); };
            panel.Controls.Add(previous);

            date.Format = DateTimePickerFormat.Custom;
            date.CustomFormat = "ddd dd MMM yyyy";
            date.Location = new Point(38, 5);
            date.Width = 155;
            panel.Controls.Add(date);

            Button next = Ui.Button("›", false);
            next.Size = new Size(30, 30);
            next.Location = new Point(200, 4);
            next.Click += delegate { date.Value = date.Value.AddDays(1); };
            panel.Controls.Add(next);

            channelFilter.Location = new Point(241, 4);
            channelFilter.Width = 165;
            panel.Controls.Add(channelFilter);
            Panel searchField = Ui.SearchBox(search, 195);
            searchField.Location = new Point(417, 4);
            panel.Controls.Add(searchField);

            if (canManage)
            {
                Button add = Ui.IconButton("Add Broadcast", "plus", true, "white");
                add.Name = "addAction";
                add.Location = new Point(655, 4);
                add.Width = 155;
                add.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                add.Click += delegate { AddBroadcast(); };
                panel.Controls.Add(add);
            }
            return panel;
        }

        // Builds the colour key below the timeline.
        private TableLayoutPanel buildTimelineLegend()
        {
            TableLayoutPanel footer = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2, RowCount = 1, BackColor = Color.White, Padding = new Padding(8, 5, 8, 5)
            };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 106));
            footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            FlowLayoutPanel legend = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = Color.White, Margin = Padding.Empty, WrapContents = true
            };
            legend.Controls.Add(createLegendItem("Scheduled", ColorTranslator.FromHtml("#D6E8FC"), ColorTranslator.FromHtml("#CDEFF3")));
            if (PreferencesService.account.highlightLiveBroadcasts) legend.Controls.Add(createLegendItem("On air", Ui.Blue, ScheduleTimeline.accentColour(1)));
            if (PreferencesService.account.showCurrentTimeMarker) legend.Controls.Add(createLegendItem("Current time", Ui.currentTimeRed, Color.Empty));
            nowButton.Size = new Size(90, 30);
            nowButton.Margin = new Padding(5, 0, 0, 0);
            nowButton.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            nowButton.Enabled = false;
            nowButton.AccessibleName = "Scroll to current time";
            nowButton.Click += delegate
            {
                if (timelineView == null || timelineView.currentTimePosition < 0) return;
                int target = Math.Max(0, timelineView.currentTimePosition - timeline.ClientSize.Width / 2);
                timeline.AutoScrollPosition = new Point(target, -timeline.AutoScrollPosition.Y);
                loadVisibleArtwork();
                channelColumn.Invalidate();
            };
            footer.Controls.Add(legend, 0, 0);
            footer.Controls.Add(nowButton, 1, 0);
            return footer;
        }

        // Builds one item of the colour key.
        private static Panel createLegendItem(string title, Color first, Color second)
        {
            Panel item = new Panel { Height = 28, Margin = new Padding(0, 0, 9, 0) };
            Label label = Ui.Label(title, 8, false);
            label.ForeColor = Ui.Muted;
            label.Location = new Point(32, 6);
            if (second.IsEmpty) label.Left = 14;
            item.Width = label.Right + 5;
            item.Controls.Add(label);
            item.Paint += (sender, args) =>
            {
                using SolidBrush firstBrush = new SolidBrush(first);
                if (second.IsEmpty) args.Graphics.FillRectangle(firstBrush, 4, 5, 3, 18);
                else
                {
                    args.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    using var firstShape = Ui.RoundedPath(new Rectangle(2, 8, 12, 12), 3);
                    using var secondShape = Ui.RoundedPath(new Rectangle(17, 8, 12, 12), 3);
                    args.Graphics.FillPath(firstBrush, firstShape);
                    using SolidBrush secondBrush = new SolidBrush(second);
                    args.Graphics.FillPath(secondBrush, secondShape);
                }
            };
            return item;
        }

        // Builds the details panel on the right.
        private Panel BuildDetails()
        {
            Panel card = Ui.Card();
            card.Padding = new Padding(14);
            TableLayoutPanel content = new TableLayoutPanel
            {
                Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1, RowCount = 0, Margin = Padding.Empty, BackColor = Color.White
            };
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            card.Controls.Add(content);

            Label heading = Ui.Label("Broadcast details", 11, true);
            addDetailRow(content, heading, 10);
            art.Height = 146;
            art.Dock = DockStyle.Top;
            art.SizeChanged += delegate
            {
                int height = Math.Clamp(art.Width * 9 / 16, 90, 200);
                if (art.Height != height) art.Height = height;
            };
            addDetailRow(content, art, 12);
            detailTitle.Font = Ui.DisplayFont(16);
            addDetailRow(content, detailTitle, 4);
            detailSubtitle.ForeColor = Ui.Muted;
            addDetailRow(content, detailSubtitle, 8);
            addDetailRow(content, detailStatus, 12);
            addDetailMetric(content, detailTime, "clock", "blue", 7);
            addDetailMetric(content, detailChannel, "radio-tower", "blue", 7);
            addDetailMetric(content, detailGenre, "tags", "blue", 7);
            addDetailMetric(content, detailDuration, "timer", "blue", 7);
            addDetailMetric(content, detailRating, "star", "amber", 12);

            changeTimes.Visible = false;
            changeTimes.Click += delegate { ChangeTimes(); };
            changeTimes.Height = 36;
            changeTimes.Dock = DockStyle.Top;
            addDetailRow(content, changeTimes, 7);
            deleteEntry.Visible = false;
            deleteEntry.ForeColor = Ui.Red;
            deleteEntry.Click += delegate { DeleteBroadcast(); };
            deleteEntry.Height = 36;
            deleteEntry.Dock = DockStyle.Top;
            addDetailRow(content, deleteEntry, 14);
            Label descHeading = Ui.Label("Description", 10, true);
            addDetailRow(content, descHeading, 5);
            addDetailRow(content, detailDescription, 8);

            void fitLabels()
            {
                int width = Math.Max(80, card.ClientSize.Width - card.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - 4);
                foreach (Control child in content.Controls)
                {
                    if (child is Label label && label.MaximumSize.Width != width)
                        label.MaximumSize = new Size(width, 0);
                }
            }
            card.SizeChanged += delegate { fitLabels(); };
            fitLabels();
            return Ui.ScrollingCard(card);
        }

        // Adds a detail line with an icon and a label.
        private static void addDetailMetric(TableLayoutPanel content, Label label, string iconName, string colour, int bottomMargin)
        {
            TableLayoutPanel row = new() { ColumnCount = 2, RowCount = 1, AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Color.White };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            PictureBox icon = new() { Image = Ui.SmallIcon(iconName, colour, 17), SizeMode = PictureBoxSizeMode.CenterImage,
                Size = new Size(22, 22), Margin = Padding.Empty };
            label.Margin = new Padding(0, 3, 0, 0);
            row.Controls.Add(icon, 0, 0);
            row.Controls.Add(label, 1, 0);
            row.SizeChanged += delegate { label.MaximumSize = new Size(Math.Max(60, row.ClientSize.Width - 30), 0); };
            // Empty details keep the row hidden until the selected broadcast supplies text.
            label.TextChanged += delegate { row.Visible = !string.IsNullOrEmpty(label.Text); };
            addDetailRow(content, row, bottomMargin);
            row.Visible = !string.IsNullOrEmpty(label.Text);
        }

        // Adds a control to the bottom of the details panel.
        private static void addDetailRow(TableLayoutPanel content, Control child, int bottomMargin)
        {
            int row = content.RowCount++;
            content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            child.Margin = new Padding(0, 0, 0, bottomMargin);
            child.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            content.Controls.Add(child, 0, row);
        }

        // Updates the status line to say whether the broadcast is live, upcoming or finished.
        private void updateDetailStatus()
        {
            string text = string.Empty;
            Color colour = Ui.Muted;
            if (selectedEntry != null && date.Value.Date == DateTime.Today)
            {
                DateTime now = DateTime.Now;
                if (StartOf(selectedEntry) <= now && now < EndOf(selectedEntry))
                {
                    text = "●  On air";
                    colour = Ui.Blue;
                }
                else if (now < StartOf(selectedEntry)) text = "Upcoming broadcast";
                else text = "Broadcast ended";
            }
            else if (selectedEntry != null) text = "Scheduled broadcast";
            if (detailStatus.Text != text) detailStatus.Text = text;
            if (detailStatus.ForeColor != colour) detailStatus.ForeColor = colour;
        }

        // refresh = true (the Refresh button) reloads the channel hash table and the schedule tree
        // from SQL first, both at the same time, to pick up changes made by other users.
        // Re-selecting the channel fires SelectedIndexChanged, which reloads the timeline.
        private async Task FillChannelsAsync(bool refresh = false)
        {
            try
            {
                if (refresh) await Task.WhenAll(channelService.RefreshAsync(), scheduleService.RefreshAsync());
                allChannels = await channelService.GetAllAsync();
            }
            catch (Exception error)
            {
                Feedback.Error(error);
                if (!refresh) allChannels = new List<Channel>(); // a failed refresh keeps the last list
            }

            if (IsDisposed || Disposing) return;
            string? chosen = channelFilter.SelectedItem as string;
            channelFilter.Items.Clear();
            channelFilter.Items.Add("All Channels");
            foreach (Channel c in allChannels)
                channelFilter.Items.Add(c.Name);
            int keep = -1;
            if (chosen != null)
            {
                keep = channelFilter.Items.IndexOf(chosen);
            }

            if (keep > 0)
            {
                channelFilter.SelectedIndex = keep;
            }
            else
            {
                channelFilter.SelectedIndex = 0;
            }
        }

        // Returns the date and time a broadcast starts.
        private static DateTime StartOf(Schedule entry)
        {
            return entry.StartsAt;
        }

        // Next day when the broadcast runs past midnight
        private static DateTime EndOf(Schedule entry)
        {
            return entry.EndsAt;
        }

        // Where a broadcast starts on the selected day's timeline, in minutes after midnight.
        // A broadcast carried over from the day before starts at 00:00.
        private static double VisibleStartMinutes(Schedule entry, DateTime day)
        {
            return Math.Max(0, (StartOf(entry) - day).TotalMinutes);
        }

        // Loads the day's broadcasts in the background and rebuilds the timeline. A newer request makes an older one
        // stop.
        private async Task RefreshTimelineAsync()
        {
            if (IsDisposed || Disposing || channelFilter.SelectedItem == null) return;
            // Ignore results from an older request if the user changed the filters meanwhile
            int version = ++loadVersion;
            DateTime requestedDay = date.Value.Date;
            if (timelineView != null && timelineView.displayedDay != requestedDay) timelineView.setClockEnabled(false);
            nowButton.Enabled = false;
            loadingTimeline.Visible = true;
            loadingTimeline.BringToFront();
            try
            {
                List<Schedule> loaded = await scheduleService.GetByDateAsync(requestedDay);
                if (version != loadVersion || IsDisposed || Disposing) return;

                List<Channel> channels = allChannels.ToList();
                List<Schedule> entries = loaded.Where(s => s.Programme != null).ToList();
                string chosen = channelFilter.SelectedItem?.ToString() ?? "All Channels";
                if (chosen != "All Channels") channels = channels.Where(c => c.Name == chosen).ToList();
                if (chosen != "All Channels")
                    entries = entries.Where(s => channels.Any(c => c.ChannelId == s.ChannelId)).ToList();
                string term = search.Text.Trim();
                if (term.Length != 0)
                    entries = entries.Where(s =>
                        s.Programme!.Title.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0).ToList();

                DateTime day = requestedDay;
                int firstHour = 6;
                int lastHour = 13;
                if (entries.Count > 0)
                {
                    firstHour = Math.Min(6, entries.Min(item => (int)(VisibleStartMinutes(item, day) / 60)));
                    // Retain the next-day portion of an overnight broadcast.
                    lastHour = Math.Max(13, entries.Max(item => (int)Math.Ceiling((EndOf(item) - day).TotalHours)));
                }
                if (day == DateTime.Today)
                {
                    firstHour = Math.Min(firstHour, DateTime.Now.Hour);
                    lastHour = Math.Max(lastHour, 23);
                }

                int previousSelection = selectedEntry?.ScheduleId ?? 0;
                Point previousScroll = timeline.AutoScrollPosition;
                bool keepScroll = timelineView != null && timelineView.displayedDay == day;
                ScheduleTimeline canvas = new ScheduleTimeline(day, firstHour, lastHour, channels, entries, ShowDetails, imageService);
                canvas.liveTimeChanged += delegate
                {
                    updateDetailStatus();
                    bool enabled = !loadingTimeline.Visible && canvas.currentTimePosition >= 0;
                    if (nowButton.Enabled != enabled) nowButton.Enabled = enabled;
                };
                timeline.SuspendLayout();
                try
                {
                    while (timeline.Controls.Count > 0)
                    {
                        Control oldCanvas = timeline.Controls[0];
                        timeline.Controls.RemoveAt(0);
                        oldCanvas.Dispose();
                    }
                    timeline.AutoScrollPosition = Point.Empty;
                    timelineView = canvas;
                    timeline.Controls.Add(canvas);
                    channelColumn.setChannels(channels);
                }
                finally
                {
                    timeline.ResumeLayout(true);
                }
                if (keepScroll) timeline.AutoScrollPosition = new Point(-previousScroll.X, -previousScroll.Y);
                else if (PreferencesService.account.jumpToCurrentTime && canvas.currentTimePosition >= 0)
                {
                    int target = Math.Max(0, canvas.currentTimePosition - timeline.ClientSize.Width / 2);
                    timeline.AutoScrollPosition = new Point(target, 0);
                }
                else timeline.AutoScrollPosition = Point.Empty;
                channelColumn.Invalidate();
                loadVisibleArtwork();

                Schedule? first = entries.FirstOrDefault(item => item.ScheduleId == previousSelection);
                if (first == null) first = entries.FirstOrDefault();
                if (first != null)
                {
                    Channel? channel = channels.Find(item => item.ChannelId == first.ChannelId);
                    if (channel != null) ShowDetails(first, first.Programme!, channel);
                    else ShowEmptyDetails();
                }
                else ShowEmptyDetails();
            }
            catch (Exception error)
            {
                if (version == loadVersion && !IsDisposed && !Disposing) Feedback.Error(error);
            }
            finally
            {
                if (version == loadVersion && !IsDisposed && !Disposing)
                {
                    loadingTimeline.Visible = false;
                    if (timelineView != null) timelineView.setClockEnabled(timelineView.displayedDay == date.Value.Date);
                }
            }
        }

        // Loads the pictures of the cards that are visible after scrolling.
        private void loadVisibleArtwork()
        {
            if (IsDisposed || Disposing || timeline.IsDisposed || timelineView == null || timelineView.IsDisposed || !timelineView.IsHandleCreated) return;
            Rectangle visible = timelineView.RectangleToClient(timeline.RectangleToScreen(timeline.ClientRectangle));
            timelineView.loadVisibleArtwork(visible);
        }

        // Shows a broadcast's details in the panel.
        private void ShowDetails(Schedule entry, Programme programme, Channel channel)
        {
            selectedEntry = entry;
            art.setProgramme(programme);
            timelineView?.selectEntry(entry.ScheduleId);
            updateDetailStatus();
            changeTimes.Visible = canManage;
            deleteEntry.Visible = canManage;
            string genreName = programme.Genre?.Name ?? "";
            detailTitle.Text = programme.Title;
            if (programme.Series == null)
            {
                detailSubtitle.Text = genreName;
            }
            else
            {
                detailSubtitle.Text = genreName + " · " + programme.Series.SeriesName;
                if (programme.SeasonNumber.HasValue && programme.SeasonNumber.Value > 0 &&
                    programme.EpisodeNumber.HasValue && programme.EpisodeNumber.Value > 0)
                {
                    detailSubtitle.Text += " · S" + programme.SeasonNumber.Value + " E" + programme.EpisodeNumber.Value;
                }
            }

            detailTime.Text = "Time: " + PreferencesService.formatDateTime(StartOf(entry), "dd MMM yyyy,") +
                " - " + PreferencesService.formatTime(EndOf(entry));
            if (EndOf(entry).Date > StartOf(entry).Date)
            {
                detailTime.Text += " (next day)";
            }
            detailChannel.Text = "Channel: " + channel.ChannelNum + " " + channel.Name;
            detailGenre.Text = "Genre: " + genreName;
            detailRating.Text = "Audience rating: " + AudienceRatingDisplay.format(programme.AudienceRating);
            detailDuration.Text = "Duration: " + Ui.DurationText(programme.DurationMinutes);
            detailDescription.Text = programme.Description ?? "";
        }

        // Clears the details panel.
        private void ShowEmptyDetails()
        {
            selectedEntry = null;
            art.setProgramme(null);
            timelineView?.selectEntry(0);
            updateDetailStatus();
            detailDuration.Text = "";
            changeTimes.Visible = false;
            deleteEntry.Visible = false;
            detailTitle.Text = "No programme selected";
            detailSubtitle.Text = "Select a broadcast to see its details.";
            detailTime.Text = "";
            detailChannel.Text = "";
            detailGenre.Text = "";
            detailRating.Text = "";
            detailDescription.Text = "";
        }
        // Opens the add-broadcast dialog and saves the new broadcast. Shows a message when something is wrong, for
        // example an overlap.
        private async void AddBroadcast()
        {
            try
            {
                Permissions.Require(Permissions.CanManageSchedule(session));
                List<Programme> programmes = await programmeService.GetAllAsync();

                if (allChannels.Count == 0 || programmes.Count == 0)
                {
                    throw new ArgumentException("Add at least one channel and one programme before scheduling a broadcast.");
                }

                Schedule entry;
                using (BroadcastDialog dialog = new BroadcastDialog(allChannels, programmes, date.Value.Date, null))
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    entry = new Schedule
                    {
                        ChannelId = dialog.ChannelId,
                        ProgrammeId = dialog.ProgrammeId,
                        BroadcastDate = dialog.BroadcastDate,
                        StartTime = dialog.StartTime,
                        EndTime = dialog.EndTime,
                        CreatedBy = session.CurrentUser!.UserId
                    };
                }

                // Service checks the channel, programme and user exist and that the slot is free
                await scheduleService.AddAsync(entry);
                Feedback.Success("Broadcast added to the schedule.");

                if (date.Value.Date != entry.BroadcastDate.Date)
                {
                    date.Value = entry.BroadcastDate.Date;   // ValueChanged refreshes the timeline
                }
                else
                {
                    await RefreshTimelineAsync();
                }
            }
            catch (Exception error)
            {
                Feedback.Error(error);
            }
        }

        // Opens the dialog to change the selected broadcast's start time and saves it.
        private async void ChangeTimes()
        {
            // Copy the field: the timeline may refresh (and change it) while we wait
            Schedule? entry = selectedEntry;
            if (entry == null) return;
            try
            {
                Permissions.Require(Permissions.CanManageSchedule(session));
                List<Programme> programmes;
                if (entry.Programme != null)
                {
                    programmes = new List<Programme> { entry.Programme };
                }
                else
                {
                    programmes = await programmeService.GetAllAsync();
                }

                TimeSpan start;
                using (BroadcastDialog dialog = new BroadcastDialog(allChannels, programmes,
                    entry.BroadcastDate.Date, entry))
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    start = dialog.StartTime;
                }

                // The end time follows from the programme's duration
                if (!await scheduleService.UpdateTimesAsync(entry.ScheduleId, start))
                {
                    throw new ArgumentException("This broadcast no longer exists.");
                }

                Feedback.Success("Broadcast times updated.");
                await RefreshTimelineAsync();
            }
            catch (Exception error)
            {
                Feedback.Error(error);
            }
        }

        // Deletes the selected broadcast after the user confirms.
        private async void DeleteBroadcast()
        {
            Schedule? entry = selectedEntry;
            if (entry == null) return;
            string title = entry.Programme?.Title ?? "this broadcast";
            if (!Feedback.Confirm(this, "Delete broadcast?",
                "Remove '" + title + "' at " + PreferencesService.formatTime(StartOf(entry)) + " from the schedule?",
                "Delete", true)) return;
            try
            {
                Permissions.Require(Permissions.CanManageSchedule(session));
                if (!await scheduleService.DeleteAsync(entry.ScheduleId))
                {
                    throw new ArgumentException("This broadcast no longer exists.");
                }

                Feedback.Success("Broadcast removed from the schedule.");
                await RefreshTimelineAsync();
            }
            catch (Exception error)
            {
                Feedback.Error(error);
            }
        }

    }

    // Add a broadcast (all fields) or change an existing broadcast's times (times only).
    public class BroadcastDialog : Form
    {
        // The drop-down for the channel.
        private readonly ComboBox channel = Ui.Combo();

        // The drop-down for the programme, with search as you type.
        private readonly ComboBox programme = Ui.Combo();

        // The date picker for the broadcast day.
        private readonly DateTimePicker day = new DateTimePicker();

        // The time picker for the start time.
        private readonly DateTimePicker start = new DateTimePicker();

        // The read-only time picker for the end time.
        private readonly DateTimePicker end = new DateTimePicker();

        // The channel the user chose, after the dialog is saved.
        public int ChannelId { get; private set; }

        // The programme the user chose, after the dialog is saved.
        public int ProgrammeId { get; private set; }

        // The day the user chose, after the dialog is saved.
        public DateTime BroadcastDate { get; private set; }

        // The start time the user chose, after the dialog is saved.
        public TimeSpan StartTime { get; private set; }

        // The end time, worked out from the start time and the programme's duration.
        public TimeSpan EndTime { get; private set; }

        // Every programme that can be chosen.
        private readonly List<Programme> programmeList;

        // The programmes that match what the user has typed.
        private readonly List<ListChoice> programmeChoices = new List<ListChoice>();
        
        // The label of the end time box, which also warns about a next-day end or a missing duration.
        private readonly Label endLabel = Ui.Label("End time (from duration)", 9, false);

        // Creates the dialog for a new broadcast, or for changing an existing one when it is given.
        public BroadcastDialog(List<Channel> channels, List<Programme> programmes, DateTime initialDate, Schedule? existing)
        {
            bool editing = existing != null;
            programmeList = programmes;
            string title = "Add broadcast";
            string subtitle = "Schedule a new programme broadcast.";
            string windowTitle = "ChannelGuru - Add Broadcast";
            string headerIcon = "calendar-plus";
            if (editing)
            {
                title = "Change times";
                subtitle = "Update the start time of a scheduled broadcast.";
                windowTitle = "ChannelGuru - Change Broadcast Times";
                headerIcon = "clock";
            }

            PopupStyle.configure(this, windowTitle, new Size(540, 505));
            BackColor = Ui.Background;
            DoubleBuffered = true;

            TableLayoutPanel layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Ui.Background,
                ColumnCount = 1,
                RowCount = 2,
                Margin = Padding.Empty
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));

            Panel body = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Ui.Background,
                Padding = new Padding(16, 12, 16, 12),
                Margin = Padding.Empty,
                TabIndex = 0
            };
            Panel card = Ui.Card();
            card.Dock = DockStyle.Fill;
            card.TabIndex = 0;
            body.Controls.Add(card);
            layout.Controls.Add(body, 0, 0);

            Panel tile = PopupStyle.createIconTile(headerIcon, "blue", Ui.PaleBlue);
            tile.Location = new Point(20, 18);
            Label header = Ui.Label(title, 19, true);
            header.Font = Ui.DisplayFont(19);
            header.ForeColor = Ui.Navy;
            header.Location = new Point(80, 16);
            Label description = Ui.Label(subtitle, 9, false);
            description.ForeColor = Ui.Muted;
            description.MaximumSize = new Size(406, 0);
            description.Location = new Point(81, 50);
            card.Controls.AddRange(new Control[] { tile, header, description });

            foreach (Channel c in channels.OrderBy(c => c.ChannelNum))
                channel.Items.Add(new ListChoice(c.ChannelId, c.ChannelNum + "  " + c.Name));
            foreach (Programme p in programmes.OrderBy(p => p.Title))
                programmeChoices.Add(new ListChoice(p.ProgrammeId, p.Title + " (" + Ui.DurationText(p.DurationMinutes) + ")"));
            programme.Items.AddRange(programmeChoices.ToArray());

            day.Format = DateTimePickerFormat.Custom;
            day.CustomFormat = "ddd dd MMM yyyy";
            start.Format = DateTimePickerFormat.Custom;
            start.CustomFormat = PreferencesService.timePattern;
            start.ShowUpDown = true;
            end.Format = DateTimePickerFormat.Custom;
            end.CustomFormat = PreferencesService.timePattern;
            end.ShowUpDown = true;
            end.Enabled = false;

            addBroadcastField(card, channel, Ui.Label("Channel", 10, true), "radio-tower", 20, 86, 468, 0);
            string programmeLabel = "Programme";
            if (!editing)
            {
                programmeLabel = "Programme (type to search)";
            }
            addBroadcastField(card, programme, Ui.Label(programmeLabel, 10, true), "clapperboard", 20, 156, 468, 1);
            if (!editing)
            {
                // After addBroadcastField, which sets the font the row height depends on.
                makeProgrammeSearchable();
            }
            addBroadcastField(card, day, Ui.Label("Date", 10, true), "calendar-days", 20, 226, 468, 2);
            addBroadcastField(card, start, Ui.Label("Start time", 10, true), "clock", 20, 296, 226, 3);
            endLabel.Font = Ui.SharedFont("Segoe UI", 9, FontStyle.Bold);
            addBroadcastField(card, end, endLabel, "clock", 262, 296, 226, 4);
            end.TabStop = false;

            string hint = "End time is calculated automatically from the programme duration.";
            if (editing)
            {
                hint = "Only the start time can be changed. End time follows the duration.";
            }
            PictureBox hintIcon = new PictureBox
            {
                Location = new Point(22, 376),
                Size = new Size(16, 16),
                Image = Ui.SmallIcon("info", "muted", 15),
                SizeMode = PictureBoxSizeMode.CenterImage,
                TabStop = false
            };
            Label hintLabel = Ui.Label(hint, 9, false);
            hintLabel.Location = new Point(44, 375);
            hintLabel.MaximumSize = new Size(444, 0);
            hintLabel.ForeColor = Ui.Muted;
            card.Controls.AddRange(new Control[] { hintIcon, hintLabel });

            day.Value = initialDate.Date;
            if (existing != null)
            {
                SelectChoice(channel, existing.ChannelId);
                SelectChoice(programme, existing.ProgrammeId);
                start.Value = initialDate.Date.Add(existing.StartTime);
                // Only the start time can change; ScheduleService.UpdateTimesAsync keeps channel, programme and date
                channel.Enabled = false;
                programme.Enabled = false;
                day.Enabled = false;
            }
            else
            {
                if (channel.Items.Count > 0) channel.SelectedIndex = 0;
                if (programme.Items.Count > 0) programme.SelectedIndex = 0;
                start.Value = initialDate.Date.AddHours(20);
            }
            programme.SelectedIndexChanged += delegate { ShowEndTime(); };
            start.ValueChanged += delegate { ShowEndTime(); };
            ShowEndTime();

            FlowLayoutPanel footer = PopupStyle.createFooter();
            footer.TabIndex = 1;
            Button save = Ui.IconButton("Save", "check", true);
            save.Click += Save;
            PopupStyle.addAction(footer, save, 1);
            save.Width = 144;
            Button cancel = Ui.IconButton("Cancel", "x", false, "muted");
            cancel.DialogResult = DialogResult.Cancel;
            PopupStyle.addAction(footer, cancel, 0);
            layout.Controls.Add(footer, 0, 1);
            Controls.Add(layout);
            AcceptButton = save;
            CancelButton = cancel;

            Shown += delegate
            {
                if (editing)
                {
                    start.Focus();
                }
                else
                {
                    channel.Focus();
                }
            };
        }

        // Adds an input with an icon and a label to the dialog card.
        private static void addBroadcastField(Panel card, Control field, Label label, string iconName,
            int left, int top, int width, int tabIndex)
        {
            PictureBox icon = new PictureBox
            {
                Location = new Point(left + 2, top + 1),
                Size = new Size(18, 18),
                Image = Ui.SmallIcon(iconName, "blue", 16),
                SizeMode = PictureBoxSizeMode.CenterImage,
                TabStop = false
            };
            label.Location = new Point(left + 26, top);
            label.ForeColor = Ui.LabelInk;
            field.Font = Ui.SharedFont("Segoe UI", 10);
            field.AccessibleName = label.Text;
            field.TabIndex = 0;
            InputShell shell = new InputShell(field)
            {
                Location = new Point(left, top + 22),
                Size = new Size(width, 42),
                TabIndex = tabIndex
            };
            card.Controls.AddRange(new Control[] { icon, label, shell });
        }

        // Typing in the box narrows the list to programmes whose title contains the text.
        private void makeProgrammeSearchable()
        {
            programme.DropDownStyle = ComboBoxStyle.DropDown;
            programme.AutoCompleteMode = AutoCompleteMode.None;
            programme.TextUpdate += delegate { filterProgrammes(); };
            programme.Leave += delegate { pickTypedProgramme(); };
        }

        // Narrows the programme drop-down to the titles that match what the user typed.
        private void filterProgrammes()
        {
            string typed = programme.Text;
            string search = typed.Trim();
            List<ListChoice> matches = programmeChoices
                .Where(choice => choice.Text.Contains(search, StringComparison.OrdinalIgnoreCase)).ToList();
            // Close the list and clear the highlight first; changing an open list's rows crashes WinForms.
            programme.DroppedDown = false;
            programme.SelectedIndex = -1;
            programme.BeginUpdate();
            programme.Items.Clear();
            programme.Items.AddRange(matches.ToArray());
            programme.EndUpdate();
            programme.DroppedDown = matches.Count > 0;
            // Clearing the list also clears the box, so put the typed text back.
            programme.Text = typed;
            programme.SelectionStart = typed.Length;
            // An open list hides the mouse pointer.
            Cursor.Current = Cursors.Default;
            ShowEndTime();
        }

        // Leaving the box with one match, or an exact title, picks it.
        private void pickTypedProgramme()
        {
            if (programme.SelectedItem != null) return;
            foreach (object item in programme.Items)
            {
                if (item is ListChoice choice && string.Equals(choice.Text, programme.Text.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    programme.SelectedItem = item;
                    return;
                }
            }
            if (programme.Items.Count == 1)
            {
                programme.SelectedIndex = 0;
            }
        }

        // Chooses the item with this ID in a drop-down.
        private static void SelectChoice(ComboBox combo, int id)
        {
            foreach (object item in combo.Items)
            {
                if (item is ListChoice choice && choice.Id == id)
                {
                    combo.SelectedItem = item;
                    return;
                }
            }
        }

        // Returns only the hours and minutes of a date and time.
        private static TimeSpan ToMinutes(DateTime value)
        {
            return new TimeSpan(value.Hour, value.Minute, 0);
        }

        // Returns the programme chosen in the drop-down, or null.
        private Programme? SelectedProgramme()
        {
            if (programme.SelectedItem is not ListChoice choice || choice.Id == null) return null;
            return programmeList.FirstOrDefault(p => p.ProgrammeId == choice.Id);
        }

        // Start time plus the programme's duration; it can pass midnight (e.g. 23:00 + 2h50 = 01:50)
        private void ShowEndTime()
        {
            Programme? chosen = SelectedProgramme();
            if (chosen == null)
            {
                end.Value = start.Value;
                endLabel.Text = "End time (choose a programme)";
                return;
            }
            if (chosen.DurationMinutes < 1)
            {
                end.Value = start.Value;
                endLabel.Text = "End time (no duration set)";
                return;
            }
            DateTime ends = start.Value.AddMinutes(chosen.DurationMinutes);
            end.Value = ends;
            if (ends.Date > start.Value.Date)
            {
                endLabel.Text = "End time (next day)";
            }
            else
            {
                endLabel.Text = "End time (from duration)";
            }
        }

        // Checks the choices and closes the dialog with a result. Shows a message when something is wrong.
        private void Save(object? sender, EventArgs e)
        {
            if (channel.SelectedItem is not ListChoice chosenChannel || chosenChannel.Id == null ||
                programme.SelectedItem is not ListChoice chosenProgramme || chosenProgramme.Id == null)
            {
                Feedback.Warning("Choose a channel and a programme.");
                return;
            }

            Programme? chosen = SelectedProgramme();
            if (chosen == null || chosen.DurationMinutes < 1)
            {
                Feedback.Warning("This programme has no duration yet. Set it on the Programmes page first.");
                return;
            }

            TimeSpan startTime = ToMinutes(start.Value);

            ChannelId = chosenChannel.Id.Value;
            ProgrammeId = chosenProgramme.Id.Value;
            BroadcastDate = day.Value.Date;
            StartTime = startTime;
            EndTime = TimeSpan.FromMinutes((startTime.TotalMinutes + chosen.DurationMinutes) % 1440);
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
