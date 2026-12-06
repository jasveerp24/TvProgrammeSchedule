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
using TvProgrammeSchedule.WinForms.Artwork;

namespace TvProgrammeSchedule.WinForms.Forms
{
    // Task 19: Browse, search, filter, sort and (if permitted) manage programmes.
    public partial class ProgrammeForm : Form
    {
        private const string AllGenres = "All Genres";

        private readonly AuthenticationService session;
        private readonly ProgrammeService programmeService;
        private readonly GenreService genreService;
        private readonly SeriesService seriesService;
        private readonly bool canEdit;
        private readonly artworkEditor artwork;
        private readonly catalogueCardView cardView;
        private bool saving;
        private readonly DataGridView grid = Ui.Grid();
        private readonly TextBox search = Ui.TextBox("Search programmes");
        private readonly ComboBox genreFilter = Ui.Combo(AllGenres);
        private readonly ComboBox sorting = Ui.Combo("Title A-Z", "Title Z-A", "Genre A-Z", "Rating high-low");
        private readonly TextBox title = Ui.TextBox("Title");
        private readonly TextBox description = Ui.TextBox("Description");
        private readonly ComboBox genre = Ui.Combo();
        private readonly ComboBox series = Ui.Combo();
        private readonly NumericUpDown season = new NumericUpDown();
        private readonly NumericUpDown episode = new NumericUpDown();
        private readonly NumericUpDown durationHours = new NumericUpDown();
        private readonly NumericUpDown durationMinutes = new NumericUpDown();
        private readonly TextBox rating = Ui.TextBox("Not rated");
        private readonly Label editorTitle = Ui.Label("Programme details", 11, true);
        private readonly Label footer = Ui.Label("", 8, false);
        private List<Programme> allProgrammes = new List<Programme>();
        private List<Programme> filteredProgrammes = new List<Programme>();
        private int editingId;
        private editorTransition editorMotion = null!;
        private bool editorInitialized;
        private int selectAfterLoad;
        private bool refreshing;

        // selectProgrammeId: a programme to select once the list has loaded (used by the Series page)
        public ProgrammeForm(AuthenticationService currentUser, DbContextOptions<TvScheduleContext> options,
            int selectProgrammeId = 0)
        {
            InitializeComponent();
            selectAfterLoad = selectProgrammeId;
            Permissions.Require(Permissions.CanView(currentUser));
            session = currentUser;
            programmeService = new ProgrammeService(options);
            genreService = new GenreService(options);
            seriesService = new SeriesService(options);
            canEdit = Permissions.CanManageProgrammes(session);
            artworkImageService imageService = new artworkImageService(new customArtworkService(options, session));
            artwork = new artworkEditor(imageService, canEdit);
            cardView = new catalogueCardView(grid, imageService, canEdit, "programmes", selectCard, deleteCard);
            cardView.tableShown += restoreTableSelection;
            BackColor = Ui.Background;
            Dock = DockStyle.Fill;

            Panel filter = BuildFilterBar();
            Panel left = cardView;
            Ui.setEmptyText(grid, "No programmes available for these filters.");
            Panel right = BuildEditor();
            Controls.Add(Ui.PageLayout("Programmes", "Browse and manage the programme catalogue",
                filter, Ui.TwoColumnContent(left, right), "clapperboard", () => LoadAllAsync(true)));

            Ui.AddTextColumn(grid, "Title", "Title", 30);
            Ui.AddTextColumn(grid, "Genre", "Genre", 17);
            Ui.AddTextColumn(grid, "Series", "Series", 20);
            Ui.AddTextColumn(grid, "Episode", "Episode", 10);
            Ui.AddTextColumn(grid, "Rating", "Rating /10", 12);
            Ui.AddTextColumn(grid, "Duration", "Duration", 10);
            if (canEdit)
            {
                Ui.AddActionColumn(grid, "Edit", "Edit");
                Ui.AddActionColumn(grid, "Delete", "Delete");
            }
            grid.CurrentCellChanged += delegate
            {
                if (!refreshing && cardView.isTableView)
                {
                    ShowSelected();
                }
            };
            grid.CellContentClick += GridAction;
            search.TextChanged += delegate { RefreshGrid(); };
            genreFilter.SelectedIndexChanged += delegate { RefreshGrid(); };
            sorting.SelectedIndexChanged += delegate { RefreshGrid(); };

            genre.SelectedIndexChanged += delegate { artwork.setGenre((genre.SelectedItem as ListChoice)?.Text); };
            ClearEditor();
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
                add.Name = "addAction";
                add.Size = new Size(150, 31);
                add.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                add.Click += delegate { StartAdding(); };
                filter.Controls.Add(add);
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
            description.Multiline = true;
            description.ScrollBars = ScrollBars.Vertical;
            description.Height = 36;
            season.Minimum = 0;
            season.Maximum = 999;
            episode.Minimum = 0;
            episode.Maximum = 9999;
            int y = 12;
            y = Ui.FieldRow(body, y, ("Title", title));
            y = Ui.FieldRow(body, y, ("Description", description));
            y = Ui.FieldRow(body, y, ("Genre", genre), ("Series", series));
            y = Ui.FieldRow(body, y, ("Season (0 = none)", season), ("Episode (0 = none)", episode));
            // Broadcast dates are set on the Schedule screen, not on the programme
            y = Ui.FieldRow(body, y, ("TMDB audience rating", rating));
            // A broadcast ends this long after its start time
            durationHours.Maximum = 23;
            durationMinutes.Maximum = 59;
            y = Ui.FieldRow(body, y, ("Duration (hours)", durationHours), ("Minutes", durationMinutes));
            durationHours.Enabled = canEdit;
            durationMinutes.Enabled = canEdit;

            title.ReadOnly = !canEdit;
            description.ReadOnly = !canEdit;
            genre.Enabled = canEdit;
            series.Enabled = canEdit;
            season.Enabled = canEdit;
            episode.Enabled = canEdit;
            rating.ReadOnly = true;

            artwork.addTo(body, y);
            Panel lower = artwork.createFooter(body);
            int footerTop = 0;
            if (canEdit)
            {
                Button save = Ui.IconButton("Save", "check", true, "white");
                save.Click += Save;
                Button clear = Ui.IconButton("Clear", "rotate-ccw", false, "muted");
                clear.Click += delegate { StartAdding(); };
                footerTop = Ui.ButtonRow(lower, 0, save, clear);
            }
            footer.ForeColor = Ui.Muted;
            footer.Location = new Point(14, footerTop);
            footer.MaximumSize = new Size(230, 0);
            lower.Controls.Add(footer);
            lower.Height = footerTop + 32;
            Panel editorCard = Ui.Card();
            editorCard.Width = 260;
            editorMotion = Ui.createPinnedEditorPanel(editorCard, body, editorTitle, "clapperboard");
            return editorCard;
        }

