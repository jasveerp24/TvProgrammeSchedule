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
    // Series page: everyone can browse; Admin and Scheduler can add, edit and delete.
    // Covers TC_APP_005 (add a series) and TC_APP_006 (end date before start date is rejected).
    public class SeriesForm : Form
    {
        private readonly AuthenticationService session;
        private readonly SeriesService seriesService;
        private readonly bool canEdit;
        private readonly DataGridView grid = Ui.Grid();
        private readonly TextBox search = Ui.TextBox("Search series");
        private readonly ComboBox statusFilter = Ui.Combo("All Statuses", "Active", "Ended");
        private readonly TextBox name = Ui.TextBox("Series name");
        private readonly TextBox description = Ui.TextBox("Description");
        private readonly DateTimePicker startDate = new DateTimePicker();
        private readonly DateTimePicker endDate = new DateTimePicker();
        private readonly CheckBox active = new CheckBox { Text = "Active (still running)", AutoSize = true };
        private readonly Label editorTitle = Ui.Label("Series details", 11, true);
        private readonly Label footer = Ui.Label("", 8, false);
        private readonly Label emptyList = Ui.Label("No series found.", 10, false);
        private List<Series> allSeries = new List<Series>();
        private int editingId;
        // True while the editor holds a new, unsaved series: list refreshes must not overwrite it
        private bool adding;

        public SeriesForm(AuthenticationService currentUser, DbContextOptions<TvScheduleContext> options)
        {
            Permissions.Require(Permissions.CanView(currentUser));
            session = currentUser;
            seriesService = new SeriesService(options);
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
            Controls.Add(Ui.PageLayout("Series", "Shows made up of seasons and episodes",
                BuildFilterBar(), Ui.TwoColumnContent(left, right)));

            Ui.AddTextColumn(grid, "Name", "Series", 40);
            Ui.AddTextColumn(grid, "Start", "Start", 19);
            Ui.AddTextColumn(grid, "End", "End", 19);
            Ui.AddTextColumn(grid, "Status", "Status", 15);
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
            statusFilter.SelectedIndexChanged += delegate { RefreshGrid(); };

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
            editorTitle.Location = new Point(14, 14);
            card.Controls.Add(editorTitle);
            Ui.FieldLabel(card, "Series name", 46);
            Ui.Field(card, name, 65);
            Ui.FieldLabel(card, "Description (optional)", 101);
            description.Multiline = true;
            description.ScrollBars = ScrollBars.Vertical;
            description.Height = 62;
            Ui.Field(card, description, 120);

            // Tick the box on a date picker to set that date; untick to leave it empty
            Ui.FieldLabel(card, "Start date (tick to set)", 192);
            startDate.Format = DateTimePickerFormat.Custom;
            startDate.CustomFormat = "dd MMM yyyy";
            startDate.ShowCheckBox = true;
            Ui.Field(card, startDate, 211);
            Ui.FieldLabel(card, "End date (tick to set)", 246);
            endDate.Format = DateTimePickerFormat.Custom;
            endDate.CustomFormat = "dd MMM yyyy";
            endDate.ShowCheckBox = true;
            Ui.Field(card, endDate, 265);
            active.Location = new Point(14, 302);
            card.Controls.Add(active);

            name.ReadOnly = !canEdit;
            description.ReadOnly = !canEdit;
            startDate.Enabled = canEdit;
            endDate.Enabled = canEdit;
            active.Enabled = canEdit;

            int footerTop = 340;
            if (canEdit)
            {
                Button save = Ui.Button("Save", true);
                save.Location = new Point(14, 340);
                save.Width = 104;
                save.Click += Save;
                card.Controls.Add(save);
                Button clear = Ui.Button("Clear", false);
                clear.Location = new Point(125, 340);
                clear.Width = 100;
                clear.Click += delegate { ClearEditor(); };
                card.Controls.Add(clear);
                footerTop = 391;
            }
            footer.ForeColor = Ui.Muted;
            footer.Location = new Point(14, footerTop);
            footer.MaximumSize = new Size(230, 0);
            card.Controls.Add(footer);
            return card;
        }

        private async Task LoadSeriesAsync()
        {
            try
            {
                allSeries = await seriesService.GetAllAsync();
                RefreshGrid();
            }
            catch (Exception error) { Feedback.Error(error); }
        }

        private static string StatusText(Series series)
        {
            return series.Status ? "Active" : "Ended";
        }

        private static string DateText(DateTime? value)
        {
            return value.HasValue ? value.Value.ToString("dd MMM yyyy") : "";
        }

        private void RefreshGrid()
        {
            if (statusFilter.SelectedItem == null) return;
            string term = search.Text.Trim();
            string chosenStatus = statusFilter.Text;

            List<Series> list = allSeries.Where(s =>
                (term.Length == 0 || s.SeriesName.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0) &&
                (chosenStatus == "All Statuses" || StatusText(s) == chosenStatus))
                .OrderBy(s => s.SeriesName).ToList();

            grid.Rows.Clear();
            foreach (Series s in list)
            {
                int row = grid.Rows.Add(s.SeriesName, DateText(s.StartDate), DateText(s.EndDate), StatusText(s));
                grid.Rows[row].Tag = s;
            }
            emptyList.Visible = list.Count == 0;
            footer.Text = list.Count + " series displayed";
            if (list.Count == 0) ClearEditor();
            else { grid.Rows[0].Selected = true; ShowSelected(); }
        }

        private void ShowSelected()
        {
            if (adding) return;
            if (grid.CurrentRow?.Tag is not Series series) return;
            editingId = series.SeriesId;
            editorTitle.Text = canEdit ? "Edit series" : "Series details";
            name.Text = series.SeriesName;
            description.Text = series.Description ?? "";
            SetDate(startDate, series.StartDate);
            SetDate(endDate, series.EndDate);
            active.Checked = series.Status;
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
            return picker.Checked ? picker.Value.Date : null;
        }

        private void ClearEditor()
        {
            editingId = 0;
            adding = true;
            editorTitle.Text = canEdit ? "Add series" : "Series details";
            name.Text = "";
            description.Text = "";
            SetDate(startDate, null);
            SetDate(endDate, null);
            active.Checked = true;
        }

        private async void Save(object? sender, EventArgs e)
        {
            try
            {
                Permissions.Require(Permissions.CanManageProgrammes(session));
                Series series = new Series
                {
                    SeriesName = name.Text.Trim(),
                    Description = string.IsNullOrWhiteSpace(description.Text) ? null : description.Text.Trim(),
                    StartDate = GetDate(startDate),
                    EndDate = GetDate(endDate),
                    Status = active.Checked
                };

                if (editingId == 0)
                {
                    await seriesService.AddAsync(series);
                }
                else if (!await seriesService.UpdateAsync(editingId, series))
                {
                    throw new ArgumentException("This series no longer exists.");
                }

                adding = false;
                await LoadSeriesAsync();
                Feedback.Success("Series saved.");
            }
            catch (Exception error) { Feedback.Error(error); }
        }

        private async void GridAction(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || !canEdit) return;
            if (grid.Rows[e.RowIndex].Tag is not Series series) return;
            string column = grid.Columns[e.ColumnIndex].Name;
            if (column == "Edit")
            {
                grid.CurrentCell = grid.Rows[e.RowIndex].Cells[0];
                ShowSelected();
            }
            else if (column == "Delete")
            {
                if (!Feedback.Confirm(this, "Delete series?", "Delete the series '" + series.SeriesName + "'?",
                    "Delete", true)) return;
                try
                {
                    Permissions.Require(Permissions.CanManageProgrammes(session));
                    await seriesService.DeleteAsync(series.SeriesId);
                    await LoadSeriesAsync();
                    Feedback.Success("Series deleted.");
                }
                catch (Exception error) { Feedback.Error(error); }
            }
        }
    }
}