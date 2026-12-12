using System.Drawing.Drawing2D;

namespace TvProgrammeSchedule.WinForms.Forms;

// Draws a tick that appears stroke by stroke, used to show success.
internal sealed class CheckmarkAnimation : Control
{
    // Runs the animation.
    private readonly UiMotion motion;
    
    // How much of the tick is drawn, from 0 to 1.
    private float progress;

    // Creates the control with flicker-free painting.
    public CheckmarkAnimation()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        TabStop = false;
        BackColor = Ui.LightGreen;
        AccessibleName = "Success";
        motion = new UiMotion(this);
        if (!PreferencesService.animationsEnabled) progress = 1;
    }

    // Starts the 650 ms animation.
    public void start()
    {
        motion.start(650, fraction =>
        {
            progress = fraction;
            Invalidate();
        }, smoothStep: true);
    }

    // Draws the part of the tick that is visible so far.
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (progress <= 0) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = Math.Min(Width, Height) / 48f;
        e.Graphics.TranslateTransform(Width / 2f, Height / 2f);
        e.Graphics.ScaleTransform(scale, scale);
        PointF first = new PointF(-11, 0);
        PointF middle = new PointF(-4, 7);
        PointF last = new PointF(12, -9);
        using Pen pen = new Pen(Ui.Green, 3) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        // The share of the animation spent on the first (short) stroke of the tick.
        const float firstPart = 0.30435f;
        if (progress <= firstPart)
        {
            e.Graphics.DrawLine(pen, first, interpolate(first, middle, progress / firstPart));
        }
        else
        {
            e.Graphics.DrawLines(pen, new[] { first, middle, interpolate(middle, last, (progress - firstPart) / (1 - firstPart)) });
        }
        e.Graphics.ResetTransform();
    }

    // Returns the point part of the way from the first point to the last.
    private static PointF interpolate(PointF first, PointF last, float fraction)
    {
        return new PointF(first.X + (last.X - first.X) * fraction, first.Y + (last.Y - first.Y) * fraction);
    }
}
