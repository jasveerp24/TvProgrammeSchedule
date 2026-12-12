using System.Drawing.Drawing2D;

namespace TvProgrammeSchedule.WinForms.Forms;

// One line in the sign-in page's feature list: an icon, a title and a description. It lights up when hovered.
internal sealed class LoginFeatureRow : Panel
{
    // Runs the hover animation.
    private readonly UiMotion motion;

    // The row's icon.
    private readonly Image? icon;

    // The row's normal background colour.
    private readonly Color resting = ColorTranslator.FromHtml("#1D304D");

    // The background colour while hovered.
    private readonly Color hovered = ColorTranslator.FromHtml("#2D486B");

    // The icon tile's normal colour.
    private readonly Color iconResting = ColorTranslator.FromHtml("#284366");

    // How far the hover animation has gone, from 0 to 1.
    private float hoverAmount;
    
    // True when the row is animating towards the hovered colour.
    private bool hoverTarget;

    // Creates the row with its icon, title and description.
    public LoginFeatureRow(string iconName, string title, string description)
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        TabStop = false;
        BackColor = resting;
        icon = Ui.SmallIcon(iconName, "white", 28);
        motion = new UiMotion(this);

        Label heading = Ui.Label(title, 10, true);
        heading.ForeColor = Color.White;
        heading.Location = new Point(52, 0);
        Label text = Ui.Label(description, 9, false);
        text.MaximumSize = new Size(238, 0);
        text.Location = new Point(52, 22);
        text.ForeColor = ColorTranslator.FromHtml("#D5E0F0");
        Controls.AddRange(new Control[] { heading, text });
        MouseEnter += enterRow;
        MouseLeave += leaveRow;
        foreach (Control child in Controls)
        {
            child.MouseEnter += enterRow;
            child.MouseLeave += leaveRow;
        }
    }

    // Starts the hover animation when the mouse enters.
    private void enterRow(object? sender, EventArgs e)
    {
        animateHover(true);
    }

    // Starts the reverse animation when the mouse leaves the row (not when it only moves onto a child control).
    private void leaveRow(object? sender, EventArgs e)
    {
        if (!ClientRectangle.Contains(PointToClient(Cursor.Position))) animateHover(false);
    }

    // Animates to the hovered or resting colour.
    private void animateHover(bool target)
    {
        if (target == hoverTarget) return;
        hoverTarget = target;
        float start = hoverAmount;
        float end = 0;
        if (target) end = 1;
        motion.start(300, fraction =>
        {
            hoverAmount = start + (end - start) * fraction;
            Invalidate(true);
        });
    }

    // Paints the row's resting background.
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using SolidBrush background = new(resting);
        e.Graphics.FillRectangle(background, ClientRectangle);
        if (Width < 2 || Height < 2) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using GraphicsPath path = RoundedSurfacePainter.path(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 8);
        using SolidBrush brush = new(UiMotion.blend(resting, hovered, hoverAmount));
        e.Graphics.FillPath(brush, path);
    }

    // Draws the hover colour, the icon tile and the icon.
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        float grow = 0;
        if (PreferencesService.animationsEnabled) grow = hoverAmount;
        float size = 36 + grow * 3;
        RectangleF tile = new(24 - size / 2, 25 - size / 2 - grow * 2, size, size);
        using GraphicsPath shape = RoundedSurfacePainter.path(tile, 8);
        using SolidBrush fill = new(UiMotion.blend(iconResting, Ui.Blue, hoverAmount));
        e.Graphics.FillPath(fill, shape);
        if (icon != null)
        {
            float iconSize = 23 + grow * 2.5f;
            RectangleF bounds = new(tile.X + (tile.Width - iconSize) / 2, tile.Y + (tile.Height - iconSize) / 2, iconSize, iconSize);
            e.Graphics.DrawImage(icon, bounds);
        }
    }
}
