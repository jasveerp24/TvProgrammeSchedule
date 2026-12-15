using Microsoft.EntityFrameworkCore;

namespace TvProgrammeSchedulingSystem.Data;

// Checks that the database has the artwork columns and table this version of the app needs.
public static class ArtworkSchema
{
    // Returns true when every required artwork column exists. Always true for the in-memory test database.
    public static async Task<bool> isReadyAsync(DbContextOptions<TvScheduleContext> options)
    {
        await using var database = new TvScheduleContext(options);
        if (!database.Database.IsRelational())
        {
            return true;
        }

        await database.Database.OpenConnectionAsync();
        await using var command = database.Database.GetDbConnection().CreateCommand();
        command.CommandText = @"SELECT CASE WHEN
            OBJECT_ID('dbo.custom_artwork', 'U') IS NOT NULL AND
            COL_LENGTH('dbo.custom_artwork', 'image_id') IS NOT NULL AND
            COL_LENGTH('dbo.custom_artwork', 'image_data') IS NOT NULL AND
            COL_LENGTH('dbo.custom_artwork', 'content_type') IS NOT NULL AND
            COL_LENGTH('dbo.custom_artwork', 'created_at_utc') IS NOT NULL AND
            COL_LENGTH('dbo.programs', 'image_source') IS NOT NULL AND
            COL_LENGTH('dbo.programs', 'image_path') IS NOT NULL AND
            COL_LENGTH('dbo.programs', 'custom_image_id') IS NOT NULL AND
            COL_LENGTH('dbo.series', 'image_source') IS NOT NULL AND
            COL_LENGTH('dbo.series', 'image_path') IS NOT NULL AND
            COL_LENGTH('dbo.series', 'custom_image_id') IS NOT NULL AND
            COL_LENGTH('dbo.series', 'primary_genre_id') IS NOT NULL
            THEN 1 ELSE 0 END;";
        object? result = await command.ExecuteScalarAsync();
        return result != null && Convert.ToInt32(result) == 1;
    }
}
