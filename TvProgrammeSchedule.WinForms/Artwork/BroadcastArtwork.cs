using System.Drawing.Drawing2D;
using TvProgrammeSchedule.WinForms.Forms;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.WinForms.Artwork;

// Each owner has its own small rendered cover. Obsolete requests cannot repaint it.
internal sealed class BroadcastArtwork : IDisposable
{
    private static readonly SemaphoreSlim loadGate = new(4, 4);
    private readonly Control owner;
    private readonly ArtworkImageService service;
    private CancellationTokenSource? pending;
    private Bitmap? cover;
    private (string? source, string? path, int? customId, string? genre, Size size)? current;
    private bool disposed;

    internal BroadcastArtwork(Control owner, ArtworkImageService service)
    {
        this.owner = owner;
        this.service = service;
        owner.Disposed += delegate { Dispose(); };
    }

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

    internal bool draw(Graphics graphics, Rectangle bounds, int radius, Color background)
    {
        if (cover == null || SystemInformation.HighContrast) return false;
        ArtworkPainting.drawRounded(graphics, cover, bounds, radius, background);
        return true;
    }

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

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        clear();
    }
}

internal sealed class BroadcastArtworkSurface : Control
{
    private readonly BroadcastArtwork artwork;
    private Programme? programme;
    private readonly string iconName;
    private readonly string iconColour;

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

    internal void setProgramme(Programme? value)
    {
        programme = value;
        refreshArtwork();
    }

    private void refreshArtwork()
    {
        if (artwork == null) return;
        if (IsHandleCreated && Visible) artwork.load(programme, new Size(Width - 2, Height - 2));
        else artwork.clear();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        refreshArtwork();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        refreshArtwork();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (artwork != null) refreshArtwork();
    }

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
