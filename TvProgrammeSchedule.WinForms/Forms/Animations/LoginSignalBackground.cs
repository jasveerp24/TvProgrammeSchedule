using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace TvProgrammeSchedule.WinForms.Forms;

// The sign-in page's animated background: slow rings at the top right and waves at the bottom.
internal sealed class LoginSignalBackground : FlowLayoutPanel
{
    // Ticks about every 33 ms to redraw the frame.
    private readonly System.Windows.Forms.Timer animationTimer = new() { Interval = 33 };

    // Measures the time since the animation started.
    private readonly Stopwatch clock = new();

    // The seconds already played, kept when the animation is paused.
    private double elapsed;
    
    // True once the control has been disposed.
    private bool animationDisposed;

    // Creates the control with flicker-free painting.
    public LoginSignalBackground()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        animationTimer.Tick += updateFrame;
    }

    // Starts the animation, unless it is already running, hidden or switched off in Settings.
    public void start()
    {
        if (animationDisposed || animationTimer.Enabled || !Visible) return;
        if (!PreferencesService.animationsEnabled || !PreferencesService.device.animatedLoginBackground) { Invalidate(); return; }
        clock.Restart();
        animationTimer.Start();
    }

    // Pauses the animation and remembers how far it got.
    public void stop()
    {
        if (animationDisposed) return;
        if (animationTimer.Enabled) elapsed += clock.Elapsed.TotalSeconds;
        clock.Reset();
        animationTimer.Stop();
    }

    // Redraws the animated areas on each timer tick.
    private void updateFrame(object? sender, EventArgs e)
    {
        if (!Visible || !PreferencesService.animationsEnabled || !PreferencesService.device.animatedLoginBackground)
        {
            stop();
            Invalidate();
            return;
        }
        // Only repaint the decorative areas, not the feature card or sign-in controls.
        Rectangle upper = upperArea();
        Rectangle lower = lowerArea();
        if (upper.Width > 0 && upper.Height > 0) Invalidate(upper);
        if (lower.Width > 0 && lower.Height > 0) Invalidate(lower);
    }

    // Returns the area at the top right where the rings are drawn.
    private Rectangle upperArea()
    {
        int left = Math.Max(0, Width - 240);
        return new Rectangle(left, 0, Width - left, Math.Min(132, Height));
    }

    // Returns the area at the bottom where the waves are drawn.
    private Rectangle lowerArea()
    {
        int top = Math.Max(0, Height - 48);
        if (Controls.Count > 0)
        {
            Control footer = Controls[Controls.Count - 1];
            top = Math.Max(top, footer.Bottom + 3);
        }
        top = Math.Min(top, Height);
        return new Rectangle(0, top, Width, Height - top);
    }

    // Stops the animation when the control is hidden.
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible) stop();
    }

    // Draws the animated rings and waves, unless animations are off or high contrast is on.
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
        if (SystemInformation.HighContrast || Width < 1 || Height < 1 || !PreferencesService.device.animatedLoginBackground) return;
        double seconds = 0;
        if (PreferencesService.animationsEnabled && PreferencesService.device.animatedLoginBackground) seconds = elapsed + clock.Elapsed.TotalSeconds;
        GraphicsState state = e.Graphics.Save();
        try
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (e.ClipRectangle.IntersectsWith(upperArea())) paintRings(e.Graphics, seconds);
            if (e.ClipRectangle.IntersectsWith(lowerArea())) paintWaves(e.Graphics, seconds);
        }
        finally
        {
            e.Graphics.Restore(state);
        }
    }

    // Draws the slowly growing rings.
    private void paintRings(Graphics graphics, double seconds)
    {
        GraphicsState state = graphics.Save();
        try
        {
            graphics.SetClip(upperArea(), CombineMode.Intersect);
            float centerX = Width - 21 + (float)(Math.Sin(seconds * Math.PI / 4) * 12);
            float centerY = -37 + (float)(Math.Cos(seconds * Math.PI / 4) * 5);
            double travel = seconds / 4.8;
            for (int index = 0; index < 5; index++)
            {
                double phase = (travel + index / 5.0) % 1;
                float radius = 30 + (float)(phase * 125);
                float envelope = (float)Math.Sin(phase * Math.PI);
                int alpha = (int)(envelope * 125);
                RectangleF circle = new(centerX - radius, centerY - radius, radius * 2, radius * 2);
                using Pen ring = new(Color.FromArgb(alpha, 96, 165, 250), 1.4f);
                graphics.DrawEllipse(ring, circle);
                float pulse = (float)(Math.Sin(seconds * 1.4 + index * 0.9) * 0.5 + 0.5);
                using Pen signal = new(Color.FromArgb((int)(envelope * (120 + pulse * 100)), 103, 232, 249), 2.5f);
                signal.StartCap = LineCap.Round;
                signal.EndCap = LineCap.Round;
                graphics.DrawArc(signal, circle, (float)((seconds * 48 + index * 36) % 360), 42);
            }
        }
        finally
        {
            graphics.Restore(state);
        }
    }

    // Draws the moving waves.
    private void paintWaves(Graphics graphics, double seconds)
    {
        Rectangle area = lowerArea();
        if (area.Height < 8) return;
        GraphicsState state = graphics.Save();
        try
        {
            graphics.SetClip(area, CombineMode.Intersect);
            float amplitude = Math.Min(12, area.Height * 0.25f);
            for (int index = 0; index < 3; index++)
            {
                float center = area.Top + area.Height * (0.38f + index * 0.22f);
                PointF[] points = new PointF[65];
                for (int point = 0; point < points.Length; point++)
                {
                    float progress = point / 64f;
                    double angle = progress * Math.PI * 2 - seconds * Math.PI / 3 + index * 0.65;
                    points[point] = new PointF(progress * Width, center + (float)Math.Sin(angle) * amplitude);
                }
                using Pen wave = new(Color.FromArgb(115 - index * 23, 96, 165, 250), 1.5f);
                graphics.DrawLines(wave, points);

                // A bright signal packet travels along each wave and fades at its ends.
                double phase = (seconds / 3.8 + index * 0.30) % 1;
                float packet = (float)(phase * 1.3 - 0.15);
                for (int point = 1; point < points.Length; point++)
                {
                    float distance = Math.Abs((point - 0.5f) / 64f - packet);
                    if (distance >= 0.12f) continue;
                    int alpha = (int)((1 - distance / 0.12f) * 230);
                    using Pen light = new(Color.FromArgb(alpha, 103, 232, 249), 2.7f);
                    light.StartCap = LineCap.Round;
                    light.EndCap = LineCap.Round;
                    graphics.DrawLine(light, points[point - 1], points[point]);
                }
            }
        }
        finally
        {
            graphics.Restore(state);
        }
    }

    // Stops the timer when the control is closed.
    protected override void Dispose(bool disposing)
    {
        if (disposing && !animationDisposed)
        {
            animationDisposed = true;
            animationTimer.Dispose();
            clock.Stop();
        }
        base.Dispose(disposing);
    }
}
