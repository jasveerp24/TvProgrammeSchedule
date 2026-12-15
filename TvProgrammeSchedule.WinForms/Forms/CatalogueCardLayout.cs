using System;

namespace TvProgrammeSchedule.WinForms.Forms;

// The sizes and paging rules for the card view of programmes and series.
internal static class CatalogueCardLayout
{
    // The number of cards on one page.
    internal const int pageSize = 24;

    // Returns the number of the last page (counting from 0) for this many records.
    internal static int lastPage(int recordCount)
    {
        if (recordCount <= 0)
        {
            return 0;
        }
        return (recordCount - 1) / pageSize;
    }

    // Keeps a page number between the first page and the last page.
    internal static int clampPage(int page, int recordCount)
    {
        return Math.Clamp(page, 0, lastPage(recordCount));
    }

    // Always 3 cards per row, whatever the screen size or Windows display scale.
    internal const int columnCount = 3;

    // Returns the width of one card so that three fit in a row.
    internal static int cardWidth(int availableWidth)
    {
        return Math.Max(100, availableWidth / columnCount - 8);
    }

    // Returns the picture height for a card width, in a 16:9 shape.
    internal static int imageHeight(int width)
    {
        return Math.Max(48, (int)Math.Round(width * 9.0 / 16.0));
    }

    // Returns the description text, or "No description available." when it is empty.
    internal static string descriptionText(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return "No description available.";
        }
        return description;
    }
}
