using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;

namespace TvProgrammeSchedule.WinForms.Assets
{
    // Loads embedded PNG icons from the Assets/Icons folder.
    internal static class IconAssets
    {
        private static readonly Dictionary<string, Image> iconCache =
            new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);

        public static Image? getIcon(string iconName, string iconColour)
        {
            if (string.IsNullOrWhiteSpace(iconName) || string.IsNullOrWhiteSpace(iconColour))
            {
                throw new ArgumentException("Specify both an icon name and colour.");
            }

            string cacheKey = iconName + "-" + iconColour;
            if (iconCache.TryGetValue(cacheKey, out Image? existingIcon))
            {
                return existingIcon;
            }

            string resourceName =
                "TvProgrammeSchedule.WinForms.Assets.Icons." + cacheKey + ".png";
            Stream? iconStream = typeof(IconAssets).Assembly.GetManifestResourceStream(resourceName);
            if (iconStream == null)
            {
                return null;
            }

            using (iconStream)
            using (Image originalIcon = Image.FromStream(iconStream))
            {
                Image loadedIcon = new Bitmap(originalIcon);
                iconCache.Add(cacheKey, loadedIcon);
                return loadedIcon;
            }
        }

        public static Image? getSmallIcon(string iconName, string iconColour, int size)
        {
            if (size < 1 || size > 256)
            {
                throw new ArgumentOutOfRangeException(nameof(size),
                    "Icon size must be between 1 and 256 pixels.");
            }

            string cacheKey = iconName + "-" + iconColour + "-" + size;
            if (iconCache.TryGetValue(cacheKey, out Image? existingIcon))
            {
                return existingIcon;
            }

            Image? originalIcon = getIcon(iconName, iconColour);
            if (originalIcon == null)
            {
                return null;
            }

            Bitmap resizedIcon = new Bitmap(size, size);
            using (Graphics graphics = Graphics.FromImage(resizedIcon))
            {
                graphics.Clear(Color.Transparent);
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.DrawImage(originalIcon, new Rectangle(0, 0, size, size));
            }

            iconCache.Add(cacheKey, resizedIcon);
            return resizedIcon;
        }
    }
}
