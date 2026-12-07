using System.Drawing.Drawing2D;
using TvProgrammeSchedule.WinForms.Artwork;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.WinForms.Forms;

internal sealed class ScheduleTimeline : Panel
{
    internal const int channelColumnWidth = 154;
    private const int channelWidth = 0;
    internal const int headerHeight = 49;
    internal const int rowHeight = 58;
    private const int hourWidth = 120;
    private readonly DateTime day;
    private readonly int firstHour;
    private readonly int lastHour;
    private readonly List<Channel> channels;
    private readonly List<ScheduleBroadcastCard> cards = new();
    private readonly ToolTip hints = PreferencesService.createToolTip();
    private readonly System.Windows.Forms.Timer clock = new() { Interval = 1000 };
    private readonly bool isEmpty;
    private int markerX = -1;
    private int currentX = -1;
    private string markerText = string.Empty;
    private int selectedId;
    private bool clockEnabled = true;
    private bool disposed;

    public event EventHandler? liveTimeChanged;
    internal DateTime displayedDay => day;
    internal int currentTimePosition => currentX;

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

    internal void loadVisibleArtwork(Rectangle visible)
    {
        foreach (ScheduleBroadcastCard card in cards)
        {
            if (visible.IntersectsWith(card.Bounds)) card.loadArtwork();
            else card.releaseArtwork();
        }
    }

    internal static Color rowColour(int index)
    {
        if (SystemInformation.HighContrast) return SystemColors.Window;
        if (index % 2 == 0) return ColorTranslator.FromHtml("#F5F9FF");
        return ColorTranslator.FromHtml("#F0FAFB");
    }

    internal static Color accentColour(int index)
    {
        if (index % 2 == 0) return Ui.Blue;
        return ColorTranslator.FromHtml("#087F95");
    }

    internal void selectEntry(int id)
    {
        if (selectedId == id) return;
        selectedId = id;
        foreach (ScheduleBroadcastCard card in cards) card.setSelected(card.entry.ScheduleId == id);
    }

    internal void setClockEnabled(bool enabled)
    {
        if (disposed) return;
        clockEnabled = enabled;
        if (!enabled) clock.Stop();
        else if (Visible && IsHandleCreated) clock.Start();
        updateClock(DateTime.Now);
    }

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

    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (!disposed) clock.Stop();
        base.OnHandleDestroyed(e);
    }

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

    private void invalidateMarker(int x)
    {
        if (x < 0) return;
        // Include the entire badge and its anti-aliased edge when it moves.
        int left = Math.Max(channelWidth, x - 82);
        int right = Math.Min(Width, x + 82);
        if (right > left) Invalidate(new Rectangle(left, 0, right - left, Height));
    }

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
