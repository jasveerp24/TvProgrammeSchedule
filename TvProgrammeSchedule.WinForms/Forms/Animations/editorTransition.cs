using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace TvProgrammeSchedule.WinForms.Forms;

internal sealed class editorTransition
{
    private readonly Label title;
    private readonly editorHeaderSurface header;
    private string mode = string.Empty;

    public editorTransition(Panel card, Panel bar, Label title, PictureBox tile)
    {
        this.title = title;
        header = new editorHeaderSurface(title.Font, tile.Image, title.Text)
        {
            BackColor = Ui.Background,
            Dock = DockStyle.Fill
        };
        bar.Controls.Add(header);
        header.BringToFront();
        title.Visible = false;
        tile.Visible = false;
    }

    public void setMode(string nextMode, string heading)
    {
        bool animate = mode.Length > 0 && mode != nextMode;
        mode = nextMode;
        title.Text = heading;
        header.setMode(nextMode, heading, animate);
    }

    public static void restoreSelection<T>(DataGridView grid, int editingId, bool canEdit, Func<T, int> getId)
    {
        grid.CurrentCell = null;
        grid.ClearSelection();
        foreach (DataGridViewRow row in grid.Rows)
        {
            if (row.Tag is T record && getId(record) == editingId)
            {
                grid.CurrentCell = row.Cells[0];
                row.Selected = true;
                return;
            }
        }
        if (!canEdit && grid.Rows.Count > 0)
        {
            grid.CurrentCell = grid.Rows[0].Cells[0];
            grid.Rows[0].Selected = true;
        }
    }
}

internal sealed class editorHeaderSurface : Control
{
    private const int duration = 440;
    private readonly uiMotion motion;
    private readonly Font headingFont;
    private readonly Font badgeFont = new Font("Segoe UI", 8, FontStyle.Bold);
    private readonly Image? addIcon = Ui.SmallIcon("plus", "white", 18);
    private readonly Image? editIcon = Ui.SmallIcon("edit", "blue", 18);
    private readonly Image? detailsIcon;
    private readonly bool catalogueStyle;
    private readonly Font subtitleFont = new Font("Segoe UI", 8, FontStyle.Regular);
    private Bitmap? previousFrame;
    private Bitmap? targetFrame;
    private string mode = string.Empty;
    private string heading;
    private float progress = 1;
    private int transitionVersion;
    private bool pending;

    public editorHeaderSurface(Font font, Image? icon, string initialHeading)
    {
        headingFont = (Font)font.Clone();
        detailsIcon = icon;
        heading = initialHeading;
        catalogueStyle = initialHeading == "Programme details" || initialHeading == "Series details" ||
            initialHeading == "Channel details" || initialHeading == "Genre details";
        AccessibleName = initialHeading;
        AccessibleRole = AccessibleRole.StaticText;
        TabStop = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        motion = new uiMotion(this);
        SizeChanged += delegate
        {
            if (!pending && progress >= 1) clearFrames();
            Invalidate();
        };
    }

    public void setMode(string nextMode, string nextHeading, bool animate)
    {
        if (mode == nextMode && heading == nextHeading) return;

        bool canAnimate = animate && IsHandleCreated && Visible &&
            ClientSize.Width > 0 && ClientSize.Height > 0 &&
            preferencesService.animationsEnabled;

        // Keep the old header visible while the form changes its native input values.
        if (canAnimate && targetFrame == null)
        {
            targetFrame = renderFrame(mode, heading);
        }

        mode = nextMode;
        heading = nextHeading;
        AccessibleName = nextHeading;
        int version = ++transitionVersion;

        if (!canAnimate)
        {
            motion.stop();
            pending = false;
            progress = 1;
            clearFrames();
            Invalidate();
            return;
        }

        motion.stop();
        pending = true;
        BeginInvoke(new Action(() =>
        {
            if (IsDisposed || Disposing || version != transitionVersion) return;
            pending = false;
            beginTransition();
        }));
    }

    private void beginTransition()
    {
        motion.stop();
        if (ClientSize.Width < 1 || ClientSize.Height < 1 || !Visible)
        {
            progress = 1;
            clearFrames();
            Invalidate();
            return;
        }

        // Capture only our painted header, never the native input controls.
        Bitmap currentFrame = createFrame();
        using (Graphics graphics = Graphics.FromImage(currentFrame))
        {
            drawComposite(graphics, new Rectangle(Point.Empty, currentFrame.Size));
        }
        clearFrames();
        previousFrame = currentFrame;
        targetFrame = renderFrame(mode, heading);
        progress = 0;
        motion.start(duration, fraction =>
        {
            progress = fraction;
            if (fraction >= 1)
            {
                clearFrames();
            }
            Invalidate();
        }, true);
    }

