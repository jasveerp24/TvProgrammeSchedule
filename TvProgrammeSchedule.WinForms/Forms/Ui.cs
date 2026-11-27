using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using TvProgrammeSchedule.WinForms.Assets;

namespace TvProgrammeSchedule.WinForms.Forms
{
    // Shared colours and simple WinForms styling for Tasks 17–23.
    public static class Ui
    {
        public static readonly Color Navy = ColorTranslator.FromHtml("#0F2342");
        public static readonly Color Background = ColorTranslator.FromHtml("#F1F5F9");
        public static readonly Color Blue = ColorTranslator.FromHtml("#2563EB");
        public static readonly Color HoverBlue = ColorTranslator.FromHtml("#1D4ED8");
        public static readonly Color Ink = ColorTranslator.FromHtml("#1E293B");
        public static readonly Color Muted = ColorTranslator.FromHtml("#64748B");
        public static readonly Color Border = ColorTranslator.FromHtml("#E2E8F0");
        public static readonly Color PaleBlue = ColorTranslator.FromHtml("#DBEAFE");
        public static readonly Color Red = ColorTranslator.FromHtml("#DC2626");
        public static readonly Color Green = ColorTranslator.FromHtml("#15803D");
        public static readonly Color LightGreen = ColorTranslator.FromHtml("#DCFCE7");
        public static readonly Color LightRed = ColorTranslator.FromHtml("#FEE2E2");
        public static readonly Color RowHover = ColorTranslator.FromHtml("#EFF6FF");
        // Editor panels: a faint slate surface so white inputs stand out, with slate input borders.
        public static readonly Color Surface = ColorTranslator.FromHtml("#F8FAFC");
        public static readonly Color InputBorder = ColorTranslator.FromHtml("#CBD5E1");
        public static readonly Color InputHover = ColorTranslator.FromHtml("#94A3B8");
        public static readonly Color LabelInk = ColorTranslator.FromHtml("#475569");

        // Public method names remain stable until teammates agree on a shared rename.
                public static Image? Icon(string name, string colour = "blue")
        {
            return IconAssets.getIcon(name, colour);
        }

        public static Image? SmallIcon(string name, string colour, int size)
        {
            return IconAssets.getSmallIcon(name, colour, size);
        }
        // A running time in minutes as "2h 50m", "58m" or "2h"
        public static string DurationText(int minutes)
        {
            if (minutes < 60) return minutes + "m";
            return minutes % 60 == 0 ? minutes / 60 + "h" : minutes / 60 + "h " + minutes % 60 + "m";
        }

        // Controls never dispose their Font, so one shared instance per family/size/style avoids piling up GDI handles
        private static readonly Dictionary<(string, float, FontStyle), Font> fonts = new();

        public static Font SharedFont(string family, float size, FontStyle style = FontStyle.Regular)
        {
            if (!fonts.TryGetValue((family, size, style), out Font? font))
            {
                font = new Font(family, size, style);
                fonts[(family, size, style)] = font;
            }
            return font;
        }

        public static Label Label(string text, int size, bool bold)
        {
            FontStyle fontStyle;
            if (bold)
            {
                fontStyle = FontStyle.Bold;
            }
            else
            {
                fontStyle = FontStyle.Regular;
            }

            return new Label
            {
                Text = text,
                AutoSize = true,
                Font = SharedFont("Segoe UI", size, fontStyle),
                ForeColor = Ink,
                BackColor = Color.Transparent,
                // Show "&" literally instead of treating it as a keyboard-shortcut marker
                UseMnemonic = false
            };
        }

        // Windows 11 ships Segoe UI Variable Display, a tighter headline cut; older Windows falls back to Segoe UI.
        private static readonly string displayFamily =
            Array.Exists(FontFamily.Families, f => f.Name == "Segoe UI Variable Display") ? "Segoe UI Variable Display" : "Segoe UI";

        public static Font DisplayFont(float size)
        {
            return SharedFont(displayFamily, size, FontStyle.Bold);
        }

