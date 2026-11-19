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
        public static readonly Color SidebarNavy = Navy;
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

        // Public method names remain stable until teammates agree on a shared rename.
                public static Image? Icon(string name, string colour = "blue")
        {
            return IconAssets.getIcon(name, colour);
        }

        public static Image? SmallIcon(string name, string colour, int size)
        {
            return IconAssets.getSmallIcon(name, colour, size);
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
                Font = new Font("Segoe UI", size, fontStyle),
                ForeColor = Ink,
                BackColor = Color.Transparent
            };
        }

        public static Panel Card()
        {
            return new roundedCard { BackColor = Color.White, Padding = new Padding(14) };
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
                fontStyle = FontStyle.Regular;
                backgroundColour = Color.White;
                textColour = Ink;
                hoverColour = Background;
                borderSize = 1;
            }

            Button button = new Button
            {
                Text = text,
                Height = 34,
                Font = new Font("Segoe UI", 9, fontStyle),
                BackColor = backgroundColour,
                ForeColor = textColour,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderSize = borderSize;
            button.FlatAppearance.BorderColor = Border;
            button.FlatAppearance.MouseOverBackColor = hoverColour;
            RoundCorners(button, 8);
            return button;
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
                Font = new Font("Segoe UI", 9),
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
                Font = new Font("Segoe UI", 9),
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
                Font = new Font("Segoe UI", 9),
                RowTemplate = { Height = 46 }
            };
            grid.ColumnHeadersDefaultCellStyle.BackColor = PaleBlue;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Ink;
            grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9, FontStyle.Bold);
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
            return grid;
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

        public static TableLayoutPanel PageLayout(string title, string subtitle, Control filterBar, Control mainContent)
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
            Label h = Label(title, 18, true);
            h.Location = new Point(0, 5);
            Label sub = Label(subtitle, 9, false);
            sub.ForeColor = Muted;
            sub.Location = new Point(0, 42);
            heading.Controls.Add(h);
            heading.Controls.Add(sub);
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

        public static Panel FilterPanel()
        {
            return new Panel { Dock = DockStyle.Fill, BackColor = Background };
        }
    }

    // Native WinForms card, no UI library or NuGet package.
    internal class roundedCard : Panel
    {
        public roundedCard()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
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
