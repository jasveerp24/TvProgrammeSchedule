using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using TvProgrammeSchedule.WinForms.Forms;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.WinForms.Artwork;

internal sealed class ArtworkEditor : Panel
{
    private readonly ArtworkImageService imageService;
    private readonly ArtworkPreviewSurface preview = new ArtworkPreviewSurface();
    private readonly Label status = Ui.Label("", 8, false);
    private readonly Button chooseImage = Ui.Button("Choose image", false);
    private readonly Button useDefault = Ui.Button("Use default", false);
    private readonly Button toggle = Ui.Button("Show artwork", false);
    private bool expanded;
    private bool animating;
    private readonly UiMotion motion;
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

    internal ArtworkEditor(ArtworkImageService imageService, bool canEdit)
    {
        this.imageService = imageService;
        this.canEdit = canEdit;
        BackColor = Color.Transparent;
        Height = 177;
        if (canEdit)
        {
            Height = 218;
        }
        // The artwork is hidden until the user asks for it, so the editor stays short.
        toggle.AccessibleName = "Show or hide artwork";
        motion = new UiMotion(this);
        toggle.Click += delegate
        {
            expanded = !expanded;
            // Slide open downwards or closed upwards; the controls below follow the height.
            animating = true;
            arrange();
            int from = Height;
            int to = targetHeight();
            motion.start(220, fraction =>
            {
                Height = from + (int)Math.Round((to - from) * fraction);
                if (fraction >= 1)
                {
                    animating = false;
                    arrange();
                }
            }, smoothStep: true);
        };
        preview.BackColor = Color.Transparent;
        preview.AccessibleName = "Artwork preview";
        preview.Location = new Point(0, 19);
        preview.Height = 128;
        status.AutoSize = false;
        status.AutoEllipsis = true;
        status.ForeColor = Ui.Muted;
        status.Location = new Point(2, 152);
        status.Height = 20;
        Controls.AddRange(new Control[] { toggle, preview, status });
        Controls.AddRange(new Control[] { chooseImage, useDefault });
        if (canEdit)
        {
            chooseImage.Click += chooseAsync;
            useDefault.Click += delegate
            {
                cancelUpload();
                pendingImage = null;
                changed = true;
                source = "default";
                path = GenreArtwork.getKey(genreName);
                customId = null;
                refreshPreview();
            };
        }
        Resize += delegate { arrange(); };
        arrange();
    }

    private void arrange()
    {
        int previewWidth = Math.Max(1, ClientSize.Width);
        toggle.SetBounds(0, 0, previewWidth, 34);
        if (expanded)
        {
            toggle.Text = "Hide artwork";
        }
        else
        {
            toggle.Text = "Show artwork";
        }
        // While sliding closed the details stay visible and are cut off by the shrinking height.
        bool showDetails = expanded || animating;
        preview.Visible = showDetails;
        status.Visible = showDetails;
        chooseImage.Visible = canEdit && showDetails;
        useDefault.Visible = canEdit && showDetails;
        int previewHeight = Math.Max(56, (int)Math.Round(previewWidth * 9.0 / 16.0));
        preview.SetBounds(0, toggle.Bottom + 6, previewWidth, previewHeight);
        status.SetBounds(2, preview.Bottom + 5, Math.Max(1, previewWidth - 4), 20);
        int width = Math.Max(1, (previewWidth - 8) / 2);
        int buttonTop = status.Bottom + 4;
        chooseImage.SetBounds(0, buttonTop, width, 34);
        useDefault.SetBounds(width + 8, buttonTop, width, 34);
        if (!animating && Height != targetHeight())
        {
            Height = targetHeight();
        }
    }

    private int targetHeight()
    {
        if (!expanded)
        {
            return toggle.Bottom;
        }
        if (canEdit)
        {
            return chooseImage.Bottom + 8;
        }
        return status.Bottom + 5;
    }

    internal int addTo(Panel card, int y)
    {
        SetBounds(14, y, Math.Max(150, card.ClientSize.Width - 28), Height);
        Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        card.Controls.Add(this);
        return y + Height + 6;
    }

    // Keep the controls below the artwork together when the preview changes height.
    internal Panel createFooter(Panel card)
    {
        Panel content = new Panel
        {
            BackColor = Color.Transparent,
            Location = new Point(0, Bottom + 6),
            Width = card.ClientSize.Width,
            Height = 1,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        card.Controls.Add(content);
        SizeChanged += delegate { content.Top = Bottom + 6; };
        return content;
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
            path = GenreArtwork.getKey(genre);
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
            string key = GenreArtwork.getKey(genreName);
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
            byte[] bytes = await ArtworkImageService.prepareUploadAsync(dialog.FileName, cancellation.Token);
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
                image = await Task.Run(() => ArtworkImageService.decode(pending), cancellation.Token);
            }
            else
            {
                replacePreview(ArtworkImageService.loadDefault(genreName));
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

internal sealed class ArtworkPreviewSurface : Control
{
    private Bitmap? artwork;
    private Bitmap? cover;

    internal ArtworkPreviewSurface()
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
        rebuildCover();
    }

    protected override void OnSizeChanged(EventArgs args)
    {
        base.OnSizeChanged(args);
        rebuildCover();
    }

    private void rebuildCover()
    {
        cover?.Dispose();
        cover = null;
        if (artwork != null && Width > 4 && Height > 4)
        {
            cover = ArtworkPainting.createCover(artwork, new Size(Width - 2, Height - 2));
        }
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
        Rectangle frame = new Rectangle(1, 1, ClientSize.Width - 2, ClientSize.Height - 2);
        ArtworkPainting.drawRounded(graphics, cover, frame, 9, Ui.PaleBlue);
        using GraphicsPath outline = Ui.RoundedPath(frame, 9);
        using Pen border = new Pen(Ui.Border);
        graphics.DrawPath(border, outline);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            artwork?.Dispose();
            artwork = null;
            cover?.Dispose();
            cover = null;
        }
        base.Dispose(disposing);
    }
}
