using System.Buffers.Binary;

namespace TvProgrammeSchedulingSystem.Services;

// Reads the width and height of a PNG or JPEG file from its header, so oversized images can be refused before they
// are decoded.
public static class ArtworkImageInfo
{
    // The largest allowed width or height in pixels.
    public const int maximumDimension = 8192;
    
    // The largest allowed number of pixels (width times height).
    public const long maximumPixels = 24000000;

    // Check dimensions before passing untrusted bytes to a native image decoder.
    public static (int width, int height) getDimensions(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length > CustomArtworkService.maximumImageBytes)
        {
            throw new ArgumentException("Choose an image no larger than 5 MB.");
        }
        ReadOnlySpan<byte> data = bytes;
        ReadOnlySpan<byte> pngSignature = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 };
        if (data.Length >= 33 && data.StartsWith(pngSignature) &&
            BinaryPrimitives.ReadUInt32BigEndian(data.Slice(8, 4)) == 13 &&
            data.Slice(12, 4).SequenceEqual("IHDR"u8))
        {
            uint width = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(16, 4));
            uint height = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(20, 4));
            return checkSize(width, height);
        }
        if (data.Length >= 4 && data[0] == 255 && data[1] == 216)
        {
            int position = 2;
            while (position < data.Length)
            {
                if (data[position++] != 255)
                {
                    break;
                }
                while (position < data.Length && data[position] == 255)
                {
                    position++;
                }
                if (position >= data.Length)
                {
                    break;
                }
                byte marker = data[position++];
                if (marker == 217 || marker == 218)
                {
                    break;
                }
                if (marker == 1 || (marker >= 208 && marker <= 215))
                {
                    continue;
                }
                if (position + 2 > data.Length)
                {
                    break;
                }
                int length = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(position, 2));
                if (length < 2 || length > data.Length - position)
                {
                    break;
                }
                if (isFrame(marker) && length >= 8)
                {
                    uint height = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(position + 3, 2));
                    uint width = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(position + 5, 2));
                    return checkSize(width, height);
                }
                position += length;
            }
        }
        throw new ArgumentException("Choose a valid JPEG or PNG image.");
    }

    // Returns true for the JPEG markers that describe the image's frame (and so hold its size).
    private static bool isFrame(byte marker)
    {
        return marker >= 192 && marker <= 207 && marker != 196 && marker != 200 && marker != 204;
    }

    // Returns the size, or throws an exception when it is zero or larger than the allowed limits.
    private static (int width, int height) checkSize(uint width, uint height)
    {
        if (width == 0 || height == 0 || width > maximumDimension || height > maximumDimension ||
            (long)width * height > maximumPixels)
        {
            throw new ArgumentException("Choose an image with dimensions no larger than 8192 pixels per side and 24 megapixels.");
        }
        return ((int)width, (int)height);
    }
}
