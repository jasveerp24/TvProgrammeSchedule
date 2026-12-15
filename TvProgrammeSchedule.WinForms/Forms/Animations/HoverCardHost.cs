using System.Drawing.Drawing2D;

namespace TvProgrammeSchedule.WinForms.Forms;

// A fixed outer slot reserves space for the existing content card and its lift.
internal sealed class HoverCardHost : Panel
{
    // The card that is lifted.
    private readonly Control card;

    // Runs the animation.
    private readonly UiMotion motion;

    // How many pixels the card rises.
    private readonly int lift;

    // How long the animation takes, in milliseconds.
    private readonly int duration;

    // The colour of the shadow-like surround.
    private readonly Color surround;

    // How far the animation has gone, from 0 to 1.
    private float fraction;
    
    // True while the mouse is over the card.
    private bool hovered;

    // Creates the host around a card with its lift, duration and surround colour.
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

    // Makes the control and everything inside it report mouse enter and leave.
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

    // Starts the lift or lower animation.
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

    // Places the card inside the host, raised by the current amount.
    private void arrange()
    {
        card.SetBounds(2, lift + 1 - raisedBy(), Math.Max(1, Width - 4), Math.Max(1, Height - lift - 5));
    }

    // Returns how many pixels the card is raised now. Zero when animations are off.
    private int raisedBy()
    {
        if (!PreferencesService.animationsEnabled) return 0;
        return (int)Math.Round(fraction * lift);
    }

    // Places the card again when the host is resized.
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (card != null) arrange();
    }

    // Draws the surround behind the raised card.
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
