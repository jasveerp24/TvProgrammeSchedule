using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using TvProgrammeSchedule.WinForms.Forms;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.WinForms.Artwork;

// A collapsible panel on the programme and series forms. It previews the artwork and lets an editor choose a custom
// image or go back to the default.
internal sealed class ArtworkEditor : Panel
{
    // Loads and saves the artwork images.
    private readonly ArtworkImageService imageService;

    // The preview picture.
    private readonly ArtworkPreviewSurface preview = new ArtworkPreviewSurface();

    // The line of text that says where the picture comes from.
    private readonly Label status = Ui.Label("", 8, false);

    // The button that opens the file picker.
    private readonly Button chooseImage = Ui.Button("Choose image", false);

    // The button that switches back to the default genre picture.
    private readonly Button useDefault = Ui.Button("Use default", false);

    // The button that shows or hides the preview.
    private readonly Button toggle = Ui.Button("Show artwork", false);

    // True while the preview is open.
    private bool expanded;

    // True while the panel is opening or closing.
    private bool animating;

    // Plays the open and close animation.
    private readonly UiMotion motion;

    // True when the signed-in user is allowed to change the artwork.
    private readonly bool canEdit;

    // Cancels the preview that is still loading when a newer one is needed.
    private CancellationTokenSource? previewCancellation;

    // Cancels the image that is still being read from disk when the user picks another.
    private CancellationTokenSource? uploadCancellation;

    // The artwork source: "tmdb", "default" or "custom". Null means none.
    private string? source;

    // The TMDB image path or the default image name.
    private string? path;

    // The ID of the custom image stored in the database.
    private int? customId;

    // The genre's name, used to pick the default picture.
    private string? genreName;

    // The image the user chose but has not saved yet.
    private byte[]? pendingImage;

    // True when the user changed the artwork.
    private bool changed;

    // True while a chosen image is being checked and resized.
    private bool preparing;
    
    // A counter that lets the editor ignore results from requests that are out of date.
    private int revision;

    // Creates the editor. When canEdit is false the buttons are disabled.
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

    // Places the toggle button, the preview and the buttons for the current width.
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

    // Returns the height the panel should have, open or closed.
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

    // Adds the editor to a card at the given height and returns the height used.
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

    // Shows the artwork of an existing record, or the default for a new one.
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

    // Changes the genre used for the default picture and refreshes the preview.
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

    // Returns true when the user changed the artwork.
    internal bool hasChange()
    {
        return changed;
    }

    // Returns true while a chosen image is still being prepared.
    internal bool isPreparing()
    {
        return preparing;
    }

    // Returns the image the user chose but has not saved yet, or null.
    internal byte[]? getPendingImage()
    {
        return pendingImage;
    }

    // Copies the artwork choice onto a programme before it is saved.
    internal void applyTo(Programme programme)
    {
        if (pendingImage == null)
        {
            programme.imageSource = source;
            programme.imagePath = path;
            programme.customImageId = customId;
        }
    }

    // Copies the artwork choice onto a series before it is saved.
    internal void applyTo(Series series)
    {
        if (pendingImage == null)
        {
            series.imageSource = source;
            series.imagePath = path;
            series.customImageId = customId;
        }
    }

    // Runs when the user clicks Choose image. Reads the file in the background, checks and resizes it, then shows it.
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

    // Cancels an image that is still being prepared and ignores its result.
    private void cancelUpload()
    {
        revision++;
        uploadCancellation?.Cancel();
        uploadCancellation = null;
        preparing = false;
        chooseImage.Enabled = canEdit;
    }

    // Updates the status text to match the current artwork source.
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

    // Loads the picture for the current artwork in the background and shows it. A newer request cancels an older one.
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

    // Swaps in a new preview picture and frees the old one.
    private void replacePreview(Bitmap image)
    {
        preview.setImage(image);
    }

    // Cancels any work still running and frees the resources when the panel is closed.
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

// The control that draws the artwork preview, cropped to fill its area.
internal sealed class ArtworkPreviewSurface : Control
{
    // The full artwork picture.
    private Bitmap? artwork;
    // The picture cropped and scaled to the control's current size.
    private Bitmap? cover;

    // Creates the control with flicker-free painting.
    internal ArtworkPreviewSurface()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor, true);
    }

    // Shows a new picture and frees the old one.
    internal void setImage(Bitmap image)
    {
        Bitmap? previous = artwork;
        artwork = image;
        previous?.Dispose();
        rebuildCover();
    }

    // Rebuilds the cropped picture when the control is resized.
    protected override void OnSizeChanged(EventArgs args)
    {
        base.OnSizeChanged(args);
        rebuildCover();
    }

    // Frees the old cropped picture and builds a new one for the current size.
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

    // Draws the cropped picture with rounded corners.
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

    // Frees the pictures when the control is closed.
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