        public static Panel Card()
        {
            return new RoundedCard { BackColor = Color.White, Padding = new Padding(14) };
        }

        public static Button Button(string text, bool primary)
        {
            FontStyle fontStyle;
            Color backgroundColour;
            Color textColour;
            Color hoverColour;
            int borderSize;

            if (primary)
            {
                fontStyle = FontStyle.Bold;
                backgroundColour = Blue;
                textColour = Color.White;
                hoverColour = HoverBlue;
                borderSize = 0;
            }
            else
            {
                // Same weight as the primary button so a Save/Clear pair reads as one set.
                fontStyle = FontStyle.Bold;
                backgroundColour = Color.White;
                textColour = Ink;
                hoverColour = Background;
                borderSize = 1;
            }

            Button button = new RoundedButton
            {
                Text = text,
                Height = 34,
                Font = SharedFont("Segoe UI", 9, fontStyle),
                BackColor = backgroundColour,
                ForeColor = textColour,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderSize = borderSize;
            button.FlatAppearance.BorderColor = primary ? Border : InputBorder;
            button.FlatAppearance.MouseOverBackColor = primary ? hoverColour : RowHover;
            button.FlatAppearance.MouseDownBackColor = primary ? ColorTranslator.FromHtml("#1E40AF") : PaleBlue;
            return button;
        }

        // Refresh button for a page header. Disabled while reloading, so repeated clicks cannot stack up reloads.
        public static Button RefreshButton(Func<Task> reload)
        {
            Button refresh = Button("Refresh", false);
            refresh.Width = 95;
            refresh.Click += async delegate
            {
                refresh.Enabled = false;
                try { await reload(); }
                finally { refresh.Enabled = true; }
            };
            return refresh;
        }

        public static Button IconButton(string label, string icon, bool primary, string colour = "white")
        {
            Button button = Button("  " + label, primary);
            int iconSize;
            ContentAlignment imageAlignment;
            TextImageRelation imageRelation;

            if (icon == "arrow-right")
            {
                iconSize = 17;
                imageAlignment = ContentAlignment.MiddleRight;
                imageRelation = TextImageRelation.TextBeforeImage;
            }
            else
            {
                iconSize = 18;
                imageAlignment = ContentAlignment.MiddleLeft;
                imageRelation = TextImageRelation.ImageBeforeText;
            }

            button.Image = SmallIcon(icon, colour, iconSize);
            button.ImageAlign = imageAlignment;
            button.TextImageRelation = imageRelation;
            button.TextAlign = ContentAlignment.MiddleCenter;
            button.Padding = new Padding(10, 0, 10, 0);
            return button;
        }

        public static void RoundCorners(Control control, int radius)
        {
            void Update(object?sender, EventArgs args)
            {
                if (control.Width < 2 || control.Height < 2) return;
                using (GraphicsPath path = RoundedPath(new Rectangle(0, 0, control.Width, control.Height), radius))
                {
                    Region? old = control.Region;
                    control.Region = new Region(path);
                    old?.Dispose();
                }
            }
            control.SizeChanged += Update;
            Update(control, EventArgs.Empty);
        }

        public static GraphicsPath RoundedPath(Rectangle area, int radius)
        {
            int diameter = Math.Min(radius * 2, Math.Min(area.Width, area.Height));
            GraphicsPath path = new GraphicsPath();
            if (diameter < 2) { path.AddRectangle(area); return path; }
            int right = area.Right - diameter;
            int bottom = area.Bottom - diameter;
            path.AddArc(area.Left, area.Top, diameter, diameter, 180, 90);
            path.AddArc(right, area.Top, diameter, diameter, 270, 90);
            path.AddArc(right, bottom, diameter, diameter, 0, 90);
            path.AddArc(area.Left, bottom, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static TextBox TextBox(string placeholder)
        {
            return new TextBox
            {
                PlaceholderText = placeholder,
                Height = 31,
                Font = SharedFont("Segoe UI", 9),
                BorderStyle = BorderStyle.FixedSingle,
                ForeColor = Ink,
                BackColor = Color.White
            };
        }

        // The icon is inside the same search area as the TextBox.
        public static Panel SearchBox(TextBox input, int width)
        {
            Panel panel = new Panel { Size = new Size(width, 34), BackColor = Color.White };
            RoundCorners(panel, 7);
            PictureBox image = new PictureBox
            {
                Image = Icon("search", "muted"),
                SizeMode = PictureBoxSizeMode.Zoom,
                Location = new Point(10, 8),
                Size = new Size(18, 18)
            };
            input.BorderStyle = BorderStyle.None;
            input.Location = new Point(35, 8);
            input.Width = width - 44;
            input.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            panel.Controls.Add(image);
            panel.Controls.Add(input);
            panel.Paint += (sender, e) =>
            {
                using (Pen pen = new Pen(Border))
                using (GraphicsPath p = RoundedPath(new Rectangle(0, 0, panel.Width - 1, panel.Height - 1), 7))
                    e.Graphics.DrawPath(pen, p);
            };
            panel.Click += (sender, e) => input.Focus();
            image.Click += (sender, e) => input.Focus();
            return panel;
        }

        public static ComboBox Combo(params string[] choices)
        {
            ComboBox combo = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = SharedFont("Segoe UI", 9),
                Height = 30,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White
            };
            combo.Items.AddRange(choices);
            if (combo.Items.Count > 0) combo.SelectedIndex = 0;
            return combo;
        }

        public static DataGridView Grid()
        {
            DataGridView grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.None,
                AutoGenerateColumns = false,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                MultiSelect = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                EnableHeadersVisualStyles = false,
                ColumnHeadersHeight = 42,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                // Single uses the light GridColor; the default (Raised) draws dark 3D lines
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single,
                GridColor = Border,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                Font = SharedFont("Segoe UI", 9),
                RowTemplate = { Height = 46 }
            };
            grid.ColumnHeadersDefaultCellStyle.BackColor = PaleBlue;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Ink;
            grid.ColumnHeadersDefaultCellStyle.Font = SharedFont("Segoe UI", 9, FontStyle.Bold);
            grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = PaleBlue;
            grid.DefaultCellStyle.BackColor = Color.White;
            grid.DefaultCellStyle.ForeColor = Ink;
            grid.DefaultCellStyle.SelectionBackColor = RowHover;
            grid.DefaultCellStyle.SelectionForeColor = Ink;
            grid.AlternatingRowsDefaultCellStyle.BackColor = ColorTranslator.FromHtml("#F8FAFC");
            grid.CellMouseEnter += (sender, e) =>
            {
                if (e.RowIndex < 0) return;
                grid.Rows[e.RowIndex].DefaultCellStyle.BackColor = RowHover;
                grid.Cursor = e.ColumnIndex >= 0 && grid.Columns[e.ColumnIndex] is DataGridViewButtonColumn ? Cursors.Hand : Cursors.Default;
            };
            grid.CellMouseLeave += (sender, e) =>
            {
                if (e.RowIndex < 0 || e.RowIndex >= grid.Rows.Count) return;
                if (e.RowIndex % 2 == 0)
                {
                    grid.Rows[e.RowIndex].DefaultCellStyle.BackColor = Color.White;
                }
                else
                {
                    grid.Rows[e.RowIndex].DefaultCellStyle.BackColor = ColorTranslator.FromHtml("#F8FAFC");
                }
            };
            grid.CellPainting += PaintPillCell;
            return grid;
        }

        // Action buttons become rounded pills with icons and "Status" text becomes a coloured chip.
        // Pages that paint their own cells (User Management) unhook this handler and attach their own.
        private static readonly Font pillFont = SharedFont("Segoe UI", 8, FontStyle.Bold);

        internal static void PaintPillCell(object? sender, DataGridViewCellPaintingEventArgs e)
        {
            if (sender is not DataGridView grid || e.Graphics == null || e.RowIndex < 0 || e.ColumnIndex < 0) return;
            DataGridViewColumn column = grid.Columns[e.ColumnIndex];
            string text;
            string? glyph = null;
            string glyphColour = "blue";
            Color fill;
            Color foreground;
            int maxWidth = 90;
            if (column is DataGridViewButtonColumn button)
            {
                text = button.Text ?? "";
                if (column.Name == "Delete")
                {
                    glyph = "minus"; glyphColour = "red";
                    fill = ColorTranslator.FromHtml("#FFF1F2"); foreground = Red;
                }
                else
                {
                    glyph = column.Name == "Edit" ? "edit" : null;
                    fill = RowHover; foreground = Blue;
                }
            }
            else if (column.Name == "Status" && e.Value is string status && status.Length > 0)
            {
                text = "●  " + status;
                bool active = status == "Active";
                fill = active ? LightGreen : Background;
                foreground = active ? Green : Muted;
                maxWidth = 100;
            }
            else return;

            e.PaintBackground(e.CellBounds, true);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            int width = Math.Min(e.CellBounds.Width - 8, maxWidth);
            Rectangle pill = new Rectangle(e.CellBounds.X + (e.CellBounds.Width - width) / 2,
                e.CellBounds.Y + 10, width, e.CellBounds.Height - 20);
            if (pill.Width < 10 || pill.Height < 5) { e.Handled = true; return; }
            using (SolidBrush brush = new SolidBrush(fill))
            using (GraphicsPath path = RoundedPath(pill, 7))
                e.Graphics.FillPath(brush, path);
            Rectangle textArea = pill;
            if (glyph != null && Icon(glyph, glyphColour) is Image image)
            {
                e.Graphics.DrawImage(image, pill.X + 9, pill.Y + (pill.Height - 15) / 2, 15, 15);
                textArea = new Rectangle(pill.X + 20, pill.Y, pill.Width - 20, pill.Height);
            }
            TextRenderer.DrawText(e.Graphics, text, pillFont, textArea, foreground,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            e.Handled = true;
        }

        public static void AddTextColumn(DataGridView grid, string name, string title, int widthPercent)
        {
            DataGridViewTextBoxColumn col = new DataGridViewTextBoxColumn
            {
                Name = name,
                HeaderText = title,
                FillWeight = widthPercent,
                MinimumWidth = 55,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
            grid.Columns.Add(col);
        }

        public static void AddActionColumn(DataGridView grid, string name, string title)
        {
            DataGridViewButtonColumn col = new DataGridViewButtonColumn
            {
                Name = name,
                HeaderText = "",
                Text = title,
                UseColumnTextForButtonValue = true,
                FillWeight = 11,
                MinimumWidth = 66,
                FlatStyle = FlatStyle.Flat,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
            col.DefaultCellStyle.BackColor = Color.White;
            col.DefaultCellStyle.ForeColor = Blue;
            grid.Columns.Add(col);
        }

        public static TableLayoutPanel PageLayout(string title, string subtitle, Control filterBar, Control mainContent,
            string icon = "", Func<Task>? refresh = null)
        {
            TableLayoutPanel page = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Background,
                Padding = new Padding(24, 4, 24, 16),
                ColumnCount = 1,
                RowCount = 3
            };
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            Panel heading = new Panel { Dock = DockStyle.Fill };
            // Same icon as the sidebar item, on a tile, so each page is recognisable at a glance.
            int textLeft = 0;
            if (icon != "")
            {
                PictureBox tile = new PictureBox { Image = SmallIcon(icon, "blue", 22), SizeMode = PictureBoxSizeMode.CenterImage,
                    BackColor = PaleBlue, Size = new Size(46, 46), Location = new Point(0, 8) };
                RoundCorners(tile, 12);
                heading.Controls.Add(tile);
                textLeft = 60;
            }
            Label h = Label(title, 18, true);
            h.Font = DisplayFont(18);
            h.Location = new Point(textLeft - 2, 4);
            Label sub = Label(subtitle, 9, false);
            sub.ForeColor = Muted;
            sub.Location = new Point(textLeft, 40);
            heading.Controls.Add(h);
            heading.Controls.Add(sub);
            if (refresh != null)
            {
                // Top right of the header, like the Users and My Profile pages, so it never meets the filter bar
                Button refreshButton = RefreshButton(refresh);
                heading.Controls.Add(refreshButton);
                heading.Resize += delegate { refreshButton.Location = new Point(heading.ClientSize.Width - refreshButton.Width, 14); };
            }
            page.Controls.Add(heading, 0, 0);
            page.Controls.Add(filterBar, 0, 1);
            page.Controls.Add(mainContent, 0, 2);
            return page;
        }

        public static TableLayoutPanel TwoColumnContent(Control left, Control right)
        {
            TableLayoutPanel panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 70));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            left.Dock = DockStyle.Fill;
            right.Dock = DockStyle.Fill;
            left.Margin = new Padding(0, 0, 12, 0);
            right.Margin = new Padding(0);
            panel.Controls.Add(left, 0, 0);
            panel.Controls.Add(right, 1, 0);
            return panel;
        }

        public static Label FieldLabel(Control parent, string text, int y)
        {
            Label l = Label(text, 9, false);
            l.ForeColor = Muted;
            l.Location = new Point(14, y);
            parent.Controls.Add(l);
            return l;
        }

        public static T Field<T>(Control parent, T control, int y) where T : Control
        {
            control.Location = new Point(14, y);
            control.Width = Math.Max(120, parent.Width - 30);
            control.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            parent.Controls.Add(control);
            return control;
        }

        // Turns an editor card into the shared editor style: navy title bar (as on Home) over a slate surface.
        public static void EditorPanel(Panel card, Label title, string icon)
        {
            const int barHeight = 54;
            card.BackColor = Surface;
            PictureBox tile = new PictureBox { Image = SmallIcon(icon, "white", 18), SizeMode = PictureBoxSizeMode.CenterImage,
                BackColor = Blue, Size = new Size(32, 32), Location = new Point(14, 11) };
            RoundCorners(tile, 8);
            card.Controls.Add(tile);
            title.Font = DisplayFont(12);
            title.ForeColor = Color.White;
            title.BackColor = Navy;
            title.Location = new Point(56, 15);
            title.AutoEllipsis = true;
            // The navy bar is its own control so it moves with the editor when it scrolls;
            // painted on the card itself it stayed put and left stripes behind
            Panel bar = new Panel { BackColor = card.BackColor, Location = new Point(0, 0), Size = new Size(card.Width, barHeight),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            bar.Paint += (sender, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush navy = new SolidBrush(Navy))
                using (GraphicsPath shape = RoundedPath(new Rectangle(0, 0, bar.Width - 1, barHeight * 2), 10))
                    e.Graphics.FillPath(navy, shape);
            };
            card.Controls.Add(bar);
            bar.SendToBack();
        }

        // Lays out one row of labelled inputs (one or more columns) and returns the y for the next row.
        public static int FieldRow(Control parent, int y, params (string Text, Control Input)[] cells)
        {
            const int left = 14, gap = 10, labelHeight = 18;
            Label[] labels = new Label[cells.Length];
            InputShell[] shells = new InputShell[cells.Length];
            for (int i = 0; i < cells.Length; i++)
            {
                labels[i] = Label(cells[i].Text, 8, true);
                labels[i].ForeColor = LabelInk;
                parent.Controls.Add(labels[i]);
                shells[i] = new InputShell(cells[i].Input);
                parent.Controls.Add(shells[i]);
            }
            void Arrange()
            {
                int total = Math.Max(150, parent.ClientSize.Width - left * 2);
                int width = (total - gap * (cells.Length - 1)) / cells.Length;
                for (int i = 0; i < cells.Length; i++)
                {
                    int x = left + i * (width + gap);
                    labels[i].Location = new Point(x + 2, y);
                    shells[i].SetBounds(x, y + labelHeight, width, shells[i].Height);
                }
            }
            parent.Resize += delegate { Arrange(); };
            Arrange();
            int tallest = 0;
            foreach (InputShell shell in shells) tallest = Math.Max(tallest, shell.Height);
            return y + labelHeight + tallest + 4;
        }

        // Places editor buttons side by side, sharing the panel width; returns the y below them.
        public static int ButtonRow(Control parent, int y, params Button[] buttons)
        {
            const int left = 14, gap = 10, height = 38;
            foreach (Button button in buttons) parent.Controls.Add(button);
            void Arrange()
            {
                int total = Math.Max(150, parent.ClientSize.Width - left * 2);
                int width = (total - gap * (buttons.Length - 1)) / buttons.Length;
                for (int i = 0; i < buttons.Length; i++)
                    buttons[i].SetBounds(left + i * (width + gap), y, width, height);
            }
            parent.Resize += delegate { Arrange(); };
            Arrange();
            return y + height + 10;
        }

        public static Panel FilterPanel()
        {
            return new Panel { Dock = DockStyle.Fill, BackColor = Background };
        }
    }

