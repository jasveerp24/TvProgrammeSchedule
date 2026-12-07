using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace TvProgrammeSchedule.WinForms.Forms;

// Paints only the glow tile; no database calls or background threads are needed.
internal sealed class GlowAnimation : Control
{
    private readonly System.Windows.Forms.Timer animationTimer = new() { Interval = 25 };
    private readonly Stopwatch animationClock = new();
    private readonly Image? icon;
    private Color tileColour;
    private readonly Color glowColour;
    private readonly bool circular;
    private readonly int cycleMilliseconds;
    private readonly int repetitions;
    private readonly int tileSize;
    private readonly bool iconOnly;
    private Bitmap? glyphHalo;
    private int haloIconSize;
    private const int glyphSpread = 3;
    private float intensity;
    private bool animationDisposed;

    public GlowAnimation(Image? icon, Color tileColour, Color glowColour,
        int tileSize, int cycleMilliseconds, int repetitions, bool circular = false, bool iconOnly = false)
    {
        this.icon = icon;
        this.tileColour = tileColour;
        this.glowColour = glowColour;
        this.tileSize = Math.Max(4, tileSize);
        this.cycleMilliseconds = Math.Max(100, cycleMilliseconds);
        this.repetitions = Math.Max(0, repetitions);
        this.circular = circular;
        this.iconOnly = iconOnly;
        DoubleBuffered = true;
        ResizeRedraw = true;
        TabStop = false;
        Size = new Size(this.tileSize + 32, this.tileSize + 32);
        animationTimer.Tick += updateGlow;
    }

    public void start()
    {
        if (animationDisposed || animationTimer.Enabled) return;
        stop();
        if (!Visible || !PreferencesService.animationsEnabled || (iconOnly && !PreferencesService.device.logoGlow)) return;
        animationClock.Restart();
        animationTimer.Start();
    }

    public void setTileColour(Color colour)
    {
        tileColour = colour;
        Invalidate();
    }

    public void stop()
    {
        if (animationDisposed) return;
        animationTimer.Stop();
        animationClock.Reset();
        intensity = 0;
        Invalidate();
    }

    private void updateGlow(object? sender, EventArgs e)
    {
        bool glowTurnedOff = iconOnly && !PreferencesService.device.logoGlow;
        bool repeatsFinished = repetitions > 0 &&
            animationClock.Elapsed.TotalMilliseconds >= (double)cycleMilliseconds * repetitions;
        if (!Visible || !PreferencesService.animationsEnabled || glowTurnedOff || repeatsFinished)
        {
            stop();
            return;
        }
        double position = (animationClock.Elapsed.TotalMilliseconds % cycleMilliseconds) / cycleMilliseconds;
        intensity = (float)((1 - Math.Cos(position * Math.PI * 2)) / 2);
        Invalidate();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible) stop();
    }

    private GraphicsPath makeShape(Rectangle bounds)
    {
        if (circular)
        {
            GraphicsPath circle = new GraphicsPath();
            circle.AddEllipse(bounds);
            return circle;
        }
        return Ui.RoundedPath(bounds, 15);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        int size = Math.Min(tileSize, Math.Min(Width - 2, Height - 2));
        if (size < 2) return;
        Rectangle tile = new Rectangle((Width - size) / 2, (Height - size) / 2, size, size);
        if (!iconOnly)
        {
            int maxSpread = 14;
            int glowAlpha = 14;
            if (circular && tileSize <= 12)
            {
                maxSpread = 10;
                glowAlpha = 30;
            }
            for (int spread = maxSpread; spread >= 2; spread -= 2)
            {
                Rectangle expanded = tile;
                expanded.Inflate(spread, spread);
                using GraphicsPath glowShape = makeShape(expanded);
                using SolidBrush glowBrush = new SolidBrush(Color.FromArgb((int)(intensity * glowAlpha), glowColour));
                e.Graphics.FillPath(glowBrush, glowShape);
            }
        }
        using (GraphicsPath tileShape = makeShape(tile))
        using (SolidBrush tileBrush = new SolidBrush(tileColour))
        {
            e.Graphics.FillPath(tileBrush, tileShape);
        }
        if (icon != null)
        {
            int iconSize = Math.Min(size - 4, icon.Width);
            if (iconSize < 1) return;
            Rectangle iconBounds = new((Width - iconSize) / 2, (Height - iconSize) / 2, iconSize, iconSize);
            if (iconOnly && intensity > 0)
            {
                paintGlyphGlow(e.Graphics, tile, iconBounds);
            }
            e.Graphics.DrawImage(icon, iconBounds);
        }
    }

    private void paintGlyphGlow(Graphics graphics, Rectangle tile, Rectangle iconBounds)
    {
        if (icon == null) return;
        if (glyphHalo == null || haloIconSize != iconBounds.Width)
        {
            glyphHalo?.Dispose();
            glyphHalo = createGlyphHalo(icon, iconBounds.Width);
            haloIconSize = iconBounds.Width;
        }

        Rectangle haloBounds = iconBounds;
        haloBounds.Inflate(glyphSpread, glyphSpread);
        GraphicsState state = graphics.Save();
        try
        {
            using GraphicsPath shape = makeShape(tile);
            graphics.SetClip(shape, CombineMode.Intersect);
            using ImageAttributes opacity = new();
            ColorMatrix matrix = new() { Matrix33 = intensity };
            opacity.SetColorMatrix(matrix);
            graphics.DrawImage(glyphHalo, haloBounds, 0, 0, glyphHalo.Width, glyphHalo.Height,
                GraphicsUnit.Pixel, opacity);
        }
        finally
        {
            graphics.Restore(state);
        }
    }

    private Bitmap createGlyphHalo(Image source, int size)
    {
        int dimension = size + glyphSpread * 2;
        using Bitmap mask = new(dimension, dimension);
        using (Graphics graphics = Graphics.FromImage(mask))
        {
            graphics.Clear(Color.Transparent);
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.DrawImage(source, new Rectangle(glyphSpread, glyphSpread, size, size));
        }

        // Cache a small blurred alpha mask instead of glowing around the blue tile.
        Bitmap halo = new(dimension, dimension, PixelFormat.Format32bppArgb);
        for (int y = 0; y < dimension; y++)
        {
            for (int x = 0; x < dimension; x++)
            {
                double alpha = 0;
                double totalWeight = 0;
                for (int offsetY = -glyphSpread; offsetY <= glyphSpread; offsetY++)
                {
                    for (int offsetX = -glyphSpread; offsetX <= glyphSpread; offsetX++)
                    {
                        int distance = offsetX * offsetX + offsetY * offsetY;
                        if (distance > glyphSpread * glyphSpread) continue;
                        double weight = Math.Exp(-distance / 4.0);
                        totalWeight += weight;
                        int sampleX = x + offsetX;
                        int sampleY = y + offsetY;
                        if (sampleX >= 0 && sampleX < dimension && sampleY >= 0 && sampleY < dimension)
                        {
                            alpha += mask.GetPixel(sampleX, sampleY).A * weight;
                        }
                    }
                }
                int glowAlpha = Math.Clamp((int)Math.Round(alpha / totalWeight * 2.2), 0, 255);
                halo.SetPixel(x, y, Color.FromArgb(glowAlpha, glowColour));
            }
        }
        return halo;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !animationDisposed)
        {
            animationDisposed = true;
            animationTimer.Dispose();
            glyphHalo?.Dispose();
            glyphHalo = null;
            animationClock.Stop();
        }
        base.Dispose(disposing);
    }
}
