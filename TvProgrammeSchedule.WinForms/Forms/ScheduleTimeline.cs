using System.Drawing.Drawing2D;
using TvProgrammeSchedule.WinForms.Artwork;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.WinForms.Forms;

// The schedule for one day: a row for each channel, an hour scale, a card for each broadcast and a red line at the
// current time.
internal sealed class ScheduleTimeline : Panel
{
    // The width of the channel name column, in pixels.
    internal const int channelColumnWidth = 154;

    // The width of the area the cards start after. It is zero because the channel names are drawn in a separate
    // column.
    private const int channelWidth = 0;

    // The height of the hour scale at the top, in pixels.
    internal const int headerHeight = 49;

    // The height of each channel row, in pixels.
    internal const int rowHeight = 58;

    // The width of one hour on the scale, in pixels.
    private const int hourWidth = 120;

    // The day shown.
    private readonly DateTime day;

    // The first hour shown on the scale.
    private readonly int firstHour;

    // The last hour shown on the scale.
    private readonly int lastHour;

    // The channels, one row each.
    private readonly List<Channel> channels;

    // The broadcast cards.
    private readonly List<ScheduleBroadcastCard> cards = new();

    // The tooltip that shows details when the mouse rests on a card.
    private readonly ToolTip hints = PreferencesService.createToolTip();

    // Ticks every second to move the current-time line.
    private readonly System.Windows.Forms.Timer clock = new() { Interval = 1000 };

    // True when there are no channels or no broadcasts to show.
    private readonly bool isEmpty;

    // The horizontal position of the badge, or -1 when it is not shown.
    private int markerX = -1;

    // The horizontal position of the current time, or -1 when it is not on this day.
    private int currentX = -1;

    // The time text shown in the badge.
    private string markerText = string.Empty;

    // The ID of the selected broadcast.
    private int selectedId;

    // True while the clock may move the line.
    private bool clockEnabled = true;

    // True once the control has been disposed.
    private bool disposed;

    public event EventHandler? liveTimeChanged;
    // The day this timeline shows.
    internal DateTime displayedDay => day;
    
    // The horizontal position of the current time line, or -1 when it is not shown.
    internal int currentTimePosition => currentX;

    // Creates the timeline for a day and builds a card for each broadcast.
    public ScheduleTimeline(DateTime day, int firstHour, int lastHour, List<Channel> channels,
        List<Schedule> entries, Action<Schedule, Programme, Channel> select, ArtworkImageService imageService)
    {
        this.day = day.Date;
        this.firstHour = firstHour;
        this.lastHour = lastHour;
        this.channels = channels;
        isEmpty = entries.Count == 0;
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Color.White;
        int width = channelWidth + (lastHour - firstHour + 1) * hourWidth;
        int height = headerHeight + Math.Max(1, channels.Count) * rowHeight;
        if (isEmpty) height = Math.Max(height, 136);
        Size = new Size(width, height);
        AccessibleName = "Broadcast timeline";
        SuspendLayout();
        for (int index = 0; index < channels.Count; index++)
        {
            Channel channel = channels[index];
            foreach (Schedule entry in entries.Where(item => item.ChannelId == channel.ChannelId).OrderBy(item => item.StartsAt))
            {
                if (entry.Programme == null) continue;
                double startMinutes = Math.Max(0, (entry.StartsAt - this.day).TotalMinutes);
                double endMinutes = (entry.EndsAt - this.day).TotalMinutes;
                int left = channelWidth + (int)((startMinutes - firstHour * 60) * 2);
                int durationWidth = Math.Max(1, (int)((endMinutes - startMinutes) * 2));
                int cardWidth = Math.Max(1, durationWidth - Math.Min(4, durationWidth / 3));
                ScheduleBroadcastCard card = new ScheduleBroadcastCard(entry, index, imageService)
                {
                    Location = new Point(left, headerHeight + index * rowHeight + 7),
                    Size = new Size(cardWidth, 44)
                };
                card.Click += delegate { select(entry, entry.Programme!, channel); };
                hints.SetToolTip(card, entry.Programme.Title + "\n" + PreferencesService.formatDateTime(entry.StartsAt) +
                    " – " + PreferencesService.formatDateTime(entry.EndsAt));
                cards.Add(card);
                Controls.Add(card);
            }
        }
        ResumeLayout(false);
        clock.Tick += delegate { updateClock(DateTime.Now); };
        updateClock(DateTime.Now);
    }

