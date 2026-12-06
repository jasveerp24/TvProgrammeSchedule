using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using TvProgrammeSchedule.WinForms.Forms;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.WinForms.Artwork;

internal sealed class artworkEditor : Panel
{
    private readonly artworkImageService imageService;
    private readonly artworkPreviewSurface preview = new artworkPreviewSurface();
    private readonly Label status = Ui.Label("", 8, false);
    private readonly Button chooseImage = Ui.Button("Choose image", false);
    private readonly Button useDefault = Ui.Button("Use default", false);
    private readonly bool canEdit;
    private CancellationTokenSource? previewCancellation;
    private CancellationTokenSource? uploadCancellation;
    private string? source;
    private string? path;
    private int? customId;
    private string? genreName;
    private byte[]? pendingImage;
    private bool changed;
    private bool preparing;
    private int revision;

    internal artworkEditor(artworkImageService imageService, bool canEdit)
    {
        this.imageService = imageService;
        this.canEdit = canEdit;
        BackColor = Color.Transparent;
        Height = 177;
        if (canEdit)
        {
            Height = 218;
        }
        Label heading = Ui.Label("Artwork", 8, true);
        heading.ForeColor = Ui.LabelInk;
        heading.Location = new Point(2, 0);
        preview.BackColor = Color.Transparent;
        preview.AccessibleName = "Artwork preview";
        preview.Location = new Point(0, 19);
        preview.Height = 128;
        status.AutoSize = false;
        status.AutoEllipsis = true;
        status.ForeColor = Ui.Muted;
        status.Location = new Point(2, 152);
        status.Height = 20;
        Controls.AddRange(new Control[] { heading, preview, status });
        Controls.AddRange(new Control[] { chooseImage, useDefault });
        chooseImage.Visible = canEdit;
        useDefault.Visible = canEdit;
        if (canEdit)
        {
            chooseImage.Click += chooseAsync;
            useDefault.Click += delegate
            {
                cancelUpload();
                pendingImage = null;
                changed = true;
                source = "default";
                path = genreArtwork.getKey(genreName);
                customId = null;
                refreshPreview();
            };
        }
        Resize += delegate { arrange(); };
        arrange();
    }

    private void arrange()
    {
        preview.Width = Math.Max(1, ClientSize.Width);
        status.Width = Math.Max(1, ClientSize.Width - 4);
        int width = Math.Max(1, (ClientSize.Width - 8) / 2);
        chooseImage.SetBounds(0, 176, width, 34);
        useDefault.SetBounds(width + 8, 176, width, 34);
    }

    internal int addTo(Panel card, int y)
    {
        SetBounds(14, y, Math.Max(150, card.ClientSize.Width - 28), Height);
        Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        card.Controls.Add(this);
        return y + Height + 6;
    }

    internal void setRecord(string? imageSource, string? imagePath, int? customImageId, string? genre, bool isNew = false)
    {
        cancelUpload();
        pendingImage = null;
        source = imageSource;
        path = imagePath;
        customId = customImageId;
        genreName = genre;
        changed = isNew;
        if (isNew)
        {
            source = "default";
            path = genreArtwork.getKey(genre);
        }
        refreshPreview();
    }

