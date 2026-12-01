using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace TvProgrammeSchedule.WinForms.Forms;

// Paints only the glow tile; no database calls or background threads are needed.
internal sealed class glowAnimation : Control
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
    private float intensity;
    private bool animationDisposed;

    public glowAnimation(Image? icon, Color tileColour, Color glowColour,
        int tileSize, int cycleMilliseconds, int repetitions, bool circular = false)
    {
        this.icon = icon;
        this.tileColour = tileColour;
        this.glowColour = glowColour;
        this.tileSize = Math.Max(4, tileSize);
        this.cycleMilliseconds = Math.Max(100, cycleMilliseconds);
        this.repetitions = Math.Max(0, repetitions);
        this.circular = circular;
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
        if (!Visible || !SystemInformation.IsMenuAnimationEnabled || SystemInformation.HighContrast) return;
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
        if (!Visible || (repetitions > 0 && animationClock.Elapsed.TotalMilliseconds >= (double)cycleMilliseconds * repetitions))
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
        using (GraphicsPath tileShape = makeShape(tile))
        using (SolidBrush tileBrush = new SolidBrush(tileColour))
        {
            e.Graphics.FillPath(tileBrush, tileShape);
        }
        if (icon != null)
        {
            int iconSize = Math.Min(size - 4, icon.Width);
            e.Graphics.DrawImage(icon, (Width - iconSize) / 2, (Height - iconSize) / 2, iconSize, iconSize);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !animationDisposed)
        {
            animationDisposed = true;
            animationTimer.Dispose();
            animationClock.Stop();
        }
        base.Dispose(disposing);
    }
}
