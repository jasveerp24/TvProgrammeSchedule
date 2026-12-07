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
    // Series page: everyone can browse; Admin and Scheduler can add, edit and delete.
    // Covers TC_APP_005 (add a series) and TC_APP_006 (end date before start date is rejected).
    public class SeriesForm : Form
    {
        private readonly AuthenticationService session;
        private readonly SeriesService seriesService;
        private readonly ProgrammeService programmeService;
        private readonly Action<int>? openProgramme;
        private readonly bool canEdit;
        private readonly GenreService genreService;
        private readonly ArtworkEditor artwork;
        private readonly CatalogueCardView cardView;
        private readonly ComboBox primaryGenre = Ui.Combo();
        private bool saving;
        private int? loadedPrimaryGenreId;
        private readonly DataGridView grid = Ui.Grid();
        private readonly TextBox search = Ui.TextBox("Search series");
        private readonly ComboBox statusFilter = Ui.Combo("All Statuses", "Active", "Upcoming", "Ended");
        private readonly TextBox name = Ui.TextBox("Series name");
        private readonly TextBox description = Ui.TextBox("Description");
        private readonly DateTimePicker startDate = new DateTimePicker();
        private readonly DateTimePicker endDate = new DateTimePicker();
        private readonly TextBox rating = Ui.TextBox("Not rated");
        private readonly Label editorTitle = Ui.Label("Series details", 11, true);
        private readonly Label footer = Ui.Label("", 8, false);
        private readonly ListBox episodes = new ListBox();
        private readonly Label episodesMessage = Ui.Label("", 9, false);
        private List<Series> allSeries = new List<Series>();
        private List<Series> filteredSeries = new List<Series>();
        private List<Programme> allEpisodes = new List<Programme>();
        private int editingId;
        private EditorTransition editorMotion = null!;
        private bool editorInitialized;
        private bool refreshing;

        // openProgramme is given by the dashboard so an episode can be opened on the Programmes page
        public SeriesForm(AuthenticationService currentUser, DbContextOptions<TvScheduleContext> options,
            Action<int>? openProgramme = null)
        {
            Permissions.Require(Permissions.CanView(currentUser));
            session = currentUser;
            seriesService = new SeriesService(options);
            programmeService = new ProgrammeService(options);
            this.openProgramme = openProgramme;
            canEdit = Permissions.CanManageProgrammes(session);
            genreService = new GenreService(options);
            ArtworkImageService imageService = new ArtworkImageService(new CustomArtworkService(options, session));
            artwork = new ArtworkEditor(imageService, canEdit);
            cardView = new CatalogueCardView(grid, imageService, canEdit, "series", selectCard, deleteCard);
            cardView.tableShown += restoreTableSelection;
            Dock = DockStyle.Fill;
            BackColor = Ui.Background;

            Panel left = cardView;
            Ui.setEmptyText(grid, "No series found.");
            Panel right = BuildEditor();
            Controls.Add(Ui.PageLayout("Series", "Shows made up of seasons and episodes",
                BuildFilterBar(), Ui.TwoColumnContent(left, right), "list-video", () => LoadSeriesAsync(true)));

            Ui.AddTextColumn(grid, "Name", "Series", 40);
            Ui.AddTextColumn(grid, "Start", "Start", 19);
            Ui.AddTextColumn(grid, "End", "End", 19);
            Ui.AddTextColumn(grid, "Episodes", "Episodes", 12);
            Ui.AddTextColumn(grid, "Status", "Status", 15);
            Ui.AddTextColumn(grid, "Rating", "Rating /10", 13);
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
            statusFilter.SelectedIndexChanged += delegate { RefreshGrid(); };

            primaryGenre.SelectedIndexChanged += delegate { artwork.setGenre(selectedGenreName()); };
            ClearEditor();
            Load += async delegate { await LoadSeriesAsync(); };
        }

        private Panel BuildFilterBar()
        {
            Panel filter = Ui.FilterPanel();
            Panel searchField = Ui.SearchBox(search, 250);
            searchField.Location = new Point(0, 4);
            filter.Controls.Add(searchField);
            statusFilter.Location = new Point(261, 4);
            statusFilter.Width = 150;
            filter.Controls.Add(statusFilter);
            if (canEdit)
            {
                Button add = Ui.IconButton("Add Series", "plus", true, "white");
                add.Name = "addAction";
                add.Width = 140;
                add.Location = new Point(650, 4);
                add.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                add.Click += delegate { startAdding(); };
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
            description.Height = 44;
            // Tick the box on a date picker to set that date; untick to leave it empty
            startDate.Format = DateTimePickerFormat.Custom;
            startDate.CustomFormat = "dd MMM yyyy";
            startDate.ShowCheckBox = true;
            endDate.Format = DateTimePickerFormat.Custom;
            endDate.CustomFormat = "dd MMM yyyy";
            endDate.ShowCheckBox = true;
            int y = 12;
            y = Ui.FieldRow(body, y, ("Series name", name));
            y = Ui.FieldRow(body, y, ("Description (optional)", description));
            y = Ui.FieldRow(body, y, ("Primary genre (optional)", primaryGenre));
            primaryGenre.Enabled = canEdit;
            y = Ui.FieldRow(body, y, ("Start date (tick to set)", startDate));
            y = Ui.FieldRow(body, y, ("End date (tick to set)", endDate));
            rating.ReadOnly = true;
            y = Ui.FieldRow(body, y, ("TMDB audience rating", rating));

            name.ReadOnly = !canEdit;
            description.ReadOnly = !canEdit;
            startDate.Enabled = canEdit;
            endDate.Enabled = canEdit;

            artwork.addTo(body, y);
            Panel lower = artwork.createFooter(body);
            int footerTop = 0;
            Button[] actions = Array.Empty<Button>();
            if (canEdit)
            {
                Button save = Ui.IconButton("Save", "check", true, "white");
                save.Click += Save;
                Button clear = Ui.IconButton("Clear", "rotate-ccw", false, "muted");
                clear.Click += delegate { startAdding(); };
                actions = new[] { save, clear };
            }

            // Divider separates the series' own fields from the read-only list of its episodes.
            Panel divider = new Panel { BackColor = Ui.Border, Height = 1, Width = Math.Max(100, lower.ClientSize.Width - 28), Location = new Point(14, footerTop + 2),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            lower.Controls.Add(divider);
            lower.Resize += delegate { divider.Width = Math.Max(100, lower.ClientSize.Width - 28); };
            episodes.Height = 82;
            episodes.Font = new Font("Segoe UI", 9);
            episodes.IntegralHeight = false;
            episodes.DoubleClick += delegate { OpenSelectedEpisode(); };
            // Message shows inside the empty list box rather than below it.
            episodesMessage.ForeColor = Ui.Muted;
            episodesMessage.BackColor = Color.White;
            episodesMessage.MaximumSize = new Size(200, 0);
            lower.Controls.Add(episodesMessage);
            int listTop = footerTop + 12;
            footerTop = Ui.FieldRow(lower, listTop, ("Episodes", episodes));
            episodesMessage.Location = new Point(58, listTop + 32);
            PictureBox emptyIcon = new() { Image = Ui.SmallIcon("list-video", "blue", 22), Size = new Size(25, 25),
                SizeMode = PictureBoxSizeMode.CenterImage, BackColor = Color.White, Location = new Point(27, listTop + 32) };
            emptyIcon.Visible = !string.IsNullOrEmpty(episodesMessage.Text);
            episodesMessage.TextChanged += delegate { emptyIcon.Visible = !string.IsNullOrEmpty(episodesMessage.Text); };
            lower.Controls.Add(emptyIcon);
            emptyIcon.BringToFront();
            episodesMessage.BringToFront();
            if (openProgramme != null)
            {
                Button open = Ui.IconButton("Open in Programmes", "arrow-right", false, "blue");
                open.Click += delegate { OpenSelectedEpisode(); };
                footerTop = Ui.ButtonRow(lower, footerTop + 2, open);
            }

            footer.ForeColor = Ui.Muted;
            footer.Location = new Point(14, footerTop);
            footer.MaximumSize = new Size(230, 0);
            lower.Controls.Add(footer);
            lower.Height = footerTop + 32;
            Panel editorCard = Ui.Card();
            editorCard.Width = 260;
            editorMotion = Ui.createPinnedEditorPanel(editorCard, body, editorTitle, "list-video", actions);
            return editorCard;
        }

        // refresh = true rebuilds the series and programme hash tables from SQL, picking up changes made elsewhere
        private async Task LoadSeriesAsync(bool refresh = false)
        {
            using IDisposable loading = Ui.beginGridLoad(grid);
            cardView.setLoading(true);
            try
            {
                if (refresh) await Task.WhenAll(seriesService.RefreshAsync(), programmeService.RefreshAsync(), genreService.RefreshAsync());
                int? selectedGenreId = (primaryGenre.SelectedItem as ListChoice)?.Id;
                List<Genre> genres = await genreService.GetAllAsync();
                if (IsDisposed)
                {
                    return;
                }
                primaryGenre.Items.Clear();
                primaryGenre.Items.Add(new ListChoice(null, "(none)"));
                foreach (Genre genre in genres)
                {
                    primaryGenre.Items.Add(new ListChoice(genre.GenreId, genre.Name));
                }
                selectPrimaryGenre(selectedGenreId);
                allSeries = await seriesService.GetAllAsync();
                // Episodes are programmes that belong to a series; films have no series
                allEpisodes = (await programmeService.GetAllAsync()).Where(p => p.SeriesId != null).ToList();
                if (!IsDisposed)
                {
                    RefreshGrid(true);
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

        // Worked out from the start/end dates, so it is always up to date
        private static string StatusText(Series series)
        {
            if (series.IsActive) return "Active";
            if (series.StartDate > DateTime.Today) return "Upcoming";
            return "Ended";
        }

        private static string DateText(DateTime? value)
        {
            if (value.HasValue) return value.Value.ToString("dd MMM yyyy");
            return "";
        }

        private void RefreshGrid(bool reloadEditor = false)
        {
            if (statusFilter.SelectedItem == null) return;
            string term = search.Text.Trim();
            string chosenStatus = statusFilter.Text;

            List<Series> list = allSeries.Where(s =>
                (term.Length == 0 || s.SeriesName.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0) &&
                (chosenStatus == "All Statuses" || StatusText(s) == chosenStatus))
                .OrderBy(s => s.SeriesName).ToList();

            if (refreshing) return;
            Dictionary<int, int> episodeCounts = allEpisodes.Where(item => item.SeriesId.HasValue)
                .GroupBy(item => item.SeriesId!.Value).ToDictionary(group => group.Key, group => group.Count());
            Dictionary<int, string> genreNames = primaryGenre.Items.OfType<ListChoice>()
                .Where(choice => choice.Id.HasValue).ToDictionary(choice => choice.Id!.Value, choice => choice.Text);
            filteredSeries = list;
            if (cardView.isTableView)
            {
                restoreTableSelection();
            }
            List<CatalogueCardEntry> entries = list.Select(item => createCardEntry(item, episodeCounts, genreNames)).ToList();
            cardView.setRecords(entries, editingId, !reloadEditor);
            footer.Text = list.Count + " series displayed";
            if (!canEdit)
            {
                Series? selectedRecord = list.FirstOrDefault(item => item.SeriesId == editingId);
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
                Series? record = allSeries.FirstOrDefault(item => item.SeriesId == editingId);
                if (record == null) ClearEditor();
                else if (reloadEditor) showRecord(record);
            }
            else if (!editorInitialized && reloadEditor)
            {
                ClearEditor();
            }
            if (reloadEditor) editorInitialized = true;
        }

        private static CatalogueCardEntry createCardEntry(Series record, Dictionary<int, int> episodeCounts,
            Dictionary<int, string> genreNames)
        {
            string genreName = "No genre assigned";
            if (record.primaryGenreId.HasValue && genreNames.TryGetValue(record.primaryGenreId.Value, out string? name))
            {
                genreName = name;
            }
            string licence = "No licence date limits";
            if (record.StartDate.HasValue && record.EndDate.HasValue)
            {
                licence = DateText(record.StartDate) + " – " + DateText(record.EndDate);
            }
            else if (record.StartDate.HasValue)
            {
                licence = "From " + DateText(record.StartDate);
            }
            else if (record.EndDate.HasValue)
            {
                licence = "Until " + DateText(record.EndDate);
            }
            string summary = CatalogueCardLayout.descriptionText(record.Description);
            int count = episodeCounts.GetValueOrDefault(record.SeriesId);
            string episodeText = count + " episode(s)";
            return new CatalogueCardEntry(record.SeriesId, record.SeriesName, genreName, summary,
                AudienceRatingDisplay.format(record.AudienceRating), episodeText, record.imageSource,
                record.imagePath, record.customImageId, genreName, StatusText(record), licence);
        }

        private void selectCard(int id)
        {
            if (saving || refreshing)
            {
                return;
            }
            Series? record = allSeries.FirstOrDefault(item => item.SeriesId == id);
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
                Dictionary<int, int> episodeCounts = allEpisodes.Where(item => item.SeriesId.HasValue)
                    .GroupBy(item => item.SeriesId!.Value).ToDictionary(group => group.Key, group => group.Count());
                foreach (Series record in filteredSeries)
                {
                    int row = grid.Rows.Add(record.SeriesName, DateText(record.StartDate), DateText(record.EndDate),
                        episodeCounts.GetValueOrDefault(record.SeriesId), StatusText(record), AudienceRatingDisplay.gridValue(record.AudienceRating));
                    grid.Rows[row].Tag = record;
                }
                EditorTransition.restoreSelection<Series>(grid, editingId, canEdit, record => record.SeriesId);
            }
            finally
            {
                grid.ResumeLayout();
                refreshing = wasRefreshing;
            }
        }

        private async void deleteCard(int id)
        {
            Series? record = allSeries.FirstOrDefault(item => item.SeriesId == id);
            if (record != null)
            {
                await deleteRecordAsync(record);
            }
        }

        private void ShowSelected()
        {
            if (grid.CurrentRow?.Tag is not Series series) return;
            if (canEdit && editingId == series.SeriesId) return;
            showRecord(series);
        }

        private void showRecord(Series series)
        {
            editingId = series.SeriesId;
            cardView.setSelected(editingId);
            if (canEdit) editorMotion.setMode("Edit", "Edit series");
            else editorMotion.setMode("Details", "Series details");
            name.Text = series.SeriesName;
            description.Text = series.Description ?? "";
            SetDate(startDate, series.StartDate);
            SetDate(endDate, series.EndDate);
            rating.Text = AudienceRatingDisplay.details(series.AudienceRating, series.VoteCount);
            loadedPrimaryGenreId = series.primaryGenreId;
            selectPrimaryGenre(series.primaryGenreId);
            artwork.setRecord(series.imageSource, series.imagePath, series.customImageId, selectedGenreName());
            FillEpisodes(series.SeriesId);
        }

        private string? selectedGenreName()
        {
            if (primaryGenre.SelectedItem is ListChoice choice && choice.Id.HasValue)
            {
                return choice.Text;
            }
            return null;
        }

        private void selectPrimaryGenre(int? genreId)
        {
            foreach (object item in primaryGenre.Items)
            {
                if (item is ListChoice choice && choice.Id == genreId)
                {
                    primaryGenre.SelectedItem = item;
                    return;
                }
            }
            if (primaryGenre.Items.Count > 0)
            {
                primaryGenre.SelectedIndex = 0;
            }
        }

        private void FillEpisodes(int seriesId)
        {
            episodes.Items.Clear();
            List<Programme> list = allEpisodes.Where(p => p.SeriesId == seriesId)
                .OrderBy(p => p.SeasonNumber).ThenBy(p => p.EpisodeNumber).ThenBy(p => p.Title).ToList();
            foreach (Programme p in list)
            {
                string number = "";
                if (p.SeasonNumber != null) number += "S" + p.SeasonNumber + " ";
                if (p.EpisodeNumber != null) number += "E" + p.EpisodeNumber;
                episodes.Items.Add(new ListChoice(p.ProgrammeId,
                    (number + "  " + p.Title).Trim() + " (" + Ui.DurationText(p.DurationMinutes) + ", " + AudienceRatingDisplay.format(p.AudienceRating) + ")"));
            }
            episodesMessage.Text = "";
            if (list.Count == 0) episodesMessage.Text = "No episodes yet. Add them on the Programmes page.";
            if (list.Count > 0) episodes.SelectedIndex = 0;
        }

        private void OpenSelectedEpisode()
        {
            if (openProgramme == null) return;
            if (episodes.SelectedItem is not ListChoice choice || choice.Id == null)
            {
                Feedback.Warning("Select an episode to open.");
                return;
            }
            openProgramme(choice.Id.Value);
        }

        private static void SetDate(DateTimePicker picker, DateTime? value)
        {
            if (value.HasValue && value.Value >= picker.MinDate && value.Value <= picker.MaxDate)
            {
                picker.Value = value.Value;
                picker.Checked = true;
            }
            else
            {
                picker.Value = DateTime.Today;
                picker.Checked = false;
            }
        }

        private static DateTime? GetDate(DateTimePicker picker)
        {
            if (picker.Checked) return picker.Value.Date;
            return null;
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
            editingId = 0;
            cardView.setSelected(0);
            if (canEdit) editorMotion.setMode("Add", "Add series");
            else editorMotion.setMode("Details", "Series details");
            name.Text = "";
            description.Text = "";
            SetDate(startDate, null);
            SetDate(endDate, null);
            rating.Text = "Not rated";
            loadedPrimaryGenreId = null;
            selectPrimaryGenre(null);
            artwork.setRecord(null, null, null, null, canEdit);
            episodes.Items.Clear();
            episodesMessage.Text = "Save the series first, then add its episodes on the Programmes page.";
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
                Series series = new Series
                {
                    SeriesName = name.Text.Trim(),
                    Description = Ui.OptionalText(description.Text),
                    StartDate = GetDate(startDate),
                    EndDate = GetDate(endDate),
                    primaryGenreId = (primaryGenre.SelectedItem as ListChoice)?.Id
                };

                artwork.applyTo(series);
                bool creating = editingId == 0;
                if (creating)
                {
                    await seriesService.AddAsync(series, artwork.getPendingImage(), session);
                }
                else if (!await seriesService.UpdateAsync(editingId, series, artwork.hasChange(), series.primaryGenreId != loadedPrimaryGenreId, artwork.getPendingImage(), session))
                {
                    throw new ArgumentException("This series no longer exists.");
                }

                if (!IsDisposed)
                {
                    await LoadSeriesAsync();
                    if (IsDisposed) return;
                    if (creating) ClearEditor();
                    Enabled = true;
                    Feedback.Success("Series saved.");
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
            if (grid.Rows[e.RowIndex].Tag is not Series series)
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
                await deleteRecordAsync(series);
            }
        }

        private async Task deleteRecordAsync(Series record)
        {
            if (!canEdit || saving)
            {
                return;
            }
            if (!Feedback.Confirm(this, "Delete series?", "Delete the series '" + record.SeriesName + "'?",
                "Delete", true))
            {
                return;
            }
            saving = true;
            Enabled = false;
            try
            {
                Permissions.Require(Permissions.CanManageProgrammes(session));
                if (!await seriesService.DeleteAsync(record.SeriesId))
                {
                    throw new ArgumentException("This series no longer exists.");
                }
                if (!IsDisposed)
                {
                    await LoadSeriesAsync();
                    if (!IsDisposed)
                    {
                        Enabled = true;
                        Feedback.Success("Series deleted.");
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
}