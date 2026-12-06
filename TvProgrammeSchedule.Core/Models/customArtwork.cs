namespace TvProgrammeSchedulingSystem.Models;

public sealed class customArtwork
{
    public int imageId { get; set; }
    public byte[] imageData { get; set; } = Array.Empty<byte>();
    public string contentType { get; set; } = string.Empty;
    public DateTime createdAtUtc { get; set; }
}
