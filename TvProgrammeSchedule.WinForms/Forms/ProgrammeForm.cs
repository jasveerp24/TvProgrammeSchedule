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
    // Browse, search, filter, sort and (if permitted) manage programmes.
    public partial class ProgrammeForm : Form
    {
        // The text of the first item in the genre filter, which shows every genre.
        private const string AllGenres = "All Genres";

        // The signed-in session.
        private readonly AuthenticationService session;

        // The service that reads and changes programmes.
        private readonly ProgrammeService programmeService;

        // The service that reads genres.
        private readonly GenreService genreService;

        // The service that reads series.
        private readonly SeriesService seriesService;

        // True when the user may add, edit and delete programmes.
        private readonly bool canEdit;

        // The panel that previews and changes the programme's artwork.
        private readonly ArtworkEditor artwork;

        // The card view of the programmes, shown instead of the table when cards are chosen.
        private readonly CatalogueCardView cardView;

        // True while a save is running, so a second save is ignored.
        private bool saving;

        // The table of programmes.
        private readonly DataGridView grid = Ui.Grid();

        // The search box above the table.
        private readonly TextBox search = Ui.TextBox("Search programmes");

        // The filter that shows only one genre.
        private readonly ComboBox genreFilter = Ui.Combo(AllGenres);

        // The drop-down that chooses how the programmes are sorted.
        private readonly ComboBox sorting = Ui.Combo("Title A-Z", "Title Z-A", "Genre A-Z", "Rating high-low");

        // The text box for the programme's title.
        private readonly TextBox title = Ui.TextBox("Title");

        // The text box for the programme's description.
        private readonly TextBox description = Ui.TextBox("Description");

        // The drop-down for the genre.
        private readonly ComboBox genre = Ui.Combo();

        // The drop-down for the series. "None" means a film.
        private readonly ComboBox series = Ui.Combo();

        // The box for the season number.
        private readonly NumericUpDown season = new NumericUpDown();

        // The box for the episode number.
        private readonly NumericUpDown episode = new NumericUpDown();

        // The box for the hours of the running time.
        private readonly NumericUpDown durationHours = new NumericUpDown();

        // The box for the minutes of the running time.
        private readonly NumericUpDown durationMinutes = new NumericUpDown();

        // The read-only box that shows the TMDB rating.
        private readonly TextBox rating = Ui.TextBox("Not rated");

        // The heading of the editor card.
        private readonly Label editorTitle = Ui.Label("Programme details", 11, true);

        // The text at the bottom that shows how many programmes are listed.
        private readonly Label footer = Ui.Label("", 8, false);

        // Every programme loaded from the service.
        private List<Programme> allProgrammes = new List<Programme>();

        // The programmes that match the search, filter and sort.
        private List<Programme> filteredProgrammes = new List<Programme>();

        // The ID of the programme being edited, or 0 when adding a new one.
        private int editingId;

        // Animates the editor heading.
        private EditorTransition editorMotion = null!;

        // True once the editor has been set up.
        private bool editorInitialized;

        // The ID of the programme to select after the next reload.
        private int selectAfterLoad;
        
        // True while the table is being refreshed by code, so selection events are ignored.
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
            ArtworkImageService imageService = new ArtworkImageService(new CustomArtworkService(options, session));
            artwork = new ArtworkEditor(imageService, canEdit);
            cardView = new CatalogueCardView(grid, imageService, canEdit, "programmes", selectCard, deleteCard);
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

        // Builds the bar with the search box, the genre filter, the sort box, the view switch and the Add button.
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

        // Builds the editor card with its fields and the artwork panel.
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
            footer.ForeColor = Ui.Muted;
            footer.Location = new Point(14, 0);
            footer.MaximumSize = new Size(230, 0);
            lower.Controls.Add(footer);
            lower.Height = 32;
            Button[] actions = Array.Empty<Button>();
            if (canEdit)
            {
                Button save = Ui.IconButton("Save", "check", true, "white");
                save.Click += Save;
                Button clear = Ui.IconButton("Clear", "rotate-ccw", false, "muted");
                clear.Click += delegate { StartAdding(); };
                actions = new[] { save, clear };
            }
            Panel editorCard = Ui.Card();
            editorCard.Width = 260;
            editorMotion = Ui.createPinnedEditorPanel(editorCard, body, editorTitle, "clapperboard", actions);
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
                finally
                {
                    refreshing = false;
                }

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

        // Fills the table and the cards with the programmes that match the search, the filter and the sort.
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

        // Builds the data for one programme card.
        private static CatalogueCardEntry createCardEntry(Programme programme)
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
            string summary = CatalogueCardLayout.descriptionText(programme.Description);
            return new CatalogueCardEntry(programme.ProgrammeId, programme.Title, metadata, summary,
                AudienceRatingDisplay.format(programme.AudienceRating), extra,
                programme.imageSource, programme.imagePath, programme.customImageId, GenreName(programme));
        }

        // Selects a programme when its card is clicked.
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

        // Selects the table row of the programme being edited again after a refresh.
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
                        EpisodeText(programme), AudienceRatingDisplay.gridValue(programme.AudienceRating), Ui.DurationText(programme.DurationMinutes));
                    grid.Rows[row].Tag = programme;
                }
                EditorTransition.restoreSelection<Programme>(grid, editingId, canEdit, record => record.ProgrammeId);
            }
            finally
            {
                grid.ResumeLayout();
                refreshing = wasRefreshing;
            }
        }

        // Deletes the programme of a card after the user confirms.
        private async void deleteCard(int id)
        {
            Programme? record = allProgrammes.FirstOrDefault(item => item.ProgrammeId == id);
            if (record != null)
            {
                await deleteRecordAsync(record);
            }
        }

        // Returns the programme's genre name, or empty text when it has none.
        private static string GenreName(Programme p)
        {
            return p.Genre?.Name ?? "";
        }

        // Returns the season and episode as "S1 E2", or empty text for a film.
        private static string EpisodeText(Programme p)
        {
            if (p.SeasonNumber != null && p.EpisodeNumber != null) return "S" + p.SeasonNumber + " E" + p.EpisodeNumber;
            if (p.EpisodeNumber != null) return "E" + p.EpisodeNumber;
            if (p.SeasonNumber != null) return "S" + p.SeasonNumber;
            return "";
        }

        // Returns the programme that is selected in the table, or null.
        private Programme? Selected()
        {
            return grid.CurrentRow?.Tag as Programme;
        }

        // Shows the programme that is selected in the table.
        private void ShowSelected()
        {
            Programme? p = Selected();
            if (p == null) return;
            if (canEdit && editingId == p.ProgrammeId) return;
            showRecord(p);
        }

        // Shows a programme in the editor.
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
            rating.Text = AudienceRatingDisplay.details(p.AudienceRating, p.VoteCount);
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
            combo.SelectedIndex = Ui.FirstIndex(combo);
        }

        // Clears the editor so a new programme can be typed.
        private void StartAdding()
        {
            ClearEditor();
            title.Focus();
        }

        // Empties the editor fields and switches to add mode.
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
            editingId = 0;
            cardView.setSelected(0);
            if (canEdit) editorMotion.setMode("Add", "Add programme");
            else editorMotion.setMode("Details", "Programme details");
            title.Text = "";
            description.Text = "";
            genre.SelectedIndex = Ui.FirstIndex(genre);
            series.SelectedIndex = Ui.FirstIndex(series);
            season.Value = 0;
            episode.Value = 0;
            durationHours.Value = 0;
            durationMinutes.Value = 0;
            rating.Text = "Not rated";
            artwork.setRecord(null, null, null, (genre.SelectedItem as ListChoice)?.Text, canEdit);
        }

        // Saves the programme as a new programme or as changes to the one being edited, with its artwork. Shows a
        // message when something is wrong.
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
                    Description = Ui.OptionalText(description.Text),
                    GenreId = chosenGenre.Id.Value,
                    SeriesId = chosenSeries?.Id,
                    SeasonNumber = Ui.OptionalNumber(season),
                    EpisodeNumber = Ui.OptionalNumber(episode),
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

        // Handles a click on the Edit or Delete button in a table row.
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

        // Deletes a programme after the user confirms. Shows a message when it cannot be deleted.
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
        // The ID of the choice, or null for "None".
        public int? Id { get; }
        // The text shown in the drop-down.
        public string Text { get; }

        // Creates a drop-down choice with an ID and a text.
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
