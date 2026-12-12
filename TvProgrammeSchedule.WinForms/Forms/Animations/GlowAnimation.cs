using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace TvProgrammeSchedule.WinForms.Forms;

// Paints only the glow tile; no database calls or background threads are needed.
internal sealed class GlowAnimation : Control
{
    // Ticks about every 25 ms to redraw the glow.
    private readonly System.Windows.Forms.Timer animationTimer = new() { Interval = 25 };

    // Measures the time since the animation started.
    private readonly Stopwatch animationClock = new();

    // The icon drawn on the tile, or null for none.
    private readonly Image? icon;

    // The colour of the tile behind the icon.
    private Color tileColour;

    // The colour of the glow.
    private readonly Color glowColour;

    // True for a round tile, false for a rounded square.
    private readonly bool circular;

    // How long one glow cycle takes, in milliseconds.
    private readonly int cycleMilliseconds;

    // How many cycles to play. Zero repeats until stopped.
    private readonly int repetitions;

    // The size of the tile in pixels.
    private readonly int tileSize;

    // True to glow around the icon only, without a tile.
    private readonly bool iconOnly;

    // The soft outline drawn around the icon. It is built once and reused.
    private Bitmap? glyphHalo;

    // The icon size the halo was built for.
    private int haloIconSize;

    // How many pixels the halo spreads beyond the icon.
    private const int glyphSpread = 3;

    // The current glow strength, from 0 to 1.
    private float intensity;
    
    // True once the control has been disposed.
    private bool animationDisposed;

    // Creates the glow with its icon, colours, size, cycle length and number of repeats.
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

    // Starts the glow, unless it is already running.
    public void start()
    {
        if (animationDisposed || animationTimer.Enabled) return;
        stop();
        if (!Visible || !PreferencesService.animationsEnabled || (iconOnly && !PreferencesService.device.logoGlow)) return;
        animationClock.Restart();
        animationTimer.Start();
    }

    // Changes the tile colour and redraws.
    public void setTileColour(Color colour)
    {
        tileColour = colour;
        Invalidate();
    }

    // Stops the glow.
    public void stop()
    {
        if (animationDisposed) return;
        animationTimer.Stop();
        animationClock.Reset();
        intensity = 0;
        Invalidate();
    }

    // Runs on each timer tick: works out the glow strength and stops when the cycles are finished or the logo glow is
    // switched off.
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

    // Stops the animation when the control is hidden.
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible) stop();
    }

    // Builds the outline of the tile: a circle or a rounded square.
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

    // Draws the tile, the glow and the icon.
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

    // Draws the soft halo around the icon.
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

    // Builds a blurred outline of the icon, used for the halo.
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

    // Stops the timer and frees the pictures when the control is closed.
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
