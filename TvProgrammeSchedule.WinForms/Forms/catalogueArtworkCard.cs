using System.Drawing.Drawing2D;
using TvProgrammeSchedule.WinForms.Artwork;

namespace TvProgrammeSchedule.WinForms.Forms;

// All painting stays inside a fixed hit area; hover never changes the grid layout.
internal sealed class catalogueArtworkCard : Button
{
    private static readonly SemaphoreSlim imageLoads = new SemaphoreSlim(4, 4);
    internal readonly catalogueCardEntry entry;
    private readonly artworkImageService imageService;
    private readonly bool canEdit;
    private readonly uiMotion motion;
    private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
    private Bitmap? artwork;
    private Bitmap? cover;
    private ContextMenuStrip? actions;
    private bool started;
    private bool selected;
    private float hover;
    private int imageHeight;

    internal catalogueArtworkCard(catalogueCardEntry entry, artworkImageService imageService, bool canEdit)
    {
        this.entry = entry;
        this.imageService = imageService;
        this.canEdit = canEdit;
        Text = entry.title;
        AccessibleName = entry.title + ", " + entry.metadata;
        AccessibleDescription = entry.description + " " + entry.rating + ", " + entry.extra;
        AccessibleRole = AccessibleRole.PushButton;
        TabStop = true;
        Cursor = Cursors.Hand;
        Margin = new Padding(4);
        BackColor = Ui.Background;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        motion = new uiMotion(this);
        setWidth(220);
    }

    internal void setActions(Action edit, Action delete)
    {
        actions = new ContextMenuStrip();
        actions.Items.Add("Edit", Ui.SmallIcon("edit", "blue", 16), delegate { edit(); });
        actions.Items.Add("Delete", Ui.SmallIcon("trash-2", "red", 16), delegate { delete(); });
        ContextMenuStrip = actions;
    }

    internal void setWidth(int width)
    {
        int newImageHeight = catalogueCardLayout.imageHeight(width - 24);
        int newHeight = newImageHeight + 156;
        if (!string.IsNullOrEmpty(entry.licence))
        {
            newHeight += 18;
        }
        if (Width != width || Height != newHeight)
        {
            imageHeight = newImageHeight;
            Size = new Size(width, newHeight);
            rebuildCover();
        }
    }

    internal void setSelected(bool value)
    {
        if (selected != value)
        {
            selected = value;
            Invalidate();
        }
    }

