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
    // Task 20: Catalogue, filters, details, associated broadcasts and authorised CRUD.
    public partial class ChannelForm : Form
    {
        private readonly SessionContext user;
        private readonly IChannelGuruData data;
        private readonly bool canEdit;
        private readonly DataGridView grid = Ui.Grid();
        private readonly TextBox search = Ui.TextBox("Search channels");
        private readonly ComboBox typeFilter = Ui.Combo("All Types");
        private readonly ComboBox onAirFilter = Ui.Combo("All Statuses", "On Air", "Off Air");
        private readonly TextBox name = Ui.TextBox("Channel name");
        private readonly ComboBox type = Ui.Combo("General Entertainment", "Lifestyle", "Documentary", "Factual", "Children", "News", "Sport", "Other");
        private readonly ComboBox source = Ui.Combo("Internal", "External (Partner)");
        private readonly CheckBox onAir = new CheckBox { Text = "On air", AutoSize = true };
        private readonly Label editorTitle = Ui.Label("Channel details", 11, true);
        private readonly ListBox associated = new ListBox();
        private readonly Label emptyMessage = Ui.Label("", 9, false);
        private readonly Label emptyList = Ui.Label("No channels available for these filters.", 10, false);
        private int editingId;

        public ChannelForm(SessionContext currentUser, IChannelGuruData repository)
        {
            InitializeComponent();
            Text = "Preview records: changes are temporary and not saved to SQL.";
            Permissions.Require(Permissions.CanView(currentUser));
            user = currentUser;
            data = repository;
            canEdit = Permissions.CanManageChannels(user);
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

            Ui.AddTextColumn(grid, "Number", "#", 7);
            Ui.AddTextColumn(grid, "Name", "Channel", 32);
            Ui.AddTextColumn(grid, "Type", "Type", 23);
            Ui.AddTextColumn(grid, "Source", "Schedule Source", 22);
            Ui.AddTextColumn(grid, "Status", "Status", 14);
            if (canEdit)
            {
                Ui.AddActionColumn(grid, "Edit", "Edit");
                Ui.AddActionColumn(grid, "Delete", "Delete");
            }
            grid.SelectionChanged += delegate { ShowSelected(); };
            grid.CellContentClick += GridAction;
            search.TextChanged += delegate { RefreshGrid(); };
            typeFilter.SelectedIndexChanged += delegate { RefreshGrid(); };
            onAirFilter.SelectedIndexChanged += delegate { RefreshGrid(); };

            FillTypes();
            RefreshGrid();
        }

        private Panel BuildFilterBar()
        {
            Panel filter = Ui.FilterPanel();
            Panel searchField = Ui.SearchBox(search, 250);
            searchField.Location = new Point(0, 4);
            filter.Controls.Add(searchField);
            typeFilter.Location = new Point(261, 4);
            typeFilter.Width = 150;
            filter.Controls.Add(typeFilter);
            onAirFilter.Location = new Point(422, 4);
            onAirFilter.Width = 150;
            filter.Controls.Add(onAirFilter);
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
            Ui.FieldLabel(card, "Type", 101);
            Ui.Field(card, type, 120);
            Ui.FieldLabel(card, "Schedule source", 155);
            Ui.Field(card, source, 175);
            onAir.Location = new Point(14, 212);
            card.Controls.Add(onAir);
            name.ReadOnly = !canEdit;
            type.Enabled = canEdit;
            source.Enabled = canEdit;
            onAir.Enabled = canEdit;

            if (canEdit)
            {
                Button save = Ui.Button("Save", true);
                save.Location = new Point(14, 249);
                save.Width = 104;
                save.Click += Save;
                card.Controls.Add(save);
                Button cancel = Ui.Button("Clear", false);
                cancel.Location = new Point(125, 249);
                cancel.Width = 100;
                cancel.Click += delegate { ClearEditor(); };
                card.Controls.Add(cancel);
            }

            Label broadcasts = Ui.Label("Today's scheduled programmes", 10, true);
            int broadcastsTop = 251;
            if (canEdit)
            {
                broadcastsTop = 306;
            }
            broadcasts.Location = new Point(14, broadcastsTop);
            card.Controls.Add(broadcasts);
            int associatedTop = 281;
            if (canEdit)
            {
                associatedTop = 335;
            }
            associated.Location = new Point(14, associatedTop);
            associated.Size = new Size(220, 162);
            associated.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            associated.Font = new Font("Segoe UI", 9);
            associated.BorderStyle = BorderStyle.FixedSingle;
            card.Controls.Add(associated);
            int emptyTop = 453;
            if (canEdit)
            {
                emptyTop = 508;
            }
            emptyMessage.Location = new Point(14, emptyTop);
            emptyMessage.ForeColor = Ui.Muted;
            emptyMessage.MaximumSize = new Size(225, 0);
            card.Controls.Add(emptyMessage);
            return card;
        }

        private void FillTypes()
        {
            List<string> values = data.GetChannels(user).Select(c => c.Type).Distinct().OrderBy(t => t).ToList();
            typeFilter.Items.Clear();
            typeFilter.Items.Add("All Types");
            foreach (string value in values) typeFilter.Items.Add(value);
            typeFilter.SelectedIndex = 0;
        }

        private void RefreshGrid()
        {
            if (typeFilter.SelectedItem == null || onAirFilter.SelectedItem == null) return;
            try
            {
                List<Channel> channels = data.GetChannels(user);
                string term = search.Text.Trim();
                string chosenType = typeFilter.SelectedItem.ToString();
                channels = channels.Where(c =>
                    (term.Length == 0 || c.Name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0) &&
                    (chosenType == "All Types" || c.Type == chosenType) &&
                    (onAirFilter.SelectedIndex == 0 || (onAirFilter.SelectedIndex == 1 && c.OnAir) ||
                     (onAirFilter.SelectedIndex == 2 && !c.OnAir))).OrderBy(c => c.Name).ToList();

                grid.Rows.Clear();
                foreach (Channel c in channels)
                {
                    string channelStatus = "Off Air";
                    if (c.OnAir)
                    {
                        channelStatus = "On Air";
                    }
                    int row = grid.Rows.Add(c.Id, c.Name, c.Type, c.ScheduleSource, channelStatus);
                    grid.Rows[row].Tag = c;
                }
                emptyList.Visible = channels.Count == 0;
                if (channels.Count == 0)
                {
                    emptyMessage.Text = "No channels match these filters.";
                }
                else
                {
                    emptyMessage.Text = "";
                }
                if (channels.Count == 0) ClearEditor();
                else { grid.Rows[0].Selected = true; ShowSelected(); }
            }
            catch (Exception error) { Feedback.Error(error); }
        }

        private Channel Selected()
        {
            if (grid.CurrentRow == null)
            {
                return null;
            }
            else
            {
                return grid.CurrentRow.Tag as Channel;
            }
        }

        private void ShowSelected()
        {
            Channel channel = Selected();
            if (channel == null) return;
            editingId = channel.Id;
            if (canEdit)
            {
                editorTitle.Text = "Edit channel";
            }
            else
            {
                editorTitle.Text = "Channel details";
            }
            name.Text = channel.Name;
            if (!type.Items.Contains(channel.Type)) type.Items.Add(channel.Type);
            if (!source.Items.Contains(channel.ScheduleSource)) source.Items.Add(channel.ScheduleSource);
            type.SelectedItem = channel.Type;
            source.SelectedItem = channel.ScheduleSource;
            onAir.Checked = channel.OnAir;
            FillBroadcasts(channel.Id);
        }

        private void FillBroadcasts(int channelId)
        {
            associated.Items.Clear();
            List<ScheduleEntry> entries = data.GetSchedules(user)
                .Where(s => s.ChannelId == channelId && s.Start.Date == DateTime.Today).OrderBy(s => s.Start).ToList();
            List<Programme> programmes = data.GetProgrammes(user);
            foreach (ScheduleEntry item in entries)
            {
                Programme programme = programmes.Find(p => p.Id == item.ProgrammeId);
                associated.Items.Add(item.Start.ToString("HH:mm") + "  " +
                    GetProgrammeTitle(programme));
            }
            if (entries.Count == 0) associated.Items.Add("No broadcasts scheduled today.");
        }

        private static string GetProgrammeTitle(Programme programme)
        {
            if (programme == null)
            {
                return "Unknown programme";
            }
            else
            {
                return programme.Title;
            }
        }

        private void ClearEditor()
        {
            editingId = 0;
            if (canEdit)
            {
                editorTitle.Text = "Add channel";
            }
            else
            {
                editorTitle.Text = "Channel details";
            }
            name.Text = "";
            type.SelectedIndex = 0;
            source.SelectedIndex = 0;
            onAir.Checked = true;
            associated.Items.Clear();
        }

        private void Save(object sender, EventArgs e)
        {
            try
            {
                Permissions.Require(Permissions.CanManageChannels(user));
                Channel channel = new Channel
                {
                    Id = editingId, Name = name.Text, Type = type.Text,
                    ScheduleSource = source.Text, OnAir = onAir.Checked
                };
                data.SaveChannel(user, channel);
                FillTypes();
                RefreshGrid();
                Feedback.Success("Channel saved to the preview catalogue (not SQL).");
            }
            catch (Exception error) { Feedback.Error(error); }
        }

        private void GridAction(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || !canEdit) return;
            Channel c = grid.Rows[e.RowIndex].Tag as Channel;
            if (c == null) return;
            if (grid.Columns[e.ColumnIndex].Name == "Edit")
            {
                grid.CurrentCell = grid.Rows[e.RowIndex].Cells[0];
                ShowSelected();
            }
            else if (grid.Columns[e.ColumnIndex].Name == "Delete")
            {
                if (MessageBox.Show("Delete '" + c.Name + "'?", "Confirm delete",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                try
                {
                    data.DeleteChannel(user, c.Id);
                    FillTypes();
                    RefreshGrid();
                    Feedback.Success("Preview channel deleted (not SQL).");
                }
                catch (Exception error) { Feedback.Error(error); }
            }
        }
    }
}
