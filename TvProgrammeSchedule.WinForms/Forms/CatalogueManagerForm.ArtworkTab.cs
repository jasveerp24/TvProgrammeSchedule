using TvProgrammeSchedule.WinForms.Artwork;

namespace TvProgrammeSchedule.WinForms.Forms;

// The Artwork tab of the Catalogue Manager: refresh missing artwork, manage the local image cache and browse the
// default genre pictures.
public sealed partial class CatalogueManagerForm
{
    // The button that empties the local image cache.
    private readonly Button clearCacheButton = Ui.Button("Clear local cache", false);

    // The preview of the selected genre's default picture.
    private readonly ArtworkPreviewSurface defaultPreview = new ArtworkPreviewSurface { BackColor = Color.White };

    // The drop-down that chooses which genre's default picture to preview.
    private readonly ComboBox defaultGenre = Ui.Combo();

    // The height of the area that holds the cache card and the default pictures card.
    private int artworkWorkspaceHeight = 270;

    // The card that shows the cache size and the Clear button.
    private Panel? cacheCard;

    // The label that shows how many images the cache holds and how big it is.
    private Label? cacheUsage;
    
    // A counter that lets the form ignore results of out-of-date cache size requests.
    private int cacheUsageVersion;

    // Builds the Artwork tab.
    private Control buildArtworkTab()
    {
        TableLayoutPanel rows = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3,
            Margin = Padding.Empty, BackColor = Ui.Background
        };
        rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 90));
        rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 90));
        rows.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        refreshArtworkButton.Text = "Refresh";
        refreshArtworkButton.Size = new Size(124, 34);
        applyButtonIcon(refreshArtworkButton, "refresh-cw", "blue");
        refreshArtworkButton.Click += async delegate { await refreshMissingArtworkAsync(); };
        rows.Controls.Add(createMaintenanceCard("Refresh missing artwork", "Retrieve missing TMDB images and series genres. Existing artwork and schedules are preserved.", "refresh-cw", refreshArtworkButton), 0, 0);
        clearCacheButton.Text = "Clear cache";
        clearCacheButton.Size = new Size(124, 34);
        applyButtonIcon(clearCacheButton, "hard-drive", "blue");
        clearCacheButton.Click += async delegate { await clearCacheAsync(); };
        cacheCard = createMaintenanceCard("Local image cache", "Calculating local cache usage…", "hard-drive", clearCacheButton);
        cacheUsage = cacheCard.Controls.OfType<Label>().Last();
        cacheCard.VisibleChanged += async delegate
        {
            if (cacheCard.Visible) await refreshCacheUsageAsync();
        };
        rows.Controls.Add(cacheCard, 0, 1);

        Button browse = Ui.Button("Browse", false);
        browse.Size = new Size(124, 34);
        applyButtonIcon(browse, "images", "blue");
        Panel gallery = createMaintenanceCard("Default genre artwork", "Review the 29 bundled fallback images.", "images", browse);
        defaultGenre.Items.AddRange(new object[] { "General", "Action", "Adventure", "Action & Adventure", "Animation",
            "Comedy", "Crime", "Documentary", "Drama", "Family", "Fantasy", "History", "Horror", "Kids", "Music",
            "Mystery", "News", "Reality", "Romance", "Science Fiction", "Sci-Fi & Fantasy", "Soap", "Sports", "Talk",
            "Thriller", "TV Movie", "War", "War & Politics", "Western" });
        defaultGenre.SetBounds(16, 88, 248, 30);
        Panel genreField = new InputShell(defaultGenre);
        genreField.SetBounds(16, 88, 248, genreField.Height);
        defaultPreview.SetBounds(16, 132, 272, 153);
        Panel previewArea = new Panel { BackColor = Color.White, Location = new Point(0, 0) };
        // The expanded area is laid out below the card's normal heading.
        genreField.Location = new Point(16, 6);
        defaultPreview.Location = new Point(16, 50);
        previewArea.Controls.AddRange(new Control[] { genreField, defaultPreview });
        previewArea.SetBounds(0, 76, 304, 215);
        previewArea.Visible = false;
        gallery.Controls.Add(previewArea);
        bool expanded = false;
        browse.Click += delegate
        {
            expanded = !expanded;
            previewArea.Visible = expanded;
            if (expanded)
            {
                browse.Text = "Hide";
                artworkWorkspaceHeight = 486;
                defaultPreview.setImage(ArtworkImageService.loadDefault(defaultGenre.SelectedItem as string));
            }
            else
            {
                browse.Text = "Browse";
                artworkWorkspaceHeight = 270;
            }
            arrangeActiveTab?.Invoke();
        };
        defaultGenre.SelectedIndexChanged += delegate
        {
            if (!expanded) return;
            defaultPreview.setImage(ArtworkImageService.loadDefault(defaultGenre.SelectedItem as string));
        };
        defaultGenre.SelectedIndex = 0;
        rows.Controls.Add(gallery, 0, 2);
        return rows;
    }

    // Builds a card with a heading, a description and one action button.
    private static Panel createMaintenanceCard(string heading, string description, string icon, Button action)
    {
        Panel card = Ui.Card();
        card.Dock = DockStyle.Fill;
        card.Margin = new Padding(0, 0, 0, 8);
        PictureBox tile = createCatalogueTile(icon, 34, 20);
        tile.Location = new Point(14, 14);
        Label title = Ui.Label(heading, 11, true);
        title.Location = new Point(60, 12);
        Label detail = Ui.Label(description, 9, false);
        detail.ForeColor = Ui.Muted;
        detail.AutoSize = false;
        detail.Location = new Point(60, 36);
        card.Controls.AddRange(new Control[] { tile, title, detail, action });
        void arrange()
        {
            action.Location = new Point(Math.Max(60, card.ClientSize.Width - action.Width - 14), 23);
            detail.Size = new Size(Math.Max(1, action.Left - 72), 42);
        }
        card.Resize += delegate { arrange(); };
        arrange();
        return card;
    }

    // Reads the size of the image cache in the background and shows it.
    private async Task refreshCacheUsageAsync()
    {
        int version = ++cacheUsageVersion;
        try
        {
            var usage = await Task.Run(ArtworkImageService.getCacheUsage);
            if (!IsDisposed && cacheUsage != null && !cacheUsage.IsDisposed && version == cacheUsageVersion)
            {
                cacheUsage.Text = $"{usage.count} cached images · {usage.bytes / (1024d * 1024d):0.0} MiB / 128 MiB target. Database records are not affected.";
            }
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
        {
            if (!IsDisposed && cacheUsage != null && !cacheUsage.IsDisposed && version == cacheUsageVersion)
            {
                cacheUsage.Text = "Cache usage unavailable. Catalogue records are not affected.";
            }
        }
    }

    // Asks the user to confirm, then deletes every file in the image cache.
    private async Task clearCacheAsync()
    {
        if (isBusy || !TvProgrammeSchedulingSystem.Services.Permissions.CanManageUsers(session)) return;
        if (!Feedback.Confirm(this, "Clear local image cache?", "Downloaded TMDB images will be removed from this computer. Images may be downloaded again when you browse the catalogue.", "Clear cache", true)) return;
        await runOperationAsync("Clearing local image cache...", async (token, progress) =>
        {
            int removed = await Task.Run(() => ArtworkImageService.clearLocalCache(token), token);
            resultBox.Text = $"Removed {removed} cached image files. Images currently in use or downloaded later may remain.";
        });
        await refreshCacheUsageAsync();
    }
}