    // Loads the pictures of the cards that are on screen.
    internal void loadVisibleArtwork(Rectangle visible)
    {
        foreach (ScheduleBroadcastCard card in cards)
        {
            if (visible.IntersectsWith(card.Bounds)) card.loadArtwork();
            else card.releaseArtwork();
        }
    }

    // Returns the background colour of a channel row. Rows alternate.
    internal static Color rowColour(int index)
    {
        if (SystemInformation.HighContrast) return SystemColors.Window;
        if (index % 2 == 0) return ColorTranslator.FromHtml("#F5F9FF");
        return ColorTranslator.FromHtml("#F0FAFB");
    }

    // Returns the accent colour of a channel row. Rows alternate.
    internal static Color accentColour(int index)
    {
        if (index % 2 == 0) return Ui.Blue;
        return ColorTranslator.FromHtml("#087F95");
    }

    // Selects the broadcast with this ID and redraws the cards.
    internal void selectEntry(int id)
    {
        if (selectedId == id) return;
        selectedId = id;
        foreach (ScheduleBroadcastCard card in cards) card.setSelected(card.entry.ScheduleId == id);
    }

    // Switches the moving current-time line on or off.
    internal void setClockEnabled(bool enabled)
    {
        if (disposed) return;
        clockEnabled = enabled;
        if (!enabled) clock.Stop();
        else if (Visible && IsHandleCreated) clock.Start();
        updateClock(DateTime.Now);
    }

