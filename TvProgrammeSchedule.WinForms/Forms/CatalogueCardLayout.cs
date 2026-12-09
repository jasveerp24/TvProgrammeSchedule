using System;

namespace TvProgrammeSchedule.WinForms.Forms;

internal static class CatalogueCardLayout
{
    internal const int pageSize = 24;

    internal static int lastPage(int recordCount)
    {
        if (recordCount <= 0)
        {
            return 0;
        }
        return (recordCount - 1) / pageSize;
    }

    internal static int clampPage(int page, int recordCount)
    {
        return Math.Clamp(page, 0, lastPage(recordCount));
    }

    // Always 3 cards per row, whatever the screen size or Windows display scale.
    internal const int columnCount = 3;

    internal static int cardWidth(int availableWidth)
    {
        return Math.Max(100, availableWidth / columnCount - 8);
    }

    internal static int imageHeight(int width)
    {
                // return Math.Max(48, (int)Math.Round(width * 9.0 / 16.0));
        return Math.Max(48, (int)Math.Round(width * 3.0 / 4.0));
    }

    internal static string descriptionText(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return "No description available.";
        }
        return description;
    }
}
