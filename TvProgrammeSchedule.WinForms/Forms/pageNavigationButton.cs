using System.Drawing.Drawing2D;

namespace TvProgrammeSchedule.WinForms.Forms;

internal sealed class pageNavigationButton : Button
{
    private readonly uiMotion selectionMotion;
    private readonly uiMotion hoverMotion;
    private bool selected;
    private bool pressed;
    private float selectionAmount;
    private float hoverAmount;

    public pageNavigationButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        selectionMotion = new uiMotion(this);
        hoverMotion = new uiMotion(this);
    }

    internal void setSelected(bool value)
    {
        if (selected == value) return;
        selected = value;
        float initial = selectionAmount;
        float target = 0;
        if (value) target = 1;
        selectionMotion.start(180, progress =>
        {
            selectionAmount = initial + (target - initial) * progress;
            Invalidate();
        }, true);
    }

    private void animateHover(float target)
    {
        float initial = hoverAmount;
        hoverMotion.start(165, progress =>
        {
            hoverAmount = initial + (target - initial) * progress;
            Invalidate();
        });
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); animateHover(1); }
    protected override void OnMouseLeave(EventArgs e) { pressed = false; base.OnMouseLeave(e); animateHover(0); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) pressed = true; base.OnMouseDown(e); Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed = false; base.OnMouseUp(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { pressed = false; base.OnLostFocus(e); Invalidate(); }
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture && pressed) { pressed = false; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics graphics = e.Graphics;
        graphics.Clear(roundedSurfacePainter.surround(this));
        if (Width < 18 || Height < 18) return;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = Math.Max(1, DeviceDpi) / 96f;
        Color fill = uiMotion.blend(Ui.Navy, Color.FromArgb(35, 68, 109), hoverAmount);
        Color edge = uiMotion.blend(Ui.Navy, Color.FromArgb(75, 105, 145), hoverAmount);
        fill = uiMotion.blend(fill, Color.FromArgb(30, 71, 130), selectionAmount);
        edge = uiMotion.blend(edge, Color.FromArgb(96, 165, 250), selectionAmount);
        Color ink = uiMotion.blend(Color.FromArgb(214, 226, 242), Color.White, Math.Max(hoverAmount, selectionAmount));
        if (pressed) fill = uiMotion.blend(fill, Ui.Navy, 0.25f);
        if (SystemInformation.HighContrast)
        {
            fill = SystemColors.Control;
            ink = SystemColors.ControlText;
            edge = SystemColors.ControlText;
            if (selected || hoverAmount > 0) { fill = SystemColors.Highlight; ink = SystemColors.HighlightText; edge = ink; }
        }
        float inset = Math.Max(1, scale);
        using GraphicsPath outline = roundedSurfacePainter.path(
            new RectangleF(inset, inset, Width - 2 * inset, Height - 2 * inset), 8 * scale);
        using SolidBrush background = new(fill);
        using Pen border = new(edge, 1.2f * scale);
        graphics.FillPath(background, outline);
        graphics.DrawPath(border, outline);

        if (selectionAmount > 0)
        {
            // Keep the light within the button and centre it vertically.
            float markerHeight = Math.Min(22 * scale, Height * 0.54f);
            float markerTop = (Height - markerHeight) / 2;
            float markerLeft = 4.5f * scale;
            GraphicsState state = graphics.Save();
            graphics.SetClip(outline, CombineMode.Intersect);
            if (!SystemInformation.HighContrast)
            {
                using SolidBrush halo = new(Color.FromArgb((int)(38 * selectionAmount), 147, 197, 253));
                using GraphicsPath haloPath = roundedSurfacePainter.path(
                    new RectangleF(markerLeft - 2 * scale, markerTop - 2 * scale, 7 * scale, markerHeight + 4 * scale), 3 * scale);
                graphics.FillPath(halo, haloPath);
            }
            Color markerColour = uiMotion.blend(fill, Color.White, selectionAmount);
            if (SystemInformation.HighContrast) markerColour = ink;
            using SolidBrush markerBrush = new(markerColour);
            using GraphicsPath marker = roundedSurfacePainter.path(
                new RectangleF(markerLeft, markerTop, 3 * scale, markerHeight), 1.5f * scale);
            graphics.FillPath(markerBrush, marker);
            graphics.Restore(state);
        }
        if (Focused && ShowFocusCues)
        {
            Color focus = Color.FromArgb(191, 219, 254);
            if (SystemInformation.HighContrast) focus = ink;
            using Pen ring = new(focus, 1.4f * scale);
            using GraphicsPath inner = roundedSurfacePainter.path(
                new RectangleF(3 * scale, 3 * scale, Width - 6 * scale, Height - 6 * scale), 6 * scale);
            graphics.DrawPath(ring, inner);
        }
        int offset = 0;
        if (preferencesService.animationsEnabled)
            offset = (int)Math.Round(3 * hoverAmount * scale);
        int left = (int)Math.Round(12 * scale) + offset;
        if (Image != null)
        {
            graphics.DrawImage(Image, left, (Height - Image.Height) / 2, Image.Width, Image.Height);
            left += Image.Width + (int)Math.Round(10 * scale);
        }
        TextRenderer.DrawText(graphics, Text.Trim(), Font, new Rectangle(left, 0, Math.Max(1, Width - left - 8), Height), ink,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
    }
}
