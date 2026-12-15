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
    // Genres page: everyone can browse; Admin and Scheduler can add, edit and delete.
    // Covers TC_APP_003 (add a genre) and TC_APP_011 (genre in use cannot be deleted).
    public class GenreForm : Form
    {
        // The signed-in session.
        private readonly AuthenticationService session;

        // The service that reads and changes genres.
        private readonly GenreService genreService;

        // True when the user may add, edit and delete genres.
        private readonly bool canEdit;

        // The table of genres.
        private readonly DataGridView grid = Ui.Grid();

        // The search box above the table.
        private readonly TextBox search = Ui.TextBox("Search genres");

        // The text box for the genre's name.
        private readonly TextBox name = Ui.TextBox("Genre name");

        // The text box for the genre's description.
        private readonly TextBox description = Ui.TextBox("Description");

        // The heading of the editor card.
        private readonly Label editorTitle = Ui.Label("Genre details", 11, true);

        // The text at the bottom that shows how many genres are listed.
        private readonly Label footer = Ui.Label("", 8, false);

        // The list of channels that carry the selected genre.
        private readonly ListBox channels = new ListBox();

        // The message shown when the genre has no channels or they could not be loaded.
        private readonly Label channelsMessage = new Label { AutoSize = true };

        // A counter that lets the form ignore results of out-of-date channel requests.
        private int channelsRequest;

        // Every genre loaded from the service.
        private List<Genre> allGenres = new List<Genre>();

        // The ID of the genre being edited, or 0 when adding a new one.
        private int editingId;

        // Animates the editor heading.
        private EditorTransition editorMotion = null!;

        // True once the editor has been set up.
        private bool editorInitialized;
        
        // True while the table is being refreshed by code, so selection events are ignored.
        private bool refreshing;

        // Creates the page for the signed-in user. Requires permission to view.
        public GenreForm(AuthenticationService currentUser, DbContextOptions<TvScheduleContext> options)
        {
            Permissions.Require(Permissions.CanView(currentUser));
            session = currentUser;
            genreService = new GenreService(options);
            canEdit = Permissions.CanManageProgrammes(session);
            Dock = DockStyle.Fill;
            BackColor = Ui.Background;

            Panel left = Ui.Card();
            left.Padding = new Padding(5);
            left.Controls.Add(grid);
            Ui.setEmptyText(grid, "No genres found.");
            Panel right = BuildEditor();
            Controls.Add(Ui.PageLayout("Genres", "Categories used to group programmes",
                BuildFilterBar(), Ui.TwoColumnContent(left, right), "tags", () => LoadGenresAsync(true)));

            Ui.AddTextColumn(grid, "Name", "Genre", 35);
            Ui.AddTextColumn(grid, "Description", "Description", 60);
            if (canEdit)
            {
                Ui.AddActionColumn(grid, "Edit", "Edit");
                Ui.AddActionColumn(grid, "Delete", "Delete");
            }
            grid.CurrentCellChanged += delegate { if (!refreshing) ShowSelected(); };
            grid.CellContentClick += GridAction;
            search.TextChanged += delegate { RefreshGrid(); };

            ClearEditor();
            Load += async delegate { await LoadGenresAsync(); };
        }

        // Builds the bar with the search box and the Add button.
        private Panel BuildFilterBar()
        {
            Panel filter = Ui.FilterPanel();
            Panel searchField = Ui.SearchBox(search, 250);
            searchField.Location = new Point(0, 4);
            filter.Controls.Add(searchField);
            if (canEdit)
            {
                Button add = Ui.IconButton("Add Genre", "plus", true, "white");
                add.Name = "addAction";
                add.Width = 140;
                add.Location = new Point(650, 4);
                add.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                add.Click += delegate { startAdding(); };
                filter.Controls.Add(add);
            }
            return filter;
        }

        // Builds the editor card with its fields and the channels list.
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
            description.Height = 90;
            int y = 12;
            y = Ui.FieldRow(body, y, ("Genre name", name));
            y = Ui.FieldRow(body, y, ("Description (optional)", description));
            name.ReadOnly = !canEdit;
            description.ReadOnly = !canEdit;

            // Read-only list of the channels that carry the selected genre.
            channels.Height = 120;
            channels.Font = new Font("Segoe UI", 9);
            channels.IntegralHeight = false;
            channelsMessage.ForeColor = Ui.Muted;
            channelsMessage.BackColor = Color.White;
            channelsMessage.MaximumSize = new Size(200, 0);
            body.Controls.Add(channelsMessage);
            int listTop = y + 6;
            y = Ui.FieldRow(body, listTop, ("Channels showing this genre", channels));
            channelsMessage.Location = new Point(58, listTop + 32);
            PictureBox emptyIcon = new() { Image = Ui.SmallIcon("radio-tower", "blue", 22), Size = new Size(25, 25),
                SizeMode = PictureBoxSizeMode.CenterImage, BackColor = Color.White, Location = new Point(27, listTop + 32) };
            channelsMessage.TextChanged += delegate { emptyIcon.Visible = !string.IsNullOrEmpty(channelsMessage.Text); };
            body.Controls.Add(emptyIcon);
            emptyIcon.BringToFront();
            channelsMessage.BringToFront();

            footer.ForeColor = Ui.Muted;
            footer.Location = new Point(14, y + 4);
            footer.MaximumSize = new Size(230, 0);
            body.Controls.Add(footer);
            Panel editorCard = Ui.Card();
            editorCard.Width = 260;
            Button[] actions = Array.Empty<Button>();
            if (canEdit)
            {
                Button save = Ui.IconButton("Save", "check", true, "white");
                save.Click += Save;
                Button clear = Ui.IconButton("Clear", "rotate-ccw", false, "muted");
                clear.Click += delegate { startAdding(); };
                actions = new[] { save, clear };
            }
            editorMotion = Ui.createPinnedEditorPanel(editorCard, body, editorTitle, "tags", actions);
            return editorCard;
        }

        // refresh = true rebuilds the genre hash table from SQL, picking up changes made elsewhere
        private async Task LoadGenresAsync(bool refresh = false)
        {
            using IDisposable loading = Ui.beginGridLoad(grid);
            try
            {
                if (refresh) await genreService.RefreshAsync();
                allGenres = await genreService.GetAllAsync();
                RefreshGrid(true);
            }
            catch (Exception error)
            {
                Feedback.Error(error);
            }
        }

        // Fills the table with the genres that match the search text.
        private void RefreshGrid(bool reloadEditor = false)
        {
            string term = search.Text.Trim();
            List<Genre> genres = allGenres.Where(g =>
                term.Length == 0 ||
                g.Name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 ||
                (g.Description ?? "").IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(g => g.Name).ToList();

            if (refreshing) return;
            refreshing = true;
            try
            {
                grid.Rows.Clear();
                foreach (Genre g in genres)
                {
                    int row = grid.Rows.Add(g.Name, g.Description ?? "");
                    grid.Rows[row].Tag = g;
                }
                EditorTransition.restoreSelection<Genre>(grid, editingId, canEdit, record => record.GenreId);
            }
            finally
            {
                refreshing = false;
            }
            footer.Text = genres.Count + " genre(s) displayed";
            if (!canEdit)
            {
                if (grid.CurrentRow == null) ClearEditor();
                else ShowSelected();
                return;
            }
            if (editingId != 0)
            {
                Genre? record = allGenres.FirstOrDefault(item => item.GenreId == editingId);
                if (record == null) ClearEditor();
                else if (reloadEditor) showRecord(record);
            }
            else if (!editorInitialized && reloadEditor)
            {
                ClearEditor();
            }
            if (reloadEditor) editorInitialized = true;
        }

        // Shows the genre that is selected in the table.
        private void ShowSelected()
        {
            if (grid.CurrentRow?.Tag is not Genre genre) return;
            if (canEdit && editingId == genre.GenreId) return;
            showRecord(genre);
        }

        // Shows a genre in the editor and loads the channels that carry it.
        private void showRecord(Genre genre)
        {
            editingId = genre.GenreId;
            if (canEdit) editorMotion.setMode("Edit", "Edit genre");
            else editorMotion.setMode("Details", "Genre details");
            name.Text = genre.Name;
            description.Text = genre.Description ?? "";
            _ = showChannelsAsync(genre.GenreId);
        }

        // Loads the channels of a genre in the background. A newer request makes an older one stop.
        private async Task showChannelsAsync(int genreId)
        {
            int request = ++channelsRequest;
            channels.Items.Clear();
            if (genreId <= 0)
            {
                channelsMessage.Text = "Save the genre to see the channels that show it.";
                return;
            }
            channelsMessage.Text = "Loading channels…";
            try
            {
                List<Channel> found = await genreService.GetChannelsAsync(genreId);
                // A newer selection has already replaced this one.
                if (request != channelsRequest || IsDisposed) return;
                foreach (Channel channel in found.OrderBy(item => item.ChannelNum))
                {
                    channels.Items.Add(channel.ChannelNum + "  " + channel.Name);
                }
                channelsMessage.Text = "";
                if (found.Count == 0) channelsMessage.Text = "No channel shows this genre yet.";
            }
            catch (Exception)
            {
                // The list is only extra information, so a failure shows here instead of in a pop-up.
                if (request != channelsRequest || IsDisposed) return;
                channelsMessage.Text = "Channels could not be loaded.";
            }
        }

        // Clears the editor so a new genre can be typed.
        private void startAdding()
        {
            ClearEditor();
            name.Focus();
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
            if (canEdit) editorMotion.setMode("Add", "Add genre");
            else editorMotion.setMode("Details", "Genre details");
            name.Text = "";
            description.Text = "";
            _ = showChannelsAsync(0);
        }

        // Saves the genre as a new genre or as changes to the one being edited. Shows a message when something is
        // wrong.
        private async void Save(object? sender, EventArgs e)
        {
            try
            {
                Permissions.Require(Permissions.CanManageProgrammes(session));
                string genreName = name.Text.Trim();
                string? genreDescription = Ui.OptionalText(description.Text);

                bool creating = editingId == 0;
                if (creating)
                {
                    await genreService.AddAsync(genreName, genreDescription);
                }
                else if (!await genreService.UpdateAsync(editingId, genreName, genreDescription))
                {
                    throw new ArgumentException("This genre no longer exists.");
                }

                await LoadGenresAsync();
                if (creating) ClearEditor();
                Feedback.Success("Genre saved.");
            }
            catch (Exception error)
            {
                Feedback.Error(error);
            }
        }

        // Handles a click on the Edit or Delete button in a table row.
        private async void GridAction(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || !canEdit) return;
            if (grid.Rows[e.RowIndex].Tag is not Genre genre) return;
            string column = grid.Columns[e.ColumnIndex].Name;
            if (column == "Edit")
            {
                grid.CurrentCell = grid.Rows[e.RowIndex].Cells[0];
                ShowSelected();
            }
            else if (column == "Delete")
            {
                if (!Feedback.Confirm(this, "Delete genre?", "Delete the genre '" + genre.Name + "'?",
                    "Delete", true)) return;
                try
                {
                    Permissions.Require(Permissions.CanManageProgrammes(session));
                    if (!await genreService.DeleteAsync(genre.GenreId))
                        throw new ArgumentException("This genre no longer exists.");
                    await LoadGenresAsync();
                    Feedback.Success("Genre deleted.");
                }
                catch (Exception error)
                {
                    Feedback.Error(error);
                }
            }
        }
    }
}