    // Starts or stops the clock when the timeline is shown or hidden.
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (disposed) return;
        if (Visible && IsHandleCreated && clockEnabled)
        {
            updateClock(DateTime.Now);
            clock.Start();
        }
        else clock.Stop();
    }

    // Starts the clock when the control gets its window.
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (disposed) return;
        if (Visible && clockEnabled)
        {
            updateClock(DateTime.Now);
            clock.Start();
        }
    }

    // Stops the clock when the window is destroyed.
    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (!disposed) clock.Stop();
        base.OnHandleDestroyed(e);
    }

    // Moves the current-time line and live highlights to the given time.
    private void updateClock(DateTime now)
    {
        bool today = clockEnabled && day == now.Date;
        int nextX = -1;
        string nextText = string.Empty;
        if (today && now.TimeOfDay.TotalHours >= firstHour && now.TimeOfDay.TotalHours < lastHour + 1)
        {
            nextX = channelWidth + (int)(now.TimeOfDay.TotalMinutes * 2 - firstHour * hourWidth);
            nextText = PreferencesService.formatTime(now);
        }
        currentX = nextX;
        if (!PreferencesService.account.showCurrentTimeMarker) nextX = -1;
        if (markerX != nextX || markerText != nextText)
        {
            invalidateMarker(markerX);
            markerX = nextX;
            markerText = nextText;
            invalidateMarker(markerX);
        }
        foreach (ScheduleBroadcastCard card in cards)
        {
            bool live = today && card.entry.StartsAt <= now && now < card.entry.EndsAt;
            card.setLive(live && PreferencesService.account.highlightLiveBroadcasts);
            int localMarker = -1;
            if (markerX >= card.Left && markerX < card.Right) localMarker = markerX - card.Left;
            card.setMarker(localMarker);
        }
        liveTimeChanged?.Invoke(this, EventArgs.Empty);
    }

    // Redraws the area around the time badge, including its soft edges.
    private void invalidateMarker(int x)
    {
        if (x < 0) return;
        // Include the entire badge and its anti-aliased edge when it moves.
        int left = Math.Max(channelWidth, x - 82);
        int right = Math.Min(Width, x + 82);
        if (right > left) Invalidate(new Rectangle(left, 0, right - left, Height));
    }

    // Draws the row backgrounds, the hour lines and the current-time line.
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics graphics = e.Graphics;
        Color headerColour = ColorTranslator.FromHtml("#E8F0FA");
        if (SystemInformation.HighContrast) headerColour = SystemColors.Window;
        using SolidBrush headerBrush = new(headerColour);
        graphics.FillRectangle(headerBrush, 0, 0, Width, headerHeight);
        using Pen divider = new(Ui.Border);
        Color textColour = Ui.Ink;
        if (SystemInformation.HighContrast) textColour = SystemColors.WindowText;
        for (int index = 0; index < channels.Count; index++)
        {
            int top = headerHeight + index * rowHeight;
            using SolidBrush rowBrush = new(rowColour(index));
            graphics.FillRectangle(rowBrush, 0, top, Width, rowHeight);
            graphics.DrawLine(divider, 0, top + rowHeight - 1, Width, top + rowHeight - 1);
        }
        using Pen guide = new(Ui.Border) { DashStyle = DashStyle.Dot };
        for (int hour = firstHour; hour <= lastHour; hour++)
        {
            int x = channelWidth + (hour - firstHour) * hourWidth;
            graphics.DrawLine(guide, x, headerHeight, x, Height);
            TextRenderer.DrawText(graphics, PreferencesService.formatTime(day.AddHours(hour)), Ui.SharedFont("Segoe UI", 9),
                new Rectangle(x + 5, 0, hourWidth - 10, 26), textColour, TextFormatFlags.VerticalCenter);
        }
        if (isEmpty) drawEmpty(graphics);
        if (markerX >= 0) drawMarker(graphics);
    }

    // Draws a channel's name and number in its row.
    internal static void drawChannel(Graphics graphics, Channel channel, int index, int top, Color textColour)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle badge = new(10, top + 15, 34, 28);
        Color badgeColour = accentColour(index);
        Color badgeText = Color.White;
        if (SystemInformation.HighContrast)
        {
            badgeColour = SystemColors.Highlight;
            badgeText = SystemColors.HighlightText;
        }
        using GraphicsPath path = Ui.RoundedPath(badge, 7);
        using SolidBrush brush = new(badgeColour);
        graphics.FillPath(brush, path);
        TextRenderer.DrawText(graphics, channel.ChannelNum.ToString(), Ui.SharedFont("Segoe UI", 9, FontStyle.Bold), badge, badgeText,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        TextRenderer.DrawText(graphics, channel.Name, Ui.SharedFont("Segoe UI", 9, FontStyle.Bold),
            new Rectangle(52, top + 5, channelColumnWidth - 61, rowHeight - 10), textColour,
            TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    // Draws the "no broadcasts" message.
    private void drawEmpty(Graphics graphics)
    {
        Rectangle area = new(channelWidth + 12, headerHeight + 10, 340, 66);
        using GraphicsPath path = Ui.RoundedPath(area, 8);
        using SolidBrush brush = new(BackColor);
        graphics.FillPath(brush, path);
        using Pen edge = new(Ui.Border);
        graphics.DrawPath(edge, path);
        Image? icon = Ui.SmallIcon("calendar-days", "blue", 25);
        if (icon != null) graphics.DrawImage(icon, area.X + 13, area.Y + 20, 25, 25);
        TextRenderer.DrawText(graphics, "No scheduled broadcasts", Ui.SharedFont("Segoe UI", 11, FontStyle.Bold),
            new Point(area.X + 50, area.Y + 10), Ui.Ink);
        TextRenderer.DrawText(graphics, "Change the selected date or filters.", Ui.SharedFont("Segoe UI", 9),
            new Point(area.X + 50, area.Y + 35), Ui.Muted);
    }

    // Draws the red current-time line and its badge.
    private void drawMarker(Graphics graphics)
    {
        Color markerColour = Ui.currentTimeRed;
        if (SystemInformation.HighContrast) markerColour = SystemColors.Highlight;
        GraphicsState state = graphics.Save();
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        using Pen line = new(markerColour, 2);
        graphics.DrawLine(line, markerX, 38, markerX, Height);
        int badgeWidth = 48;
        if (PreferencesService.account.timeFormat == "12") badgeWidth = 76;
        int left = Math.Clamp(markerX - badgeWidth / 2, channelWidth, Width - badgeWidth);
        Rectangle badge = new(left, 26, badgeWidth, 20);
        using GraphicsPath path = Ui.RoundedPath(badge, 10);
        Color badgeColour = Ui.Red;
        Color badgeInk = Color.White;
        if (SystemInformation.HighContrast)
        {
            badgeColour = SystemColors.Highlight;
            badgeInk = SystemColors.HighlightText;
        }
        using SolidBrush brush = new(badgeColour);
        graphics.FillPath(brush, path);
        graphics.Restore(state);
        TextRenderer.DrawText(graphics, markerText, Ui.SharedFont("Segoe UI", 8, FontStyle.Bold), badge, badgeInk,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    // Stops the clock and frees the resources when the control is closed.
    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            clock.Stop();
            clock.Dispose();
            hints.Dispose();
        }
        base.Dispose(disposing);
    }
}
