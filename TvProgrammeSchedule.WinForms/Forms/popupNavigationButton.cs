using System.Drawing.Drawing2D;

namespace TvProgrammeSchedule.WinForms.Forms;

internal sealed class popupNavigationButton : Button
{
    private readonly uiMotion motion;
    private readonly uiMotion popupMotion;
    private float openAmount;
    private float hoverAmount;
    private bool popupOpen;
    private bool pressed;

    public popupNavigationButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        motion = new uiMotion(this);
        popupMotion = new uiMotion(this);
    }

    public void setPopupOpen(bool value)
    {
        popupOpen = value;
        pressed = false;
        updateHover(ClientRectangle.Contains(PointToClient(Cursor.Position)));
        popupMotion.stop();
        if (value)
        {
            openAmount = 1;
            Invalidate();
            Update();
        }
        else
        {
            float initial = openAmount;
            popupMotion.start(165, fraction =>
            {
                openAmount = initial * (1 - fraction);
                Invalidate();
            });
        }
    }

    private void updateHover(bool hovered)
    {
        float initial = hoverAmount;
        float target = 0;
        if (hovered) target = 1;
        motion.start(165, fraction =>
        {
            hoverAmount = initial + (target - initial) * fraction;
            Invalidate();
        });
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); updateHover(true); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); pressed = false; updateHover(false); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) pressed = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed = false; base.OnMouseUp(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { pressed = false; base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics graphics = e.Graphics;
        graphics.Clear(Ui.Navy);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        if (Width < 10 || Height < 10) return;
        Color fill = uiMotion.blend(Ui.Navy, Color.FromArgb(35, 68, 109), hoverAmount);
        Color edge = uiMotion.blend(Ui.Navy, Color.FromArgb(75, 105, 145), hoverAmount);
        if (pressed) fill = Color.FromArgb(20, 48, 83);
        if (Focused && ShowFocusCues) edge = Color.FromArgb(147, 197, 253);
        fill = uiMotion.blend(fill, Color.FromArgb(23, 60, 114), openAmount);
        edge = uiMotion.blend(edge, Color.FromArgb(96, 165, 250), openAmount);
        if (SystemInformation.HighContrast)
        {
            fill = SystemColors.Control;
            edge = SystemColors.ControlText;
            if (popupOpen || Focused) { fill = SystemColors.Highlight; edge = SystemColors.HighlightText; }
        }
        using (GraphicsPath path = Ui.RoundedPath(new Rectangle(1, 1, Width - 3, Height - 3), 8))
        using (SolidBrush brush = new SolidBrush(fill))
        using (Pen pen = new Pen(edge, 1.4f))
        {
            graphics.FillPath(brush, path);
            graphics.DrawPath(pen, path);
        }
        if (openAmount > 0)
        {
            Color markerColour = uiMotion.blend(fill, Color.FromArgb(147, 197, 253), openAmount);
            using SolidBrush accent = new SolidBrush(markerColour);
            using GraphicsPath marker = Ui.RoundedPath(new Rectangle(4, 8, 3, Height - 16), 2);
            graphics.FillPath(accent, marker);
        }
        int offset = 0;
        if (SystemInformation.IsMenuAnimationEnabled && !SystemInformation.HighContrast) offset = (int)Math.Round(3 * hoverAmount);
        if (pressed) offset = 1;
        if (Image != null) graphics.DrawImage(Image, 11 + offset, (Height - Image.Height) / 2, Image.Width, Image.Height);
        Color textColour = Color.White;
        if (SystemInformation.HighContrast)
        {
            textColour = SystemColors.ControlText;
            if (popupOpen || Focused) textColour = SystemColors.HighlightText;
        }
        TextRenderer.DrawText(graphics, Text.Trim(), Font, new Rectangle(40 + offset, 0, Math.Max(1, Width - 67 - offset), Height), textColour,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        int arrowX = Width - 19 + offset;
        int arrowY = Height / 2 - 6;
        using Pen arrow = new Pen(textColour, 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        graphics.DrawLines(arrow, new[] { new Point(arrowX, arrowY + 10), new Point(arrowX + 9, arrowY + 1) });
        graphics.DrawLines(arrow, new[] { new Point(arrowX + 3, arrowY + 1), new Point(arrowX + 9, arrowY + 1), new Point(arrowX + 9, arrowY + 7) });
    }
}
