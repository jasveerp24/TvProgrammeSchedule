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
    // Task 19: Browse, search, filter, sort and (if permitted) manage programmes.
    public partial class ProgrammeForm : Form
    {
        private const string AllGenres = "All Genres";
        private const string NoRating = "(none)";

        private readonly AuthenticationService session;
        private readonly ProgrammeService programmeService;
        private readonly GenreService genreService;
        private readonly SeriesService seriesService;
        private readonly bool canEdit;
        private readonly DataGridView grid = Ui.Grid();
        private readonly TextBox search = Ui.TextBox("Search programmes");
        private readonly ComboBox genreFilter = Ui.Combo(AllGenres);
        private readonly ComboBox sorting = Ui.Combo("Title A-Z", "Title Z-A", "Broadcast: newest", "Broadcast: oldest", "Genre A-Z");
        private readonly TextBox title = Ui.TextBox("Title");
        private readonly TextBox description = Ui.TextBox("Description");
        private readonly ComboBox genre = Ui.Combo();
        private readonly ComboBox series = Ui.Combo();
        private readonly NumericUpDown season = new NumericUpDown();
        private readonly NumericUpDown episode = new NumericUpDown();
        private readonly ComboBox rating = Ui.Combo(NoRating, "U", "PG", "12", "15", "18");
        private readonly DateTimePicker broadcastDate = new DateTimePicker();
        private readonly Label editorTitle = Ui.Label("Programme details", 11, true);
        private readonly Label footer = Ui.Label("", 8, false);
        private readonly Label emptyList = Ui.Label("No programmes available for these filters.", 10, false);
        private List<Programme> allProgrammes = new List<Programme>();
        private int editingId;
        // True while the editor holds a new, unsaved programme: list refreshes must not overwrite it
        private bool adding;

        public ProgrammeForm(AuthenticationService currentUser, DbContextOptions<TvScheduleContext> options)
        {
            InitializeComponent();
            Permissions.Require(Permissions.CanView(currentUser));
            session = currentUser;
            programmeService = new ProgrammeService(options, session);
            genreService = new GenreService(options);
            seriesService = new SeriesService(options);
            canEdit = Permissions.CanManageProgrammes(session);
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
            Controls.Add(Ui.PageLayout("Programmes", "Browse and manage the programme catalogue",
                filter, Ui.TwoColumnContent(left, right)));

            Ui.AddTextColumn(grid, "Title", "Title", 30);
            Ui.AddTextColumn(grid, "Genre", "Genre", 17);
            Ui.AddTextColumn(grid, "Series", "Series", 20);
            Ui.AddTextColumn(grid, "Episode", "Episode", 10);
            Ui.AddTextColumn(grid, "Rating", "Rating", 8);
            Ui.AddTextColumn(grid, "Broadcast", "Broadcast", 15);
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
            genreFilter.SelectedIndexChanged += delegate { RefreshGrid(); };
            sorting.SelectedIndexChanged += delegate { RefreshGrid(); };

            Load += async delegate { await LoadAllAsync(); };
        }

        private Panel BuildFilterBar()
        {
            Panel filter = Ui.FilterPanel();
            Panel searchField = Ui.SearchBox(search, 250);
            searchField.Location = new Point(0, 4);
            filter.Controls.Add(searchField);
            genreFilter.Location = new Point(261, 4);
            genreFilter.Width = 155;
            filter.Controls.Add(genreFilter);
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
            // Spacing kept tight so the whole editor fits without a scrollbar on a 1280x800 (150%) screen
            Ui.FieldLabel(card, "Description", 95);
            description.Multiline = true;
            description.ScrollBars = ScrollBars.Vertical;
            description.Height = 44;
            Ui.Field(card, description, 114);
            Ui.FieldLabel(card, "Genre", 165);
            Ui.Field(card, genre, 184);
            Ui.FieldLabel(card, "Series", 214);
            Ui.Field(card, series, 233);
            Ui.FieldLabel(card, "Season / Episode (0 = none)", 263);
            season.Minimum = 0;
            season.Maximum = 999;
            season.Location = new Point(14, 283);
            season.Width = 105;
            card.Controls.Add(season);
            episode.Minimum = 0;
            episode.Maximum = 9999;
            episode.Location = new Point(129, 283);
            episode.Width = 105;
            card.Controls.Add(episode);
            Ui.FieldLabel(card, "Age rating", 313);
            Ui.Field(card, rating, 333);
            Ui.FieldLabel(card, "Broadcast date", 363);
            broadcastDate.Format = DateTimePickerFormat.Custom;
            broadcastDate.CustomFormat = "dd MMM yyyy";
            Ui.Field(card, broadcastDate, 383);

            title.ReadOnly = !canEdit;
            description.ReadOnly = !canEdit;
            genre.Enabled = canEdit;
            series.Enabled = canEdit;
            season.Enabled = canEdit;
            episode.Enabled = canEdit;
            rating.Enabled = canEdit;
            broadcastDate.Enabled = canEdit;

            int footerTop = 420;
            if (canEdit)
            {
                Button save = Ui.Button("Save", true);
                save.Width = 107;
                save.Location = new Point(14, 420);
                save.Click += Save;
                card.Controls.Add(save);
                Button clear = Ui.Button("Clear", false);
                clear.Width = 99;
                clear.Location = new Point(129, 420);
                clear.Click += delegate { ClearEditor(); };
                card.Controls.Add(clear);
                footerTop = 462;
            }
            footer.ForeColor = Ui.Muted;
            footer.Location = new Point(14, footerTop);
            footer.MaximumSize = new Size(230, 0);
            card.Controls.Add(footer);
            return card;
        }

        private async Task LoadAllAsync()
        {
            try
            {
                List<Genre> genres = await genreService.GetAllAsync();
                List<Series> seriesList = await seriesService.GetAllAsync();
                allProgrammes = await programmeService.GetAllAsync();

                // Each dropdown item shows a name but remembers the database id
                genre.Items.Clear();
                foreach (Genre g in genres) genre.Items.Add(new ListChoice(g.GenreId, g.Name));

                series.Items.Clear();
                series.Items.Add(new ListChoice(null, "(none)"));
                foreach (Series s in seriesList) series.Items.Add(new ListChoice(s.SeriesId, s.SeriesName));

                string? chosen = genreFilter.SelectedItem as string;
                genreFilter.Items.Clear();
                genreFilter.Items.Add(AllGenres);
                foreach (Genre g in genres) genreFilter.Items.Add(g.Name);
                genreFilter.SelectedItem = chosen != null && genreFilter.Items.Contains(chosen) ? chosen : AllGenres;

                RefreshGrid();
            }
            catch (Exception error) { Feedback.Error(error); }
        }

        private void RefreshGrid()
        {
            if (genreFilter.SelectedItem == null || sorting.SelectedItem == null) return;
            string term = search.Text.Trim();
            string chosenGenre = genreFilter.SelectedItem.ToString() ?? AllGenres;

            List<Programme> list = allProgrammes.Where(p =>
                (term.Length == 0 || p.Title.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0) &&
                (chosenGenre == AllGenres || GenreName(p) == chosenGenre)).ToList();

            switch (sorting.SelectedIndex)
            {
                case 1: list = list.OrderByDescending(p => p.Title).ToList(); break;
                case 2: list = list.OrderByDescending(p => p.BroadcastDate).ToList(); break;
                case 3: list = list.OrderBy(p => p.BroadcastDate).ToList(); break;
                case 4: list = list.OrderBy(p => GenreName(p)).ThenBy(p => p.Title).ToList(); break;
                default: list = list.OrderBy(p => p.Title).ToList(); break;
            }

            grid.Rows.Clear();
            foreach (Programme p in list)
            {
                int row = grid.Rows.Add(p.Title, GenreName(p), p.Series?.SeriesName ?? "",
                    EpisodeText(p), p.AgeRating ?? "", p.BroadcastDate.ToString("dd MMM yyyy"));
                grid.Rows[row].Tag = p;
            }
            emptyList.Visible = list.Count == 0;
            footer.Text = list.Count == 0
                ? "No programmes available for these filters."
                : list.Count + " programme(s) displayed";
            if (grid.Rows.Count == 0) ClearEditor();
            else { grid.Rows[0].Selected = true; ShowSelected(); }
        }

        private static string GenreName(Programme p)
        {
            return p.Genre?.Name ?? "";
        }

        private static string EpisodeText(Programme p)
        {
            if (p.SeasonNumber != null && p.EpisodeNumber != null) return "S" + p.SeasonNumber + " E" + p.EpisodeNumber;
            if (p.EpisodeNumber != null) return "E" + p.EpisodeNumber;
            if (p.SeasonNumber != null) return "S" + p.SeasonNumber;
            return "";
        }

        private Programme? Selected()
        {
            return grid.CurrentRow?.Tag as Programme;
        }

        private void ShowSelected()
        {
            if (adding) return;
            Programme? p = Selected();
            if (p == null) return;
            editingId = p.ProgrammeId;
            editorTitle.Text = canEdit ? "Edit programme" : "Programme details";
            title.Text = p.Title;
            description.Text = p.Description ?? "";
            SelectChoice(genre, p.GenreId);
            SelectChoice(series, p.SeriesId);
            season.Value = Math.Min(season.Maximum, p.SeasonNumber ?? 0);
            episode.Value = Math.Min(episode.Maximum, p.EpisodeNumber ?? 0);
            rating.SelectedItem = string.IsNullOrEmpty(p.AgeRating) || !rating.Items.Contains(p.AgeRating)
                ? NoRating
                : p.AgeRating;
            broadcastDate.Value = ClampDate(p.BroadcastDate);
        }

        // Selects the dropdown item whose id matches, or the first item if none match
        private static void SelectChoice(ComboBox combo, int? id)
        {
            foreach (object item in combo.Items)
            {
                if (item is ListChoice choice && choice.Id == id)
                {
                    combo.SelectedItem = item;
                    return;
                }
            }
            combo.SelectedIndex = combo.Items.Count > 0 ? 0 : -1;
        }

        private DateTime ClampDate(DateTime value)
        {
            if (value < broadcastDate.MinDate) return broadcastDate.MinDate;
            if (value > broadcastDate.MaxDate) return broadcastDate.MaxDate;
            return value;
        }

        private void ClearEditor()
        {
            editingId = 0;
            adding = true;
            editorTitle.Text = canEdit ? "Add programme" : "Programme details";
            title.Text = "";
            description.Text = "";
            genre.SelectedIndex = genre.Items.Count > 0 ? 0 : -1;
            series.SelectedIndex = series.Items.Count > 0 ? 0 : -1;
            season.Value = 0;
            episode.Value = 0;
            rating.SelectedItem = NoRating;
            broadcastDate.Value = DateTime.Today;
        }

        private async void Save(object? sender, EventArgs e)
        {
            try
            {
                Permissions.Require(Permissions.CanManageProgrammes(session));

                if (genre.SelectedItem is not ListChoice chosenGenre || chosenGenre.Id == null)
                {
                    throw new ArgumentException("Choose a genre. Add genres to the database first if the list is empty.");
                }

                ListChoice? chosenSeries = series.SelectedItem as ListChoice;
                string chosenRating = rating.Text;

                Programme programme = new Programme
                {
                    Title = title.Text.Trim(),
                    Description = string.IsNullOrWhiteSpace(description.Text) ? null : description.Text.Trim(),
                    GenreId = chosenGenre.Id.Value,
                    SeriesId = chosenSeries?.Id,
                    SeasonNumber = season.Value == 0 ? null : (int)season.Value,
                    EpisodeNumber = episode.Value == 0 ? null : (int)episode.Value,
                    AgeRating = chosenRating == NoRating ? null : chosenRating,
                    BroadcastDate = broadcastDate.Value.Date
                };

                if (editingId == 0)
                {
                    await programmeService.AddAsync(programme);
                }
                else if (!await programmeService.UpdateAsync(editingId, programme))
                {
                    throw new ArgumentException("This programme no longer exists.");
                }

                adding = false;
                await LoadAllAsync();
                Feedback.Success("Programme saved.");
            }
            catch (Exception error) { Feedback.Error(error); }
        }

        private async void GridAction(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || !canEdit) return;
            if (grid.Rows[e.RowIndex].Tag is not Programme p) return;
            if (grid.Columns[e.ColumnIndex].Name == "Edit")
            {
                grid.CurrentCell = grid.Rows[e.RowIndex].Cells[0];
                ShowSelected();
            }
            else if (grid.Columns[e.ColumnIndex].Name == "Delete")
            {
                if (!Feedback.Confirm(this, "Delete programme?", "Delete the programme '" + p.Title + "'?",
                    "Delete", true)) return;
                try
                {
                    Permissions.Require(Permissions.CanManageProgrammes(session));
                    if (!await programmeService.DeleteAsync(p.ProgrammeId))
                    {
                        throw new ArgumentException(
                            "This programme no longer exists.");
                    }
                    await LoadAllAsync();
                    Feedback.Success("Programme deleted.");
                }
                catch (Exception error) { Feedback.Error(error); }
            }
        }

        private void ProgrammeForm_Load(object sender, EventArgs e)
        {

        }
    }

    // An item for a ComboBox that shows text but remembers a database id.
    // Id is null for "(none)" choices, e.g. a programme with no series.
    public sealed class ListChoice
    {
        public int? Id { get; }
        public string Text { get; }

        public ListChoice(int? id, string text)
        {
            Id = id;
            Text = text;
        }

        // The ComboBox displays whatever ToString() returns
        public override string ToString()
        {
            return Text;
        }
    }
}