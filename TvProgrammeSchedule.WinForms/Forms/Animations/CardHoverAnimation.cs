using System.Drawing.Drawing2D;

namespace TvProgrammeSchedule.WinForms.Forms;

// Paints a card inside a fixed hit area, so hovering never moves neighbouring controls.
internal sealed class CardHoverAnimation : Control
{
    // Runs the hover animation.
    private readonly UiMotion motion;

    // The card's title.
    private readonly string heading;

    // The card's description.
    private readonly string description;

    // The name of the icon on the card.
    private readonly string iconName;

    // True when the user may use this feature, false when it is locked, or null when no badge is shown.
    private readonly bool? allowed;

    // The card's normal background colour.
    private readonly Color normal;

    // How many pixels the card rises when hovered.
    private readonly int lift;

    // How far the hover animation has gone, from 0 (resting) to 1 (fully raised).
    private float progress;
    
    // True while the mouse is over the card.
    private bool hovered;

    // Creates the card with its texts, icon, access state, colour and lift.
    public CardHoverAnimation(string heading, string description, string iconName, bool? allowed,
        Color normal, int lift = 6)
    {
        this.heading = heading;
        this.description = description;
        this.iconName = iconName;
        this.allowed = allowed;
        this.normal = normal;
        this.lift = lift;
        DoubleBuffered = true;
        ResizeRedraw = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = Ui.Background;
        Dock = DockStyle.Fill;
        Margin = new Padding(3);
        AccessibleName = heading + ": " + description;
        AccessibleRole = AccessibleRole.StaticText;
        motion = new UiMotion(this);
    }

    // Starts the hover animation when the mouse enters.
    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        animate(true);
    }

    // Starts the reverse animation when the mouse leaves.
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        animate(false);
    }

    // Animates the card to the raised or resting position.
    private void animate(bool active)
    {
        if (hovered == active) return;
        hovered = active;
        float from = progress;
        float target = 0;
        if (active) target = 1;
        motion.start(320, fraction =>
        {
            progress = from + (target - from) * fraction;
            Invalidate();
        });
    }

    // Does not paint a background of its own, so the parent's colour shows through.
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? BackColor);
    }

    // Draws the card, its icon, texts and access badge.
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Width < 35 || Height < 38) return;
        Graphics graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        int raise = 0;
        if (PreferencesService.animationsEnabled) raise = (int)Math.Round(lift * progress);
        int top = 8 - raise;
        Rectangle bounds = new(5, top, Width - 10, Height - 18);
        Color fill = UiMotion.blend(normal, ColorTranslator.FromHtml("#FAFCFF"), progress);
        Color border = UiMotion.blend(Ui.Border, ColorTranslator.FromHtml("#93B8FA"), progress);
        Color status = Ui.Green;
        if (allowed == false)
        {
            status = UiMotion.blend(Ui.Muted, Ui.Red, progress);
            border = UiMotion.blend(Ui.Border, ColorTranslator.FromHtml("#FCA5A5"), progress);
            fill = UiMotion.blend(normal, ColorTranslator.FromHtml("#FFF7F7"), progress);
        }
        if (SystemInformation.HighContrast)
        {
            fill = SystemColors.Window;
            border = SystemColors.WindowText;
            status = SystemColors.WindowText;
        }
        if (progress > 0 && !SystemInformation.HighContrast)
        {
            for (int spread = 5; spread >= 1; spread--)
            {
                Rectangle shadow = bounds;
                shadow.Offset(0, 3);
                shadow.Inflate(spread, spread);
                using GraphicsPath shadowPath = Ui.RoundedPath(shadow, 11 + spread);
                using SolidBrush shadowBrush = new(Color.FromArgb((int)(8 * progress), Ui.Blue));
                graphics.FillPath(shadowBrush, shadowPath);
            }
        }
        using GraphicsPath path = Ui.RoundedPath(bounds, 11);
        using SolidBrush background = new(fill);
        using Pen edge = new(border);
        graphics.FillPath(background, path);
        graphics.DrawPath(edge, path);
        int iconSize = 22 + (int)Math.Round(4 * progress);
        Image? icon = Ui.Icon(iconName, "blue");
        if (icon == null) icon = Ui.Icon("info", "muted");
        if (icon != null) graphics.DrawImage(icon, new Rectangle(bounds.Left + 13, bounds.Top + 12, iconSize, iconSize));
        if (allowed.HasValue)
        {
            Rectangle mark = new(bounds.Right - 32, bounds.Top + 13, 16 + (int)Math.Round(2 * progress), 16 + (int)Math.Round(2 * progress));
            using Pen pen = new(status, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            if (allowed.Value)
            {
                graphics.DrawEllipse(pen, mark);
                graphics.DrawLines(pen, new Point[] { new(mark.X + 4, mark.Y + 8), new(mark.X + 7, mark.Y + 11), new(mark.X + 12, mark.Y + 5) });
            }
            else
            {
                graphics.DrawArc(pen, mark.X + 4, mark.Y, 8, 10, 180, 180);
                using GraphicsPath lockBody = Ui.RoundedPath(new Rectangle(mark.X + 2, mark.Y + 7, 12, 10), 2);
                graphics.DrawPath(pen, lockBody);
                graphics.DrawLine(pen, mark.X + 8, mark.Y + 10, mark.X + 8, mark.Y + 13);
            }
        }
        int textWidth = Math.Max(1, bounds.Width - 26);
        Color ink = Ui.Navy;
        if (SystemInformation.HighContrast) ink = SystemColors.WindowText;
        TextRenderer.DrawText(graphics, heading, Ui.SharedFont("Segoe UI", 11, FontStyle.Bold),
            new Rectangle(bounds.Left + 13, bounds.Top + 42, textWidth, 24), ink,
            TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter);
        Color descriptionColour = Ui.Muted;
        if (allowed.HasValue) descriptionColour = status;
        if (SystemInformation.HighContrast) descriptionColour = SystemColors.WindowText;
        TextRenderer.DrawText(graphics, description, Ui.SharedFont("Segoe UI", 9),
            new Rectangle(bounds.Left + 13, bounds.Top + 68, textWidth, Math.Max(1, bounds.Height - 72)), descriptionColour,
            TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
    }
}
