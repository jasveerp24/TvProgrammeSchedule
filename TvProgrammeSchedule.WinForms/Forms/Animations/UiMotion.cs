using System.Diagnostics;

namespace TvProgrammeSchedule.WinForms.Forms;

// A small animation helper: calls a drawing method with a number from 0 to 1 over a set time, about 60 times a
// second.
internal sealed class UiMotion : IDisposable
{
    // The control being animated.
    private readonly Control owner;

    // The timer that drives the frames, about every 16 ms.
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 16 };

    // Measures the time since the animation started.
    private readonly Stopwatch clock = new();

    // The method called for each frame.
    private Action<float>? update;

    // How long the animation takes, in milliseconds.
    private int duration;

    // True to ease the start and end of the animation.
    private bool smoothStep;
    
    // True once the helper has been disposed.
    private bool disposed;

    // Creates the helper for a control and stops it when the control is closed.
    public UiMotion(Control owner)
    {
        this.owner = owner;
        timer.Tick += tick;
        owner.Disposed += ownerDisposed;
    }

    // Starts an animation. When animations are off or the control is hidden it jumps straight to the final frame.
    public void start(int milliseconds, Action<float> paintFrame, bool smoothStep = false)
    {
        if (disposed || owner.IsDisposed) return;
        stop();
        if (!owner.Visible || !PreferencesService.animationsEnabled)
        {
            paintFrame(1);
            return;
        }
        duration = Math.Max(1, milliseconds);
        this.smoothStep = smoothStep;
        update = paintFrame;
        clock.Restart();
        paintFrame(0);
        timer.Start();
    }

    // Runs on each timer tick: calculates how far the animation has gone and draws the frame.
    private void tick(object? sender, EventArgs e)
    {
        if (owner.IsDisposed || update == null)
        {
            stop();
            return;
        }
        float fraction = Math.Min(1f, (float)clock.Elapsed.TotalMilliseconds / duration);
        if (!owner.Visible || !PreferencesService.animationsEnabled) fraction = 1;
        float remaining = 1 - fraction;
        if (smoothStep)
        {
            update(fraction * fraction * (3 - 2 * fraction));
        }
        else
        {
            update(1 - remaining * remaining * remaining);
        }
        if (fraction >= 1) stop();
    }

    // Stops the animation.
    public void stop()
    {
        if (disposed) return;
        timer.Stop();
        clock.Reset();
        update = null;
    }

    // Returns the colour part of the way from one colour to another.
    public static Color blend(Color from, Color to, float fraction)
    {
        fraction = Math.Clamp(fraction, 0f, 1f);
        return Color.FromArgb(
            (int)Math.Round(from.R + (to.R - from.R) * fraction),
            (int)Math.Round(from.G + (to.G - from.G) * fraction),
            (int)Math.Round(from.B + (to.B - from.B) * fraction));
    }

    // Frees the helper when its control is closed.
    private void ownerDisposed(object? sender, EventArgs e)
    {
        Dispose();
    }

    // Frees the timer and stops the animation.
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        owner.Disposed -= ownerDisposed;
        timer.Dispose();
        clock.Stop();
        update = null;
    }
}
