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
    // Task 19: Browse, search, filter, sort and (if permitted) manage programmes.
    public partial class ProgrammeForm : Form
    {
        private readonly SessionContext user;
        private readonly IChannelGuruData data;
        private readonly bool canEdit;
        private readonly DataGridView grid = Ui.Grid();
        private readonly TextBox search = Ui.TextBox("Search programmes");
        private readonly ComboBox genres = Ui.Combo("All Genres");
        private readonly ComboBox sorting = Ui.Combo("Title A-Z", "Title Z-A", "Duration: shortest", "Duration: longest", "Genre A-Z");
        private readonly TextBox title = Ui.TextBox("Title");
        private readonly TextBox description = Ui.TextBox("Description");
        private readonly ComboBox genre = Ui.Combo("Documentary", "News", "Lifestyle", "Music", "Children", "Sport", "Entertainment", "Other");
        private readonly NumericUpDown duration = new NumericUpDown();
        private readonly ComboBox rating = Ui.Combo("U", "PG", "12", "15", "18");
        private readonly ComboBox status = Ui.Combo("Ready", "Scheduled", "Acquired");
        private readonly Label editorTitle = Ui.Label("Programme details", 11, true);
        private readonly Label footer = Ui.Label("", 8, false);
        private readonly Label emptyList = Ui.Label("No programmes available for these filters.", 10, false);
        private int editingId;

        public ProgrammeForm(SessionContext currentUser, IChannelGuruData repository)
        {
            InitializeComponent();
            Text = "Preview records: changes are temporary and not saved to SQL.";
            Permissions.Require(Permissions.CanView(currentUser));
            user = currentUser;
            data = repository;
            canEdit = Permissions.CanManageProgrammes(user);
            BackColor = Ui.Background;
            Dock = DockStyle.Fill;

            Panel filter = BuildFilterBar();
            Panel left = Ui.Card();
            left.Padding = new Padding(0);
            left.Controls.Add(grid);
            emptyList.ForeColor = Ui.Muted;
            emptyList.Location = new Point(24, 65);
            left.Controls.Add(emptyList);
            emptyList.BringToFront();
            Panel right = BuildEditor();
            Controls.Add(Ui.PageLayout("Programmes", "PREVIEW CATALOGUE: changes are not saved to SQL",
                filter, Ui.TwoColumnContent(left, right)));

            Ui.AddTextColumn(grid, "Title", "Title", 32);
            Ui.AddTextColumn(grid, "Genre", "Genre", 21);
            Ui.AddTextColumn(grid, "Duration", "Duration", 16);
            Ui.AddTextColumn(grid, "Rating", "Rating", 10);
            Ui.AddTextColumn(grid, "Status", "Status", 17);
            if (canEdit)
            {
                Ui.AddActionColumn(grid, "Edit", "Edit");
                Ui.AddActionColumn(grid, "Delete", "Delete");
            }
            grid.SelectionChanged += delegate { ShowSelected(); };
            grid.CellContentClick += GridAction;
            search.TextChanged += delegate { RefreshGrid(); };
            genres.SelectedIndexChanged += delegate { RefreshGrid(); };
            sorting.SelectedIndexChanged += delegate { RefreshGrid(); };

            FillGenres();
            RefreshGrid();
        }

        private Panel BuildFilterBar()
        {
            Panel filter = Ui.FilterPanel();
            Panel searchField = Ui.SearchBox(search, 250);
            searchField.Location = new Point(0, 4);
            filter.Controls.Add(searchField);
            genres.Location = new Point(261, 4);
            genres.Width = 155;
            filter.Controls.Add(genres);
            sorting.Location = new Point(427, 4);
            sorting.Width = 175;
            filter.Controls.Add(sorting);

            if (canEdit)
            {
                Button add = Ui.IconButton("Add Programme", "plus", true, "white");
                add.Size = new Size(150, 31);
                add.Anchor = AnchorStyles.Right | AnchorStyles.Top;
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
            Ui.FieldLabel(card, "Title", 46);
            Ui.Field(card, title, 65);
            Ui.FieldLabel(card, "Description", 99);
            description.Multiline = true;
            description.ScrollBars = ScrollBars.Vertical;
            description.Height = 62;
            Ui.Field(card, description, 118);
            Ui.FieldLabel(card, "Genre", 190);
            Ui.Field(card, genre, 209);
            Ui.FieldLabel(card, "Duration (minutes)", 244);
            duration.Minimum = 1;
            duration.Maximum = 1440;
            duration.Value = 30;
            Ui.Field(card, duration, 264);
            Ui.FieldLabel(card, "Age rating", 300);
            Ui.Field(card, rating, 320);
            Ui.FieldLabel(card, "Status", 354);
            Ui.Field(card, status, 374);

            title.ReadOnly = !canEdit;
            description.ReadOnly = !canEdit;
            genre.Enabled = canEdit;
            rating.Enabled = canEdit;
            status.Enabled = canEdit;
            duration.Enabled = canEdit;

            if (canEdit)
            {
                Button save = Ui.Button("Save", true);
                save.Width = 107;
                save.Location = new Point(14, 421);
                save.Click += Save;
                card.Controls.Add(save);
                Button clear = Ui.Button("Clear", false);
                clear.Width = 99;
                clear.Location = new Point(129, 421);
                clear.Click += delegate { ClearEditor(); };
                card.Controls.Add(clear);
            }
            footer.ForeColor = Ui.Muted;
            int footerTop = 421;
            if (canEdit)
            {
                footerTop = 472;
            }
            footer.Location = new Point(14, footerTop);
            footer.MaximumSize = new Size(230, 0);
            card.Controls.Add(footer);
            return card;
        }

        private void FillGenres()
        {
            List<string> values = data.GetProgrammes(user).Select(p => p.Genre).Distinct().OrderBy(s => s).ToList();
            genres.Items.Clear();
            genres.Items.Add("All Genres");
            foreach (string value in values) genres.Items.Add(value);
            genres.SelectedIndex = 0;
        }

        private void RefreshGrid()
        {
            if (genres.SelectedItem == null || sorting.SelectedItem == null) return;
            try
            {
                List<Programme> list = data.GetProgrammes(user);
                string term = search.Text.Trim();
                string chosenGenre = genres.SelectedItem.ToString();
                list = list.Where(p => (term.Length == 0 || p.Title.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                    && (chosenGenre == "All Genres" || p.Genre == chosenGenre)).ToList();

                switch (sorting.SelectedIndex)
                {
                    case 1: list = list.OrderByDescending(p => p.Title).ToList(); break;
                    case 2: list = list.OrderBy(p => p.DurationMinutes).ToList(); break;
                    case 3: list = list.OrderByDescending(p => p.DurationMinutes).ToList(); break;
                    case 4: list = list.OrderBy(p => p.Genre).ThenBy(p => p.Title).ToList(); break;
                    default: list = list.OrderBy(p => p.Title).ToList(); break;
                }
                grid.Rows.Clear();
                foreach (Programme p in list)
                {
                    int row = grid.Rows.Add(p.Title, p.Genre, p.DurationMinutes + " min", p.Rating, p.Status);
                    grid.Rows[row].Tag = p;
                }
                emptyList.Visible = list.Count == 0;
                if (list.Count == 0)
                {
                    footer.Text = "No programmes available for these filters.";
                }
                else
                {
                    footer.Text = list.Count + " programme(s) displayed";
                }
                if (grid.Rows.Count == 0) ClearEditor();
                else { grid.Rows[0].Selected = true; ShowSelected(); }
            }
            catch (Exception error) { Feedback.Error(error); }
        }

        private Programme Selected()
        {
            if (grid.CurrentRow == null)
            {
                return null;
            }
            else
            {
                return grid.CurrentRow.Tag as Programme;
            }
        }

        private void ShowSelected()
        {
            Programme p = Selected();
            if (p == null) return;
            editingId = p.Id;
            if (canEdit)
            {
                editorTitle.Text = "Edit programme";
            }
            else
            {
                editorTitle.Text = "Programme details";
            }
            title.Text = p.Title;
            description.Text = p.Description;
            if (!genre.Items.Contains(p.Genre)) genre.Items.Add(p.Genre);
            genre.SelectedItem = p.Genre;
            duration.Value = Math.Max(1, Math.Min(1440, p.DurationMinutes));
            rating.SelectedItem = p.Rating;
            status.SelectedItem = p.Status;
        }

        private void ClearEditor()
        {
            editingId = 0;
            if (canEdit)
            {
                editorTitle.Text = "Add programme";
            }
            else
            {
                editorTitle.Text = "Programme details";
            }
            title.Text = "";
            description.Text = "";
            genre.SelectedIndex = 0;
            duration.Value = 30;
            rating.SelectedIndex = 0;
            status.SelectedIndex = 0;
        }

        private void Save(object sender, EventArgs e)
        {
            try
            {
                Permissions.Require(Permissions.CanManageProgrammes(user));
                Programme programme = new Programme
                {
                    Id = editingId,
                    Title = title.Text,
                    Description = description.Text,
                    Genre = genre.Text,
                    DurationMinutes = (int)duration.Value,
                    Rating = rating.Text,
                    Status = status.Text
                };
                data.SaveProgramme(user, programme);
                FillGenres();
                RefreshGrid();
                Feedback.Success("Programme saved to the preview catalogue (not SQL).");
            }
            catch (Exception error) { Feedback.Error(error); }
        }

        private void GridAction(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || !canEdit) return;
            Programme p = grid.Rows[e.RowIndex].Tag as Programme;
            if (p == null) return;
            if (grid.Columns[e.ColumnIndex].Name == "Edit")
            {
                grid.CurrentCell = grid.Rows[e.RowIndex].Cells[0];
                ShowSelected();
            }
            else if (grid.Columns[e.ColumnIndex].Name == "Delete")
            {
                if (MessageBox.Show("Delete '" + p.Title + "'?", "Confirm delete",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                try
                {
                    data.DeleteProgramme(user, p.Id);
                    FillGenres();
                    RefreshGrid();
                    Feedback.Success("Preview programme deleted (not SQL).");
                }
                catch (Exception error) { Feedback.Error(error); }
            }
        }
    }
}
