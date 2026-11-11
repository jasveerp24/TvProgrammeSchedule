using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using TvProgrammeSchedule.Core.Preview;
using TvProgrammeSchedule.Core.Preview.Data;
using TvProgrammeSchedule.WinForms.Forms;
using TvProgrammeSchedule.Core.Preview.Models;

namespace TvProgrammeSchedule.WinForms.Forms
{
    // Task 18: Read-only television schedule UI.
    // Schedule publishing/editing is left to the teammate who owns that service.
    public partial class ScheduleForm : Form
    {
        private readonly SessionContext user;
        private readonly IChannelGuruData data;
        private readonly Panel timeline = new Panel();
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

        public ScheduleForm(SessionContext currentUser, IChannelGuruData repository)
        {
            InitializeComponent();
            Text = "Preview schedule: entries are demonstration records, not live SQL data.";
            Permissions.Require(Permissions.CanView(currentUser));
            user = currentUser;
            data = repository;
            Dock = DockStyle.Fill;
            BackColor = Ui.Background;

            Panel left = Ui.Card();
            left.Padding = new Padding(0);
            timeline.Dock = DockStyle.Fill;
            timeline.AutoScroll = true;
            timeline.BackColor = Color.White;
            left.Controls.Add(timeline);
            Panel right = BuildDetails();
            Controls.Add(Ui.PageLayout("Schedule", "PREVIEW SCHEDULE: entries are not loaded from SQL",
                BuildFilters(), Ui.TwoColumnContent(left, right)));

            FillChannels();
            date.Value = DateTime.Today;
            date.ValueChanged += delegate { RefreshTimeline(); };
            channelFilter.SelectedIndexChanged += delegate { RefreshTimeline(); };
            search.TextChanged += delegate { RefreshTimeline(); };
            RefreshTimeline();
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

            if (Permissions.CanManageSchedule(user))
            {
                Button manage = Ui.Button("Manage Schedule", true);
                manage.Location = new Point(655, 4);
                manage.Width = 145;
                manage.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                manage.Click += delegate
                {
                    MessageBox.Show("The scheduling editor belongs to your teammate's module. " +
                        "Connect that page during integration.", "Integration point",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                };
                panel.Controls.Add(manage);
                panel.Resize += delegate { manage.Left = panel.ClientSize.Width - manage.Width; manage.Top = 4; };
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
            Label descHeading = Ui.Label("Description", 10, true);
            descHeading.Location = new Point(13, 361);
            card.Controls.Add(descHeading);
            detailDescription.Location = new Point(13, 388);
            detailDescription.MaximumSize = new Size(220, 0);
            card.Controls.Add(detailDescription);
            return card;
        }

        private void DrawLandscape(object sender, PaintEventArgs e)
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

        private void FillChannels()
        {
            channelFilter.Items.Clear();
            channelFilter.Items.Add("All Channels");
            foreach (Channel c in data.GetChannels(user).OrderBy(c => c.Id))
                channelFilter.Items.Add(c.Name);
            channelFilter.SelectedIndex = 0;
        }

        private void RefreshTimeline()
        {
            if (channelFilter.SelectedItem == null) return;
            try
            {
                List<Channel> channels = data.GetChannels(user).OrderBy(c => c.Id).ToList();
                List<Programme> programmes = data.GetProgrammes(user);
                List<ScheduleEntry> entries = data.GetSchedules(user)
                    .Where(s => s.Start.Date == date.Value.Date)
                    .OrderBy(s => s.Start).ToList();
                string chosen = channelFilter.SelectedItem.ToString();
                if (chosen != "All Channels") channels = channels.Where(c => c.Name == chosen).ToList();
                if (chosen != "All Channels")
                    entries = entries.Where(s => channels.Any(c => c.Id == s.ChannelId)).ToList();
                string term = search.Text.Trim();
                if (term.Length != 0)
                    entries = entries.Where(s =>
                    {
                        Programme p = programmes.Find(x => x.Id == s.ProgrammeId);
                        return p != null && p.Title.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
                    }).ToList();

                while (timeline.Controls.Count > 0)
                {
                    Control oldCanvas = timeline.Controls[0];
                    timeline.Controls.RemoveAt(0);
                    oldCanvas.Dispose();
                }
                int firstHour = 6;
                int lastHour = 13;
                if (entries.Count > 0)
                {
                    firstHour = Math.Min(6, entries.Min(item => item.Start.Hour));
                    lastHour = Math.Max(13, entries.Max(item => GetEndHour(item.End)));
                }
                int width = 154 + (lastHour - firstHour + 1) * 120;
                int height = 43 + Math.Max(1, channels.Count) * 58;
                Panel canvas = new Panel { Size = new Size(width, height), BackColor = Color.White };
                timeline.Controls.Add(canvas);
                if (entries.Count == 0)
                {
                    Label emptyLabel = Ui.Label("No scheduled broadcasts found for the selected filters.", 10, false);
                    emptyLabel.Location = new Point(165, 85);
                    emptyLabel.ForeColor = Ui.Muted;
                    canvas.Controls.Add(emptyLabel);
                    ShowEmptyDetails();
                }

                Label chHeader = Ui.Label("Channel", 9, false);
                chHeader.Location = new Point(12, 14);
                chHeader.ForeColor = Ui.Muted;
                canvas.Controls.Add(chHeader);
                for (int hour = firstHour; hour <= lastHour; hour++)
                {
                    Label tick = Ui.Label(hour.ToString("00") + ":00", 9, false);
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
                    Label channelName = Ui.Label(channel.Id + "  " + channel.Name, 9, true);
                    channelName.Location = new Point(10, 17);
                    band.Controls.Add(channelName);

                    List<ScheduleEntry> rowEntries = entries.Where(s => s.ChannelId == channel.Id)
                        .OrderBy(s => s.Start).ToList();
                    foreach (ScheduleEntry entry in rowEntries)
                    {
                        Programme programme = programmes.Find(p => p.Id == entry.ProgrammeId);
                        if (programme == null) continue;
                        int x = 154 + (int)(entry.Start - date.Value.Date.AddHours(firstHour)).TotalMinutes * 2;
                        int itemWidth = Math.Max(24, (int)(entry.End - entry.Start).TotalMinutes * 2 - 4);
                        Button item = new Button
                        {
                            Text = entry.Start.ToString("HH:mm") + "\n" + programme.Title,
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
                        ScheduleEntry selectedEntry = entry;
                        Programme selectedProgramme = programme;
                        Channel selectedChannel = channel;
                        item.Click += delegate { ShowDetails(selectedEntry, selectedProgramme, selectedChannel); };
                        band.Controls.Add(item);
                    }
                }
                if (entries.Count > 0)
                {
                    ScheduleEntry first = entries[0];
                    Programme p = programmes.Find(x => x.Id == first.ProgrammeId);
                    Channel c = channels.Find(x => x.Id == first.ChannelId);
                    if (p != null && c != null) ShowDetails(first, p, c);
                    else ShowEmptyDetails();
                }
            }
            catch (Exception error) { Feedback.Error(error); }
        }

        private void ShowDetails(ScheduleEntry entry, Programme programme, Channel channel)
        {
            detailTitle.Text = programme.Title;
            detailSubtitle.Text = programme.Genre + " · " + programme.Status;
            detailTime.Text = "Time: " + entry.Start.ToString("dd MMM yyyy, HH:mm") +
                " - " + entry.End.ToString("HH:mm");
            detailChannel.Text = "Channel: " + channel.Name;
            detailGenre.Text = "Genre: " + programme.Genre;
            detailRating.Text = "Age rating: " + programme.Rating;
            detailDescription.Text = programme.Description;
        }

        private void ShowEmptyDetails()
        {
            detailTitle.Text = "No programme selected";
            detailSubtitle.Text = "Select a broadcast to see its details.";
            detailTime.Text = "";
            detailChannel.Text = "";
            detailGenre.Text = "";
            detailRating.Text = "";
            detailDescription.Text = "";
        }
        private static int GetEndHour(DateTime endTime)
        {
            int endHour = endTime.Hour;
            if (endTime.Minute > 0)
            {
                endHour++;
            }

            return endHour;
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
}
