using System.Drawing.Drawing2D;

namespace TvProgrammeSchedule.WinForms.Forms;

// Keep the existing dashboard colour and padding animations, without native square focus borders.
internal sealed class pageNavigationButton : Button
{
    private bool selected;
    private bool hovered;
    private bool pressed;

    public pageNavigationButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    internal void setSelected(bool value)
    {
        selected = value;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { hovered = true; base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { hovered = false; pressed = false; base.OnMouseLeave(e); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) pressed = true; base.OnMouseDown(e); Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed = false; base.OnMouseUp(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { pressed = false; base.OnLostFocus(e); Invalidate(); }
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture && pressed) { pressed = false; Invalidate(); }
    }
    protected override void OnPaddingChanged(EventArgs e) { base.OnPaddingChanged(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics graphics = e.Graphics;
        graphics.Clear(roundedSurfacePainter.surround(this));
        if (Width < 10 || Height < 10) return;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Color fill = BackColor;
        Color ink = ForeColor;
        if (hovered && !FlatAppearance.MouseOverBackColor.IsEmpty) fill = FlatAppearance.MouseOverBackColor;
        if (pressed && !FlatAppearance.MouseDownBackColor.IsEmpty) fill = FlatAppearance.MouseDownBackColor;
        if (SystemInformation.HighContrast)
        {
            fill = SystemColors.Control;
            ink = SystemColors.ControlText;
            if (selected || hovered) { fill = SystemColors.Highlight; ink = SystemColors.HighlightText; }
        }
        using GraphicsPath outline = roundedSurfacePainter.outline(this, 8);
        using SolidBrush background = new(fill);
        graphics.FillPath(background, outline);
        if (selected && Height > 19)
        {
            using SolidBrush halo = new(Color.FromArgb(70, 191, 219, 254));
            using SolidBrush accent = new(Color.FromArgb(219, 234, 254));
            using GraphicsPath haloPath = Ui.RoundedPath(new Rectangle(1, 7, 7, Height - 14), 3);
            using GraphicsPath accentPath = Ui.RoundedPath(new Rectangle(2, 9, 3, Height - 18), 2);
            graphics.FillPath(halo, haloPath);
            graphics.FillPath(accent, accentPath);
        }
        if (Focused && ShowFocusCues)
        {
            Color focus = Color.FromArgb(147, 197, 253);
            if (SystemInformation.HighContrast) focus = ink;
            using Pen ring = new(focus, 1.5f);
            using GraphicsPath inner = roundedSurfacePainter.path(new RectangleF(2, 2, Width - 4, Height - 4),
                roundedSurfacePainter.scaledRadius(7, DeviceDpi));
            graphics.DrawPath(ring, inner);
        }
        int left = Padding.Left;
        if (Image != null)
        {
            graphics.DrawImage(Image, left, (Height - Image.Height) / 2, Image.Width, Image.Height);
            left += Image.Width + 10;
        }
        TextRenderer.DrawText(graphics, Text.Trim(), Font, new Rectangle(left, 0, Math.Max(1, Width - left - 8), Height), ink,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}