    // Rounded input frame: white field, slate border, darker on hover, blue border with a pale-blue ring on focus.
    // The real input control lives inside unchanged, so form code keeps reading and writing it directly.
    internal class InputShell : Panel
    {
        private const int Ring = 2;
        private readonly Control input;
        private readonly Panel? clip;
        private readonly Button? passwordToggle;
        private bool hovered;

        public InputShell(Control field, bool showPasswordToggle = false)
        {
            input = field;
            DoubleBuffered = true;
            ResizeRedraw = true;
            Cursor = Cursors.IBeam;
            bool multiline = (input is TextBox box && box.Multiline) || input is ListBox;
            if (input is TextBox text)
            {
                text.BorderStyle = BorderStyle.None;
                text.BackColor = Color.White;
                Controls.Add(input);
            }
            else if (input is NumericUpDown number)
            {
                number.BorderStyle = BorderStyle.None;
                number.BackColor = Color.White;
                Controls.Add(input);
            }
            else if (input is ListBox list)
            {
                list.BorderStyle = BorderStyle.None;
                Controls.Add(input);
            }
            else
            {
                // ComboBox and DateTimePicker always draw their own border; a clipping panel hides it.
                clip = new Panel { BackColor = Color.White };
                clip.Controls.Add(input);
                Controls.Add(clip);
                Cursor = Cursors.Hand;
            }
            input.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            Height = multiline ? input.Height + 16 + Ring * 2 : 34;

            if (showPasswordToggle && input is TextBox passwordBox && !passwordBox.Multiline)
            {
                var toggle = new Button
                {
                    Text = "", Width = 30, Height = 26,
                    FlatStyle = FlatStyle.Flat, BackColor = Color.White,
                    UseVisualStyleBackColor = false,
                    Cursor = Cursors.Hand, TabStop = true, TabIndex = 1,
                    ImageAlign = ContentAlignment.MiddleCenter,
                    AccessibleDescription = "Show or hide this password only."
                };
                passwordToggle = toggle;
                toggle.FlatAppearance.BorderSize = 0;
                passwordBox.TabIndex = 0;
                Controls.Add(toggle);

                toggle.Click += delegate
                {
                    int start = passwordBox.SelectionStart;
                    int length = passwordBox.SelectionLength;
                    passwordBox.UseSystemPasswordChar = !passwordBox.UseSystemPasswordChar;
                    UpdatePasswordEye();
                    passwordBox.Focus();
                    passwordBox.Select(start, length);
                    Invalidate();
                };
                passwordBox.TextChanged += delegate
                {
                    // Clearing after success or pressing Clear always restores masking.
                    if (passwordBox.TextLength == 0 && !passwordBox.UseSystemPasswordChar)
                    {
                        passwordBox.UseSystemPasswordChar = true;
                        UpdatePasswordEye();
                    }
                };
                passwordBox.EnabledChanged += delegate
                {
                    toggle.Enabled = passwordBox.Enabled;
                };
                toggle.Enter += delegate { Invalidate(); };
                toggle.Leave += delegate { Invalidate(); };
                passwordBox.UseSystemPasswordChar = true;
                toggle.Enabled = passwordBox.Enabled;
                UpdatePasswordEye();
                PerformLayout();
            }

            input.Enter += delegate { Invalidate(); };
            input.Leave += delegate { Invalidate(); };
            input.EnabledChanged += delegate { if (clip != null) clip.BackColor = Fill; Invalidate(); };
            EventHandler hoverOn = delegate { hovered = true; Invalidate(); };
            EventHandler hoverOff = delegate { hovered = ClientRectangle.Contains(PointToClient(MousePosition)); Invalidate(); };
            MouseEnter += hoverOn;
            MouseLeave += hoverOff;
            input.MouseEnter += hoverOn;
            input.MouseLeave += hoverOff;
            Click += delegate { input.Focus(); };
        }