        // refresh = true rebuilds the genre, series and programme hash tables from SQL, picking up changes made elsewhere
        private async Task LoadAllAsync(bool refresh = false)
        {
            using IDisposable loading = Ui.beginGridLoad(grid);
            cardView.setLoading(true);
            try
            {
                if (refresh) await Task.WhenAll(genreService.RefreshAsync(), seriesService.RefreshAsync(), programmeService.RefreshAsync());
                List<Genre> genres = await genreService.GetAllAsync();
                List<Series> seriesList = await seriesService.GetAllAsync();
                allProgrammes = await programmeService.GetAllAsync();
                if (IsDisposed)
                {
                    return;
                }

                int? selectedGenreId = (genre.SelectedItem as ListChoice)?.Id;
                int? selectedSeriesId = (series.SelectedItem as ListChoice)?.Id;
                // Each dropdown item shows a name but remembers the database id
                genre.Items.Clear();
                foreach (Genre g in genres) genre.Items.Add(new ListChoice(g.GenreId, g.Name));

                series.Items.Clear();
                series.Items.Add(new ListChoice(null, "(none)"));
                foreach (Series s in seriesList) series.Items.Add(new ListChoice(s.SeriesId, s.SeriesName));

                SelectChoice(genre, selectedGenreId);
                SelectChoice(series, selectedSeriesId);
                string? chosen = genreFilter.SelectedItem as string;
                refreshing = true;
                try
                {
                    genreFilter.Items.Clear();
                    genreFilter.Items.Add(AllGenres);
                    foreach (Genre g in genres) genreFilter.Items.Add(g.Name);
                    if (chosen != null && genreFilter.Items.Contains(chosen)) genreFilter.SelectedItem = chosen;
                    else genreFilter.SelectedItem = AllGenres;
                }
                finally { refreshing = false; }

                RefreshGrid(true);

                if (selectAfterLoad != 0)
                {
                    int targetId = selectAfterLoad;
                    selectAfterLoad = 0;
                    selectCard(targetId);
                    cardView.setSelected(editingId, true);
                }
            }
            catch (Exception error)
            {
                if (!IsDisposed)
                {
                    Feedback.Error(error);
                }
            }
            finally
            {
                if (!IsDisposed)
                {
                    cardView.setLoading(false);
                }
            }
        }

