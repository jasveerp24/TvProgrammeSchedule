using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace TvProgrammeSchedule.WinForms.Forms;

// A flat progress bar that can show exact progress or a moving "busy" bar.
internal sealed class CatalogueProgressTrack : Control
{
    // Ticks about every 16 ms to move the busy bar.
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 16 };

    // Measures the time for the busy animation.
    private readonly Stopwatch clock = new();

    // Whether the bar shows exact progress (blocks) or a moving busy bar (marquee).
    private ProgressBarStyle style = ProgressBarStyle.Blocks;

    // The current progress, from 0 to 100.
    private int value;
    
    // The colour of the bar.
    private Color tone = Ui.Blue;

    // The largest progress value, 100.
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
            if (style == ProgressBarStyle.Marquee && PreferencesService.animationsEnabled)
            {
                clock.Start();
                timer.Start();
            }
            Invalidate();
        }
    }

    // Creates the control with flicker-free painting.
    public CatalogueProgressTrack()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Color.White;
        AccessibleRole = AccessibleRole.ProgressBar;
        AccessibleName = "Catalogue operation progress";
        timer.Tick += delegate
        {
            if (!PreferencesService.animationsEnabled)
            {
                timer.Stop();
            }
            Invalidate();
        };
    }

    // Changes the bar's colour and redraws it.
    internal void setTone(Color color)
    {
        tone = color;
        Invalidate();
    }

    // Draws the track and the bar.
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Width < 2 || Height < 2) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        RectangleF track = new RectangleF(0, 0, Width - 1, Height - 1);
        using GraphicsPath outline = RoundedSurfacePainter.path(track, Height / 2f);
        using SolidBrush background = new SolidBrush(Ui.Border);
        e.Graphics.FillPath(background, outline);
        float left = 0;
        float length = Width * Value / 100f;
        if (style == ProgressBarStyle.Marquee)
        {
            length = Math.Max(12, Width * 0.27f);
            if (PreferencesService.animationsEnabled)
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
            using GraphicsPath segment = RoundedSurfacePainter.path(new RectangleF(left, 0, length, Height - 1), Height / 2f);
            e.Graphics.FillPath(fill, segment);
        }
        finally
        {
            e.Graphics.Restore(state);
        }
    }

    // Stops the timer when the control is closed.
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
