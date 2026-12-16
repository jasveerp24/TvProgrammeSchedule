using System.Drawing.Drawing2D;
using TvProgrammeSchedule.WinForms.Forms;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.WinForms.Artwork;

// Each owner has its own small rendered cover. Obsolete requests cannot repaint it.
internal sealed class BroadcastArtwork : IDisposable
{
    // Limiting concurrent loads with SemaphoreSlim is adapted.
    // Adapted to allow at most 4 broadcast pictures to load at the same time.
    private static readonly SemaphoreSlim loadGate = new(4, 4);

    // The control the picture is drawn on.
    private readonly Control owner;

    // Loads the artwork images.
    private readonly ArtworkImageService service;

    // Cancels the load that is still running when a newer one starts.
    private CancellationTokenSource? pending;

    // The cover picture, already scaled for the control.
    private Bitmap? cover;
    private (string? source, string? path, int? customId, string? genre, Size size)? current;

    // True once the object has been disposed, so late results are ignored.
    private bool disposed;

    // Creates the helper for a control.
    internal BroadcastArtwork(Control owner, ArtworkImageService service)
    {
        this.owner = owner;
        this.service = service;
        owner.Disposed += delegate { Dispose(); };
    }

    // Starts loading the artwork for a programme in the background. A newer request replaces an older one.
    internal async void load(Programme? programme, Size size)
    {
        if (disposed || owner.IsDisposed || owner.Disposing) return;
        if (programme == null || size.Width < 2 || size.Height < 2 || SystemInformation.HighContrast)
        {
            clear();
            return;
        }
        var key = (source: programme.imageSource, path: programme.imagePath, customId: programme.customImageId, genre: programme.Genre?.Name, size: size);
        if (current == key) return;
        clear();
        current = key;
        CancellationTokenSource request = new();
        pending = request;
        CancellationToken token = request.Token;
        Bitmap? next = null;
        try
        {
            await loadGate.WaitAsync(token);
            try
            {
                using Bitmap source = await service.loadAsync(key.source, key.path, key.customId, key.genre, token);
                token.ThrowIfCancellationRequested();
                next = ArtworkPainting.createCover(source, size);
            }
            finally
            {
                loadGate.Release();
            }
            if (!disposed && !owner.IsDisposed && ReferenceEquals(pending, request) && !token.IsCancellationRequested)
            {
                cover = next;
                next = null;
                owner.Invalidate();
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error)
        {
            System.Diagnostics.Debug.WriteLine("Broadcast artwork unavailable: " + error.GetType().Name);
        }
        finally
        {
            next?.Dispose();
            if (ReferenceEquals(pending, request)) pending = null;
            request.Dispose();
        }
    }

    // Draws the cover with rounded corners. Returns false when there is nothing to draw.
    internal bool draw(Graphics graphics, Rectangle bounds, int radius, Color background)
    {
        if (cover == null || SystemInformation.HighContrast) return false;
        ArtworkPainting.drawRounded(graphics, cover, bounds, radius, background);
        return true;
    }

    // Cancels any load that is running and clears the picture.
    internal void clear()
    {
        if (pending == null && current == null && cover == null) return;
        pending?.Cancel();
        pending = null;
        current = null;
        cover?.Dispose();
        cover = null;
        if (!disposed && !owner.IsDisposed) owner.Invalidate();
    }

    // Cancels any load that is running and frees the picture.
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        clear();
    }
}

// A control that shows the artwork of one programme, or an icon when there is none.
internal sealed class BroadcastArtworkSurface : Control
{
    // Loads and keeps the picture.
    private readonly BroadcastArtwork artwork;

    // The programme whose artwork is shown.
    private Programme? programme;

    // The name of the icon shown when there is no picture.
    private readonly string iconName;
    
    // The colour of that icon.
    private readonly string iconColour;

    // Creates the control with the fallback icon.
    internal BroadcastArtworkSurface(ArtworkImageService service, string iconName, string iconColour)
    {
        this.iconName = iconName;
        this.iconColour = iconColour;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        artwork = new BroadcastArtwork(this, service);
        TabStop = false;
        AccessibleName = "Broadcast artwork";
    }

    // Sets the programme whose artwork is shown and reloads it.
    internal void setProgramme(Programme? value)
    {
        programme = value;
        refreshArtwork();
    }

    // Loads the picture when the control is ready to show it.
    private void refreshArtwork()
    {
        if (artwork == null) return;
        if (IsHandleCreated && Visible) artwork.load(programme, new Size(Width - 2, Height - 2));
        else artwork.clear();
    }

    // Loads the picture when the control gets its window handle.
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        refreshArtwork();
    }

    // Loads the picture when the control becomes visible.
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        refreshArtwork();
    }

    // Loads the picture again at the new size.
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (artwork != null) refreshArtwork();
    }

    // Draws the picture, or the fallback icon when there is none.
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Width < 4 || Height < 4) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle frame = new(1, 1, Width - 2, Height - 2);
        if (!artwork.draw(e.Graphics, frame, 8, Ui.PaleBlue))
        {
            ArtworkPainting.drawRounded(e.Graphics, null, frame, 8, Ui.PaleBlue);
            int size = Math.Min(32, Math.Min(Width, Height) - 8);
            if (size > 0)
            {
                Image? icon = Ui.SmallIcon(iconName, iconColour, size);
                if (icon != null) e.Graphics.DrawImage(icon, (Width - size) / 2, (Height - size) / 2, size, size);
            }
        }
    }
}
