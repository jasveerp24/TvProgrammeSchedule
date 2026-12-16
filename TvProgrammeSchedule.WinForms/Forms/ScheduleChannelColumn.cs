using System.Drawing.Drawing2D;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.WinForms.Forms;

// The channel column has its own viewport; only vertical scrolling is shared.
internal sealed class ScheduleChannelColumn : Control
{
    // The timeline that this column scrolls together with.
    private readonly ScrollableControl timeline;

    // The channels shown in the column.
    private List<Channel> channels = new();

    // Creates the column next to a timeline.
    public ScheduleChannelColumn(ScrollableControl timeline)
    {
        this.timeline = timeline;
        Dock = DockStyle.Left;
        Width = ScheduleTimeline.channelColumnWidth;
        BackColor = Color.White;
        DoubleBuffered = true;
        ResizeRedraw = true;
        AccessibleName = "Channel column";
        timeline.Scroll += refresh;
        timeline.SizeChanged += refresh;
        timeline.Layout += refreshLayout;
    }

    // Sets the channels shown in the column and redraws it.
    public void setChannels(List<Channel> values)
    {
        channels = values.ToList();
        AccessibleDescription = string.Join(", ", channels.Select(channel => channel.ChannelNum + " " + channel.Name));
        Invalidate();
    }

    // Redraws the column.
    private void refresh(object? sender, EventArgs e) { Invalidate(); }
    
    // Redraws the column after the layout changed.
    private void refreshLayout(object? sender, LayoutEventArgs e) { Invalidate(); }

    // Draws the channel names and numbers, lined up with the timeline's rows.
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        int offset = timeline.AutoScrollPosition.Y;
        Color text = Ui.Ink;
        Color header = ColorTranslator.FromHtml("#E8F0FA");
        if (SystemInformation.HighContrast) { text = SystemColors.WindowText; header = SystemColors.Window; }
        using SolidBrush headerBrush = new(header);
        graphics.FillRectangle(headerBrush, 0, offset, Width, ScheduleTimeline.headerHeight);
        TextRenderer.DrawText(graphics, "Channel", Ui.SharedFont("Segoe UI", 9, FontStyle.Bold),
            new Rectangle(12, offset, Width - 20, ScheduleTimeline.headerHeight), text, TextFormatFlags.VerticalCenter);
        using Pen edge = new(Ui.Border);
        for (int index = 0; index < channels.Count; index++)
        {
            int top = offset + ScheduleTimeline.headerHeight + index * ScheduleTimeline.rowHeight;
            if (top + ScheduleTimeline.rowHeight < 0 || top > Height) continue;
            using SolidBrush fill = new(ScheduleTimeline.rowColour(index));
            graphics.FillRectangle(fill, 0, top, Width, ScheduleTimeline.rowHeight);
            ScheduleTimeline.drawChannel(graphics, channels[index], index, top, text);
            graphics.DrawLine(edge, 0, top + ScheduleTimeline.rowHeight - 1, Width, top + ScheduleTimeline.rowHeight - 1);
        }
        graphics.DrawLine(edge, Width - 1, 0, Width - 1, Height);
    }

    // Scrolls the timeline when the mouse wheel is used over the column.
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        int vertical = Math.Max(0, -timeline.AutoScrollPosition.Y - e.Delta / 3);
        timeline.AutoScrollPosition = new Point(-timeline.AutoScrollPosition.X, vertical);
        Invalidate();
    }

    // Stops listening to the timeline when the control is closed.
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timeline.Scroll -= refresh;
            timeline.SizeChanged -= refresh;
            timeline.Layout -= refreshLayout;
        }
        base.Dispose(disposing);
    }
}