    private Bitmap createFrame()
    {
        Bitmap frame = new Bitmap(Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height));
        frame.SetResolution(DeviceDpi, DeviceDpi);
        return frame;
    }

    private Bitmap renderFrame(string frameMode, string frameHeading)
    {
        Bitmap frame = createFrame();
        using Graphics graphics = Graphics.FromImage(frame);
        graphics.Clear(BackColor);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        int width = frame.Width;
        int height = frame.Height;
        float scale = height / 54f;
        int scaled(int value) => Math.Max(1, (int)Math.Round(value * scale));
        using (SolidBrush navy = new SolidBrush(Ui.Navy))
        using (GraphicsPath shape = roundedSurfacePainter.headerOutline(width, height, DeviceDpi))
        using (Pen edge = new Pen(Ui.Border))
        {
            graphics.FillPath(navy, shape);
            graphics.DrawPath(edge, shape);
        }

        Color tileColor = Ui.Blue;
        Image? icon = detailsIcon;
        Color accent = Ui.Blue;
        if (frameMode == "Add")
        {
            if (addIcon != null) icon = addIcon;
        }
        else if (frameMode == "Edit")
        {
            if (editIcon != null)
            {
                icon = editIcon;
                tileColor = Ui.PaleBlue;
            }
            accent = Color.FromArgb(96, 165, 250);
        }

        if (catalogueStyle)
        {
            drawCatalogueHeader(graphics, frameMode, frameHeading, width, height, scale, icon);
            return frame;
        }

        Rectangle tileBounds = new Rectangle(scaled(14), scaled(11), scaled(32), scaled(32));
        using (SolidBrush tileBrush = new SolidBrush(tileColor))
        using (GraphicsPath tileShape = Ui.RoundedPath(tileBounds, scaled(8)))
        {
            graphics.FillPath(tileBrush, tileShape);
        }
        if (icon != null)
        {
            int iconSize = scaled(18);
            Rectangle iconBounds = new Rectangle(tileBounds.X + (tileBounds.Width - iconSize) / 2,
                tileBounds.Y + (tileBounds.Height - iconSize) / 2, iconSize, iconSize);
            graphics.DrawImage(icon, iconBounds);
        }

        int left = scaled(56);
        int right = width - scaled(12);
        string badgeText = frameMode + " mode";
        int badgeWidth = Math.Max(scaled(68), (int)Math.Ceiling(graphics.MeasureString(badgeText, badgeFont).Width) + scaled(12));
        int headingWidth = (int)Math.Ceiling(graphics.MeasureString(frameHeading, headingFont).Width);
        bool showBadge = frameMode != "Details" && frameMode.Length > 0 &&
            right - left >= headingWidth + badgeWidth + scaled(10);
        if (showBadge)
        {
            Rectangle badge = new Rectangle(right - badgeWidth, (height - scaled(23)) / 2, badgeWidth, scaled(23));
            using (SolidBrush badgeBrush = new SolidBrush(Color.FromArgb(40, 67, 102)))
            using (GraphicsPath badgeShape = Ui.RoundedPath(badge, scaled(11)))
            {
                graphics.FillPath(badgeBrush, badgeShape);
            }
            drawText(graphics, badgeText, badgeFont, Ui.PaleBlue, badge, StringAlignment.Center);
            right = badge.Left - scaled(6);
        }
        if (right > left)
        {
            Rectangle headingBounds = new Rectangle(left, 0, right - left, height - scaled(3));
            drawText(graphics, frameHeading, headingFont, Color.White, headingBounds, StringAlignment.Near);
        }
        if (frameMode == "Add" || frameMode == "Edit")
        {
            using SolidBrush accentBrush = new SolidBrush(accent);
            graphics.FillRectangle(accentBrush, 0, height - scaled(3), width, scaled(3));
        }
        return frame;
    }

    private void drawCatalogueHeader(Graphics graphics, string frameMode, string frameHeading,
        int width, int height, float scale, Image? icon)
    {
        int scaled(int value) => Math.Max(1, (int)Math.Round(value * scale));
        Color accent = Color.FromArgb(96, 165, 250);
        Color tileColor = Ui.Blue;
        Color pillColor = Color.FromArgb(28, 61, 105);
        Color pillText = Ui.PaleBlue;
        string badge = "New";
        string subtitle = "Create a catalogue record";
        if (frameMode == "Edit")
        {
            accent = Color.FromArgb(6, 182, 212);
            tileColor = Color.FromArgb(205, 239, 243);
            pillColor = Color.FromArgb(23, 67, 81);
            pillText = Color.FromArgb(205, 239, 243);
            badge = "Editing";
            subtitle = "Update catalogue details";
        }
        else if (frameMode != "Add")
        {
            badge = "";
            subtitle = "View catalogue details";
        }
        Rectangle tile = new Rectangle(scaled(12), (height - scaled(32)) / 2, scaled(32), scaled(32));
        using (SolidBrush brush = new SolidBrush(tileColor))
        using (GraphicsPath path = Ui.RoundedPath(tile, scaled(8)))
        {
            graphics.FillPath(brush, path);
        }
        if (icon != null)
        {
            int iconSize = scaled(18);
            Rectangle bounds = new Rectangle(tile.X + (tile.Width - iconSize) / 2,
                tile.Y + (tile.Height - iconSize) / 2, iconSize, iconSize);
            if (frameMode == "Edit")
            {
                using ImageAttributes tint = new ImageAttributes();
                tint.SetColorMatrix(new ColorMatrix(new float[][]
                {
                    new float[] { 0, 0, 0, 0, 0 },
                    new float[] { 0, 0, 0, 0, 0 },
                    new float[] { 0, 0, 0, 0, 0 },
                    new float[] { 0, 0, 0, 1, 0 },
                    new float[] { 8f / 255f, 127f / 255f, 149f / 255f, 0, 1 }
                }));
                graphics.DrawImage(icon, bounds, 0, 0, icon.Width, icon.Height, GraphicsUnit.Pixel, tint);
            }
            else
            {
                graphics.DrawImage(icon, bounds);
            }
        }
        int left = scaled(54);
        int right = width - scaled(12);
        int pillWidth = (int)Math.Ceiling(graphics.MeasureString(badge, badgeFont).Width) + scaled(24);
        int headingWidth = (int)Math.Ceiling(graphics.MeasureString(frameHeading, headingFont).Width);
        if (badge.Length > 0 && right - left >= headingWidth + pillWidth + scaled(8))
        {
            Rectangle pill = new Rectangle(right - pillWidth, (height - scaled(22)) / 2, pillWidth, scaled(22));
            using (SolidBrush brush = new SolidBrush(pillColor))
            using (GraphicsPath path = Ui.RoundedPath(pill, scaled(11)))
            {
                graphics.FillPath(brush, path);
            }
            using (SolidBrush dot = new SolidBrush(accent))
            {
                graphics.FillEllipse(dot, pill.Left + scaled(8), pill.Top + scaled(8), scaled(6), scaled(6));
            }
            Rectangle textBounds = new Rectangle(pill.Left + scaled(17), pill.Top, pill.Width - scaled(20), pill.Height);
            drawText(graphics, badge, badgeFont, pillText, textBounds, StringAlignment.Center);
            right = pill.Left - scaled(6);
        }
        if (right > left)
        {
            drawText(graphics, frameHeading, headingFont, Color.White,
                new Rectangle(left, scaled(5), right - left, scaled(25)), StringAlignment.Near);
            drawText(graphics, subtitle, subtitleFont, Color.FromArgb(163, 185, 215),
                new Rectangle(left, scaled(30), right - left, scaled(16)), StringAlignment.Near);
        }
        if (frameMode == "Add" || frameMode == "Edit")
        {
            using SolidBrush brush = new SolidBrush(accent);
            graphics.FillRectangle(brush, 1, height - scaled(2), Math.Max(0, width - 2), scaled(2));
        }
    }

    private static void drawText(Graphics graphics, string text, Font font, Color color,
        Rectangle bounds, StringAlignment alignment)
    {
        using SolidBrush brush = new SolidBrush(color);
        using StringFormat format = new StringFormat
        {
            Alignment = alignment,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap
        };
        graphics.DrawString(text, font, brush, bounds, format);
    }

    private void drawComposite(Graphics graphics, Rectangle bounds)
    {
        if (targetFrame == null) targetFrame = renderFrame(mode, heading);
        if (previousFrame == null || progress >= 1)
        {
            graphics.DrawImage(targetFrame, bounds);
            return;
        }
        graphics.DrawImage(previousFrame, bounds);
        if (progress <= 0) return;
        using ImageAttributes attributes = new ImageAttributes();
        ColorMatrix matrix = new ColorMatrix { Matrix33 = progress };
        attributes.SetColorMatrix(matrix);
        graphics.DrawImage(targetFrame, bounds, 0, 0, targetFrame.Width, targetFrame.Height,
            GraphicsUnit.Pixel, attributes);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // The cached frame covers the entire surface.
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (ClientSize.Width < 1 || ClientSize.Height < 1) return;
        drawComposite(e.Graphics, ClientRectangle);
        if (previousFrame != null && progress > 0 && progress < 1)
        {
            paintAccentSweep(e.Graphics);
        }
        base.OnPaint(e);
    }

    private void paintAccentSweep(Graphics graphics)
    {
        int stripeSize = 3;
        if (catalogueStyle) stripeSize = 2;
        int stripeHeight = Math.Max(2, (int)Math.Round(stripeSize * ClientSize.Height / 54f));
        int sweepWidth = Math.Max(1, ClientSize.Width / 4);
        int sweepLeft = (int)Math.Round((ClientSize.Width + sweepWidth) * progress) - sweepWidth;
        Rectangle stripe = new Rectangle(sweepLeft, ClientSize.Height - stripeHeight, sweepWidth, stripeHeight);
        using LinearGradientBrush brush = new LinearGradientBrush(stripe, Color.Transparent,
            Color.Transparent, LinearGradientMode.Horizontal);
        brush.InterpolationColors = new ColorBlend
        {
            Colors = new[] { Color.Transparent, Color.FromArgb(210, Ui.PaleBlue), Color.Transparent },
            Positions = new[] { 0f, 0.5f, 1f }
        };
        graphics.FillRectangle(brush, stripe);
    }

    private void clearFrames()
    {
        previousFrame?.Dispose();
        previousFrame = null;
        targetFrame?.Dispose();
        targetFrame = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            motion.Dispose();
            clearFrames();
            headingFont.Dispose();
            badgeFont.Dispose();
            subtitleFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