    internal void setGenre(string? genre)
    {
        if (string.Equals(genreName, genre, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }
        genreName = genre;
        if (pendingImage != null || source == "custom")
        {
            return;
        }
        if (source == "default")
        {
            string key = genreArtwork.getKey(genreName);
            if (path != key)
            {
                path = key;
                changed = true;
            }
        }
        refreshPreview();
    }

    internal bool hasChange()
    {
        return changed;
    }

    internal bool isPreparing()
    {
        return preparing;
    }

    internal byte[]? getPendingImage()
    {
        return pendingImage;
    }

    internal void applyTo(Programme programme)
    {
        if (pendingImage == null)
        {
            programme.imageSource = source;
            programme.imagePath = path;
            programme.customImageId = customId;
        }
    }

    internal void applyTo(Series series)
    {
        if (pendingImage == null)
        {
            series.imageSource = source;
            series.imagePath = path;
            series.customImageId = customId;
        }
    }

    private async void chooseAsync(object? sender, EventArgs args)
    {
        if (!canEdit || preparing)
        {
            return;
        }
        using OpenFileDialog dialog = new OpenFileDialog
        {
            Title = "Choose programme artwork",
            Filter = "JPEG and PNG images|*.jpg;*.jpeg;*.png",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog(FindForm()) != DialogResult.OK)
        {
            return;
        }
        cancelUpload();
        int currentRevision = revision;
        using CancellationTokenSource cancellation = new CancellationTokenSource();
        uploadCancellation = cancellation;
        preparing = true;
        chooseImage.Enabled = false;
        status.Text = "Preparing image...";
        try
        {
            byte[] bytes = await artworkImageService.prepareUploadAsync(dialog.FileName, cancellation.Token);
            if (IsDisposed || currentRevision != revision || cancellation.IsCancellationRequested)
            {
                return;
            }
            pendingImage = bytes;
            changed = true;
            refreshPreview();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception error)
        {
            if (!IsDisposed && currentRevision == revision)
            {
                updateStatus();
                Feedback.Error(error);
            }
        }
        finally
        {
            if (ReferenceEquals(uploadCancellation, cancellation))
            {
                uploadCancellation = null;
                preparing = false;
                if (!IsDisposed)
                {
                    chooseImage.Enabled = true;
                }
            }
        }
    }

    private void cancelUpload()
    {
        revision++;
        uploadCancellation?.Cancel();
        uploadCancellation = null;
        preparing = false;
        chooseImage.Enabled = canEdit;
    }

    private void updateStatus()
    {
        if (pendingImage != null)
        {
            status.Text = "Custom image — saved with record";
        }
        else if (source == "tmdb")
        {
            status.Text = "TMDB artwork · fallback if unavailable";
        }
        else if (source == "custom")
        {
            status.Text = "Custom artwork";
        }
        else
        {
            status.Text = "Default genre artwork";
        }
    }

    private async void refreshPreview()
    {
        previewCancellation?.Cancel();
        using CancellationTokenSource cancellation = new CancellationTokenSource();
        previewCancellation = cancellation;
        updateStatus();
        Bitmap? image = null;
        try
        {
            byte[]? pending = pendingImage;
            if (pending != null)
            {
                image = await Task.Run(() => artworkImageService.decode(pending), cancellation.Token);
            }
            else
            {
                replacePreview(artworkImageService.loadDefault(genreName));
                image = await imageService.loadAsync(source, path, customId, genreName, cancellation.Token);
            }
            if (!IsDisposed && !cancellation.IsCancellationRequested && ReferenceEquals(previewCancellation, cancellation))
            {
                replacePreview(image!);
                image = null;
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception error)
        {
            System.Diagnostics.Debug.WriteLine("Artwork preview failed: " + error.GetType().Name);
        }
        finally
        {
            image?.Dispose();
            if (ReferenceEquals(previewCancellation, cancellation))
            {
                previewCancellation = null;
            }
        }
    }

    private void replacePreview(Bitmap image)
    {
        preview.setImage(image);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            previewCancellation?.Cancel();
            uploadCancellation?.Cancel();
        }
        base.Dispose(disposing);
    }
}

internal sealed class artworkPreviewSurface : Control
{
    private Bitmap? artwork;

    internal artworkPreviewSurface()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor, true);
    }

    internal void setImage(Bitmap image)
    {
        Bitmap? previous = artwork;
        artwork = image;
        previous?.Dispose();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs args)
    {
        base.OnPaint(args);
        if (ClientSize.Width < 4 || ClientSize.Height < 4)
        {
            return;
        }
        Graphics graphics = args.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        Rectangle frame = new Rectangle(1, 1, ClientSize.Width - 2, ClientSize.Height - 2);
        using GraphicsPath outline = Ui.RoundedPath(frame, 9);
        // Compose the fitted picture first, then paint it through an anti-aliased rounded path.
        using Bitmap canvas = new Bitmap(frame.Width, frame.Height);
        using (Graphics painter = Graphics.FromImage(canvas))
        {
            painter.Clear(Color.FromArgb(232, 240, 250));
            painter.InterpolationMode = InterpolationMode.HighQualityBicubic;
            if (artwork != null)
            {
                double scale = Math.Min(frame.Width / (double)artwork.Width, frame.Height / (double)artwork.Height);
                int width = Math.Max(1, (int)Math.Round(artwork.Width * scale));
                int height = Math.Max(1, (int)Math.Round(artwork.Height * scale));
                painter.DrawImage(artwork, new Rectangle((frame.Width - width) / 2, (frame.Height - height) / 2, width, height));
            }
        }
        using TextureBrush brush = new TextureBrush(canvas, WrapMode.Clamp);
        brush.TranslateTransform(frame.X, frame.Y);
        graphics.FillPath(brush, outline);
        using Pen border = new Pen(Ui.Border);
        graphics.DrawPath(border, outline);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            artwork?.Dispose();
            artwork = null;
        }
        base.Dispose(disposing);
    }
}
