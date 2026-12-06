using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace TvProgrammeSchedule.WinForms.Forms;

internal sealed class catalogueProgressTrack : Control
{
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 16 };
    private readonly Stopwatch clock = new();
    private ProgressBarStyle style = ProgressBarStyle.Blocks;
    private int value;
    private Color tone = Ui.Blue;

    internal int Maximum => 100;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int Value
    {
        get { return value; }
        set
        {
            this.value = Math.Clamp(value, 0, Maximum);
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal ProgressBarStyle Style
    {
        get { return style; }
        set
        {
            style = value;
            timer.Stop();
            clock.Reset();
            if (style == ProgressBarStyle.Marquee && preferencesService.animationsEnabled)
            {
                clock.Start();
                timer.Start();
            }
            Invalidate();
        }
    }

    public catalogueProgressTrack()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Color.White;
        AccessibleRole = AccessibleRole.ProgressBar;
        AccessibleName = "Catalogue operation progress";
        timer.Tick += delegate
        {
            if (!preferencesService.animationsEnabled)
            {
                timer.Stop();
            }
            Invalidate();
        };
    }

    internal void setTone(Color color)
    {
        tone = color;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Width < 2 || Height < 2) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        RectangleF track = new RectangleF(0, 0, Width - 1, Height - 1);
        using GraphicsPath outline = roundedSurfacePainter.path(track, Height / 2f);
        using SolidBrush background = new SolidBrush(Ui.Border);
        e.Graphics.FillPath(background, outline);
        float left = 0;
        float length = Width * Value / 100f;
        if (style == ProgressBarStyle.Marquee)
        {
            length = Math.Max(12, Width * 0.27f);
            if (preferencesService.animationsEnabled)
            {
                left = (float)(clock.Elapsed.TotalMilliseconds % 1450 / 1450) * (Width + length) - length;
            }
        }
        if (length <= 0) return;
        GraphicsState state = e.Graphics.Save();
        try
        {
            e.Graphics.SetClip(outline);
            using SolidBrush fill = new SolidBrush(tone);
            using GraphicsPath segment = roundedSurfacePainter.path(new RectangleF(left, 0, length, Height - 1), Height / 2f);
            e.Graphics.FillPath(fill, segment);
        }
        finally
        {
            e.Graphics.Restore(state);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            clock.Stop();
        }
        base.Dispose(disposing);
    }
}