        public void HidePassword()
        {
            if (passwordToggle == null || input is not TextBox passwordBox) return;
            passwordBox.UseSystemPasswordChar = true;
            UpdatePasswordEye();
        }

        private void UpdatePasswordEye()
        {
            if (passwordToggle == null || input is not TextBox passwordBox) return;
            bool hidden = passwordBox.UseSystemPasswordChar;
            string fieldName = passwordBox.AccessibleName ?? "password";
            passwordToggle.AccessibleName = (hidden ? "Show " : "Hide ") + fieldName;
            passwordToggle.Image = hidden
                ? Ui.SmallIcon("eye", "muted", 20)
                : Ui.SmallIcon("eye-off", "blue", 20);
        }

        private Color Fill => input.Enabled ? Color.White : Ui.Background;

        protected override void OnParentChanged(EventArgs e)
        {
            base.OnParentChanged(e);
            if (Parent != null) BackColor = Parent.BackColor;
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            int inner = Width - Ring * 2;
            if (clip != null)
            {
                int h = input.Height - 2;
                clip.SetBounds(Ring + 4, (Height - h) / 2, Math.Max(20, inner - 8), h);
                input.SetBounds(-1, -1, clip.Width + 2, input.Height);
            }
            else if (input is TextBox box && !box.Multiline)
            {
                int reservedWidth = passwordToggle == null ? 0 : 34;
                input.SetBounds(Ring + 10, (Height - input.Height) / 2,
                    Math.Max(20, inner - 20 - reservedWidth), input.Height);
                if (passwordToggle != null)
                {
                    passwordToggle.SetBounds(Width - Ring - 36, Ring + 3, 30,
                        Math.Max(18, Height - Ring * 2 - 6));
                    passwordToggle.BringToFront();
                }
            }
            else if (input is NumericUpDown)
                input.SetBounds(Ring + 8, (Height - input.Height) / 2, Math.Max(20, inner - 12), input.Height);
            else
                input.SetBounds(Ring + 10, Ring + 8, Math.Max(20, inner - 20), Math.Max(10, Height - Ring * 2 - 16));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            bool focused = input.ContainsFocus || passwordToggle?.Focused == true;
            if (focused)
            {
                using (SolidBrush halo = new SolidBrush(Ui.PaleBlue))
                using (GraphicsPath outer = Ui.RoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), 10))
                    e.Graphics.FillPath(halo, outer);
            }
            Rectangle box = new Rectangle(Ring, Ring, Width - Ring * 2 - 1, Height - Ring * 2 - 1);
            using (GraphicsPath path = Ui.RoundedPath(box, 8))
            {
                using (SolidBrush fill = new SolidBrush(Fill))
                    e.Graphics.FillPath(fill, path);
                Color edge = focused ? Ui.Blue : hovered && input.Enabled ? Ui.InputHover : Ui.InputBorder;
                using (Pen pen = new Pen(edge, focused ? 1.6f : 1f))
                    e.Graphics.DrawPath(pen, path);
            }
        }
    }

    // Button painted with anti-aliased rounded corners. Region clipping (RoundCorners) gives jagged edges and
    // cuts off the flat border, so this draws the shape itself. Colours still come from BackColor and
    // FlatAppearance, so pages that recolour a button (e.g. the red Log Out) keep working.
    internal class RoundedButton : Button
    {
        private bool hovered;
        private bool pressed;

        public RoundedButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
        }

        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { pressed = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }

        private Color SurroundColour()
        {
            for (Control? c = Parent; c != null; c = c.Parent)
                if (c.BackColor.A == 255) return c.BackColor;
            return Ui.Background;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(SurroundColour());
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color fill = BackColor;
            if (!Enabled) fill = Ui.Border;
            else if (pressed && !FlatAppearance.MouseDownBackColor.IsEmpty) fill = FlatAppearance.MouseDownBackColor;
            else if (hovered && !FlatAppearance.MouseOverBackColor.IsEmpty) fill = FlatAppearance.MouseOverBackColor;

            // Half-pixel inset keeps the 1px border crisp on every side.
            RectangleF shape = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
            using (GraphicsPath path = RoundedPathF(shape, 8))
            {
                using (SolidBrush brush = new SolidBrush(fill))
                    g.FillPath(brush, path);
                if (FlatAppearance.BorderSize > 0)
                {
                    Color edge = hovered && Enabled ? Ui.InputHover : FlatAppearance.BorderColor;
                    using (Pen pen = new Pen(edge, 1f))
                        g.DrawPath(pen, path);
                }
            }
            if (Focused && ShowFocusCues)
            {
                using (Pen ring = new Pen(Color.FromArgb(150, Ui.Blue), 1.5f))
                using (GraphicsPath inner = RoundedPathF(new RectangleF(2.5f, 2.5f, Width - 6f, Height - 6f), 6))
                    g.DrawPath(ring, inner);
            }

            // Icon and text are centred together as one group.
            string label = Text.Trim();
            Color textColour = Enabled ? ForeColor : Ui.Muted;
            Size textSize = TextRenderer.MeasureText(g, label, Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            int imageWidth = Image == null ? 0 : Image.Width;
            int spacing = Image == null || label.Length == 0 ? 0 : 8;
            int groupWidth = imageWidth + spacing + textSize.Width;
            int x = (Width - groupWidth) / 2;
            bool textFirst = TextImageRelation == TextImageRelation.TextBeforeImage;
            int textX = textFirst ? x : x + imageWidth + spacing;
            if (Image != null)
            {
                int imageX = textFirst ? x + textSize.Width + spacing : x;
                g.DrawImage(Image, imageX, (Height - Image.Height) / 2, Image.Width, Image.Height);
            }
            TextRenderer.DrawText(g, label, Font, new Point(textX, (Height - textSize.Height) / 2), textColour,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        private static GraphicsPath RoundedPathF(RectangleF area, float radius)
        {
            float d = Math.Min(radius * 2, Math.Min(area.Width, area.Height));
            GraphicsPath path = new GraphicsPath();
            path.AddArc(area.Left, area.Top, d, d, 180, 90);
            path.AddArc(area.Right - d, area.Top, d, d, 270, 90);
            path.AddArc(area.Right - d, area.Bottom - d, d, d, 0, 90);
            path.AddArc(area.Left, area.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    // Native WinForms card, no UI library or NuGet package.
    internal class RoundedCard : Panel
    {
        public RoundedCard()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
        }

        // Windows scrolls by copying pixels, which would move the border drawn below; redraw it instead
        protected override void OnScroll(ScrollEventArgs se)
        {
            base.OnScroll(se);
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Invalidate();
        }

        protected override Point ScrollToControl(Control activeControl)
        {
            Invalidate();
            return base.ScrollToControl(activeControl);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen border = new Pen(Ui.Border))
            using (GraphicsPath path = Ui.RoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), 10))
                e.Graphics.DrawPath(border, path);
        }
    }
}
