using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Net;
using System.Text.RegularExpressions;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.WinForms.Artwork;

// Loads artwork pictures from the database, the bundled defaults or TMDB. TMDB pictures are downloaded once and kept
// in a local disk cache.
internal sealed class ArtworkImageService
{
    // The largest image file that may be read, in bytes.
    private const int maximumBytes = CustomArtworkService.maximumImageBytes;

    // The most space the disk cache may use (128 MB). Older files are removed first.
    private const long cacheLimit = 128L * 1024 * 1024;

    // Limiting concurrent downloads with SemaphoreSlim is adapted.
    // Adapted to allow at most 4 image downloads from TMDB at the same time.
    private static readonly SemaphoreSlim downloads = new SemaphoreSlim(4, 4);

    // Lock striping: hashing a file name to one of 32 locks follows the hash function.
    // Adapted to use SemaphoreSlim so two requests for the same file wait for each other while
    // different files do not.
    private static readonly SemaphoreSlim[] cacheLocks = Enumerable.Range(0, 32)
        .Select(index => new SemaphoreSlim(1, 1)).ToArray();

    // The lock that makes sure only one thread cleans the cache folder at a time.
    // Mutual exclusion with the lock statement is adapted.
    private static readonly object pruneLock = new object();
    
    // The HTTP client used to download images. It does not follow redirects and gives up after 15 seconds.
    private static readonly HttpClient http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(15)
    };
    // The folder where downloaded TMDB images are kept.
    private static readonly string cacheDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ChannelGuru", "imageCache", "tmdb", "w780");
        
    // Reads custom images stored in the database.
    private readonly CustomArtworkService storage;

    // Creates the service with the storage used for custom images.
    internal ArtworkImageService(CustomArtworkService storage)
    {
        this.storage = storage;
    }

    // Every returned bitmap belongs to the caller; no shared mutable GDI objects.
    internal async Task<Bitmap> loadAsync(string? source, string? path, int? customId, string? genreName,
        CancellationToken cancellationToken)
    {
        try
        {
            if (source == "custom" && customId.GetValueOrDefault() > 0)
            {
                var record = await storage.getAsync(customId!.Value, cancellationToken).ConfigureAwait(false);
                if (record != null)
                {
                    return await Task.Run(() => decode(record.imageData), cancellationToken).ConfigureAwait(false);
                }
            }
            else if (source == "tmdb" && isProviderPath(path))
            {
                Bitmap? image = await loadProviderAsync(path!, cancellationToken).ConfigureAwait(false);
                if (image != null)
                {
                    return image;
                }
            }
            else if (source == "default")
            {
                Bitmap? image = await Task.Run(() => loadEmbedded(path), cancellationToken).ConfigureAwait(false);
                if (image != null)
                {
                    return image;
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception error)
        {
            Debug.WriteLine("Artwork unavailable: " + error.GetType().Name);
        }
        cancellationToken.ThrowIfCancellationRequested();
        return await Task.Run(() => loadDefault(genreName), cancellationToken).ConfigureAwait(false);
    }

    // Returns true when the text looks like a TMDB image path (for example "/abc123.jpg").
    internal static bool isProviderPath(string? path)
    {
        return path != null && path.Length <= 300 &&
            Regex.IsMatch(path, @"\A/[A-Za-z0-9_-]+\.(jpg|jpeg|png|webp)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    // Loads a TMDB image: from the disk cache when it is there, otherwise downloads it, shrinks it, saves it to the
    // cache and returns it.
    private static async Task<Bitmap?> loadProviderAsync(string path, CancellationToken cancellationToken)
    {
        string fileName = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(path))) + ".jpg";
        string cacheFile = Path.Combine(cacheDirectory, fileName);
        int bucket = (int)((uint)StringComparer.Ordinal.GetHashCode(fileName) % (uint)cacheLocks.Length);
        SemaphoreSlim gate = cacheLocks[bucket];
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Bitmap? cached = await Task.Run(() => readCache(cacheFile), cancellationToken).ConfigureAwait(false);
            if (cached != null)
            {
                return cached;
            }
            await downloads.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                deadline.CancelAfter(TimeSpan.FromSeconds(15));
                using HttpResponseMessage response = await http.GetAsync("https://image.tmdb.org/t/p/w780" + path,
                    HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
                if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentLength > maximumBytes)
                {
                    return null;
                }
                using Stream stream = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
                byte[] bytes = await readLimitedAsync(stream, deadline.Token).ConfigureAwait(false);
                byte[] normalised = await Task.Run(() => normalise(bytes, 780), deadline.Token).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Run(() => writeCache(cacheFile, normalised), cancellationToken).ConfigureAwait(false);
                return await Task.Run(() => decode(normalised), cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                downloads.Release();
            }
        }
        finally
        {
            gate.Release();
        }
    }

    // Reads a stream into memory but stops with an exception when it is larger than the maximum size.
    internal static async Task<byte[]> readLimitedAsync(Stream stream, CancellationToken cancellationToken)
    {
        using MemoryStream output = new MemoryStream();
        byte[] buffer = new byte[81920];
        int count;
        while ((count = await stream.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false)) != 0)
        {
            if (output.Length + count > maximumBytes)
            {
                throw new ArgumentException("Choose an image no larger than 5 MB.");
            }
            output.Write(buffer, 0, count);
        }
        return output.ToArray();
    }

    // Reads an image file the user chose, checks its size and returns it re-encoded and shrunk, ready to be saved.
    internal static async Task<byte[]> prepareUploadAsync(string fileName, CancellationToken cancellationToken)
    {
        using FileStream stream = new FileStream(fileName, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
        byte[] bytes = await readLimitedAsync(stream, cancellationToken).ConfigureAwait(false);
        return await Task.Run(() => normalise(bytes, 1280), cancellationToken).ConfigureAwait(false);
    }

    // Decodes image bytes into a bitmap of at most 1280 pixels on its longest side.
    internal static Bitmap decode(byte[] bytes)
    {
        return render(bytes, 1280);
    }

    // Re-encodes the image bytes as a JPEG no bigger than the given size.
    private static byte[] normalise(byte[] bytes, int maximumSide)
    {
        using Bitmap image = render(bytes, maximumSide);
        using MemoryStream output = new MemoryStream();
        image.Save(output, ImageFormat.Jpeg);
        if (output.Length > maximumBytes)
        {
            throw new ArgumentException("The processed image is too large.");
        }
        return output.ToArray();
    }

    // Draws the image bytes onto a new bitmap no bigger than the given size. Checks the dimensions first.
    private static Bitmap render(byte[] bytes, int maximumSide)
    {
        var dimensions = ArtworkImageInfo.getDimensions(bytes);
        try
        {
            using MemoryStream input = new MemoryStream(bytes, false);
            using Image original = Image.FromStream(input, false, true);
            if (original.Width != dimensions.width || original.Height != dimensions.height ||
                (original.RawFormat.Guid != ImageFormat.Jpeg.Guid && original.RawFormat.Guid != ImageFormat.Png.Guid))
            {
                throw new ArgumentException("Choose a valid JPEG or PNG image.");
            }
            double scale = Math.Min(1.0, maximumSide / (double)Math.Max(original.Width, original.Height));
            Bitmap result = new Bitmap(Math.Max(1, (int)Math.Round(original.Width * scale)),
                Math.Max(1, (int)Math.Round(original.Height * scale)), PixelFormat.Format24bppRgb);
            try
            {
                using Graphics graphics = Graphics.FromImage(result);
                graphics.Clear(Color.FromArgb(15, 35, 66));
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.DrawImage(original, new Rectangle(0, 0, result.Width, result.Height));
                return result;
            }
            catch
            {
                result.Dispose();
                throw;
            }
        }
        catch (Exception error) when (error is ArgumentException || error is System.Runtime.InteropServices.ExternalException || error is OutOfMemoryException)
        {
            throw new ArgumentException("This image could not be decoded. Choose a valid JPEG or PNG image.", error);
        }
    }

    // Returns a bundled default image by its name, or null when there is none.
    private static Bitmap? loadEmbedded(string? key)
    {
        if (string.IsNullOrEmpty(key) || !Regex.IsMatch(key, @"\A[a-z0-9]+(?:-[a-z0-9]+)*\z"))
        {
            return null;
        }
        using Stream? stream = typeof(ArtworkImageService).Assembly.GetManifestResourceStream(
            "TvProgrammeSchedule.WinForms.Assets.Artwork.Genres." + key + ".jpg");
        if (stream == null)
        {
            return null;
        }
        using Image image = Image.FromStream(stream);
        return new Bitmap(image);
    }

    // Returns the bundled default image for a genre, or the general one when the genre has none.
    internal static Bitmap loadDefault(string? genreName)
    {
        Bitmap? image = loadEmbedded(GenreArtwork.getKey(genreName)) ?? loadEmbedded("general");
        if (image != null)
        {
            return image;
        }
        Bitmap emergency = new Bitmap(320, 180);
        using Graphics graphics = Graphics.FromImage(emergency);
        graphics.Clear(Color.FromArgb(15, 35, 66));
        return emergency;
    }

    // Reads a bitmap from the cache file. A damaged file is deleted and null is returned.
    private static Bitmap? readCache(string cacheFile)
    {
        if (!File.Exists(cacheFile))
        {
            return null;
        }
        try
        {
            byte[] bytes;
            using (FileStream stream = new FileStream(cacheFile, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length > maximumBytes || stream.Length == 0)
                {
                    throw new ArgumentException("Invalid cached image.");
                }
                bytes = new byte[(int)stream.Length];
                stream.ReadExactly(bytes);
            }
            Bitmap bitmap = decode(bytes);
            markAsRecentlyUsed(cacheFile);
            return bitmap;
        }
        catch (Exception error) when (isFileProblem(error) || error is ArgumentException)
        {
            // A damaged cache file is removed and the image is downloaded again.
            tryDelete(cacheFile);
            return null;
        }
    }

    // The image cache is only a speed-up, so a locked or read-only file is skipped instead of failing.
    private static bool isFileProblem(Exception error)
    {
        return error is IOException || error is UnauthorizedAccessException;
    }

    // Deletes a file. Returns false instead of failing when the file is in use or read-only.
    private static bool tryDelete(string file)
    {
        try
        {
            File.Delete(file);
            return true;
        }
        catch (Exception error) when (isFileProblem(error))
        {
            return false;
        }
    }

    // Pruning removes the oldest files first, so reading a file counts as using it.
    private static void markAsRecentlyUsed(string file)
    {
        try
        {
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow);
        }
        catch (Exception error) when (isFileProblem(error))
        {
            // Worst case the file is pruned a little early.
        }
    }

    // Writes a cache file. Uses a temporary file and then swaps it in, so a half-written file is never read.
    private static void writeCache(string cacheFile, byte[] bytes)
    {
        string temporary = cacheFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(cacheDirectory);
            File.WriteAllBytes(temporary, bytes);
            File.Move(temporary, cacheFile, true);
            pruneCache();
        }
        catch (Exception error) when (isFileProblem(error))
        {
            // Not cached this time; the image is still shown.
        }
        finally
        {
            tryDelete(temporary);
        }
    }

    // Returns how many images the cache holds and how many bytes they use.
    internal static (int count, long bytes) getCacheUsage()
    {
        int count = 0;
        long bytes = 0;
        lock (pruneLock)
        {
            if (!Directory.Exists(cacheDirectory)) return (0, 0);
            foreach (FileInfo file in new DirectoryInfo(cacheDirectory).EnumerateFiles("*.jpg"))
            {
                try
                {
                    bytes += file.Length;
                    count++;
                }
                catch (Exception error) when (isFileProblem(error))
                {
                    // A file removed while counting is simply not counted.
                }
            }
        }
        return (count, bytes);
    }

    // Deletes every file in the cache. Returns how many files were removed.
    internal static int clearLocalCache(CancellationToken cancellationToken)
    {
        int removed = 0;
        lock (pruneLock)
        {
            if (!Directory.Exists(cacheDirectory))
            {
                return removed;
            }
            foreach (string file in Directory.EnumerateFiles(cacheDirectory, "*.jpg"))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (tryDelete(file))
                {
                    removed++;
                }
            }
        }
        return removed;
    }

    // Deletes the oldest cache files until the cache is below its size limit.
    private static void pruneCache()
    {
        lock (pruneLock)
        {
            var files = new DirectoryInfo(cacheDirectory).GetFiles("*.jpg")
                .OrderBy(file => file.LastWriteTimeUtc).ToList();
            long total = files.Sum(file => file.Length);
            foreach (FileInfo file in files)
            {
                if (total <= cacheLimit)
                {
                    break;
                }
                long length = file.Length;
                if (tryDelete(file.FullName))
                {
                    total -= length;
                }
            }
        }
    }
}