    internal async void loadArtwork()
    {
        if (started || IsDisposed)
        {
            return;
        }
        started = true;
        CancellationToken token = lifetime.Token;
        Bitmap? image = null;
        bool acquired = false;
        try
        {
            await imageLoads.WaitAsync(token);
            acquired = true;
            image = await imageService.loadAsync(entry.imageSource, entry.imagePath, entry.customImageId, entry.genreName, token);
            if (!IsDisposed && !token.IsCancellationRequested)
            {
                artwork = image;
                image = null;
                rebuildCover();
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error)
        {
            System.Diagnostics.Debug.WriteLine("Card artwork unavailable: " + error.GetType().Name);
            if (!IsDisposed && !token.IsCancellationRequested)
            {
                artwork = artworkImageService.loadDefault(entry.genreName);
                rebuildCover();
            }
        }
        finally
        {
            image?.Dispose();
            if (acquired)
            {
                imageLoads.Release();
            }
        }
    }

    private void rebuildCover()
    {
        cover?.Dispose();
        cover = null;
        if (artwork != null && Width > 24 && imageHeight > 1)
        {
            cover = artworkPainting.createCover(artwork, new Size(Width - 24, imageHeight));
        }
        Invalidate();
    }

    private void animateHover(float target)
    {
        float from = hover;
        motion.start(210, fraction =>
        {
            hover = from + (target - from) * fraction;
            Invalidate();
        });
    }

    protected override void OnMouseEnter(EventArgs args)
    {
        base.OnMouseEnter(args);
        animateHover(1);
    }

    protected override void OnMouseLeave(EventArgs args)
    {
        base.OnMouseLeave(args);
        animateHover(0);
    }

    protected override void OnGotFocus(EventArgs args)
    {
        base.OnGotFocus(args);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs args)
    {
        base.OnLostFocus(args);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs args)
    {
        if (Width < 50 || Height < 50)
        {
            return;
        }
        Graphics graphics = args.Graphics;
        graphics.Clear(Parent?.BackColor ?? Ui.Background);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        int lift = 0;
        if (preferencesService.animationsEnabled)
        {
            lift = (int)Math.Round(6 * hover);
        }
        Rectangle shape = new Rectangle(4, 8 - lift, Width - 9, Height - 15);
        Color fill = uiMotion.blend(Color.White, Ui.RowHover, hover * .38f);
        Color border = uiMotion.blend(Ui.Border, ColorTranslator.FromHtml("#79A9F8"), hover);
        Color ink = Ui.Ink;
        Color muted = Ui.Muted;
        if (selected || Focused)
        {
            border = Ui.Blue;
        }
        if (SystemInformation.HighContrast)
        {
            fill = SystemColors.Window;
            ink = SystemColors.WindowText;
            muted = ink;
            border = SystemColors.WindowText;
            if (selected || Focused)
            {
                border = SystemColors.Highlight;
            }
        }
        if (hover > 0 && !SystemInformation.HighContrast)
        {
            Rectangle shadow = shape;
            shadow.Offset(0, 4);
            using GraphicsPath shadowPath = Ui.RoundedPath(shadow, 11);
            using SolidBrush shadowBrush = new SolidBrush(Color.FromArgb((int)(43 * hover), Ui.Navy));
            graphics.FillPath(shadowBrush, shadowPath);
        }
        using GraphicsPath outline = Ui.RoundedPath(shape, 11);
        if (hover > 0 && !SystemInformation.HighContrast)
        {
            // Keep both glow layers inside the fixed card bounds.
            using Pen outerGlow = new Pen(Color.FromArgb((int)(20 * hover), Ui.Blue), 4f);
            using Pen innerGlow = new Pen(Color.FromArgb((int)(36 * hover), Ui.Blue), 2.5f);
            graphics.DrawPath(outerGlow, outline);
            graphics.DrawPath(innerGlow, outline);
        }
        using SolidBrush background = new SolidBrush(fill);
        graphics.FillPath(background, outline);
        float borderWidth = 1f + .35f * hover;
        if (SystemInformation.HighContrast)
        {
            borderWidth = 1f;
        }
        if (selected || Focused)
        {
            borderWidth = 2f;
        }
        using Pen edge = new Pen(border, borderWidth);
        graphics.DrawPath(edge, outline);
        int left = 12;
        int width = Width - 24;
        Rectangle imageArea = new Rectangle(left, shape.Top + 8, width, imageHeight);
        float zoom = 1f;
        if (preferencesService.animationsEnabled)
        {
            zoom += .04f * hover;
        }
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        artworkPainting.drawRounded(graphics, cover, imageArea, 8, Ui.PaleBlue, zoom);
        if (cover == null)
        {
            Image? icon = Ui.SmallIcon("clapperboard", "blue", 24);
            if (icon != null)
            {
                graphics.DrawImage(icon, imageArea.X + (imageArea.Width - 24) / 2, imageArea.Y + (imageArea.Height - 24) / 2, 24, 24);
            }
        }
        int y = imageArea.Bottom + 8;
        drawLine(graphics, entry.title, Ui.SharedFont("Segoe UI", 10, FontStyle.Bold), new Rectangle(left, y, width, 22), ink);
        y += 23;
        drawLine(graphics, entry.metadata, Ui.SharedFont("Segoe UI", 8), new Rectangle(left, y, width, 17), muted);
        y += 22;
        TextRenderer.DrawText(graphics, entry.description, Ui.SharedFont("Segoe UI", 8), new Rectangle(left, y, width, 36), muted,
            TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl);
        y += 38;
        if (!string.IsNullOrEmpty(entry.licence))
        {
            drawLine(graphics, entry.licence, Ui.SharedFont("Segoe UI", 8), new Rectangle(left, y, width, 18), muted);
            y += 18;
        }
        using Pen divider = new Pen(Ui.Border);
        graphics.DrawLine(divider, left, y, left + width, y);
        y += 5;
        drawRatingAndStatus(graphics, new Rectangle(left, y, width, 18), ink);
        int extraWidth = width;
        if (canEdit && width > 150)
        {
            extraWidth -= 20;
        }
        int extraLeft = left;
        string extraIconName = "clock";
        if (!string.IsNullOrEmpty(entry.licence))
        {
            extraIconName = "list-video";
        }
        Image? extraIcon = Ui.SmallIcon(extraIconName, "blue", 13);
        if (extraIcon != null && extraWidth > 100)
        {
            graphics.DrawImage(extraIcon, left + 1, y + 20, 13, 13);
            extraLeft += 18;
            extraWidth -= 18;
        }
        drawLine(graphics, entry.extra, Ui.SharedFont("Segoe UI", 8), new Rectangle(extraLeft, y + 18, extraWidth, 17), muted);
        if (canEdit)
        {
            Image? editIcon = Ui.SmallIcon("edit", "blue", 14);
            if (editIcon != null && width > 150)
            {
                graphics.DrawImage(editIcon, left + width - 15, y + 19, 14, 14);
            }
        }
    }

    private void drawRatingAndStatus(Graphics graphics, Rectangle bounds, Color ink)
    {
        int ratingWidth = bounds.Width;
        if (!string.IsNullOrEmpty(entry.status))
        {
            Font statusFont = Ui.SharedFont("Segoe UI", 8, FontStyle.Bold);
            int chipWidth = Math.Min(bounds.Width / 2, TextRenderer.MeasureText(entry.status, statusFont).Width + 12);
            Rectangle chip = new Rectangle(bounds.Right - chipWidth, bounds.Top, chipWidth, bounds.Height);
            Color chipFill = Ui.Border;
            Color chipInk = Ui.LabelInk;
            if (entry.status == "Active")
            {
                chipFill = Ui.LightGreen;
                chipInk = Ui.Green;
            }
            else if (entry.status == "Upcoming")
            {
                chipFill = Ui.PaleBlue;
                chipInk = Ui.Blue;
            }
            if (SystemInformation.HighContrast)
            {
                chipFill = SystemColors.Window;
                chipInk = SystemColors.WindowText;
            }
            using GraphicsPath outline = Ui.RoundedPath(chip, 6);
            using SolidBrush fill = new SolidBrush(chipFill);
            graphics.FillPath(fill, outline);
            TextRenderer.DrawText(graphics, entry.status, statusFont, chip, chipInk,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            ratingWidth -= chipWidth + 5;
        }
        int ratingLeft = bounds.X;
        if (entry.rating != "Not rated" && ratingWidth > 75)
        {
            Image? star = Ui.SmallIcon("star", "amber", 13);
            if (star != null)
            {
                graphics.DrawImage(star, ratingLeft + 1, bounds.Y + 2, 13, 13);
                ratingLeft += 18;
                ratingWidth -= 18;
            }
        }
        drawLine(graphics, entry.rating, Ui.SharedFont("Segoe UI", 8, FontStyle.Bold),
            new Rectangle(ratingLeft, bounds.Y, Math.Max(1, ratingWidth), bounds.Height), ink);
    }

    private static void drawLine(Graphics graphics, string text, Font font, Rectangle bounds, Color colour)
    {
        TextRenderer.DrawText(graphics, text, font, bounds, colour,
            TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            lifetime.Cancel();
            lifetime.Dispose();
            actions?.Dispose();
            artwork?.Dispose();
            cover?.Dispose();
        }
        base.Dispose(disposing);
    }
}
