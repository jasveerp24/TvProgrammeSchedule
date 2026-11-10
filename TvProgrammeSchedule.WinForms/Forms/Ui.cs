using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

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

        private static readonly Dictionary<string, Image> iconCache = new Dictionary<string, Image>();

        public static Image Icon(string name, string colour = "blue")
        {
            string key = name + "-" + colour;
            if (iconCache.ContainsKey(key)) return iconCache[key];
            // PNGs are embedded next to the Forms code, without any extra folders.
            string resourceName = "TvProgrammeSchedule.WinForms.Forms." + key + ".png";
            using (System.IO.Stream stream = typeof(Ui).Assembly.GetManifestResourceStream(resourceName))
            {
                if (stream == null) return null;
                using (Image original = Image.FromStream(stream))
                    iconCache[key] = new Bitmap(original);
            }
            return iconCache[key];
        }

        // Resize the existing 48px PNG assets for buttons and navigation.
        // WinForms otherwise draws Button.Image at its original (oversized) dimensions.
        public static Image SmallIcon(string name, string colour, int size)
        {
            string key = name + "-" + colour + "-" + size;
            if (iconCache.ContainsKey(key)) return iconCache[key];
            Image original = Icon(name, colour);
            if (original == null) return null;
            Bitmap resized = new Bitmap(size, size);
            using (Graphics graphics = Graphics.FromImage(resized))
            {
                graphics.Clear(Color.Transparent);
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.DrawImage(original, new Rectangle(0, 0, size, size));
            }
            iconCache[key] = resized;
            return resized;
        }

        public static Label Label(string text, int size, bool bold)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
                ForeColor = Ink,
                BackColor = Color.Transparent
            };
        }

        public static Panel Card()
        {
            return new RoundedCard { BackColor = Color.White, Padding = new Padding(14) };
        }

        public static Button Button(string text, bool primary)
        {
            Button button = new Button
            {
                Text = text,
                Height = 34,
                Font = new Font("Segoe UI", 9, primary ? FontStyle.Bold : FontStyle.Regular),
                BackColor = primary ? Blue : Color.White,
                ForeColor = primary ? Color.White : Ink,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderSize = primary ? 0 : 1;
            button.FlatAppearance.BorderColor = Border;
            button.FlatAppearance.MouseOverBackColor = primary ? HoverBlue : Background;
            RoundCorners(button, 8);
            return button;
        }

        public static Button IconButton(string label, string icon, bool primary, string colour = "white")
        {
            Button button = Button("  " + label, primary);
            button.Image = SmallIcon(icon, colour, icon == "arrow-right" ? 17 : 18);
            // The arrow on the schedule button points forward, after its label.
            bool arrow = icon == "arrow-right";
            button.ImageAlign = arrow ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft;
            button.TextImageRelation = arrow ? TextImageRelation.TextBeforeImage : TextImageRelation.ImageBeforeText;
            button.TextAlign = ContentAlignment.MiddleCenter;
            button.Padding = new Padding(10, 0, 10, 0);
            return button;
        }

        public static void RoundCorners(Control control, int radius)
        {
            void Update(object sender, EventArgs args)
            {
                if (control.Width < 2 || control.Height < 2) return;
                using (GraphicsPath path = RoundedPath(new Rectangle(0, 0, control.Width, control.Height), radius))
                {
                    Region old = control.Region;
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
                grid.Rows[e.RowIndex].DefaultCellStyle.BackColor = e.RowIndex % 2 == 0 ? Color.White : ColorTranslator.FromHtml("#F8FAFC");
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
                Padding = new Padding(24, 4, 24, 24),
                ColumnCount = 1,
                RowCount = 3
            };
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 75));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 53));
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
    internal class RoundedCard : Panel
    {
        public RoundedCard()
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
