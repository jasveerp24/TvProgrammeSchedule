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
        private readonly GenreService genreService;
        private readonly CheckedListBox genreChoices = new CheckedListBox();
        private int selectionVersion;
        private bool genresLoading;
        private bool saving;
        private int editingId;

        public ChannelForm(AuthenticationService currentUser, DbContextOptions<TvScheduleContext> options)
        {
            InitializeComponent();
            Permissions.Require(Permissions.CanView(currentUser));
            session = currentUser;
            channelService = new ChannelService(options);
            genreService = new GenreService(options);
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
                BuildFilterBar(), Ui.TwoColumnContent(left, right), "radio"));

            Ui.AddTextColumn(grid, "Number", "#", 12);
            Ui.AddTextColumn(grid, "Name", "Channel", 50);
            Ui.AddTextColumn(grid, "Timezone", "Timezone", 30);
            if (canEdit)
            {
                Ui.AddActionColumn(grid, "Edit", "Edit");
                Ui.AddActionColumn(grid, "Delete", "Delete");
            }
            grid.SelectionChanged += delegate { ShowSelected(); };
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
            Button refresh = Ui.Button("Refresh", false);
            refresh.Location = new Point(450, 4);
            refresh.Width = 90;
            refresh.Click += async delegate
            {
                if (!saving) await LoadChannelsAsync(true);
            };
            filter.Controls.Add(refresh);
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
            card.Controls.Add(editorTitle);
            Ui.EditorPanel(card, editorTitle, "radio");
            number.Minimum = 1;
            number.Maximum = 9999;
            number.Value = 1;
            // Pick a timezone from the list or type one (e.g. GMT+4 is saved as UTC+4)
            timezone.DropDownStyle = ComboBoxStyle.DropDown;
            foreach (string value in ChannelService.Timezones) timezone.Items.Add(value);
            int y = 66;
            y = Ui.FieldRow(card, y, ("Channel name", name));
            y = Ui.FieldRow(card, y, ("Number", number), ("Timezone", timezone));
            name.ReadOnly = !canEdit;
            number.Enabled = canEdit;
            timezone.Enabled = canEdit;

            genreChoices.Height = 110;
            genreChoices.CheckOnClick = true;
            genreChoices.DisplayMember = "Name";
            genreChoices.Enabled = canEdit;
            y = Ui.FieldRow(card, y, ("Supported genres (optional)", genreChoices));

            if (canEdit)
            {
                Button save = Ui.IconButton("Save", "check", true, "white");
                save.Click += Save;
                Button cancel = Ui.Button("Clear", false);
                cancel.Click += delegate { ClearEditor(); };
                y = Ui.ButtonRow(card, y + 6, save, cancel);
            }

            // Divider separates the channel's own fields from the read-only list of today's broadcasts.
            Panel divider = new Panel { BackColor = Ui.Border, Height = 1, Location = new Point(14, y + 2),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            card.Controls.Add(divider);
            card.Resize += delegate { divider.Width = Math.Max(100, card.ClientSize.Width - 28); };
            associated.Height = 120;
            associated.Font = new Font("Segoe UI", 9);
            associated.IntegralHeight = false;
            // Message shows inside the empty list box rather than below it.
            emptyMessage.ForeColor = Ui.Muted;
            emptyMessage.BackColor = Color.White;
            emptyMessage.MaximumSize = new Size(200, 0);
            card.Controls.Add(emptyMessage);
            int listTop = y + 12;
            Ui.FieldRow(card, listTop, ("Today's scheduled programmes", associated));
            emptyMessage.Location = new Point(28, listTop + 32);
            emptyMessage.BringToFront();
            return card;
        }

        private async Task<bool> LoadChannelsAsync(bool refresh = false)
        {
            try
            {
                if (refresh)
                {
                    await channelService.RefreshAsync();
                    await genreService.RefreshAsync();
                }
                var genres = await genreService.GetAllAsync();
                genreChoices.Items.Clear();
                foreach (var genre in genres) genreChoices.Items.Add(genre);
                allChannels = await channelService.GetAllAsync();
                FillTimezones();
                RefreshGrid();
                return true;
            }
            catch (Exception error) { Feedback.Error(error); return false; }
        }

        private void FillTimezones()
        {
            // Timezones in use, west to east
            List<string> values = allChannels.Select(c => c.Timezone).Distinct()
                .OrderBy(t => Array.IndexOf(ChannelService.Timezones, t)).ThenBy(t => t).ToList();

            string? chosen = timezoneFilter.SelectedItem as string;
            timezoneFilter.Items.Clear();
            timezoneFilter.Items.Add("All Timezones");
            foreach (string value in values) timezoneFilter.Items.Add(value);
            timezoneFilter.SelectedItem = chosen != null && values.Contains(chosen) ? chosen : "All Timezones";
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
            Channel? channel = Selected();
            if (channel == null) return;
            editingId = channel.ChannelId;
            editorTitle.Text = canEdit ? "Edit channel" : "Channel details";
            name.Text = channel.Name;
            number.Value = Math.Max(number.Minimum, Math.Min(number.Maximum, channel.ChannelNum));
            timezone.Text = channel.Timezone;
            FillBroadcasts(channel.ChannelId);
            _ = FillGenresAsync(channel.ChannelId);
        }

        private async void FillBroadcasts(int channelId)
        {
            associated.Items.Clear();
            try
            {
                // Today's broadcasts, including one carried over from last night that runs past midnight
                List<Schedule> entries = (await scheduleService.GetByDateAsync(DateTime.Today))
                    .Where(s => s.ChannelId == channelId).ToList();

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
            selectionVersion++;
            genresLoading = false;
            genreChoices.Enabled = canEdit;
            for (int i = 0; i < genreChoices.Items.Count; i++) genreChoices.SetItemChecked(i, false);
            editingId = 0;
            editorTitle.Text = canEdit ? "Add channel" : "Channel details";
            name.Text = "";
            number.Value = allChannels.Count == 0
                ? 1
                : Math.Min(number.Maximum, allChannels.Max(c => c.ChannelNum) + 1);
            timezone.Text = allChannels.Count > 0 ? allChannels[0].Timezone : "UTC+0";
            associated.Items.Clear();
        }

        private async void Save(object? sender, EventArgs e)
        {
            if (saving) return;
            try
            {
                Permissions.Require(Permissions.CanManageChannels(session));
                string channelName = name.Text.Trim();
                string channelTimezone = timezone.Text.Trim();
                int channelNumber = (int)number.Value;

                if (genresLoading)
                    throw new ArgumentException("Please wait for the current operation to finish.");
                saving = true;
                grid.Enabled = false;
                genreChoices.Enabled = false;
                var genreIds = new int[genreChoices.CheckedItems.Count];
                for (int i = 0; i < genreIds.Length; i++)
                    genreIds[i] = ((Genre)genreChoices.CheckedItems[i]!).GenreId; // the list only holds genres
                await channelService.SaveWithGenresAsync(editingId, channelName,
                    channelNumber, channelTimezone, genreIds, session);

                bool refreshed = await LoadChannelsAsync();
                Feedback.Success(refreshed ? "Channel saved."
                    : "Channel saved, but the screen could not refresh. Click Refresh.");
            }
            catch (Exception error) { Feedback.Error(error); }
            finally
            {
                saving = false;
                grid.Enabled = true;
                genreChoices.Enabled = canEdit && !genresLoading;
            }
        }

        private async Task FillGenresAsync(int channelId)
        {
            int version = ++selectionVersion;
            genresLoading = true;
            genreChoices.Enabled = false;
            try
            {
                var selectedGenres = await channelService.GetGenresAsync(channelId);
                if (version != selectionVersion || editingId != channelId || IsDisposed) return;
                for (int i = 0; i < genreChoices.Items.Count; i++)
                {
                    int id = ((Genre)genreChoices.Items[i]).GenreId;
                    bool selected = false;
                    foreach (var genre in selectedGenres)
                        if (genre.GenreId == id) selected = true;
                    genreChoices.SetItemChecked(i, selected);
                }
                genresLoading = false;
            }
            catch (Exception error)
            {
                // Keep saving blocked if assignments could not be read, avoiding accidental removal.
                if (version == selectionVersion && !IsDisposed) Feedback.Error(error);
            }
            finally
            {
                if (version == selectionVersion && !IsDisposed)
                    genreChoices.Enabled = canEdit && !saving && !genresLoading;
            }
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
                    if (!await channelService.DeleteAsync(c.ChannelId))
                        throw new ArgumentException("This channel no longer exists.");
                    bool refreshed = await LoadChannelsAsync();
                    Feedback.Success(refreshed ? "Channel deleted."
                        : "Channel deleted, but the screen could not refresh. Click Refresh.");
                }
                catch (Exception error) { Feedback.Error(error); }
            }
        }
    }
}
