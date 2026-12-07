using System.Diagnostics;

namespace TvProgrammeSchedule.WinForms.Forms;

internal sealed class UiMotion : IDisposable
{
    private readonly Control owner;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 16 };
    private readonly Stopwatch clock = new();
    private Action<float>? update;
    private int duration;
    private bool smoothStep;
    private bool disposed;

    public UiMotion(Control owner)
    {
        this.owner = owner;
        timer.Tick += tick;
        owner.Disposed += ownerDisposed;
    }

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

    public void stop()
    {
        if (disposed) return;
        timer.Stop();
        clock.Reset();
        update = null;
    }

    public static Color blend(Color from, Color to, float fraction)
    {
        fraction = Math.Clamp(fraction, 0f, 1f);
        return Color.FromArgb(
            (int)Math.Round(from.R + (to.R - from.R) * fraction),
            (int)Math.Round(from.G + (to.G - from.G) * fraction),
            (int)Math.Round(from.B + (to.B - from.B) * fraction));
    }

    private void ownerDisposed(object? sender, EventArgs e)
    {
        Dispose();
    }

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
