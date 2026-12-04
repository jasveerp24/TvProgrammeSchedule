using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace TvProgrammeSchedule.WinForms.Forms;

internal interface roundedSurface
{
    int cornerRadius { get; set; }
}

internal static class roundedSurfacePainter
{
    internal static Color surround(Control control)
    {
        for (Control? parent = control.Parent; parent != null; parent = parent.Parent)
        {
            if (parent.BackColor.A == 255) return parent.BackColor;
        }
        return Ui.Background;
    }

    internal static float scaledRadius(int radius, int dpi)
    {
        return Math.Max(0f, radius * Math.Max(1, dpi) / 96f);
    }

    internal static GraphicsPath outline(Control control, int radius)
    {
        RectangleF area = new(0.5f, 0.5f, Math.Max(1, control.ClientSize.Width - 1),
            Math.Max(1, control.ClientSize.Height - 1));
        return path(area, scaledRadius(radius, control.DeviceDpi));
    }

    internal static GraphicsPath headerOutline(int width, int height, int dpi)
    {
        RectangleF area = new(0.5f, 0.5f, Math.Max(1, width - 1), Math.Max(1, height * 2 - 1));
        return path(area, scaledRadius(10, dpi));
    }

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
internal class roundedSurfacePanel : Panel, roundedSurface
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int cornerRadius { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Color cornerBorder { get; set; } = Color.Empty;

    public roundedSurfacePanel()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        roundedSurfacePainter.watchSurround(this);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (cornerRadius <= 0) base.OnPaintBackground(e);
        else roundedSurfacePainter.paint(this, e.Graphics, cornerRadius, cornerBorder);
    }
}

internal class roundedSurfaceTable : TableLayoutPanel, roundedSurface
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int cornerRadius { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Color cornerBorder { get; set; } = Color.Empty;

    public roundedSurfaceTable()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        CellBorderStyle = TableLayoutPanelCellBorderStyle.None;
        roundedSurfacePainter.watchSurround(this);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (cornerRadius <= 0) base.OnPaintBackground(e);
        else roundedSurfacePainter.paint(this, e.Graphics, cornerRadius, cornerBorder);
    }
}

internal sealed class roundedSurfacePictureBox : PictureBox, roundedSurface
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int cornerRadius { get; set; }

    public roundedSurfacePictureBox()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        roundedSurfacePainter.watchSurround(this);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (cornerRadius <= 0) base.OnPaintBackground(e);
        else roundedSurfacePainter.paint(this, e.Graphics, cornerRadius, Color.Empty);
    }
}

internal sealed class roundedSurfaceLabel : Label, roundedSurface
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int cornerRadius { get; set; }

    public roundedSurfaceLabel()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        roundedSurfacePainter.watchSurround(this);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (cornerRadius <= 0) base.OnPaintBackground(e);
        else roundedSurfacePainter.paint(this, e.Graphics, cornerRadius, Color.Empty);
    }
}
