namespace TvProgrammeSchedulingSystem.Models;

// A picture uploaded by a user and stored in the database. Stored in the dbo.custom_artwork table.
public sealed class CustomArtwork
{
    // The unique ID of the image (the primary key).
    public int imageId { get; set; }
    
    // The raw bytes of the image file.
    public byte[] imageData { get; set; } = Array.Empty<byte>();

    // The image type, either "image/jpeg" or "image/png".
    public string contentType { get; set; } = string.Empty;
    
    // When the image was uploaded, in UTC.
    public DateTime createdAtUtc { get; set; }
}