        private void RefreshGrid(bool reloadEditor = false)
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
                case 2: list = list.OrderBy(p => GenreName(p)).ThenBy(p => p.Title).ToList(); break;
                case 3: list = list.OrderByDescending(p => p.AudienceRating.HasValue)
                    .ThenByDescending(p => p.AudienceRating).ThenBy(p => p.Title).ToList(); break;
                default: list = list.OrderBy(p => p.Title).ToList(); break;
            }

            if (refreshing) return;
            filteredProgrammes = list;
            if (cardView.isTableView)
            {
                restoreTableSelection();
            }
            cardView.setRecords(list.Select(createCardEntry).ToList(), editingId, !reloadEditor);
            if (list.Count == 0) footer.Text = "No programmes available for these filters.";
            else footer.Text = list.Count + " programme(s) displayed";
            if (!canEdit)
            {
                Programme? selectedRecord = list.FirstOrDefault(item => item.ProgrammeId == editingId);
                if (selectedRecord == null)
                {
                    selectedRecord = list.FirstOrDefault();
                }
                if (selectedRecord == null)
                {
                    ClearEditor();
                }
                else
                {
                    showRecord(selectedRecord);
                }
                return;
            }
            if (editingId != 0)
            {
                Programme? record = allProgrammes.FirstOrDefault(item => item.ProgrammeId == editingId);
                if (record == null) ClearEditor();
                else if (reloadEditor) showRecord(record);
            }
            else if (!editorInitialized && reloadEditor)
            {
                ClearEditor();
            }
            if (reloadEditor) editorInitialized = true;
        }

        private static catalogueCardEntry createCardEntry(Programme programme)
        {
            string genreName = GenreName(programme);
            if (string.IsNullOrWhiteSpace(genreName))
            {
                genreName = "No genre";
            }
            string metadata = genreName;
            if (programme.Series != null)
            {
                metadata += " · " + programme.Series.SeriesName;
            }
            string episodeNumber = EpisodeText(programme);
            string extra = Ui.DurationText(programme.DurationMinutes);
            if (!string.IsNullOrWhiteSpace(episodeNumber))
            {
                extra = episodeNumber + " · " + extra;
            }
            string summary = catalogueCardLayout.descriptionText(programme.Description);
            return new catalogueCardEntry(programme.ProgrammeId, programme.Title, metadata, summary,
                audienceRatingDisplay.format(programme.AudienceRating), extra,
                programme.imageSource, programme.imagePath, programme.customImageId, GenreName(programme));
        }

        private void selectCard(int id)
        {
            if (saving || refreshing)
            {
                return;
            }
            Programme? record = allProgrammes.FirstOrDefault(item => item.ProgrammeId == id);
            if (record == null)
            {
                return;
            }
            if (editingId != id)
            {
                showRecord(record);
            }
            if (cardView.isTableView)
            {
                restoreTableSelection();
            }
        }

        private void restoreTableSelection()
        {
            bool wasRefreshing = refreshing;
            refreshing = true;
            grid.SuspendLayout();
            try
            {
                grid.Rows.Clear();
                foreach (Programme programme in filteredProgrammes)
                {
                    int row = grid.Rows.Add(programme.Title, GenreName(programme), programme.Series?.SeriesName ?? "",
                        EpisodeText(programme), audienceRatingDisplay.gridValue(programme.AudienceRating), Ui.DurationText(programme.DurationMinutes));
                    grid.Rows[row].Tag = programme;
                }
                editorTransition.restoreSelection<Programme>(grid, editingId, canEdit, record => record.ProgrammeId);
            }
            finally
            {
                grid.ResumeLayout();
                refreshing = wasRefreshing;
            }
        }

        private async void deleteCard(int id)
        {
            Programme? record = allProgrammes.FirstOrDefault(item => item.ProgrammeId == id);
            if (record != null)
            {
                await deleteRecordAsync(record);
            }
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
            Programme? p = Selected();
            if (p == null) return;
            if (canEdit && editingId == p.ProgrammeId) return;
            showRecord(p);
        }

        private void showRecord(Programme p)
        {
            editingId = p.ProgrammeId;
            cardView.setSelected(editingId);
            if (canEdit) editorMotion.setMode("Edit", "Edit programme");
            else editorMotion.setMode("Details", "Programme details");
            title.Text = p.Title;
            description.Text = p.Description ?? "";
            SelectChoice(genre, p.GenreId);
            SelectChoice(series, p.SeriesId);
            season.Value = Math.Min(season.Maximum, p.SeasonNumber ?? 0);
            episode.Value = Math.Min(episode.Maximum, p.EpisodeNumber ?? 0);
            durationHours.Value = Math.Min(durationHours.Maximum, p.DurationMinutes / 60);
            durationMinutes.Value = p.DurationMinutes % 60;
            rating.Text = audienceRatingDisplay.details(p.AudienceRating, p.VoteCount);
            artwork.setRecord(p.imageSource, p.imagePath, p.customImageId, (genre.SelectedItem as ListChoice)?.Text);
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

        private void StartAdding()
        {
            ClearEditor();
            title.Focus();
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
            finally { refreshing = wasRefreshing; }
            editingId = 0;
            cardView.setSelected(0);
            if (canEdit) editorMotion.setMode("Add", "Add programme");
            else editorMotion.setMode("Details", "Programme details");
            title.Text = "";
            description.Text = "";
            genre.SelectedIndex = genre.Items.Count > 0 ? 0 : -1;
            series.SelectedIndex = series.Items.Count > 0 ? 0 : -1;
            season.Value = 0;
            episode.Value = 0;
            durationHours.Value = 0;
            durationMinutes.Value = 0;
            rating.Text = "Not rated";
            artwork.setRecord(null, null, null, (genre.SelectedItem as ListChoice)?.Text, canEdit);
        }

        private async void Save(object? sender, EventArgs e)
        {
            if (saving || artwork.isPreparing())
            {
                return;
            }
            saving = true;
            Enabled = false;
            try
            {
                Permissions.Require(Permissions.CanManageProgrammes(session));

                if (genre.SelectedItem is not ListChoice chosenGenre || chosenGenre.Id == null)
                {
                    throw new ArgumentException("Choose a genre. Add genres to the database first if the list is empty.");
                }

                ListChoice? chosenSeries = series.SelectedItem as ListChoice;

                Programme programme = new Programme
                {
                    Title = title.Text.Trim(),
                    Description = string.IsNullOrWhiteSpace(description.Text) ? null : description.Text.Trim(),
                    GenreId = chosenGenre.Id.Value,
                    SeriesId = chosenSeries?.Id,
                    SeasonNumber = season.Value == 0 ? null : (int)season.Value,
                    EpisodeNumber = episode.Value == 0 ? null : (int)episode.Value,
                    DurationMinutes = (int)durationHours.Value * 60 + (int)durationMinutes.Value
                };

                artwork.applyTo(programme);
                bool creating = editingId == 0;
                if (creating)
                {
                    await programmeService.AddAsync(programme, artwork.getPendingImage(), session);
                }
                else if (!await programmeService.UpdateAsync(editingId, programme, artwork.hasChange(), artwork.getPendingImage(), session))
                {
                    throw new ArgumentException("This programme no longer exists.");
                }

                if (!IsDisposed)
                {
                    await LoadAllAsync();
                    if (IsDisposed) return;
                    if (creating) ClearEditor();
                    Enabled = true;
                    Feedback.Success("Programme saved.");
                }
            }
            catch (Exception error)
            {
                if (!IsDisposed)
                {
                    Enabled = true;
                    Feedback.Error(error);
                }
            }
            finally
            {
                saving = false;
                if (!IsDisposed) Enabled = true;
            }
        }

        private async void GridAction(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || !canEdit || saving)
            {
                return;
            }
            if (grid.Rows[e.RowIndex].Tag is not Programme p)
            {
                return;
            }
            string column = grid.Columns[e.ColumnIndex].Name;
            if (column == "Edit")
            {
                grid.CurrentCell = grid.Rows[e.RowIndex].Cells[0];
                ShowSelected();
            }
            else if (column == "Delete")
            {
                await deleteRecordAsync(p);
            }
        }

        private async Task deleteRecordAsync(Programme record)
        {
            if (!canEdit || saving)
            {
                return;
            }
            if (!Feedback.Confirm(this, "Delete programme?", "Delete the programme '" + record.Title + "'?",
                "Delete", true))
            {
                return;
            }
            saving = true;
            Enabled = false;
            try
            {
                Permissions.Require(Permissions.CanManageProgrammes(session));
                if (!await programmeService.DeleteAsync(record.ProgrammeId))
                {
                    throw new ArgumentException("This programme no longer exists.");
                }
                if (!IsDisposed)
                {
                    await LoadAllAsync();
                    if (!IsDisposed)
                    {
                        Enabled = true;
                        Feedback.Success("Programme deleted.");
                    }
                }
            }
            catch (Exception error)
            {
                if (!IsDisposed)
                {
                    Enabled = true;
                    Feedback.Error(error);
                }
            }
            finally
            {
                saving = false;
                if (!IsDisposed)
                {
                    Enabled = true;
                }
            }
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