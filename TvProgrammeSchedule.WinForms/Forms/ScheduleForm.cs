using System;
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
    // Task 18: Television schedule loaded from the database.
    // Admin and Scheduler can add broadcasts, change their times and delete them.
    public partial class ScheduleForm : Form
    {
        private readonly AuthenticationService session;
        private readonly ChannelService channelService;
        private readonly ScheduleService scheduleService;
        private readonly ProgrammeService programmeService;
        private readonly bool canManage;
        private List<Channel> allChannels = new List<Channel>();
        private int loadVersion;
        private Schedule? selectedEntry;
        private readonly Button changeTimes = Ui.Button("Change times", false);
        private readonly Button deleteEntry = Ui.IconButton("Delete", "trash-2", false, "red");
        private readonly Panel timeline = new Panel();
        private readonly Label loadingTimeline = Ui.Label("Loading schedule…", 10, true);
        private readonly DateTimePicker date = new DateTimePicker();
        private readonly ComboBox channelFilter = Ui.Combo("All Channels");
        private readonly TextBox search = Ui.TextBox("Search schedule");
        private readonly Label detailTitle = Ui.Label("Select a programme", 13, true);
        private readonly Label detailSubtitle = Ui.Label("Choose a scheduled broadcast to view details.", 9, false);
        private readonly Label detailTime = Ui.Label("", 9, false);
        private readonly Label detailChannel = Ui.Label("", 9, false);
        private readonly Label detailGenre = Ui.Label("", 9, false);
        private readonly Label detailRating = Ui.Label("", 9, false);
        private readonly Label detailDescription = Ui.Label("", 9, false);
        private readonly Panel art = new Panel();

        public ScheduleForm(AuthenticationService currentUser, DbContextOptions<TvScheduleContext> options)
        {
            InitializeComponent();
            Permissions.Require(Permissions.CanView(currentUser));
            session = currentUser;
            channelService = new ChannelService(options);
            scheduleService = new ScheduleService(options);
            programmeService = new ProgrammeService(options);
            canManage = Permissions.CanManageSchedule(session);
            Dock = DockStyle.Fill;
            BackColor = Ui.Background;

            Panel left = Ui.Card();
            left.Padding = new Padding(0);
            timeline.Dock = DockStyle.Fill;
            timeline.AutoScroll = true;
            timeline.BackColor = Color.White;
            left.Controls.Add(timeline);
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
                BuildFilters(), Ui.TwoColumnContent(left, right), "calendar", () => FillChannelsAsync(true)));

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

        private Panel BuildDetails()
        {
            Panel card = Ui.Card();
            card.AutoScroll = true;
            art.Location = new Point(13, 13);
            art.Height = 105;
            art.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            art.Width = 230;
            art.BackColor = Color.FromArgb(159, 198, 244);
            art.Paint += DrawLandscape;
            card.Controls.Add(art);

            detailTitle.Location = new Point(13, 133);
            detailTitle.MaximumSize = new Size(225, 0);
            card.Controls.Add(detailTitle);
            detailSubtitle.Location = new Point(13, 169);
            detailSubtitle.ForeColor = Ui.Muted;
            detailSubtitle.MaximumSize = new Size(225, 0);
            card.Controls.Add(detailSubtitle);
            detailTime.Location = new Point(13, 215);
            card.Controls.Add(detailTime);
            detailChannel.Location = new Point(13, 246);
            card.Controls.Add(detailChannel);
            detailGenre.Location = new Point(13, 279);
            card.Controls.Add(detailGenre);
            detailRating.Location = new Point(13, 312);
            card.Controls.Add(detailRating);

            // Only Admin and Scheduler see these, and only when a broadcast is selected
            changeTimes.Location = new Point(13, 343);
            changeTimes.Width = 112;
            changeTimes.Visible = false;
            changeTimes.Click += delegate { ChangeTimes(); };
            card.Controls.Add(changeTimes);
            deleteEntry.Location = new Point(132, 343);
            deleteEntry.Width = 95;
            deleteEntry.ForeColor = Ui.Red;
            deleteEntry.Visible = false;
            deleteEntry.Click += delegate { DeleteBroadcast(); };
            card.Controls.Add(deleteEntry);

            Label descHeading = Ui.Label("Description", 10, true);
            descHeading.Location = new Point(13, 390);
            card.Controls.Add(descHeading);
            detailDescription.Location = new Point(13, 417);
            detailDescription.MaximumSize = new Size(220, 0);
            card.Controls.Add(detailDescription);
            return card;
        }

        private void DrawLandscape(object? sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int w = art.ClientSize.Width;
            int h = art.ClientSize.Height;
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(32, 116, 232)))
                g.FillPolygon(brush, new Point[] { new Point(0, h), new Point(w / 4, 25),
                    new Point(w / 2, h - 20), new Point(w * 3 / 4, 10), new Point(w, h) });
            using (SolidBrush brush = new SolidBrush(Ui.Navy))
                g.FillPolygon(brush, new Point[] { new Point(0, h), new Point(w * 2 / 5, h - 40),
                    new Point(w * 3 / 5, h - 17), new Point(w, h - 35), new Point(w, h) });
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

        private async Task RefreshTimelineAsync()
        {
            if (channelFilter.SelectedItem == null) return;
            // Ignore results from an older request if the user changed the filters meanwhile
            int version = ++loadVersion;
            loadingTimeline.Visible = true;
            loadingTimeline.BringToFront();
            try
            {
                List<Schedule> loaded = await scheduleService.GetByDateAsync(date.Value.Date);
                if (version != loadVersion) return;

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

                while (timeline.Controls.Count > 0)
                {
                    Control oldCanvas = timeline.Controls[0];
                    timeline.Controls.RemoveAt(0);
                    oldCanvas.Dispose();
                }
                DateTime day = date.Value.Date;
                int firstHour = 6;
                int lastHour = 13;
                if (entries.Count > 0)
                {
                    firstHour = Math.Min(6, entries.Min(item => (int)(VisibleStartMinutes(item, day) / 60)));
                    // Hours past 24 show the early hours of the next day for broadcasts that run past midnight
                    lastHour = Math.Max(13, entries.Max(item => (int)Math.Ceiling((EndOf(item) - day).TotalHours)));
                }
                int width = 154 + (lastHour - firstHour + 1) * 120;
                int height = 43 + Math.Max(1, channels.Count) * 58;
                if (entries.Count == 0) height = Math.Max(height, 136);
                Panel canvas = new Panel { Size = new Size(width, height), BackColor = Color.White };
                timeline.Controls.Add(canvas);
                if (entries.Count == 0)
                {
                    Panel emptyCard = Ui.Card();
                    emptyCard.Location = new Point(165, 54);
                    emptyCard.Size = new Size(390, 68);
                    PictureBox emptyIcon = new PictureBox { Image = Ui.SmallIcon("calendar", "blue", 26), SizeMode = PictureBoxSizeMode.CenterImage, Location = new Point(10, 13), Size = new Size(42, 42), BackColor = Ui.PaleBlue };
                    Ui.RoundCorners(emptyIcon, 9);
                    emptyCard.Controls.Add(emptyIcon);
                    Label emptyTitle = Ui.Label("No scheduled broadcasts", 11, true);
                    emptyTitle.Location = new Point(62, 11);
                    emptyCard.Controls.Add(emptyTitle);
                    Label emptyHint = Ui.Label("Change the selected date or filters.", 9, false);
                    emptyHint.ForeColor = Ui.Muted;
                    emptyHint.Location = new Point(62, 35);
                    emptyCard.Controls.Add(emptyHint);
                    canvas.Controls.Add(emptyCard);
                    ShowEmptyDetails();
                }

                Label chHeader = Ui.Label("Channel", 9, false);
                chHeader.Location = new Point(12, 14);
                chHeader.ForeColor = Ui.Muted;
                canvas.Controls.Add(chHeader);
                for (int hour = firstHour; hour <= lastHour; hour++)
                {
                    Label tick = Ui.Label((hour % 24).ToString("00") + ":00", 9, false);
                    tick.ForeColor = Ui.Muted;
                    tick.Location = new Point(154 + (hour - firstHour) * 120, 14);
                    canvas.Controls.Add(tick);
                }

                for (int i = 0; i < channels.Count; i++)
                {
                    Channel channel = channels[i];
                    int rowTop = 43 + i * 58;
                    Panel band = new Panel
                    {
                        Location = new Point(0, rowTop),
                        Size = new Size(width, 57),
                        BackColor = GetTimelineBackground(i)
                    };
                    canvas.Controls.Add(band);
                    Label channelName = Ui.Label(channel.ChannelNum + "  " + channel.Name, 9, true);
                    channelName.Location = new Point(10, 17);
                    band.Controls.Add(channelName);

                    List<Schedule> rowEntries = entries.Where(s => s.ChannelId == channel.ChannelId)
                        .OrderBy(s => StartOf(s)).ToList();
                    foreach (Schedule entry in rowEntries)
                    {
                        Programme programme = entry.Programme!;
                        double startMinutes = VisibleStartMinutes(entry, day);
                        int x = 154 + (int)(startMinutes - firstHour * 60) * 2;
                        int itemWidth = Math.Max(24, (int)((EndOf(entry) - day).TotalMinutes - startMinutes) * 2 - 4);
                        Button item = new Button
                        {
                            Text = StartOf(entry).ToString("HH:mm") + "\n" + programme.Title,
                            TextAlign = ContentAlignment.MiddleLeft,
                            Location = new Point(x, 7),
                            Size = new Size(itemWidth, 44),
                            BackColor = Ui.PaleBlue,
                            ForeColor = Ui.Ink,
                            FlatStyle = FlatStyle.Flat,
                            Font = new Font("Segoe UI", 8, FontStyle.Regular),
                            Cursor = Cursors.Hand
                        };
                        item.FlatAppearance.BorderColor = Ui.Border;
                        item.FlatAppearance.MouseOverBackColor = ColorTranslator.FromHtml("#BFDBFE");
                        item.FlatAppearance.MouseDownBackColor = ColorTranslator.FromHtml("#93C5FD");
                        Schedule clickedEntry = entry;
                        Programme selectedProgramme = programme;
                        Channel selectedChannel = channel;
                        item.Click += delegate { ShowDetails(clickedEntry, selectedProgramme, selectedChannel); };
                        band.Controls.Add(item);
                    }
                }
                if (entries.Count > 0)
                {
                    Schedule first = entries[0];
                    Channel? c = channels.Find(x => x.ChannelId == first.ChannelId);
                    if (c != null) ShowDetails(first, first.Programme!, c);
                    else ShowEmptyDetails();
                }
            }
            catch (Exception error) { Feedback.Error(error); }
            finally
            {
                if (version == loadVersion && !IsDisposed) loadingTimeline.Visible = false;
            }
        }

        private void ShowDetails(Schedule entry, Programme programme, Channel channel)
        {
            selectedEntry = entry;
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
            }

            detailTime.Text = "Time: " + StartOf(entry).ToString("dd MMM yyyy, HH:mm") +
                " - " + EndOf(entry).ToString("HH:mm");
            if (EndOf(entry).Date > StartOf(entry).Date)
            {
                detailTime.Text += " (next day)";
            }
            detailChannel.Text = "Channel: " + channel.ChannelNum + " " + channel.Name;
            detailGenre.Text = "Genre: " + genreName;
            detailRating.Text = "Audience rating: " + audienceRatingDisplay.format(programme.AudienceRating);
            detailDescription.Text = programme.Description ?? "";
        }

        private void ShowEmptyDetails()
        {
            selectedEntry = null;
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
            catch (Exception error) { Feedback.Error(error); }
        }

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
            catch (Exception error) { Feedback.Error(error); }
        }

        private async void DeleteBroadcast()
        {
            Schedule? entry = selectedEntry;
            if (entry == null) return;
            string title = entry.Programme?.Title ?? "this broadcast";
            if (!Feedback.Confirm(this, "Delete broadcast?",
                "Remove '" + title + "' at " + StartOf(entry).ToString("HH:mm") + " from the schedule?",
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
            catch (Exception error) { Feedback.Error(error); }
        }

        private static Color GetTimelineBackground(int rowIndex)
        {
            if (rowIndex % 2 == 0)
            {
                return Color.White;
            }
            else
            {
                return Color.FromArgb(249, 252, 255);
            }
        }
    }

    // Add a broadcast (all fields) or change an existing broadcast's times (times only).
    public class BroadcastDialog : Form
    {
        private readonly ComboBox channel = Ui.Combo();
        private readonly ComboBox programme = Ui.Combo();
        private readonly DateTimePicker day = new DateTimePicker();
        private readonly DateTimePicker start = new DateTimePicker();
        private readonly DateTimePicker end = new DateTimePicker();

        public int ChannelId { get; private set; }
        public int ProgrammeId { get; private set; }
        public DateTime BroadcastDate { get; private set; }
        public TimeSpan StartTime { get; private set; }
        public TimeSpan EndTime { get; private set; }

        private readonly List<Programme> programmeList;
        private readonly Label endLabel = Ui.Label("End time (from duration)", 9, false);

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

            popupStyle.configure(this, windowTitle, new Size(540, 505));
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

            Panel tile = popupStyle.createIconTile(headerIcon, "blue", Ui.PaleBlue);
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
                programme.Items.Add(new ListChoice(p.ProgrammeId, p.Title + " (" + Ui.DurationText(p.DurationMinutes) + ")"));

            day.Format = DateTimePickerFormat.Custom;
            day.CustomFormat = "ddd dd MMM yyyy";
            start.Format = DateTimePickerFormat.Custom;
            start.CustomFormat = "HH:mm";
            start.ShowUpDown = true;
            end.Format = DateTimePickerFormat.Custom;
            end.CustomFormat = "HH:mm";
            end.ShowUpDown = true;
            end.Enabled = false;

            addBroadcastField(card, channel, Ui.Label("Channel", 10, true), "radio", 20, 86, 468, 0);
            addBroadcastField(card, programme, Ui.Label("Programme", 10, true), "clapperboard", 20, 156, 468, 1);
            addBroadcastField(card, day, Ui.Label("Date", 10, true), "calendar", 20, 226, 468, 2);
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

            FlowLayoutPanel footer = popupStyle.createFooter();
            footer.TabIndex = 1;
            Button save = Ui.IconButton("Save", "check", true);
            save.Click += Save;
            popupStyle.addAction(footer, save, 1);
            save.Width = 144;
            Button cancel = Ui.IconButton("Cancel", "x", false, "muted");
            cancel.DialogResult = DialogResult.Cancel;
            popupStyle.addAction(footer, cancel, 0);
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

        private static TimeSpan ToMinutes(DateTime value)
        {
            return new TimeSpan(value.Hour, value.Minute, 0);
        }

        private Programme? SelectedProgramme()
        {
            if (programme.SelectedItem is not ListChoice choice || choice.Id == null) return null;
            return programmeList.FirstOrDefault(p => p.ProgrammeId == choice.Id);
        }

        // Start time plus the programme's duration; it can pass midnight (e.g. 23:00 + 2h50 = 01:50)
        private void ShowEndTime()
        {
            Programme? chosen = SelectedProgramme();
            if (chosen == null || chosen.DurationMinutes < 1)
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