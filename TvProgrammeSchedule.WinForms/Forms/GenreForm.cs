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
        private readonly AuthenticationService session;
        private readonly GenreService genreService;
        private readonly bool canEdit;
        private readonly DataGridView grid = Ui.Grid();
        private readonly TextBox search = Ui.TextBox("Search genres");
        private readonly TextBox name = Ui.TextBox("Genre name");
        private readonly TextBox description = Ui.TextBox("Description");
        private readonly Label editorTitle = Ui.Label("Genre details", 11, true);
        private readonly Label footer = Ui.Label("", 8, false);
        private readonly Label emptyList = Ui.Label("No genres found.", 10, false);
        private List<Genre> allGenres = new List<Genre>();
        private int editingId;

        public GenreForm(AuthenticationService currentUser, DbContextOptions<TvScheduleContext> options)
        {
            Permissions.Require(Permissions.CanView(currentUser));
            session = currentUser;
            genreService = new GenreService(options);
            canEdit = Permissions.CanManageProgrammes(session);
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
            Controls.Add(Ui.PageLayout("Genres", "Categories used to group programmes",
                BuildFilterBar(), Ui.TwoColumnContent(left, right), "filter", () => LoadGenresAsync(true)));

            Ui.AddTextColumn(grid, "Name", "Genre", 35);
            Ui.AddTextColumn(grid, "Description", "Description", 60);
            if (canEdit)
            {
                Ui.AddActionColumn(grid, "Edit", "Edit");
                Ui.AddActionColumn(grid, "Delete", "Delete");
            }
            grid.SelectionChanged += delegate { ShowSelected(); };
            grid.CellContentClick += GridAction;
            search.TextChanged += delegate { RefreshGrid(); };

            Load += async delegate { await LoadGenresAsync(); };
        }

        private Panel BuildFilterBar()
        {
            Panel filter = Ui.FilterPanel();
            Panel searchField = Ui.SearchBox(search, 250);
            searchField.Location = new Point(0, 4);
            filter.Controls.Add(searchField);
            if (canEdit)
            {
                Button add = Ui.IconButton("Add Genre", "plus", true, "white");
                add.Width = 140;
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
            Ui.EditorPanel(card, editorTitle, "filter");
            description.Multiline = true;
            description.ScrollBars = ScrollBars.Vertical;
            description.Height = 90;
            int y = 66;
            y = Ui.FieldRow(card, y, ("Genre name", name));
            y = Ui.FieldRow(card, y, ("Description (optional)", description));
            name.ReadOnly = !canEdit;
            description.ReadOnly = !canEdit;

            int footerTop = y + 6;
            if (canEdit)
            {
                Button save = Ui.IconButton("Save", "check", true, "white");
                save.Click += Save;
                Button clear = Ui.Button("Clear", false);
                clear.Click += delegate { ClearEditor(); };
                footerTop = Ui.ButtonRow(card, y + 6, save, clear);
            }
            footer.ForeColor = Ui.Muted;
            footer.Location = new Point(14, footerTop);
            footer.MaximumSize = new Size(230, 0);
            card.Controls.Add(footer);
            return card;
        }

        // refresh = true rebuilds the genre hash table from SQL, picking up changes made elsewhere
        private async Task LoadGenresAsync(bool refresh = false)
        {
            try
            {
                if (refresh) await genreService.RefreshAsync();
                allGenres = await genreService.GetAllAsync();
                RefreshGrid();
            }
            catch (Exception error) { Feedback.Error(error); }
        }

        private void RefreshGrid()
        {
            string term = search.Text.Trim();
            List<Genre> genres = allGenres.Where(g =>
                term.Length == 0 ||
                g.Name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 ||
                (g.Description ?? "").IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(g => g.Name).ToList();

            grid.Rows.Clear();
            foreach (Genre g in genres)
            {
                int row = grid.Rows.Add(g.Name, g.Description ?? "");
                grid.Rows[row].Tag = g;
            }
            emptyList.Visible = genres.Count == 0;
            footer.Text = genres.Count + " genre(s) displayed";
            if (genres.Count == 0) ClearEditor();
            else { grid.Rows[0].Selected = true; ShowSelected(); }
        }

        private void ShowSelected()
        {
            if (grid.CurrentRow?.Tag is not Genre genre) return;
            editingId = genre.GenreId;
            editorTitle.Text = canEdit ? "Edit genre" : "Genre details";
            name.Text = genre.Name;
            description.Text = genre.Description ?? "";
        }

        private void ClearEditor()
        {
            editingId = 0;
            editorTitle.Text = canEdit ? "Add genre" : "Genre details";
            name.Text = "";
            description.Text = "";
        }

        private async void Save(object? sender, EventArgs e)
        {
            try
            {
                Permissions.Require(Permissions.CanManageProgrammes(session));
                string genreName = name.Text.Trim();
                string? genreDescription = string.IsNullOrWhiteSpace(description.Text) ? null : description.Text.Trim();

                if (editingId == 0)
                {
                    await genreService.AddAsync(genreName, genreDescription);
                }
                else if (!await genreService.UpdateAsync(editingId, genreName, genreDescription))
                {
                    throw new ArgumentException("This genre no longer exists.");
                }

                await LoadGenresAsync();
                Feedback.Success("Genre saved.");
            }
            catch (Exception error) { Feedback.Error(error); }
        }

        private async void GridAction(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || !canEdit) return;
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
                catch (Exception error) { Feedback.Error(error); }
            }
        }
    }
}