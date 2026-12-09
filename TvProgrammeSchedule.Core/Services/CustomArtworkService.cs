using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Services;

public sealed class CustomArtworkService
{
    public const int maximumImageBytes = 5 * 1024 * 1024;
    private readonly DbContextOptions<TvScheduleContext> options;
    private readonly AuthenticationService session;

    public CustomArtworkService(DbContextOptions<TvScheduleContext> options, AuthenticationService session)
    {
        this.options = options ?? throw new ArgumentNullException(nameof(options));
        this.session = session ?? throw new ArgumentNullException(nameof(session));
    }

    // The upload UI must decode, size-check and normalise the image before calling this method.
    public async Task<int> storeAsync(byte[] imageData, string contentType, CancellationToken cancellationToken = default)
    {
        //Permissions.Require(Permissions.CanManageProgrammes(session));
        ArgumentNullException.ThrowIfNull(imageData);
        if (imageData.Length == 0 || imageData.Length > maximumImageBytes)
        {
            throw new ArgumentException("Choose an image no larger than 5 MB.");
        }

        byte[] storedBytes = imageData.ToArray();
        validateHeader(storedBytes, contentType);
        await using var database = new TvScheduleContext(options);
        var artwork = new CustomArtwork
        {
            imageData = storedBytes,
            contentType = contentType,
            createdAtUtc = DateTime.UtcNow
        };
        database.customArtworkRecords.Add(artwork);
        //Permissions.Require(Permissions.CanManageProgrammes(session));
        await database.SaveChangesAsync(cancellationToken);
        return artwork.imageId;
    }

    public async Task<CustomArtwork?> getAsync(int imageId, CancellationToken cancellationToken = default)
    {
        Permissions.Require(Permissions.CanView(session));
        if (imageId <= 0)
        {
            return null;
        }

        await using var database = new TvScheduleContext(options);
        return await database.customArtworkRecords.AsNoTracking()
            .SingleOrDefaultAsync(image => image.imageId == imageId, cancellationToken);
    }

    // The editor supplies a decoded and normalised JPEG. EF inserts it with the catalogue record.
    internal static CustomArtwork prepareAttachment(byte[] imageData, AuthenticationService? session)
    {
        if (session == null)
        {
            throw new UnauthorizedAccessException("Sign in before uploading artwork.");
        }
        Permissions.Require(Permissions.CanManageProgrammes(session));
        if (imageData.Length == 0 || imageData.Length > maximumImageBytes)
        {
            throw new ArgumentException("Choose an image no larger than 5 MB.");
        }
        byte[] storedBytes = imageData.ToArray();
        validateHeader(storedBytes, "image/jpeg");
        ArtworkImageInfo.getDimensions(storedBytes);
        return new CustomArtwork
        {
            imageData = storedBytes,
            contentType = "image/jpeg",
            createdAtUtc = DateTime.UtcNow
        };
    }

    internal static void validateHeader(byte[] bytes, string contentType)
    {
        byte[] pngHeader = { 137, 80, 78, 71, 13, 10, 26, 10 };
        if (contentType == "image/png" && bytes.Length >= 24 && bytes.AsSpan().StartsWith(pngHeader))
        {
            return;
        }
        else if (contentType == "image/jpeg" && bytes.Length >= 4 && bytes[0] == 255 && bytes[1] == 216 &&
                 bytes[2] == 255 && bytes[^2] == 255 && bytes[^1] == 217)
        {
            return;
        }

        throw new ArgumentException("Choose a valid JPEG or PNG image.");
    }
}
