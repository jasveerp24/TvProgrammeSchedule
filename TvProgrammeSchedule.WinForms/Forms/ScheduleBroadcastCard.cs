using System.Drawing.Drawing2D;
using TvProgrammeSchedule.WinForms.Artwork;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.WinForms.Forms;

// A card on the schedule timeline that shows one broadcast. It changes colour when live, hovered or selected.
internal sealed class ScheduleBroadcastCard : Button
{
    // The broadcast this card shows.
    internal readonly Schedule entry;

    // The row (channel) the card is on.
    private readonly int rowIndex;

    // Runs the colour change animation.
    private readonly UiMotion motion;

    // The card's current background colour.
    private Color fill;

    // True while the broadcast is on air now.
    private bool live;

    // True while the card is the selected broadcast.
    private bool selected;

    // True while the mouse is over the card.
    private bool hovered;

    // True while the mouse button is held down on the card.
    private bool pressed;

    // The number of the colour marker on the card, or -1 for none.
    private int marker = -1;
    
    // Loads and draws the programme's picture.
    private readonly BroadcastArtwork artwork;

    // Creates the card for a broadcast on a channel row.
    public ScheduleBroadcastCard(Schedule entry, int rowIndex, ArtworkImageService imageService)
    {
        this.entry = entry;
        artwork = new BroadcastArtwork(this, imageService);
        this.rowIndex = rowIndex;
        Text = entry.Programme!.Title;
        AccessibleName = PreferencesService.formatTime(entry.StartsAt) + " " + Text;
        AccessibleDescription = PreferencesService.formatDateTime(entry.StartsAt) + " to " + PreferencesService.formatDateTime(entry.EndsAt);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = ScheduleTimeline.rowColour(rowIndex);
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        ResizeRedraw = true;
        fill = targetColour();
        motion = new UiMotion(this);
    }

    // Loads the programme's picture when the card is big enough to show it.
    internal void loadArtwork()
    {
        if (Width >= 160 && Height >= 42) artwork.load(entry.Programme, new Size(56, Height - 10));
    }

    // Frees the picture so it does not use memory while the card is off screen.
    internal void releaseArtwork()
    {
        artwork.clear();
    }

    // Marks the card as live or not and animates the colour change.
    internal void setLive(bool value)
    {
        if (live == value) return;
        live = value;
        animateColour();
    }

    // Marks the card as selected or not and animates the colour change.
    internal void setSelected(bool value)
    {
        if (selected == value) return;
        selected = value;
        Invalidate();
    }

    // Sets the colour marker number and redraws the card.
    internal void setMarker(int value)
    {
        if (marker == value) return;
        marker = value;
        Invalidate();
    }

    // Returns the colour the card should have now: live, hovered, selected or normal. High-contrast mode uses system
    // colours.
    private Color targetColour()
    {
        if (SystemInformation.HighContrast)
        {
            if (live || hovered || pressed) return SystemColors.Highlight;
            return SystemColors.Window;
        }
        Color colour;
        if (live) colour = ScheduleTimeline.accentColour(rowIndex);
        else if (rowIndex % 2 == 0) colour = ColorTranslator.FromHtml("#D6E8FC");
        else colour = ColorTranslator.FromHtml("#CDEFF3");
        if (pressed) return UiMotion.blend(colour, Ui.Navy, 0.18f);
        if (hovered) return UiMotion.blend(colour, ScheduleTimeline.accentColour(rowIndex), 0.22f);
        return colour;
    }

    // Fades the card from its current colour to its target colour.
    private void animateColour()
    {
        Color initial = fill;
        Color target = targetColour();
        motion.start(280, fraction =>
        {
            fill = UiMotion.blend(initial, target, fraction);
            Invalidate();
        }, true);
    }

    // Marks the card as hovered.
    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        hovered = true;
        animateColour();
    }

    // Marks the card as not hovered.
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hovered = false;
        pressed = false;
        animateColour();
    }

    // Marks the card as pressed when the left button goes down.
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        pressed = true;
        animateColour();
    }

    // Clears the pressed state when the mouse button is released.
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        pressed = false;
        animateColour();
    }

    // Clears the pressed state when the mouse capture is lost.
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture && pressed)
        {
            pressed = false;
            animateColour();
        }
    }

    // Draws the card: background, picture, title, times and the live marker.
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 4 || Height < 4)
        {
            e.Graphics.Clear(fill);
            return;
        }
        Graphics graphics = e.Graphics;
        graphics.Clear(BackColor);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle area = new(1, 1, Width - 3, Height - 3);
        using GraphicsPath path = Ui.RoundedPath(area, 7);
        using SolidBrush brush = new(fill);
        graphics.FillPath(brush, path);
        Color ink = Ui.Ink;
        Color timeInk = Ui.LabelInk;
        if (fill.GetBrightness() < 0.53f || live && fill.GetBrightness() < 0.62f)
        {
            ink = Color.White;
            timeInk = Color.White;
        }
        if (SystemInformation.HighContrast)
        {
            ink = SystemColors.WindowText;
            if (live || hovered || pressed) ink = SystemColors.HighlightText;
            timeInk = ink;
        }
        if (selected || Focused)
        {
            Color edge = Ui.Navy;
            if (SystemInformation.HighContrast) edge = ink;
            using Pen outline = new(edge, 2);
            graphics.DrawPath(outline, path);
            if (Focused && ShowFocusCues && Width > 12 && Height > 12)
            {
                using Pen focus = new Pen(ink, 1.2f);
                using GraphicsPath inner = Ui.RoundedPath(new Rectangle(4, 4, Width - 9, Height - 9), 4);
                graphics.DrawPath(focus, inner);
            }
        }
        else if (live || hovered)
        {
            using Pen outline = new(ScheduleTimeline.accentColour(rowIndex), 1);
            graphics.DrawPath(outline, path);
        }
        TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        int textLeft = 7;
        if (Width >= 160 && Height >= 42 && artwork.draw(graphics, new Rectangle(5, 5, 56, Height - 10), 5, fill))
        {
            textLeft = 68;
        }
        if (Width > 30)
        {
            TextRenderer.DrawText(graphics, PreferencesService.formatTime(entry.StartsAt), Ui.SharedFont("Segoe UI", 8),
                new Rectangle(textLeft, 5, Width - textLeft - 7, 15), timeInk, flags);
            TextRenderer.DrawText(graphics, Text, Ui.SharedFont("Segoe UI", 9, FontStyle.Bold),
                new Rectangle(textLeft, 22, Width - textLeft - 7, 18), ink, flags);
        }
        if (marker >= 0)
        {
            Color lineColour = Ui.currentTimeRed;
            if (SystemInformation.HighContrast) lineColour = SystemColors.HighlightText;
            using Pen halo = new(Color.White, 3);
            using Pen line = new(lineColour, 1);
            graphics.DrawLine(halo, marker, 0, marker, Height);
            graphics.DrawLine(line, marker, 0, marker, Height);
        }
    }
}
