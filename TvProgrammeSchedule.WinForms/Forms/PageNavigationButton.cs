using System.Drawing.Drawing2D;

namespace TvProgrammeSchedule.WinForms.Forms;

// A button in the left menu. It animates when hovered and when selected.
internal sealed class PageNavigationButton : Button
{
    // Runs the selection animation.
    private readonly UiMotion selectionMotion;

    // Runs the hover animation.
    private readonly UiMotion hoverMotion;

    // True when this is the page being shown.
    private bool selected;

    // True while the mouse button is held down on the button.
    private bool pressed;

    // How selected the button looks, from 0 to 1.
    private float selectionAmount;

    // How hovered the button looks, from 0 to 1.
    private float hoverAmount;

    // Creates the button with its own painting and animations.
    public PageNavigationButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        selectionMotion = new UiMotion(this);
        hoverMotion = new UiMotion(this);
    }

    // Marks the button as the current page, with an animation.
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

    // Fades the hover highlight in or out.
    private void animateHover(float target)
    {
        float initial = hoverAmount;
        hoverMotion.start(165, progress =>
        {
            hoverAmount = initial + (target - initial) * progress;
            Invalidate();
        });
    }

    // Starts the hover animation.
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); animateHover(1); }

    // Starts the reverse animation and clears the pressed state.
    protected override void OnMouseLeave(EventArgs e) { pressed = false; base.OnMouseLeave(e); animateHover(0); }

    // Remembers that the left mouse button is held down.
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) pressed = true; base.OnMouseDown(e); Invalidate(); }

    // Clears the pressed state when the mouse button is released.
    protected override void OnMouseUp(MouseEventArgs e) { pressed = false; base.OnMouseUp(e); Invalidate(); }

    // Redraws the button to show the focus outline.
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }

    // Clears the pressed state and redraws without the focus outline.
    protected override void OnLostFocus(EventArgs e) { pressed = false; base.OnLostFocus(e); Invalidate(); }
    
    // Clears the pressed state when the mouse capture is lost.
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture && pressed) { pressed = false; Invalidate(); }
    }

    // Draws the button: background, selection bar, icon and text.
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics graphics = e.Graphics;
        graphics.Clear(RoundedSurfacePainter.surround(this));
        if (Width < 18 || Height < 18) return;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = Math.Max(1, DeviceDpi) / 96f;
        Color fill = UiMotion.blend(Ui.Navy, Color.FromArgb(35, 68, 109), hoverAmount);
        Color edge = UiMotion.blend(Ui.Navy, Color.FromArgb(75, 105, 145), hoverAmount);
        fill = UiMotion.blend(fill, Color.FromArgb(30, 71, 130), selectionAmount);
        edge = UiMotion.blend(edge, Color.FromArgb(96, 165, 250), selectionAmount);
        Color ink = UiMotion.blend(Color.FromArgb(214, 226, 242), Color.White, Math.Max(hoverAmount, selectionAmount));
        if (pressed) fill = UiMotion.blend(fill, Ui.Navy, 0.25f);
        if (SystemInformation.HighContrast)
        {
            fill = SystemColors.Control;
            ink = SystemColors.ControlText;
            edge = SystemColors.ControlText;
            if (selected || hoverAmount > 0) { fill = SystemColors.Highlight; ink = SystemColors.HighlightText; edge = ink; }
        }
        float inset = Math.Max(1, scale);
        using GraphicsPath outline = RoundedSurfacePainter.path(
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
                using GraphicsPath haloPath = RoundedSurfacePainter.path(
                    new RectangleF(markerLeft - 2 * scale, markerTop - 2 * scale, 7 * scale, markerHeight + 4 * scale), 3 * scale);
                graphics.FillPath(halo, haloPath);
            }
            Color markerColour = UiMotion.blend(fill, Color.White, selectionAmount);
            if (SystemInformation.HighContrast) markerColour = ink;
            using SolidBrush markerBrush = new(markerColour);
            using GraphicsPath marker = RoundedSurfacePainter.path(
                new RectangleF(markerLeft, markerTop, 3 * scale, markerHeight), 1.5f * scale);
            graphics.FillPath(markerBrush, marker);
            graphics.Restore(state);
        }
        if (Focused && ShowFocusCues)
        {
            Color focus = Color.FromArgb(191, 219, 254);
            if (SystemInformation.HighContrast) focus = ink;
            using Pen ring = new(focus, 1.4f * scale);
            using GraphicsPath inner = RoundedSurfacePainter.path(
                new RectangleF(3 * scale, 3 * scale, Width - 6 * scale, Height - 6 * scale), 6 * scale);
            graphics.DrawPath(ring, inner);
        }
        int offset = 0;
        if (PreferencesService.animationsEnabled)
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
