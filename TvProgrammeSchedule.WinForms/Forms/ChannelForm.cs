using System;
using System.Collections.Generic;
using System.Diagnostics;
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
        private List<Channel> allChannels = new List<Channel>();
        private readonly GenreService genreService;
        private readonly ChannelPageDataLoader pageDataLoader;
        private readonly CheckedListBox genreChoices = new CheckedListBox();
        private Button? saveButton;
        private Button? clearButton;
        private Button? addChannelButton;
        private int selectionVersion;
        private bool genresLoading;
        private bool loading;
        private bool saving;
        private TimeSpan lastLoadDuration;
        private int editingId;
        private EditorTransition editorMotion = null!;
        private bool editorInitialized;
        private bool refreshing;

        public ChannelForm(AuthenticationService currentUser, DbContextOptions<TvScheduleContext> options)
        {
            InitializeComponent();
            Permissions.Require(Permissions.CanView(currentUser));
            session = currentUser;
            channelService = new ChannelService(options);
            genreService = new GenreService(options);
            scheduleService = new ScheduleService(options);
            pageDataLoader = new ChannelPageDataLoader(
                () => channelService.GetAllAsync(),
                () => genreService.GetAllAsync(),
                () => channelService.RefreshAsync(),
                () => genreService.RefreshAsync());
            canEdit = Permissions.CanManageChannels(session);
            Dock = DockStyle.Fill;
            BackColor = Ui.Background;

            Panel left = Ui.Card();
            left.Padding = new Padding(5);
            left.Controls.Add(grid);
            Ui.setEmptyText(grid, "No channels available for these filters.");
            Panel right = BuildEditor();
            Controls.Add(Ui.PageLayout("Channels", "Browse and manage your channels",
                BuildFilterBar(), Ui.TwoColumnContent(left, right), "radio-tower",
                async () => { if (!saving && !loading) await LoadChannelsAsync(true); }));

            Ui.AddTextColumn(grid, "Number", "#", 12);
            Ui.AddTextColumn(grid, "Name", "Channel", 50);
            Ui.AddTextColumn(grid, "Timezone", "Timezone", 30);
            if (canEdit)
            {
                Ui.AddActionColumn(grid, "Edit", "Edit");
                Ui.AddActionColumn(grid, "Delete", "Delete");
            }
            grid.CurrentCellChanged += delegate { if (!refreshing) ShowSelected(); };
            grid.CellContentClick += GridAction;
            search.TextChanged += delegate { RefreshGrid(); };
            timezoneFilter.SelectedIndexChanged += delegate { RefreshGrid(); };

            ClearEditor();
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
                addChannelButton = Ui.IconButton("Add Channel", "plus", true, "white");
                addChannelButton.Name = "addAction";
                addChannelButton.Width = 146;
                addChannelButton.Location = new Point(650, 4);
                addChannelButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                addChannelButton.Click += delegate { if (!loading && !saving) startAdding(); };
                filter.Controls.Add(addChannelButton);
            }
            return filter;
        }

        private Panel BuildEditor()
        {
            Panel body = new Panel
            {
                BackColor = Ui.Surface,
                Padding = new Padding(14),
                Width = 260
            };
            number.Minimum = 1;
            number.Maximum = 9999;
            number.Value = 1;
            // Pick a timezone from the list or type one (e.g. GMT+4 is saved as UTC+4)
            timezone.DropDownStyle = ComboBoxStyle.DropDown;
            foreach (string value in ChannelService.Timezones) timezone.Items.Add(value);
            int y = 12;
            y = Ui.FieldRow(body, y, ("Channel name", name));
            y = Ui.FieldRow(body, y, ("Number", number), ("Timezone", timezone));
            name.ReadOnly = !canEdit;
            number.Enabled = canEdit;
            timezone.Enabled = canEdit;

            genreChoices.Height = 110;
            genreChoices.CheckOnClick = true;
            genreChoices.DisplayMember = "Name";
            genreChoices.Enabled = canEdit;
            y = Ui.FieldRow(body, y, ("Supported genres (optional)", genreChoices));

            if (canEdit)
            {
                saveButton = Ui.IconButton("Save", "check", true, "white");
                saveButton.Click += Save;
                clearButton = Ui.IconButton("Clear", "rotate-ccw", false, "muted");
                clearButton.Click += delegate { if (!loading && !saving) startAdding(); };
            }

            // Divider separates the channel's own fields from the read-only list of today's broadcasts.
            Panel divider = new Panel { BackColor = Ui.Border, Height = 1, Location = new Point(14, y + 2),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            body.Controls.Add(divider);
            body.Resize += delegate { divider.Width = Math.Max(100, body.ClientSize.Width - 28); };
            associated.Height = 120;
            associated.Font = new Font("Segoe UI", 9);
            associated.IntegralHeight = false;
            // Message shows inside the empty list box rather than below it.
            emptyMessage.ForeColor = Ui.Muted;
            emptyMessage.BackColor = Color.White;
            emptyMessage.MaximumSize = new Size(200, 0);
            body.Controls.Add(emptyMessage);
            int listTop = y + 12;
            Ui.FieldRow(body, listTop, ("Today's scheduled programmes", associated));
            emptyMessage.Location = new Point(58, listTop + 32);
            PictureBox emptyIcon = new() { Image = Ui.SmallIcon("calendar-clock", "blue", 22), Size = new Size(25, 25),
                SizeMode = PictureBoxSizeMode.CenterImage, BackColor = Color.White, Location = new Point(27, listTop + 32) };
            emptyIcon.Visible = !string.IsNullOrEmpty(emptyMessage.Text);
            emptyMessage.TextChanged += delegate { emptyIcon.Visible = !string.IsNullOrEmpty(emptyMessage.Text); };
            body.Controls.Add(emptyIcon);
            emptyIcon.BringToFront();
            emptyMessage.BringToFront();
            Panel editorCard = Ui.Card();
            editorCard.Width = 260;
            Button[] actions = Array.Empty<Button>();
            if (saveButton != null && clearButton != null)
            {
                actions = new[] { saveButton, clearButton };
            }
            editorMotion = Ui.createPinnedEditorPanel(editorCard, body, editorTitle, "radio-tower", actions);
            return editorCard;
        }

        private async Task<bool> LoadChannelsAsync(bool refresh = false)
        {
            // A page refresh already in progress owns the page snapshot. Avoid stacking
            // duplicate loads or applying an older result after a newer one.
            if (loading) return false;

            loading = true;
            UpdateBusyState();
            using IDisposable gridLoad = Ui.beginGridLoad(grid);

            try
            {
                ChannelPageLoadResult result = await pageDataLoader.LoadAsync(refresh);
                if (IsDisposed || Disposing) return false;

                // Apply both collections only after both concurrent operations succeed.
                // This prevents the page showing channels with a stale/empty genre list.
                allChannels = result.Channels;
                HashSet<int> checkedGenreIds = new HashSet<int>();
                if (editingId == 0)
                {
                    foreach (Genre checkedGenre in genreChoices.CheckedItems) checkedGenreIds.Add(checkedGenre.GenreId);
                }
                genreChoices.Items.Clear();
                foreach (Genre genre in result.Genres)
                    genreChoices.Items.Add(genre, checkedGenreIds.Contains(genre.GenreId));

                refreshing = true;
                try
                {
                    FillTimezones();
                }
                finally
                {
                    refreshing = false;
                }
                RefreshGrid(true);

                lastLoadDuration = result.Elapsed;
                Debug.WriteLine(
                    $"Channels page data loaded in {lastLoadDuration.TotalMilliseconds:F1} ms " +
                    $"({allChannels.Count} channels, {result.Genres.Count} genres; refresh={refresh}).");
                return true;
            }
            catch (Exception error)
            {
                // Task.WhenAll waits for both operations; multiple failures are retained
                // as an AggregateException. Feedback sanitises provider error details.
                Feedback.Error(error);
                return false;
            }
            finally
            {
                loading = false;
                UpdateBusyState();
            }
        }

        private void UpdateBusyState()
        {
            bool operationBusy = loading || saving;

            grid.Enabled = !operationBusy;
            search.Enabled = !operationBusy;
            timezoneFilter.Enabled = !operationBusy;
            name.Enabled = canEdit && !operationBusy;
            number.Enabled = canEdit && !operationBusy;
            timezone.Enabled = canEdit && !operationBusy;
            genreChoices.Enabled = canEdit && !operationBusy && !genresLoading;

            if (saveButton != null)
                saveButton.Enabled = canEdit && !operationBusy && !genresLoading;
            if (clearButton != null)
                clearButton.Enabled = canEdit && !operationBusy;
            if (addChannelButton != null)
                addChannelButton.Enabled = canEdit && !operationBusy;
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
            if (chosen != null && values.Contains(chosen)) timezoneFilter.SelectedItem = chosen;
            else timezoneFilter.SelectedItem = "All Timezones";
        }

        private void RefreshGrid(bool reloadEditor = false)
        {
            if (timezoneFilter.SelectedItem == null) return;
            string term = search.Text.Trim();
            string chosenTimezone = timezoneFilter.SelectedItem.ToString() ?? "All Timezones";

            List<Channel> channels = allChannels.Where(c =>
                (term.Length == 0 || c.Name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 ||
                 c.ChannelNum.ToString() == term) &&
                (chosenTimezone == "All Timezones" || c.Timezone == chosenTimezone))
                .OrderBy(c => c.ChannelNum).ToList();

            if (refreshing) return;
            refreshing = true;
            try
            {
                grid.Rows.Clear();
                foreach (Channel c in channels)
                {
                    int row = grid.Rows.Add(c.ChannelNum, c.Name, c.Timezone);
                    grid.Rows[row].Tag = c;
                }
                EditorTransition.restoreSelection<Channel>(grid, editingId, canEdit, record => record.ChannelId);
            }
            finally
            {
                refreshing = false;
            }

            if (!canEdit)
            {
                if (grid.CurrentRow == null) ClearEditor();
                else ShowSelected();
                return;
            }
            if (editingId != 0)
            {
                Channel? record = allChannels.FirstOrDefault(item => item.ChannelId == editingId);
                if (record == null) ClearEditor();
                else if (reloadEditor) showRecord(record);
            }
            else if (!editorInitialized && reloadEditor)
            {
                ClearEditor();
            }
            if (reloadEditor) editorInitialized = true;
        }

        private Channel? Selected()
        {
            return grid.CurrentRow?.Tag as Channel;
        }

        private void ShowSelected()
        {
            Channel? channel = Selected();
            if (channel == null) return;
            if (canEdit && editingId == channel.ChannelId) return;
            showRecord(channel);
        }

        private void showRecord(Channel channel)
        {
            editingId = channel.ChannelId;
            if (canEdit) editorMotion.setMode("Edit", "Edit channel");
            else editorMotion.setMode("Details", "Channel details");
            name.Text = channel.Name;
            number.Value = Math.Max(number.Minimum, Math.Min(number.Maximum, channel.ChannelNum));
            timezone.Text = channel.Timezone;
            FillBroadcasts(channel.ChannelId);
            _ = FillGenresAsync(channel.ChannelId);
        }

        private async void FillBroadcasts(int channelId)
        {
            associated.Items.Clear();
            emptyMessage.Text = "";
            try
            {
                // Today's broadcasts, including one carried over from last night that runs past midnight
                List<Schedule> entries = await scheduleService.GetByDateAsync(DateTime.Today, channelId);

                // The user may have selected another channel while this was loading
                if (editingId != channelId || IsDisposed || Disposing) return;

                associated.Items.Clear();
                foreach (Schedule item in entries)
                {
                    string title = item.Programme?.Title ?? "Unknown programme";
                    associated.Items.Add(PreferencesService.formatTime(DateTime.Today.Add(item.StartTime)) + "  " + title);
                }
                if (entries.Count == 0) emptyMessage.Text = "No broadcasts scheduled today.";
            }
            catch (Exception error)
            {
                Feedback.Error(error);
            }
        }

        private void startAdding()
        {
            ClearEditor();
            name.Focus();
        }

        private void ClearEditor()
        {
            bool wasRefreshing = refreshing;
            refreshing = true;
            try
            {
                grid.CurrentCell = null;
                grid.ClearSelection();
            }
            finally
            {
                refreshing = wasRefreshing;
            }
            selectionVersion++;
            genresLoading = false;
            for (int i = 0; i < genreChoices.Items.Count; i++) genreChoices.SetItemChecked(i, false);
            editingId = 0;
            if (canEdit) editorMotion.setMode("Add", "Add channel");
            else editorMotion.setMode("Details", "Channel details");
            name.Text = "";
            number.Value = 1;
            timezone.Text = "UTC+0";
            if (allChannels.Count > 0)
            {
                number.Value = Math.Min(number.Maximum, allChannels.Max(c => c.ChannelNum) + 1);
                timezone.Text = allChannels[0].Timezone;
            }
            associated.Items.Clear();
            if (canEdit) emptyMessage.Text = "Save the channel to view scheduled programmes.";
            else emptyMessage.Text = "Select a channel to view scheduled programmes.";
            UpdateBusyState();
        }

        private async void Save(object? sender, EventArgs e)
        {
            if (saving) return;
            if (loading)
            {
                Feedback.Warning("Please wait for the Channels page to finish refreshing before saving.");
                return;
            }

            try
            {
                Permissions.Require(Permissions.CanManageChannels(session));
                string channelName = name.Text.Trim();
                string channelTimezone = timezone.Text.Trim();
                int channelNumber = (int)number.Value;

                if (genresLoading)
                    throw new ArgumentException("Please wait for the current operation to finish.");
                saving = true;
                UpdateBusyState();
                var genreIds = new int[genreChoices.CheckedItems.Count];
                for (int i = 0; i < genreIds.Length; i++)
                    genreIds[i] = ((Genre)genreChoices.CheckedItems[i]!).GenreId; // the list only holds genres
                bool creating = editingId == 0;
                await channelService.SaveWithGenresAsync(editingId, channelName,
                    channelNumber, channelTimezone, genreIds, session);

                bool refreshed = await LoadChannelsAsync();
                if (creating) ClearEditor();
                if (refreshed) Feedback.Success("Channel saved.");
                else Feedback.Success("Channel saved, but the screen could not refresh. Click Refresh.");
            }
            catch (Exception error)
            {
                Feedback.Error(error);
            }
            finally
            {
                saving = false;
                UpdateBusyState();
            }
        }

        private async Task FillGenresAsync(int channelId)
        {
            int version = ++selectionVersion;
            genresLoading = true;
            UpdateBusyState();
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
                    UpdateBusyState();
            }
        }

        private async void GridAction(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || !canEdit || loading || saving) return;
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
                saving = true;
                UpdateBusyState();
                try
                {
                    Permissions.Require(Permissions.CanManageChannels(session));
                    if (!await channelService.DeleteAsync(c.ChannelId))
                        throw new ArgumentException("This channel no longer exists.");
                    bool refreshed = await LoadChannelsAsync();
                    if (refreshed) Feedback.Success("Channel deleted.");
                    else Feedback.Success("Channel deleted, but the screen could not refresh. Click Refresh.");
                }
                catch (Exception error)
                {
                    Feedback.Error(error);
                }
                finally
                {
                    saving = false;
                    UpdateBusyState();
                }
            }
        }
    }
}
