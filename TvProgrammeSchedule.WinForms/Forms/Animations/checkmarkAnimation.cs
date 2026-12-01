using System.Drawing.Drawing2D;

namespace TvProgrammeSchedule.WinForms.Forms;

internal sealed class checkmarkAnimation : Control
{
    private readonly uiMotion motion;
    private float progress;

    public checkmarkAnimation()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        TabStop = false;
        BackColor = Ui.LightGreen;
        AccessibleName = "Success";
        motion = new uiMotion(this);
        if (!SystemInformation.IsMenuAnimationEnabled || SystemInformation.HighContrast) progress = 1;
    }

    public void start()
    {
        motion.start(650, fraction =>
        {
            progress = fraction;
            Invalidate();
        }, smoothStep: true);
    }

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

    private static PointF interpolate(PointF first, PointF last, float fraction)
    {
        return new PointF(first.X + (last.X - first.X) * fraction, first.Y + (last.Y - first.Y) * fraction);
    }
}
