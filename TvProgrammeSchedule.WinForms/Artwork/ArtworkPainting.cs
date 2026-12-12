using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using TvProgrammeSchedule.WinForms.Forms;

namespace TvProgrammeSchedule.WinForms.Artwork;

// Drawing helpers for artwork: cropping a picture to a size and painting it with rounded corners.
internal static class ArtworkPainting
{
    // Scales and crops an image so it fills the given size without stretching.
    internal static Bitmap createCover(Image image, Size size)
    {
        Bitmap result = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        using Graphics graphics = Graphics.FromImage(result);
        graphics.Clear(Ui.Navy);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        double scale = Math.Max(size.Width / (double)image.Width, size.Height / (double)image.Height);
        float sourceWidth = (float)(size.Width / scale);
        float sourceHeight = (float)(size.Height / scale);
        RectangleF source = new RectangleF((image.Width - sourceWidth) / 2, (image.Height - sourceHeight) / 2, sourceWidth, sourceHeight);
        using ImageAttributes attributes = new ImageAttributes();
        attributes.SetWrapMode(WrapMode.TileFlipXY);
        graphics.DrawImage(image, new Rectangle(0, 0, size.Width, size.Height), source.X, source.Y,
            source.Width, source.Height, GraphicsUnit.Pixel, attributes);
        return result;
    }

    // Draws a cover picture inside the bounds with rounded corners and a background colour. Draws nothing when the
    // area is too small.
    internal static void drawRounded(Graphics graphics, Bitmap? cover, Rectangle bounds, int radius, Color background, float zoom = 1f)
    {
        if (bounds.Width <= 1 || bounds.Height <= 1)
        {
            return;
        }
        using GraphicsPath outline = Ui.RoundedPath(bounds, radius);
        using SolidBrush fill = new SolidBrush(background);
        graphics.FillPath(fill, outline);
        if (cover != null)
        {
            using TextureBrush brush = new TextureBrush(cover, WrapMode.Clamp);
            float offsetX = bounds.X - cover.Width * (zoom - 1) / 2;
            float offsetY = bounds.Y - cover.Height * (zoom - 1) / 2;
            using Matrix transform = new Matrix(zoom, 0, 0, zoom, offsetX, offsetY);
            brush.Transform = transform;
            graphics.FillPath(brush, outline);
        }
    }
}
