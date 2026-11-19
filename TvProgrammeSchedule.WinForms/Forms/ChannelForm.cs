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
    // Task 20: Channel catalogue, filters, details, today's broadcasts and authorised CRUD.
    public partial class ChannelForm : Form
    {
        private readonly AuthenticationService session;
        private readonly ChannelService channelService;
        private readonly ScheduleService scheduleService;
        private readonly bool canEdit;
        private readonly DataGridView grid = Ui.Grid();
        private readonly TextBox search = Ui.TextBox("Search channels");
        private readonly ComboBox timezoneFilter = Ui.Combo("All Timezones");
        private readonly TextBox name = Ui.TextBox("Channel name");
        private readonly NumericUpDown number = new NumericUpDown();
        private readonly ComboBox timezone = Ui.Combo();
        private readonly Label editorTitle = Ui.Label("Channel details", 11, true);
        private readonly ListBox associated = new ListBox();
        private readonly Label emptyMessage = Ui.Label("", 9, false);
        private readonly Label emptyList = Ui.Label("No channels available for these filters.", 10, false);
        private List<Channel> allChannels = new List<Channel>();
        private int editingId;
        // True while the editor holds a new, unsaved channel: list refreshes must not overwrite it
        private bool adding;

        public ChannelForm(AuthenticationService currentUser, DbContextOptions<TvScheduleContext> options)
        {
            InitializeComponent();
            Permissions.Require(Permissions.CanView(currentUser));
            session = currentUser;
            channelService = new ChannelService(options);
            scheduleService = new ScheduleService(options);
            canEdit = Permissions.CanManageChannels(session);
            Dock = DockStyle.Fill;
            BackColor = Ui.Background;

            Panel left = Ui.Card();
            left.Padding = new Padding(0);
            left.Controls.Add(grid);
            emptyList.ForeColor = Ui.Muted;
            emptyList.Location = new Point(24, 65);
            left.Controls.Add(emptyList);
            emptyList.BringToFront();
            Panel right = BuildEditor();
            Controls.Add(Ui.PageLayout("Channels", "Browse and manage your channels",
                BuildFilterBar(), Ui.TwoColumnContent(left, right)));

            Ui.AddTextColumn(grid, "Number", "#", 12);
            Ui.AddTextColumn(grid, "Name", "Channel", 50);
            Ui.AddTextColumn(grid, "Timezone", "Timezone", 30);
            if (canEdit)
            {
                Ui.AddActionColumn(grid, "Edit", "Edit");
                Ui.AddActionColumn(grid, "Delete", "Delete");
            }
            grid.SelectionChanged += delegate { ShowSelected(); };
            grid.CellClick += (sender, e) =>
            {
                if (e.RowIndex < 0) return;
                adding = false;
                ShowSelected();
            };
            grid.CellContentClick += GridAction;
            search.TextChanged += delegate { RefreshGrid(); };
            timezoneFilter.SelectedIndexChanged += delegate { RefreshGrid(); };

            Load += async delegate { await LoadChannelsAsync(); };
        }

        private Panel BuildFilterBar()
        {
            Panel filter = Ui.FilterPanel();
            Panel searchField = Ui.SearchBox(search, 250);
            searchField.Location = new Point(0, 4);
            filter.Controls.Add(searchField);
            timezoneFilter.Location = new Point(261, 4);
            timezoneFilter.Width = 180;
            filter.Controls.Add(timezoneFilter);
            if (canEdit)
            {
                Button add = Ui.IconButton("Add Channel", "plus", true, "white");
                add.Width = 146;
                add.Location = new Point(650, 4);
                add.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                add.Click += delegate { ClearEditor(); };
                filter.Controls.Add(add);
                filter.Resize += delegate { add.Left = filter.ClientSize.Width - add.Width; add.Top = 4; };
            }
            return filter;
        }

        private Panel BuildEditor()
        {
            Panel card = Ui.Card();
            card.Width = 260;
            card.AutoScroll = true;
            editorTitle.Location = new Point(14, 14);
            card.Controls.Add(editorTitle);
            Ui.FieldLabel(card, "Channel name", 46);
            Ui.Field(card, name, 65);
            Ui.FieldLabel(card, "Channel number", 101);
            number.Minimum = 1;
            number.Maximum = 9999;
            number.Value = 1;
            Ui.Field(card, number, 120);
            Ui.FieldLabel(card, "Timezone", 155);
            // Pick an existing timezone or type a new one
            timezone.DropDownStyle = ComboBoxStyle.DropDown;
            Ui.Field(card, timezone, 175);
            name.ReadOnly = !canEdit;
            number.Enabled = canEdit;
            timezone.Enabled = canEdit;

            if (canEdit)
            {
                Button save = Ui.Button("Save", true);
                save.Location = new Point(14, 222);
                save.Width = 104;
                save.Click += Save;
                card.Controls.Add(save);
                Button cancel = Ui.Button("Clear", false);
                cancel.Location = new Point(125, 222);
                cancel.Width = 100;
                cancel.Click += delegate { ClearEditor(); };
                card.Controls.Add(cancel);
            }

            int broadcastsTop = canEdit ? 279 : 222;
            Label broadcasts = Ui.Label("Today's scheduled programmes", 10, true);
            broadcasts.Location = new Point(14, broadcastsTop);
            card.Controls.Add(broadcasts);
            associated.Location = new Point(14, broadcastsTop + 29);
            associated.Size = new Size(220, 140);
            associated.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            associated.Font = new Font("Segoe UI", 9);
            associated.BorderStyle = BorderStyle.FixedSingle;
            card.Controls.Add(associated);
            emptyMessage.Location = new Point(14, broadcastsTop + 179);
            emptyMessage.ForeColor = Ui.Muted;
            emptyMessage.MaximumSize = new Size(225, 0);
            card.Controls.Add(emptyMessage);
            return card;
        }

        private async Task LoadChannelsAsync()
        {
            try
            {
                allChannels = await channelService.GetAllAsync();
                FillTimezones();
                RefreshGrid();
            }
            catch (Exception error) { Feedback.Error(error); }
        }

        private void FillTimezones()
        {
            List<string> values = allChannels.Select(c => c.Timezone).Distinct().OrderBy(t => t).ToList();

            string? chosen = timezoneFilter.SelectedItem as string;
            timezoneFilter.Items.Clear();
            timezoneFilter.Items.Add("All Timezones");
            foreach (string value in values) timezoneFilter.Items.Add(value);
            timezoneFilter.SelectedItem = chosen != null && values.Contains(chosen) ? chosen : "All Timezones";

            timezone.Items.Clear();
            foreach (string value in values) timezone.Items.Add(value);
        }

        private void RefreshGrid()
        {
            if (timezoneFilter.SelectedItem == null) return;
            string term = search.Text.Trim();
            string chosenTimezone = timezoneFilter.SelectedItem.ToString() ?? "All Timezones";

            List<Channel> channels = allChannels.Where(c =>
                (term.Length == 0 || c.Name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 ||
                 c.ChannelNum.ToString() == term) &&
                (chosenTimezone == "All Timezones" || c.Timezone == chosenTimezone))
                .OrderBy(c => c.ChannelNum).ToList();

            grid.Rows.Clear();
            foreach (Channel c in channels)
            {
                int row = grid.Rows.Add(c.ChannelNum, c.Name, c.Timezone);
                grid.Rows[row].Tag = c;
            }
            emptyList.Visible = channels.Count == 0;
            emptyMessage.Text = channels.Count == 0 ? "No channels match these filters." : "";
            if (channels.Count == 0) ClearEditor();
            else { grid.Rows[0].Selected = true; ShowSelected(); }
        }

        private Channel? Selected()
        {
            return grid.CurrentRow?.Tag as Channel;
        }

        private void ShowSelected()
        {
            if (adding) return;
            Channel? channel = Selected();
            if (channel == null) return;
            editingId = channel.ChannelId;
            editorTitle.Text = canEdit ? "Edit channel" : "Channel details";
            name.Text = channel.Name;
            number.Value = Math.Max(number.Minimum, Math.Min(number.Maximum, channel.ChannelNum));
            timezone.Text = channel.Timezone;
            FillBroadcasts(channel.ChannelId);
        }

        private async void FillBroadcasts(int channelId)
        {
            associated.Items.Clear();
            try
            {
                List<Schedule> entries = await scheduleService.GetByChannelAndDateAsync(channelId, DateTime.Today);

                // The user may have selected another channel while this was loading
                if (editingId != channelId) return;

                associated.Items.Clear();
                foreach (Schedule item in entries)
                {
                    string title = item.Programme?.Title ?? "Unknown programme";
                    associated.Items.Add(DateTime.Today.Add(item.StartTime).ToString("HH:mm") + "  " + title);
                }
                if (entries.Count == 0) associated.Items.Add("No broadcasts scheduled today.");
            }
            catch (Exception error) { Feedback.Error(error); }
        }

        private void ClearEditor()
        {
            editingId = 0;
            adding = true;
            editorTitle.Text = canEdit ? "Add channel" : "Channel details";
            name.Text = "";
            number.Value = allChannels.Count == 0
                ? 1
                : Math.Min(number.Maximum, allChannels.Max(c => c.ChannelNum) + 1);
            timezone.Text = timezone.Items.Count > 0 ? timezone.Items[0]!.ToString() : "";
            associated.Items.Clear();
        }

        private async void Save(object? sender, EventArgs e)
        {
            try
            {
                Permissions.Require(Permissions.CanManageChannels(session));
                string channelName = name.Text.Trim();
                string channelTimezone = timezone.Text.Trim();
                int channelNumber = (int)number.Value;

                if (editingId == 0)
                {
                    await channelService.AddAsync(channelName, channelNumber, channelTimezone);
                }
                else if (!await channelService.UpdateAsync(editingId, channelName, channelNumber, channelTimezone))
                {
                    throw new ArgumentException("This channel no longer exists.");
                }

                adding = false;
                await LoadChannelsAsync();
                Feedback.Success("Channel saved.");
            }
            catch (Exception error) { Feedback.Error(error); }
        }

        private async void GridAction(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || !canEdit) return;
            if (grid.Rows[e.RowIndex].Tag is not Channel c) return;
            if (grid.Columns[e.ColumnIndex].Name == "Edit")
            {
                grid.CurrentCell = grid.Rows[e.RowIndex].Cells[0];
                ShowSelected();
            }
            else if (grid.Columns[e.ColumnIndex].Name == "Delete")
            {
                if (!Feedback.Confirm(this, "Delete channel?", "Delete the channel '" + c.Name + "'?",
                    "Delete", true)) return;
                try
                {
                    Permissions.Require(Permissions.CanManageChannels(session));
                    await channelService.DeleteAsync(c.ChannelId);
                    await LoadChannelsAsync();
                    Feedback.Success("Channel deleted.");
                }
                catch (Exception error) { Feedback.Error(error); }
            }
        }
    }
}