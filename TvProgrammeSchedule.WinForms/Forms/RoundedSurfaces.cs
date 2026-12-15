using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace TvProgrammeSchedule.WinForms.Forms;

// A control that can draw itself with rounded corners.
internal interface RoundedSurface
{
    // The corner radius in pixels. Zero means square corners.
    int cornerRadius { get; set; }
}

// Helper methods that draw the rounded shapes for the rounded controls.
internal static class RoundedSurfacePainter
{
    // Returns the colour of the nearest parent that is not transparent. It is painted behind the rounded corners.
    internal static Color surround(Control control)
    {
        for (Control? parent = control.Parent; parent != null; parent = parent.Parent)
        {
            if (parent.BackColor.A == 255) return parent.BackColor;
        }
        return Ui.Background;
    }

    // Scales a radius from 96 DPI to the screen's DPI.
    internal static float scaledRadius(int radius, int dpi)
    {
        return Math.Max(0f, radius * Math.Max(1, dpi) / 96f);
    }

    // Builds the outline of the control with rounded corners.
    internal static GraphicsPath outline(Control control, int radius)
    {
        RectangleF area = new(0.5f, 0.5f, Math.Max(1, control.ClientSize.Width - 1),
            Math.Max(1, control.ClientSize.Height - 1));
        return path(area, scaledRadius(radius, control.DeviceDpi));
    }

    // Builds the outline of a header, rounded at the top only.
    internal static GraphicsPath headerOutline(int width, int height, int dpi)
    {
        RectangleF area = new(0.5f, 0.5f, Math.Max(1, width - 1), Math.Max(1, height * 2 - 1));
        return path(area, scaledRadius(10, dpi));
    }

    // Builds a rounded rectangle path for an area and radius.
    internal static GraphicsPath path(RectangleF area, float radius)
    {
        GraphicsPath result = new();
        float diameter = Math.Min(radius * 2, Math.Min(area.Width, area.Height));
        if (diameter < 1)
        {
            result.AddRectangle(area);
            return result;
        }
        result.AddArc(area.Left, area.Top, diameter, diameter, 180, 90);
        result.AddArc(area.Right - diameter, area.Top, diameter, diameter, 270, 90);
        result.AddArc(area.Right - diameter, area.Bottom - diameter, diameter, diameter, 0, 90);
        result.AddArc(area.Left, area.Bottom - diameter, diameter, diameter, 90, 90);
        result.CloseFigure();
        return result;
    }

    // Fills the control with its background colour inside the rounded outline and draws the border.
    internal static void paint(Control control, Graphics graphics, int radius, Color border)
    {
        GraphicsState state = graphics.Save();
        try
        {
            graphics.SmoothingMode = SmoothingMode.None;
            using SolidBrush outside = new(surround(control));
            graphics.FillRectangle(outside, control.ClientRectangle);
            if (control.ClientSize.Width < 2 || control.ClientSize.Height < 2) return;

            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using GraphicsPath shape = outline(control, radius);
            using SolidBrush fill = new(control.BackColor);
            graphics.FillPath(fill, shape);
            // The stroke follows the fill's exact contour, inside the client bounds.
            if (!border.IsEmpty)
            {
                using Pen pen = new(border);
                graphics.DrawPath(pen, shape);
            }
        }
        finally
        {
            graphics.Restore(state);
        }
    }

    // Redraws the control whenever the colour behind it changes.
    internal static void watchSurround(Control control)
    {
        Control? observed = null;
        EventHandler repaint = (sender, args) => control.Invalidate();
        control.ParentChanged += delegate
        {
            if (observed != null) observed.BackColorChanged -= repaint;
            observed = control.Parent;
            if (observed != null) observed.BackColorChanged += repaint;
            control.Invalidate();
        };
        control.Disposed += delegate
        {
            if (observed != null) observed.BackColorChanged -= repaint;
        };
    }
}

// Native child controls keep their normal layout and input behaviour.
internal class RoundedSurfacePanel : Panel, RoundedSurface
{
    // The corner radius in pixels. Zero means square corners.
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int cornerRadius { get; set; }
    // The colour of the border drawn around the rounded shape.
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Color cornerBorder { get; set; } = Color.Empty;

    // Creates the panel with flicker-free painting.
    public RoundedSurfacePanel()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        RoundedSurfacePainter.watchSurround(this);
    }

    // Paints the rounded background instead of the normal square one.
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (cornerRadius <= 0) base.OnPaintBackground(e);
        else RoundedSurfacePainter.paint(this, e.Graphics, cornerRadius, cornerBorder);
    }
}

// A table layout panel with rounded corners.
internal class RoundedSurfaceTable : TableLayoutPanel, RoundedSurface
{
    // The corner radius in pixels. Zero means square corners.
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int cornerRadius { get; set; }
    
    // The colour of the border drawn around the rounded shape.
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Color cornerBorder { get; set; } = Color.Empty;

    // Creates the table with flicker-free painting.
    public RoundedSurfaceTable()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        CellBorderStyle = TableLayoutPanelCellBorderStyle.None;
        RoundedSurfacePainter.watchSurround(this);
    }

    // Paints the rounded background instead of the normal square one.
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (cornerRadius <= 0) base.OnPaintBackground(e);
        else RoundedSurfacePainter.paint(this, e.Graphics, cornerRadius, cornerBorder);
    }
}

// A picture box with rounded corners.
internal sealed class RoundedSurfacePictureBox : PictureBox, RoundedSurface
{
    // The corner radius in pixels. Zero means square corners.
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int cornerRadius { get; set; }

    // Creates the picture box with flicker-free painting.
    public RoundedSurfacePictureBox()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        RoundedSurfacePainter.watchSurround(this);
    }

    // Paints the rounded background instead of the normal square one.
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (cornerRadius <= 0) base.OnPaintBackground(e);
        else RoundedSurfacePainter.paint(this, e.Graphics, cornerRadius, Color.Empty);
    }
}

// A label with rounded corners.
internal sealed class RoundedSurfaceLabel : Label, RoundedSurface
{
    // The corner radius in pixels. Zero means square corners.
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int cornerRadius { get; set; }

    // Creates the label with flicker-free painting.
    public RoundedSurfaceLabel()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        RoundedSurfacePainter.watchSurround(this);
    }

    // Paints the rounded background instead of the normal square one.
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (cornerRadius <= 0) base.OnPaintBackground(e);
        else RoundedSurfacePainter.paint(this, e.Graphics, cornerRadius, Color.Empty);
    }
}
