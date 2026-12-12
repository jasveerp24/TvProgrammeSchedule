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
        // The dark navy colour of the left menu and banners.
        public static readonly Color Navy = ColorTranslator.FromHtml("#0F2342");

        // The light grey-blue page background.
        public static readonly Color Background = ColorTranslator.FromHtml("#F1F5F9");

        // The main blue used for buttons and highlights.
        public static readonly Color Blue = ColorTranslator.FromHtml("#2563EB");

        // The darker blue used when a blue button is hovered.
        public static readonly Color HoverBlue = ColorTranslator.FromHtml("#1D4ED8");

        // The dark text colour.
        public static readonly Color Ink = ColorTranslator.FromHtml("#1E293B");

        // The grey colour for secondary text.
        public static readonly Color Muted = ColorTranslator.FromHtml("#64748B");

        // The colour of borders and dividing lines.
        public static readonly Color Border = ColorTranslator.FromHtml("#E2E8F0");

        // The pale blue used for icon tiles and selected rows.
        public static readonly Color PaleBlue = ColorTranslator.FromHtml("#DBEAFE");

        // The red used for errors and delete buttons.
        public static readonly Color Red = ColorTranslator.FromHtml("#DC2626");

        // The bright red of the current-time line on the schedule.
        public static readonly Color currentTimeRed = ColorTranslator.FromHtml("#EF4444");

        // The green used for success and active states.
        public static readonly Color Green = ColorTranslator.FromHtml("#15803D");

        // The pale green behind green badges.
        public static readonly Color LightGreen = ColorTranslator.FromHtml("#DCFCE7");

        // The pale red behind red badges.
        public static readonly Color LightRed = ColorTranslator.FromHtml("#FEE2E2");

        // The background of a table row under the mouse.
        public static readonly Color RowHover = ColorTranslator.FromHtml("#EFF6FF");

        // Editor panels: a faint slate surface so white inputs stand out, with slate input borders.
        public static readonly Color Surface = ColorTranslator.FromHtml("#F8FAFC");

        // The border colour of text boxes.
        public static readonly Color InputBorder = ColorTranslator.FromHtml("#CBD5E1");

        // The border colour of a text box under the mouse.
        public static readonly Color InputHover = ColorTranslator.FromHtml("#94A3B8");

        // The colour of the small labels above inputs.
        public static readonly Color LabelInk = ColorTranslator.FromHtml("#475569");


        // Public method names remain stable until teammates agree on a shared rename.
                public static Image? Icon(string name, string colour = "blue")
        {
            return IconAssets.getIcon(name, colour);
        }

        // Returns a small icon of the given name, colour and size, or null when it does not exist.
        public static Image? SmallIcon(string name, string colour, int size)
        {
            return IconAssets.getSmallIcon(name, colour, size);
        }
        // A running time in minutes as "2h 50m", "58m" or "2h"
        // Blank text box means "no value".
        public static string? OptionalText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            return text.Trim();
        }

        // A number box left at 0 means "no value".
        public static int? OptionalNumber(NumericUpDown box)
        {
            if (box.Value == 0) return null;
            return (int)box.Value;
        }

        // Select the first item, or nothing when the list is empty.
        public static int FirstIndex(ComboBox combo)
        {
            if (combo.Items.Count > 0) return 0;
            return -1;
        }

        // Formats a running time in minutes as "45m", "2h" or "1h 30m".
        public static string DurationText(int minutes)
        {
            if (minutes < 60) return minutes + "m";
            if (minutes % 60 == 0) return minutes / 60 + "h";
            return minutes / 60 + "h " + minutes % 60 + "m";
        }

        // Controls never dispose their Font, so one shared instance per family/size/style avoids piling up GDI handles
        private static readonly Dictionary<(string, float, FontStyle), Font> fonts = new();

        // Returns a font from a shared cache, so the same font is not created again and again.
        public static Font SharedFont(string family, float size, FontStyle style = FontStyle.Regular)
        {
            if (!fonts.TryGetValue((family, size, style), out Font? font))
            {
                font = new Font(family, size, style);
                fonts[(family, size, style)] = font;
            }
            return font;
        }

        // Creates a label with the standard font, colour and size.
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

        // Creates a label with a rounded background.
        internal static Label roundedLabel(string text, int size, bool bold)
        {
            FontStyle style = FontStyle.Regular;
            if (bold) style = FontStyle.Bold;
            return new RoundedSurfaceLabel
            {
                Text = text, AutoSize = true, Font = SharedFont("Segoe UI", size, style),
                ForeColor = Ink, BackColor = Color.Transparent, UseMnemonic = false
            };
        }

        // Windows 11 ships Segoe UI Variable Display, a tighter headline cut; older Windows falls back to Segoe UI.
        private static readonly string displayFamily = findDisplayFamily();

        // Chooses the heading font: "Segoe UI Variable Display" when the computer has it, otherwise "Segoe UI".
        private static string findDisplayFamily()
        {
            if (Array.Exists(FontFamily.Families, f => f.Name == "Segoe UI Variable Display")) return "Segoe UI Variable Display";
            return "Segoe UI";
        }

        // Returns the bold heading font at the given size.
        public static Font DisplayFont(float size)
        {
            return SharedFont(displayFamily, size, FontStyle.Bold);
        }

        // Returns the background and text colours for a role badge.
        internal static (Color fill, Color ink) roleColours(string role)
        {
            if (role == "Admin" || role == "Administrator")
                return (ColorTranslator.FromHtml("#EDE9FE"), ColorTranslator.FromHtml("#6D28D9"));
            else if (role == "Scheduler") return (PaleBlue, HoverBlue);
            else return (Background, LabelInk);
        }

        // Creates a white card with rounded corners and a border.
        public static Panel Card()
        {
            return new RoundedCard { BackColor = Color.White, Padding = new Padding(14) };
        }

        // Makes a card change colour smoothly when the mouse moves over it.
        internal static void animateCardHover(Panel card, Color normal, Color hover)
        {
            UiMotion motion = new UiMotion(card);
            void change(Color target)
            {
                Color initial = card.BackColor;
                motion.start(165, fraction =>
                {
                    card.BackColor = UiMotion.blend(initial, target, fraction);
                    card.Invalidate();
                });
            }
            EventHandler enter = delegate { change(hover); };
            EventHandler leave = delegate
            {
                if (!card.ClientRectangle.Contains(card.PointToClient(Cursor.Position))) change(normal);
            };
            card.MouseEnter += enter;
            card.MouseLeave += leave;
            card.Paint += (sender, e) =>
            {
                if (card.BackColor == normal || card.Width < 10 || card.Height < 10 || SystemInformation.HighContrast) return;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                int radius = 8;
                if (card is RoundedSurface surface) radius = surface.cornerRadius;
                using (Pen edge = new Pen(Color.FromArgb(150, 147, 197, 253), 1.5f))
                using (GraphicsPath path = RoundedSurfacePainter.outline(card, radius))
                {
                    e.Graphics.DrawPath(edge, path);
                }
            };
            foreach (Control child in card.Controls)
            {
                child.MouseEnter += enter;
                child.MouseLeave += leave;
            }
        }

        // Creates a standard button. A primary button is blue, any other is white with a border.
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
            if (primary)
            {
                button.FlatAppearance.BorderColor = Border;
                button.FlatAppearance.MouseOverBackColor = hoverColour;
                button.FlatAppearance.MouseDownBackColor = ColorTranslator.FromHtml("#1E40AF");
            }
            else
            {
                button.FlatAppearance.BorderColor = InputBorder;
                button.FlatAppearance.MouseOverBackColor = PaleBlue;
                button.FlatAppearance.MouseDownBackColor = PaleBlue;
            }
            return button;
        }

        // Creates a square button that shows only an icon, with a tooltip description.
        public static Button iconOnlyButton(string icon, string colour, string description, int size = 34)
        {
            Button button = Button(string.Empty, false);
            button.Size = new Size(size, size);
            button.Image = SmallIcon(icon, colour, 18);
            button.ImageAlign = ContentAlignment.MiddleCenter;
            button.AccessibleName = description;
            button.AccessibleDescription = description;
            ToolTip hint = PreferencesService.createToolTip();
            hint.SetToolTip(button, description);
            button.Disposed += delegate { hint.Dispose(); };
            return button;
        }

        // Disable refresh until the reload and its final visual rotation finish.
        public static Button RefreshButton(Func<Task> reload)
        {
            Button refresh = iconOnlyButton("refresh-cw", "blue", "Refresh data");
            refresh.Image = SmallIcon("refresh-cw", "blue", 22);
            refresh.Click += async delegate
            {
                refresh.Enabled = false;
                RoundedButton? animated = refresh as RoundedButton;
                if (animated != null) animated.startRotation();
                try
                {
                    await reload();
                }
                finally
                {
                    if (!refresh.IsDisposed)
                    {
                        if (animated != null) await animated.finishRotationAsync();
                        if (!refresh.IsDisposed && !refresh.Disposing) refresh.Enabled = true;
                    }
                }
            };
            return refresh;
        }

        // Creates a button with an icon and a text label.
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

        // Gives a control rounded corners, using its own corner setting when it has one.
        public static void RoundCorners(Control control, int radius)
        {
            if (control is RoundedSurface surface)
            {
                surface.cornerRadius = radius;
                control.Invalidate();
                return;
            }

            // Compatibility for controls that do not own their background painting.
            Control? observedParent = null;
            EventHandler refresh = (sender, args) => control.Invalidate();
            void observeParent(object? sender, EventArgs args)
            {
                if (observedParent != null) observedParent.BackColorChanged -= refresh;
                observedParent = control.Parent;
                if (observedParent != null) observedParent.BackColorChanged += refresh;
                control.Invalidate();
            }
            control.ParentChanged += observeParent;
            control.SizeChanged += refresh;
            control.Disposed += delegate
            {
                if (observedParent != null) observedParent.BackColorChanged -= refresh;
            };
            control.Paint += (sender, args) => paintSmoothCorners(control, args.Graphics, radius);
            observeParent(control, EventArgs.Empty);
        }

        // Draws smooth rounded corners over the edge of a control.
        private static void paintSmoothCorners(Control control, Graphics graphics, int radius)
        {
            if (control.Width < 2 || control.Height < 2) return;
            Color surround = control.Parent?.BackColor ?? Background;
            Control? ancestor = control.Parent;
            while (surround.A < 255 && ancestor?.Parent != null)
            {
                ancestor = ancestor.Parent;
                surround = ancestor.BackColor;
            }
            if (surround.A < 255) surround = Background;
            GraphicsState state = graphics.Save();
            try
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using GraphicsPath mask = new GraphicsPath(FillMode.Alternate);
                Rectangle exterior = control.ClientRectangle;
                exterior.Inflate(3, 3);
                mask.AddRectangle(exterior);
                using GraphicsPath inside = RoundedSurfacePainter.outline(control, radius);
                mask.AddPath(inside, false);
                using SolidBrush brush = new SolidBrush(surround);
                graphics.FillPath(brush, mask);
            }
            finally
            {
                graphics.Restore(state);
            }
        }

        // Centres a child control inside its parent.
        internal static void centreChild(Control parent, Control child)
        {
            child.Dock = DockStyle.None;
            child.Anchor = AnchorStyles.None;
            void arrange()
            {
                child.Location = new Point((parent.ClientSize.Width - child.Width) / 2,
                    (parent.ClientSize.Height - child.Height) / 2);
            }
            parent.Resize += delegate { arrange(); };
            child.SizeChanged += delegate { arrange(); };
            arrange();
        }

        // Builds the outline of a rounded rectangle.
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

        // Creates a text box with a placeholder.
        public static TextBox TextBox(string placeholder)
        {
            return new TextBox
            {
                PlaceholderText = placeholder,
                AccessibleName = placeholder,
                Height = 31,
                Font = SharedFont("Segoe UI", 10),
                BorderStyle = BorderStyle.FixedSingle,
                ForeColor = Ink,
                BackColor = Color.White
            };
        }

        // Creates a rounded search box with a search icon, wrapped around a text box.
        public static Panel SearchBox(TextBox input, int width)
        {
            Panel panel = new RoundedSurfacePanel { Size = new Size(width, 34), BackColor = Color.White };
            RoundCorners(panel, 7);
            PictureBox image = new PictureBox
            {
                Image = Icon("search", "muted"),
                SizeMode = PictureBoxSizeMode.Zoom,
                Location = new Point(10, 8),
                Size = new Size(18, 18)
            };
            input.BorderStyle = BorderStyle.None;
            input.Font = SharedFont("Segoe UI", 10);
            input.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            input.TabIndex = 0;
            if (string.IsNullOrEmpty(input.AccessibleName)) input.AccessibleName = input.PlaceholderText;

            Button clear = iconOnlyButton("x", "muted", "Clear search", 26);
            clear.Image = SmallIcon("x", "muted", 15);
            clear.FlatAppearance.BorderSize = 0;
            clear.Location = new Point(width - 30, 4);
            clear.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            clear.TabIndex = 1;
            clear.Click += delegate { input.Focus(); input.Clear(); };
            panel.Controls.Add(image);
            panel.Controls.Add(input);
            panel.Controls.Add(clear);
            void arrangeSearch()
            {
                bool hasText = input.TextLength > 0;
                clear.Enabled = hasText;
                clear.Visible = hasText;
                int rightInset = 12;
                if (hasText) rightInset = 34;
                int height = input.PreferredHeight;
                input.SetBounds(35, Math.Max(0, (panel.ClientSize.Height - height) / 2),
                    Math.Max(1, panel.ClientSize.Width - 35 - rightInset), height);
                clear.Location = new Point(panel.ClientSize.Width - clear.Width - 4,
                    Math.Max(0, (panel.ClientSize.Height - clear.Height) / 2));
                image.Top = Math.Max(0, (panel.ClientSize.Height - image.Height) / 2);
            }
            input.TextChanged += delegate { arrangeSearch(); };
            panel.Resize += delegate { arrangeSearch(); };
            input.FontChanged += delegate { arrangeSearch(); };
            arrangeSearch();
            UiMotion searchFocus = new UiMotion(panel);
            float searchFocusAmount = 0;
            void updateSearchFocus()
            {
                if (panel.IsDisposed || !panel.IsHandleCreated) return;
                panel.BeginInvoke(new Action(() =>
                {
                    if (panel.IsDisposed) return;
                    float initial = searchFocusAmount;
                    float target = 0;
                    if (panel.ContainsFocus) target = 1;
                    searchFocus.start(120, fraction =>
                    {
                        searchFocusAmount = initial + (target - initial) * fraction;
                        panel.Invalidate();
                    });
                }));
            }
            panel.Paint += (sender, e) =>
            {
                Color edge = UiMotion.blend(InputBorder, Blue, searchFocusAmount);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (Pen pen = new Pen(edge))
                using (GraphicsPath path = RoundedSurfacePainter.outline(panel, 7))
                    e.Graphics.DrawPath(pen, path);
            };
            input.Enter += delegate { updateSearchFocus(); };
            input.Leave += delegate { updateSearchFocus(); };
            clear.Enter += delegate { updateSearchFocus(); };
            clear.Leave += delegate { updateSearchFocus(); };
            panel.Click += (sender, e) => input.Focus();
            image.Click += (sender, e) => input.Focus();
            return panel;
        }

        // Creates a drop-down list with the given choices and selects the first one.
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
            LimitDropDown(combo);
            return combo;
        }

        // The most rows a drop-down list shows before it scrolls.
        public const int MaximumDropDownRows = 10;

        // The Windows function that repaints a window immediately.
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool RedrawWindow(IntPtr window, IntPtr area, IntPtr region, uint flags);

        // Paints what scrolling uncovers straight away, instead of after the next batch of
        // scroll steps, so fast scrolling does not show colours drawing out of step.
        public static void PaintPromptlyWhenScrolled(Control root)
        {
            foreach (Control child in root.Controls)
            {
                PaintPromptlyWhenScrolled(child);
            }
            if (root is ScrollableControl scrolling && scrolling.AutoScroll)
            {
                void paintNow(object? sender, EventArgs args)
                {
                    const uint updateNow = 0x0100, allChildren = 0x0080;
                    if (scrolling.IsHandleCreated)
                    {
                        RedrawWindow(scrolling.Handle, IntPtr.Zero, IntPtr.Zero, updateNow | allChildren);
                    }
                }
                scrolling.Scroll += paintNow;
                scrolling.MouseWheel += paintNow;
            }
        }

        // At most 10 rows, sized to the rows the list has when it opens; the rest are reached by scrolling.
        // A short list fits below the box, so Windows opens it downwards.
        public static void LimitDropDown(ComboBox combo)
        {
            combo.MaxDropDownItems = MaximumDropDownRows;
            combo.IntegralHeight = false;
            combo.DropDown += delegate
            {
                int rows = Math.Clamp(combo.Items.Count, 1, MaximumDropDownRows);
                combo.DropDownHeight = combo.ItemHeight * rows + 2;
            };
        }

        // Creates a table with the application's look: flat style, row dividers and a hover colour.
        public static DataGridView Grid()
        {
            DataGridView grid = new StyledGrid
            {
                Dock = DockStyle.Fill,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.None,
                AutoGenerateColumns = false,
                ReadOnly = true,
                ShowCellToolTips = PreferencesService.account.showTooltips,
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
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                GridColor = Border,
                CellBorderStyle = DataGridViewCellBorderStyle.None,
                Font = SharedFont("Segoe UI", 9),
                RowTemplate = { Height = 46 }
            };
            grid.AdvancedCellBorderStyle.All = DataGridViewAdvancedCellBorderStyle.None;
            grid.AdvancedColumnHeadersBorderStyle.All = DataGridViewAdvancedCellBorderStyle.None;
            grid.ColumnHeadersDefaultCellStyle.BackColor = PaleBlue;
            grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(6, 0, 4, 0);
            grid.DefaultCellStyle.Padding = new Padding(5, 0, 4, 0);
            grid.RowPostPaint += drawGridDivider;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Ink;
            grid.ColumnHeadersDefaultCellStyle.Font = SharedFont("Segoe UI", 9, FontStyle.Bold);
            grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = grid.ColumnHeadersDefaultCellStyle.BackColor;
            grid.DefaultCellStyle.BackColor = Color.White;
            grid.DefaultCellStyle.ForeColor = Ink;
            grid.DefaultCellStyle.SelectionBackColor = ColorTranslator.FromHtml("#E5EFFF");
            grid.DefaultCellStyle.SelectionForeColor = Ink;
            grid.AlternatingRowsDefaultCellStyle.BackColor = ColorTranslator.FromHtml("#F8FAFC");
            grid.CellMouseEnter += (sender, e) =>
            {
                if (e.RowIndex < 0 || e.RowIndex >= grid.Rows.Count) return;
                grid.Rows[e.RowIndex].DefaultCellStyle.BackColor = ColorTranslator.FromHtml("#EDF4FF");
                if (e.ColumnIndex >= 0 && grid.Columns[e.ColumnIndex] is DataGridViewButtonColumn) grid.Cursor = Cursors.Hand;
                else grid.Cursor = Cursors.Default;
            };
            grid.CellMouseLeave += (sender, e) =>
            {
                if (e.RowIndex < 0 || e.RowIndex >= grid.Rows.Count) return;
                grid.Rows[e.RowIndex].DefaultCellStyle.BackColor = Color.Empty;
            };
            grid.MouseLeave += delegate
            {
                grid.Cursor = Cursors.Default;
                foreach (DataGridViewRow row in grid.Rows)
                {
                    if (row.DefaultCellStyle.BackColor == ColorTranslator.FromHtml("#EDF4FF")) row.DefaultCellStyle.BackColor = Color.Empty;
                }
                grid.Invalidate();
            };
            grid.CellMouseEnter += (sender, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex >= 0) grid.InvalidateCell(e.ColumnIndex, e.RowIndex);
            };
            grid.CellMouseLeave += (sender, e) =>
            {
                if (e.RowIndex >= 0 && e.RowIndex < grid.Rows.Count && e.ColumnIndex >= 0 && e.ColumnIndex < grid.Columns.Count)
                    grid.InvalidateCell(e.ColumnIndex, e.RowIndex);
            };
            grid.RowsAdded += delegate { grid.Invalidate(); };
            grid.RowsRemoved += delegate { grid.Invalidate(); };
            grid.DataBindingComplete += delegate { grid.Invalidate(); };
            grid.Paint += paintEmptyGrid;
            grid.CellPainting += PaintPillCell;
            return grid;
        }

        // Draws the thin line under a table row.
        private static void drawGridDivider(object? sender, DataGridViewRowPostPaintEventArgs e)
        {
            if (sender is not DataGridView grid || grid.Columns.Count == 0) return;
            int right = Math.Min(grid.ClientSize.Width, e.RowBounds.Right);
            if (right <= e.RowBounds.Left) return;
            using (Pen pen = new Pen(Border))
            {
                e.Graphics.DrawLine(pen, e.RowBounds.Left, e.RowBounds.Bottom - 1, right - 1, e.RowBounds.Bottom - 1);
            }
        }

        // Draws the message shown when a table has no rows.
        private static void paintEmptyGrid(object? sender, PaintEventArgs e)
        {
            if (sender is not StyledGrid grid || grid.Rows.Count != 0) return;
            int top = 0;
            if (grid.ColumnHeadersVisible) top = grid.ColumnHeadersHeight;
            Rectangle area = new Rectangle(0, top, grid.ClientSize.Width, grid.ClientSize.Height - top);
            if (area.Height < 90 || area.Width < 120) return;
            int middle = area.Top + area.Height / 2;
            Image? image = SmallIcon("search", "muted", 28);
            if (image != null) e.Graphics.DrawImage(image, (area.Width - 28) / 2, middle - 40, 28, 28);
            TextRenderer.DrawText(e.Graphics, grid.emptyTitle, SharedFont("Segoe UI", 11, FontStyle.Bold),
                new Rectangle(6, middle - 6, area.Width - 12, 24), Ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(e.Graphics, grid.emptySubtitle, SharedFont("Segoe UI", 9),
                new Rectangle(6, middle + 22, area.Width - 12, 24), Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
        }

        // Starts a loading state on a table. The table shows "Loading" until the returned object is disposed.
        internal static IDisposable beginGridLoad(DataGridView grid)
        {
            return new GridLoadScope(grid);
        }

        // Sets the message shown when a table is empty.
        internal static void setEmptyText(DataGridView grid, string title)
        {
            if (grid is StyledGrid styled)
            {
                styled.defaultTitle = title;
                grid.Invalidate();
            }
        }

        // Paints the background of a table cell, including the hover colour.
        internal static void paintGridCellBackground(DataGridViewCellPaintingEventArgs e)
        {
            if (e.Graphics == null || e.CellStyle == null) return;
            Color background = e.CellStyle.BackColor;
            if (e.RowIndex >= 0 && (e.State & DataGridViewElementStates.Selected) != 0)
                background = e.CellStyle.SelectionBackColor;
            using (SolidBrush brush = new SolidBrush(background))
                e.Graphics.FillRectangle(brush, e.CellBounds);
        }

        // Returns true when the mouse is over the cell.
        internal static bool isCellHovered(DataGridView grid, DataGridViewCellPaintingEventArgs e)
        {
            return grid.Enabled && e.CellBounds.Contains(grid.PointToClient(Cursor.Position));
        }

        // Action buttons become rounded pills with icons and "Status" text becomes a coloured chip.
        // Pages that paint their own cells (User Management) unhook this handler and attach their own.
        private static readonly Font pillFont = SharedFont("Segoe UI", 8, FontStyle.Bold);

        // Draws a table cell as a coloured pill, such as a role or status badge.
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
                    glyph = "trash-2"; glyphColour = "red";
                    fill = ColorTranslator.FromHtml("#FFF1F2"); foreground = Red;
                }
                else
                {
                    glyph = null;
                    if (column.Name == "Edit") glyph = "edit";
                    fill = RowHover; foreground = Blue;
                }
            }
            else if (column.Name == "Status" && e.Value is string status && status.Length > 0)
            {
                text = "●  " + status;
                fill = Background;
                foreground = Muted;
                if (status == "Active") { fill = LightGreen; foreground = Green; }
                else if (status == "Upcoming") { fill = ColorTranslator.FromHtml("#FEF3C7"); foreground = ColorTranslator.FromHtml("#92400E"); }
                maxWidth = 110;
            }
            else if ((column.Name == "Genre" || column.Name == "Role") && e.Value is string category && category.Length > 0)
            {
                text = category;
                fill = Background;
                foreground = LabelInk;
                if (column.Name == "Role")
                {
                    (fill, foreground) = roleColours(category);
                }
                maxWidth = Math.Max(40, TextRenderer.MeasureText(text, pillFont).Width + 20);
            }
            else return;
            if (column is DataGridViewButtonColumn && isCellHovered(grid, e))
            {
                if (foreground == Red) fill = ColorTranslator.FromHtml("#FECACA");
                else fill = ColorTranslator.FromHtml("#BFDBFE");
            }

            paintGridCellBackground(e);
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
                e.Graphics.DrawImage(image, pill.X + 6, pill.Y + (pill.Height - 15) / 2, 15, 15);
                textArea = new Rectangle(pill.X + 23, pill.Y, Math.Max(1, pill.Width - 25), pill.Height);
            }
            TextRenderer.DrawText(e.Graphics, text, pillFont, textArea, foreground,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis |
                TextFormatFlags.PreserveGraphicsClipping);
            e.Handled = true;
        }

        // Adds a text column that takes a percentage of the table's width.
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

        // Adds a button column, such as Edit or Delete.
        public static void AddActionColumn(DataGridView grid, string name, string title)
        {
            DataGridViewButtonColumn col = new DataGridViewButtonColumn
            {
                Name = name,
                HeaderText = "",
                Text = title,
                UseColumnTextForButtonValue = true,
                FillWeight = 11,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                Width = 86,
                MinimumWidth = 86,
                FlatStyle = FlatStyle.Flat,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
            col.DefaultCellStyle.ForeColor = Blue;
            col.ToolTipText = title;
            grid.Columns.Add(col);
        }

        // Builds the standard page layout: a heading, a filter bar and the main content.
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
                PictureBox tile = new RoundedSurfacePictureBox { Image = SmallIcon(icon, "blue", 22), SizeMode = PictureBoxSizeMode.CenterImage,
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
            page.Controls.Add(heading, 0, 0);
            page.Controls.Add(filterBar, 0, 1);
            page.Controls.Add(mainContent, 0, 2);
            if (refresh != null)
            {
                placePageActions(page, filterBar, refresh);
            }
            return page;
        }

        // Places the Refresh button in the page heading.
        private static void placePageActions(TableLayoutPanel page, Control filterBar, Func<Task> reload)
        {
            Button refresh = RefreshButton(reload);
            Control? add = filterBar.Controls["addAction"];
            FlowLayoutPanel actions = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight, WrapContents = false,
                Padding = Padding.Empty, Margin = Padding.Empty, Height = 34
            };
            refresh.Margin = Padding.Empty;
            actions.Controls.Add(refresh);
            int width = refresh.Width;
            if (add != null)
            {
                add.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                add.Height = 34;
                add.Margin = new Padding(10, 0, 0, 0);
                actions.Controls.Add(add);
                width += add.Width + 10;
            }
            actions.Width = width;
            filterBar.Controls.Add(actions);
            void positionActions()
            {
                int filtersRight = 0;
                foreach (Control control in filterBar.Controls)
                {
                    if (control != actions) filtersRight = Math.Max(filtersRight, control.Right);
                }
                int left = Math.Max(0, filterBar.ClientSize.Width - actions.Width);
                int rowHeight = 46;
                int top = 4;
                if (left < filtersRight + 12)
                {
                    rowHeight = 84;
                    top = 42;
                }
                actions.Location = new Point(left, top);
                if (page.RowStyles[1].Height != rowHeight) page.RowStyles[1].Height = rowHeight;
            }
            filterBar.Resize += delegate { positionActions(); };
            positionActions();
        }

        // Builds a layout with two columns, a table on the left and an editor on the right.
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

        // The scroll bar sits beside the rounded card, not inside it, so the card's corners and
        // navy bar stay whole when an editor has to scroll. The card fills the column, or grows to fit.
        public static Panel ScrollingCard(Panel card)
        {
            card.AutoScroll = false;
            card.Dock = DockStyle.Top;
            Panel scroller = new Panel { AutoScroll = true, BackColor = Background };
            scroller.Controls.Add(card);
            void fit(object? sender, EventArgs args)
            {
                int bottom = 0;
                foreach (Control child in card.Controls)
                {
                    if (child.Bottom > bottom)
                    {
                        bottom = child.Bottom;
                    }
                }
                card.Height = Math.Max(bottom + card.Padding.Bottom, scroller.ClientSize.Height);
            }
            foreach (Control child in card.Controls)
            {
                child.SizeChanged += fit;
                child.LocationChanged += fit;
            }
            scroller.Resize += fit;
            fit(null, EventArgs.Empty);
            return scroller;
        }

        // Places a control inside a card at a height and stretches it to the card's width.
        public static T Field<T>(Control parent, T control, int y) where T : Control
        {
            control.Location = new Point(14, y);
            control.Width = Math.Max(120, parent.Width - 30);
            control.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            parent.Controls.Add(control);
            return control;
        }

        // actions (Save, Clear) stay pinned to the bottom of the card; everything between the header and them scrolls.
        internal static EditorTransition createPinnedEditorPanel(Panel card, Panel body, Label title, string icon, params Button[] actions)
        {
            card.Padding = Padding.Empty;
            card.Controls.Add(title);
            var header = buildEditorPanel(card, title, icon);
            EditorTransition transition = new EditorTransition(card, header.bar, title, header.tile);

            Panel bodyScroller = ScrollingCard(body);
            bodyScroller.BackColor = Surface;
            card.Controls.Add(bodyScroller);
            header.bar.BringToFront();

            Panel? actionBar = null;
            if (actions.Length > 0)
            {
                actionBar = new Panel { BackColor = Surface, Width = Math.Max(150, card.ClientSize.Width - 2) };
                // A thin line shows where the scrolling fields end.
                actionBar.Paint += (sender, e) =>
                {
                    using Pen line = new Pen(Border);
                    e.Graphics.DrawLine(line, 14, 0, actionBar.Width - 15, 0);
                };
                actionBar.Height = ButtonRow(actionBar, 10, actions) - 4;
                card.Controls.Add(actionBar);
            }

            // Only the fields scroll; keep the header, the actions and the rounded outer card stationary.
            void arrangeBody()
            {
                int bottomInset = Math.Max(10, (int)Math.Ceiling(10 * card.DeviceDpi / 96f));
                int top = header.bar.Bottom;
                int bottom = card.ClientSize.Height - bottomInset;
                if (actionBar != null)
                {
                    bottom = card.ClientSize.Height - bottomInset - actionBar.Height;
                    actionBar.SetBounds(1, bottom, Math.Max(0, card.ClientSize.Width - 2), actionBar.Height);
                }
                bodyScroller.SetBounds(1, top, Math.Max(0, card.ClientSize.Width - 2), Math.Max(0, bottom - top));
            }

            card.Resize += delegate { arrangeBody(); };
            header.bar.SizeChanged += delegate { arrangeBody(); };
            arrangeBody();
            return transition;
        }

        // Builds the coloured bar and icon tile at the top of an editor card.
        private static (Panel bar, PictureBox tile) buildEditorPanel(Panel card, Label title, string icon)
        {
            const int barHeight = 54;
            card.BackColor = Surface;
            PictureBox tile = new RoundedSurfacePictureBox { Image = SmallIcon(icon, "white", 18), SizeMode = PictureBoxSizeMode.CenterImage,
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
            Panel bar = new Panel { BackColor = Background, Location = new Point(0, 0), Size = new Size(card.Width, barHeight),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            bar.Paint += (sender, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using SolidBrush navy = new SolidBrush(Navy);
                using GraphicsPath shape = RoundedSurfacePainter.headerOutline(bar.Width, bar.Height, bar.DeviceDpi);
                using Pen edge = new Pen(Border);
                e.Graphics.FillPath(navy, shape);
                e.Graphics.DrawPath(edge, shape);
            };
            card.Controls.Add(bar);
            bar.SendToBack();
            return (bar, tile);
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

        // Creates the panel that holds the filters above a table.
        public static Panel FilterPanel()
        {
            return new Panel { Dock = DockStyle.Fill, BackColor = Background };
        }
    }

    // A table that shows a loading state and an empty message.
    internal sealed class StyledGrid : DataGridView
    {
        // How many loads are running. The table shows "Loading" while it is above zero.
        internal int loadingCount;
        // The message shown when the table has no rows.
        internal string defaultTitle = "No records to display";
        internal string emptyTitle
        {
            get
            {
                if (loadingCount > 0) return "Loading records…";
                return defaultTitle;
            }
        }
        internal string emptySubtitle
        {
            get
            {
                if (loadingCount > 0) return "Retrieving the existing catalogue.";
                return "Check your filters or refresh the list.";
            }
        }
        // Creates the table with double buffering switched on.
        public StyledGrid() { DoubleBuffered = true; }

        // Paints the cells of the table in the application's style.
        protected override void OnCellPainting(DataGridViewCellPaintingEventArgs e)
        {
            DataGridViewCellStyle? cellStyle = e.CellStyle;
            if (e.Graphics == null || cellStyle == null || e.ColumnIndex < 0)
            {
                base.OnCellPainting(e);
                return;
            }

            // Keep custom badges and actions, but never ask native cells to draw their borders.
            Graphics graphics = e.Graphics;
            GraphicsState state = graphics.Save();
            try
            {
                graphics.SetClip(Rectangle.Intersect(e.CellBounds, e.ClipBounds), CombineMode.Intersect);
                base.OnCellPainting(e);
                if (e.Handled) return;
                Ui.paintGridCellBackground(e);
                Padding padding = cellStyle.Padding;
                Rectangle textArea = new Rectangle(e.CellBounds.Left + padding.Left,
                    e.CellBounds.Top + padding.Top,
                    Math.Max(0, e.CellBounds.Width - padding.Horizontal),
                    Math.Max(0, e.CellBounds.Height - padding.Vertical));
                Color foreground = cellStyle.ForeColor;
                if (e.RowIndex >= 0 && (e.State & DataGridViewElementStates.Selected) != 0)
                    foreground = cellStyle.SelectionForeColor;
                string text = Convert.ToString(e.FormattedValue) ?? "";
                if (e.RowIndex < 0) text = Columns[e.ColumnIndex].HeaderText;
                if (textArea.Width > 0 && textArea.Height > 0)
                {
                    TextRenderer.DrawText(graphics, text, cellStyle.Font ?? Font, textArea, foreground,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                        TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);
                }
                e.Handled = true;
            }
            finally
            {
                graphics.Restore(state);
            }
        }
    }

    // Marks a table as loading until it is disposed. Used with a using statement.
    internal sealed class GridLoadScope : IDisposable
    {
        // The table that is loading.
        private readonly StyledGrid? grid;

        // True once the loading state has ended.
        private bool disposed;

        // Starts the loading state on a table.
        public GridLoadScope(DataGridView control)
        {
            grid = control as StyledGrid;
            if (grid == null || grid.IsDisposed) return;
            grid.loadingCount++;
            grid.Invalidate();
        }
        // Ends the loading state.
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (grid == null || grid.IsDisposed) return;
            grid.loadingCount = Math.Max(0, grid.loadingCount - 1);
            grid.Invalidate();
        }
    }

    // Rounded input frame: white field, slate border, darker on hover, blue border with a pale-blue ring on focus.
    // The real input control lives inside unchanged, so form code keeps reading and writing it directly.
    internal class InputShell : Panel
    {
        // The width of the focus ring around the input, in pixels.
        private const int Ring = 2;

        // The text box or other control inside the shell.
        private readonly Control input;

        // The panel that clips the input to the rounded shape, or null.
        private readonly Panel? clip;

        // The show-password button, or null.
        private readonly Button? passwordToggle;

        // True while the mouse is over the shell.
        private bool hovered;

        // How strong the focus ring is now, from 0 to 1.
        private float focusAmount;

        // Runs the focus animation.
        private readonly UiMotion focusMotion;

        // Creates the shell around an input, optionally with a show-password button.
        public InputShell(Control field, bool showPasswordToggle = false)
        {
            input = field;
            focusMotion = new UiMotion(this);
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
            if (multiline) Height = input.Height + 16 + Ring * 2;
            else Height = 34;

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
                toggle.Enter += delegate { animateFocus(); };
                toggle.Leave += delegate { animateFocus(); };
                passwordBox.UseSystemPasswordChar = true;
                toggle.Enabled = passwordBox.Enabled;
                UpdatePasswordEye();
                PerformLayout();
            }

            input.Enter += delegate { animateFocus(); };
            input.Leave += delegate { animateFocus(); };
            input.EnabledChanged += delegate { if (clip != null) clip.BackColor = Fill; Invalidate(); };
            EventHandler hoverOn = delegate { hovered = true; Invalidate(); };
            EventHandler hoverOff = delegate { hovered = ClientRectangle.Contains(PointToClient(MousePosition)); Invalidate(); };
            MouseEnter += hoverOn;
            MouseLeave += hoverOff;
            input.MouseEnter += hoverOn;
            input.MouseLeave += hoverOff;
            Click += delegate { input.Focus(); };
        }

        // Starts the focus animation on the UI thread.
        private void animateFocus()
        {
            if (IsDisposed || !IsHandleCreated) return;
            BeginInvoke(new Action(() =>
            {
                if (IsDisposed) return;
                float initial = focusAmount;
                float target = 0;
                if (ContainsFocus) target = 1;
                focusMotion.start(120, fraction =>
                {
                    focusAmount = initial + (target - initial) * fraction;
                    Invalidate();
                });
            }));
        }

        // Changes the show-password button's icon to match whether the password is hidden or shown.
        private void UpdatePasswordEye()
        {
            if (passwordToggle == null || input is not TextBox passwordBox) return;
            bool hidden = passwordBox.UseSystemPasswordChar;
            string fieldName = passwordBox.AccessibleName ?? "password";
            if (hidden)
            {
                passwordToggle.AccessibleName = "Show " + fieldName;
                passwordToggle.Image = Ui.SmallIcon("eye", "muted", 20);
            }
            else
            {
                passwordToggle.AccessibleName = "Hide " + fieldName;
                passwordToggle.Image = Ui.SmallIcon("eye-off", "blue", 20);
            }
        }

        private Color Fill
        {
            get
            {
                if (input.Enabled) return Color.White;
                return Ui.Background;
            }
        }

        // Uses the parent's background colour.
        protected override void OnParentChanged(EventArgs e)
        {
            base.OnParentChanged(e);
            if (Parent != null) BackColor = Parent.BackColor;
        }

        // Places the input inside the shell.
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
                int reservedWidth = 0;
                if (passwordToggle != null) reservedWidth = 34;
                int height = box.PreferredHeight;
                input.SetBounds(Ring + 10, Math.Max(0, (Height - height) / 2),
                    Math.Max(1, inner - 20 - reservedWidth), height);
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

        // Draws the rounded box, its border and its focus ring.
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (Width < 12 || Height < 12) return;
            if (focusAmount > 0)
            {
                using (SolidBrush halo = new SolidBrush(Color.FromArgb((int)(focusAmount * 255), Ui.PaleBlue)))
                using (GraphicsPath outer = Ui.RoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), 10))
                    e.Graphics.FillPath(halo, outer);
            }
            Rectangle box = new Rectangle(Ring, Ring, Width - Ring * 2 - 1, Height - Ring * 2 - 1);
            using (GraphicsPath path = Ui.RoundedPath(box, 8))
            {
                using (SolidBrush fill = new SolidBrush(Fill))
                    e.Graphics.FillPath(fill, path);
                Color edge = Ui.InputBorder;
                if (hovered && input.Enabled) edge = Ui.Blue;
                float highlight = focusAmount;
                edge = UiMotion.blend(edge, Ui.Blue, highlight);
                using (Pen pen = new Pen(edge, 1f + highlight * 1.1f))
                    e.Graphics.DrawPath(pen, path);
            }
        }
    }

    // Button painted with anti-aliased rounded corners. Region clipping gives jagged edges and
    // cuts off the flat border, so this draws the shape itself. Colours still come from BackColor and
    // FlatAppearance, so pages that recolour a button (e.g. the red Log Out) keep working.
    internal class RoundedButton : Button
    {
        // True while the mouse button is held down on the button.
        private bool pressed;

        // How hovered the button looks, from 0 to 1.
        private float hoverAmount;

        // Runs the hover animation.
        private readonly UiMotion hoverMotion;

        // How long one turn of the busy spinner takes, in milliseconds.
        private const int rotationMilliseconds = 700;

        // Ticks about every 16 ms to turn the spinner.
        private readonly System.Windows.Forms.Timer rotationTimer = new() { Interval = 16 };

        // Measures the time for the spinner.
        private readonly System.Diagnostics.Stopwatch rotationClock = new();

        // The spinner's angle now, in degrees.
        private float rotationAngle;

        // The time at which the spinner should stop. Infinite while it should keep turning.
        private double rotationEnd = double.PositiveInfinity;

        // How long the spinner has been turning, in milliseconds.
        private double rotationElapsed;

        // Completes when the spinner has finished its last turn.
        private TaskCompletionSource<bool>? rotationCompletion;

        // Creates the button with its own painting and animations.
        public RoundedButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            hoverMotion = new UiMotion(this);
            rotationTimer.Tick += delegate
            {
                if (!Visible || !PreferencesService.animationsEnabled)
                {
                    stopRotation();
                    return;
                }
                // Avoid skipping the entire visual cycle if a reload briefly blocks the UI thread.
                rotationElapsed += Math.Min(50, rotationClock.Elapsed.TotalMilliseconds);
                rotationClock.Restart();
                if (rotationElapsed >= rotationEnd)
                {
                    stopRotation();
                    return;
                }
                rotationAngle = (float)(rotationElapsed % rotationMilliseconds / rotationMilliseconds * 360);
                Invalidate();
            };
            Disposed += delegate
            {
                stopRotation();
                rotationTimer.Dispose();
            };
        }

        // Fades the hover highlight in or out.
        private void animateHover(float target)
        {
            float initial = hoverAmount;
            hoverMotion.start(165, fraction =>
            {
                hoverAmount = initial + (target - initial) * fraction;
                Invalidate();
            });
        }

        // Starts the busy spinner, which replaces the icon while a task runs.
        public void startRotation()
        {
            if (!Visible || !PreferencesService.animationsEnabled) return;
            rotationEnd = double.PositiveInfinity;
            rotationElapsed = 0;
            rotationAngle = 0;
            rotationClock.Restart();
            rotationTimer.Start();
            Invalidate();
        }

        // Lets the spinner finish its current turn and then stops it. Returns a task that completes when it has
        // stopped.
        public Task finishRotationAsync()
        {
            if (IsDisposed || !rotationTimer.Enabled) return Task.CompletedTask;
            rotationEnd = Math.Max(rotationMilliseconds,
                Math.Ceiling(rotationElapsed / rotationMilliseconds) * rotationMilliseconds);
            rotationCompletion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            return rotationCompletion.Task;
        }

        // Stops the spinner at once.
        public void stopRotation()
        {
            rotationTimer.Stop();
            rotationClock.Reset();
            rotationEnd = double.PositiveInfinity;
            rotationElapsed = 0;
            rotationAngle = 0;
            if (!IsDisposed) Invalidate();
            rotationCompletion?.TrySetResult(true);
            rotationCompletion = null;
        }

        // Starts the hover animation.
        protected override void OnMouseEnter(EventArgs e) { animateHover(1); base.OnMouseEnter(e); }

        // Clears the pressed state and starts the reverse animation.
        protected override void OnMouseLeave(EventArgs e) { pressed = false; animateHover(0); base.OnMouseLeave(e); }

        // Remembers that the left mouse button is held down.
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) pressed = true; Invalidate(); base.OnMouseDown(e); }
        
        // Clears the pressed state when the mouse button is released.
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }

        // Returns the colour of the nearest parent that is not transparent.
        private Color SurroundColour()
        {
            for (Control? c = Parent; c != null; c = c.Parent)
                if (c.BackColor.A == 255) return c.BackColor;
            return Ui.Background;
        }

        // Draws the button: background, border, icon or spinner, and text.
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (Width < 12 || Height < 12) return;
            g.Clear(SurroundColour());
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color fill = BackColor;
            if (!Enabled)
            {
                fill = Ui.Border;
                if (Text.Length == 0 && !rotationTimer.Enabled && FlatAppearance.BorderSize == 0) fill = SurroundColour();
            }
            else if (pressed && !FlatAppearance.MouseDownBackColor.IsEmpty) fill = FlatAppearance.MouseDownBackColor;
            else if (!FlatAppearance.MouseOverBackColor.IsEmpty) fill = UiMotion.blend(BackColor, FlatAppearance.MouseOverBackColor, hoverAmount);

            bool primary = BackColor == Ui.Blue;
            bool motionEnabled = PreferencesService.animationsEnabled;
            float lift = 0;
            if (Enabled && Text.Length > 0 && motionEnabled)
            {
                lift = hoverAmount * 2.5f;
                if (pressed) lift = -1.5f;
            }
            if (Enabled && hoverAmount > 0 && !SystemInformation.HighContrast)
            {
                Color accent = Ui.Blue;
                if (BackColor == Ui.Red) accent = Ui.Red;
                using (GraphicsPath halo = RoundedPathF(new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f), 9))
                using (SolidBrush glow = new SolidBrush(Color.FromArgb((int)(hoverAmount * 145), accent)))
                {
                    g.FillPath(glow, halo);
                }
            }
            RectangleF shape = new RectangleF(2.5f, 3.5f - lift, Width - 6f, Height - 6.5f);
            if (Text.Length == 0) shape = new RectangleF(1.5f, 1.5f, Width - 4f, Height - 4f);
            using (GraphicsPath path = RoundedPathF(shape, 8))
            {
                if (primary && Enabled && hoverAmount > 0 && !SystemInformation.HighContrast)
                {
                    fill = UiMotion.blend(fill, ColorTranslator.FromHtml("#1747C5"), hoverAmount);
                    if (pressed) fill = ColorTranslator.FromHtml("#1E3A8A");
                }
                using (SolidBrush brush = new SolidBrush(fill))
                {
                    g.FillPath(brush, path);
                }
                if (FlatAppearance.BorderSize > 0 || (Enabled && hoverAmount > 0 && !SystemInformation.HighContrast))
                {
                    Color edge = FlatAppearance.BorderColor;
                    if (Enabled && hoverAmount > 0 && !SystemInformation.HighContrast)
                    {
                        Color highlight = Ui.Blue;
                        if (primary) highlight = ColorTranslator.FromHtml("#93C5FD");
                        else if (BackColor == Ui.Red) highlight = ColorTranslator.FromHtml("#FCA5A5");
                        edge = UiMotion.blend(edge, highlight, hoverAmount);
                    }
                    using (Pen pen = new Pen(edge, 1f + hoverAmount * 0.5f))
                    {
                        g.DrawPath(pen, path);
                    }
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
            if (label.Length == 0 && Image != null)
            {
                int iconX = (Width - Image.Width) / 2;
                int iconY = (Height - Image.Height) / 2;
                if (rotationTimer.Enabled)
                {
                    GraphicsState state = g.Save();
                    g.TranslateTransform(Width / 2f, Height / 2f);
                    g.RotateTransform(rotationAngle);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(Image, -Image.Width / 2f, -Image.Height / 2f, Image.Width, Image.Height);
                    g.Restore(state);
                }
                else if (Enabled) g.DrawImage(Image, iconX, iconY, Image.Width, Image.Height);
                else ControlPaint.DrawImageDisabled(g, Image, iconX, iconY, fill);
                return;
            }
            Color textColour = Ui.Muted;
            if (Enabled) textColour = ForeColor;
            Size textSize = TextRenderer.MeasureText(g, label, Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            int imageWidth = 0;
            if (Image != null) imageWidth = Image.Width;
            int spacing = 8;
            if (Image == null || label.Length == 0) spacing = 0;
            int groupWidth = imageWidth + spacing + textSize.Width;
            int x = (Width - groupWidth) / 2;
            bool textFirst = TextImageRelation == TextImageRelation.TextBeforeImage;
            int textX = x + imageWidth + spacing;
            if (textFirst) textX = x;
            if (Image != null)
            {
                int imageX = x;
                if (textFirst) imageX = x + textSize.Width + spacing;
                if (textFirst && Enabled && PreferencesService.animationsEnabled) imageX += (int)Math.Round(hoverAmount * 5);
                g.DrawImage(Image, imageX, (Height - Image.Height) / 2 - (int)Math.Round(lift), Image.Width, Image.Height);
            }
            TextRenderer.DrawText(g, label, Font, new Point(textX, (Height - textSize.Height) / 2 - (int)Math.Round(lift)), textColour,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        // Builds a rounded rectangle path from floating-point values.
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
    internal class RoundedCard : RoundedSurfacePanel
    {
        // Creates the card with its corner radius and border colour.
        public RoundedCard()
        {
            cornerRadius = 10;
            cornerBorder = Ui.Border;
        }

        // Scrolling copies existing pixels, so repaint the surface at its original bounds.
        protected override void OnScroll(ScrollEventArgs se)
        {
            base.OnScroll(se);
            Invalidate();
        }

        // Redraws the card when the mouse wheel scrolls it.
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Invalidate();
        }

        // Redraws the card when it scrolls to a control.
        protected override Point ScrollToControl(Control activeControl)
        {
            Invalidate();
            return base.ScrollToControl(activeControl);
        }
    }
}
