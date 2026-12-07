using System.Drawing.Drawing2D;

namespace TvProgrammeSchedule.WinForms.Forms;

// A fixed outer slot reserves space for the existing content card and its lift.
internal sealed class HoverCardHost : Panel
{
    private readonly Control card;
    private readonly UiMotion motion;
    private readonly int lift;
    private readonly int duration;
    private readonly Color surround;
    private float fraction;
    private bool hovered;

    public HoverCardHost(Control card, int lift, int duration, Color surround)
    {
        this.card = card;
        this.lift = lift;
        this.duration = duration;
        this.surround = surround;
        BackColor = surround;
        DoubleBuffered = true;
        ResizeRedraw = true;
        Dock = DockStyle.Fill;
        Margin = card.Margin;
        card.Dock = DockStyle.None;
        card.Anchor = AnchorStyles.None;
        Controls.Add(card);
        motion = new UiMotion(this);
        attach(this);
        attach(card);
        arrange();
    }

    private void attach(Control control)
    {
        control.MouseEnter += delegate { change(true); };
        control.MouseLeave += delegate
        {
            if (!ClientRectangle.Contains(PointToClient(Cursor.Position))) change(false);
        };
        foreach (Control child in control.Controls)
        {
            if (child != card) attach(child);
        }
    }

    private void change(bool active)
    {
        if (hovered == active) return;
        hovered = active;
        float initial = fraction;
        float target = 0;
        if (active) target = 1;
        motion.start(duration, progress =>
        {
            fraction = initial + (target - initial) * progress;
            card.Top = lift + 1 - raisedBy();
            Invalidate();
        });
    }

    private void arrange()
    {
        card.SetBounds(2, lift + 1 - raisedBy(), Math.Max(1, Width - 4), Math.Max(1, Height - lift - 5));
    }

    private int raisedBy()
    {
        if (!PreferencesService.animationsEnabled) return 0;
        return (int)Math.Round(fraction * lift);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (card != null) arrange();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (fraction <= 0 || SystemInformation.HighContrast || card.Width < 8 || card.Height < 8) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle shadow = card.Bounds;
        shadow.Offset(0, 3);
        shadow.Inflate(2, 2);
        using GraphicsPath path = Ui.RoundedPath(shadow, 12);
        using SolidBrush brush = new(Color.FromArgb((int)(40 * fraction), Ui.Blue));
        e.Graphics.FillPath(brush, path);
    }
}
