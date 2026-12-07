using System.Drawing.Drawing2D;

namespace TvProgrammeSchedule.WinForms.Forms;

// One paint surface measures the full text once and reveals it as the row expands.
internal sealed class PolicyAccordionAnimation : Control
{
    private const int headerHeight = 88;
    private readonly string heading;
    private readonly string summary;
    private readonly string description;
    private readonly Image? icon;
    private readonly UiMotion hoverMotion;
    private float fraction;
    private float hover;
    private int detailHeight;
    private bool expanded;
    private bool ready;
    private int measuredWidth = -1;
    public bool isExpanded => expanded;
    public float animationFraction => fraction;
    public int animatedHeight => headerHeight + (int)Math.Round(detailHeight * fraction);
    public event EventHandler? expandedChanged;

    public PolicyAccordionAnimation(string heading, string summary, string description, string iconName, string iconColour)
    {
        this.heading = heading;
        this.summary = summary;
        this.description = description;
        icon = Ui.Icon(iconName, iconColour);
        BackColor = Color.White;
        DoubleBuffered = true;
        ResizeRedraw = true;
        SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        TabStop = true;
        AccessibleRole = AccessibleRole.PushButton;
        AccessibleName = heading + ": " + summary + " (collapsed)";
        AccessibleDescription = description;
        hoverMotion = new UiMotion(this);
        ready = true;
        Size = new Size(420, headerHeight);
        measureDetail();
    }

    public void setExpanded(bool value)
    {
        if (expanded == value) return;
        expanded = value;
        AccessibleName = heading + ": " + summary + " (collapsed)";
        if (expanded) AccessibleName = heading + ": " + summary + " (expanded)";
        expandedChanged?.Invoke(this, EventArgs.Empty);
    }

    public void setFraction(float value)
    {
        value = Math.Clamp(value, 0f, 1f);
        if (fraction == value) return;
        fraction = value;
        Invalidate();
    }

    private void measureDetail()
    {
        if (measuredWidth == Width) return;
        measuredWidth = Width;
        int textWidth = Math.Max(40, Width - 110);
        detailHeight = TextRenderer.MeasureText(description, Ui.SharedFont("Segoe UI", 10), new Size(textWidth, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 38;
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (ready) measureDetail();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Cursor = Cursors.Default;
        if (e.Y < headerHeight) Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        animateHover(1);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        animateHover(0);
    }

    private void animateHover(float target)
    {
        float initial = hover;
        hoverMotion.start(180, progress => { hover = initial + (target - initial) * progress; Invalidate(); });
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && e.Y >= 0 && e.Y < headerHeight && ClientRectangle.Contains(e.Location))
        {
            Focus();
            setExpanded(!expanded);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            setExpanded(!expanded);
        }
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(Color.White); }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Width < 24 || Height < 24) return;
        Graphics graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        float emphasis = Math.Max(hover, fraction);
        Color fill = UiMotion.blend(Color.White, ColorTranslator.FromHtml("#F8FBFF"), fraction);
        Color edgeColour = UiMotion.blend(Ui.Border, ColorTranslator.FromHtml("#93C5FD"), emphasis);
        if (Focused) edgeColour = Ui.Blue;
        if (SystemInformation.HighContrast) { fill = SystemColors.Window; edgeColour = SystemColors.WindowText; }
        using GraphicsPath outline = Ui.RoundedPath(new Rectangle(1, 1, Width - 3, Height - 3), 12);
        using SolidBrush fillBrush = new(fill);
        using Pen edge = new(edgeColour);
        graphics.FillPath(fillBrush, outline);
        graphics.DrawPath(edge, outline);
        Rectangle tile = new(16, 20, 42, 42);
        using GraphicsPath tileShape = Ui.RoundedPath(tile, 10);
        using SolidBrush tileBrush = new(UiMotion.blend(Ui.PaleBlue, ColorTranslator.FromHtml("#BBD8FF"), emphasis));
        graphics.FillPath(tileBrush, tileShape);
        if (icon != null) graphics.DrawImage(icon, new Rectangle(25, 29, 24, 24));
        int titleWidth = Math.Max(1, Width - 128);
        Color headingColour = Ui.Navy;
        Color summaryColour = Ui.Muted;
        if (SystemInformation.HighContrast) { headingColour = SystemColors.WindowText; summaryColour = SystemColors.WindowText; }
        TextRenderer.DrawText(graphics, heading, Ui.SharedFont("Segoe UI", 12, FontStyle.Bold),
            new Rectangle(72, 15, titleWidth, 26), headingColour, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(graphics, summary, Ui.SharedFont("Segoe UI", 10),
            new Rectangle(72, 45, titleWidth, 38), summaryColour, TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
        GraphicsState arrowState = graphics.Save();
        graphics.TranslateTransform(Width - 27, 43);
        graphics.RotateTransform(180 * fraction);
        using (Pen arrow = new(UiMotion.blend(Ui.Muted, Ui.Blue, emphasis), 2) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            graphics.DrawLines(arrow, new Point[] { new(-6, -3), new(0, 3), new(6, -3) });
        graphics.Restore(arrowState);
        if (fraction <= 0 || Height <= headerHeight + 2) return;
        GraphicsState detailState = graphics.Save();
        graphics.SetClip(new Rectangle(2, headerHeight, Width - 4, Height - headerHeight - 2), CombineMode.Intersect);
        Rectangle detail = new(72, headerHeight, Math.Max(1, Width - 90), Math.Max(1, detailHeight - 14));
        using GraphicsPath detailShape = Ui.RoundedPath(detail, 8);
        using SolidBrush detailBrush = new(ColorTranslator.FromHtml("#EAF2FF"));
        graphics.FillPath(detailBrush, detailShape);
        using SolidBrush accent = new(ColorTranslator.FromHtml("#60A5FA"));
        graphics.FillRectangle(accent, detail.Left, detail.Top + 5, 3, Math.Max(1, detail.Height - 10));
        // TextRenderer uses GDI; PreserveGraphicsClipping keeps the reveal inside the animated row.
        TextRenderer.DrawText(graphics, description, Ui.SharedFont("Segoe UI", 10),
            new Rectangle(detail.Left + 12, detail.Top + 11, Math.Max(1, Width - 110), Math.Max(1, detail.Height - 15)),
            Ui.LabelInk, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);
        graphics.Restore(detailState);
    }
}

// One timer advances all rows, then the parent receives a single height change per frame.
internal sealed class PolicyAccordionHost : Panel
{
    private const int rowGap = 12;
    private const int transitionDuration = 280;
    private readonly List<PolicyAccordionAnimation> rows = new();
    private readonly UiMotion motion;
    private bool ready;
    private bool arranging;
    private bool batching;
    private int arrangedWidth = -1;

    public event EventHandler? expandedChanged;
    public bool allExpanded => rows.Count > 0 && rows.All(row => row.isExpanded);

    public PolicyAccordionHost()
    {
        AutoSize = false;
        AutoScroll = false;
        BackColor = Color.White;
        DoubleBuffered = true;
        ResizeRedraw = true;
        TabStop = false;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Height = 0;
        motion = new UiMotion(this);
        ready = true;
    }

    public void addPolicy(PolicyAccordionAnimation row)
    {
        row.Dock = DockStyle.None;
        row.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        row.Margin = Padding.Empty;
        row.TabIndex = rows.Count;
        rows.Add(row);
        Controls.Add(row);
        row.expandedChanged += rowExpandedChanged;
        arrangeRows();
    }

    public void setAllExpanded(bool expanded)
    {
        bool changed = false;
        batching = true;
        try
        {
            foreach (PolicyAccordionAnimation row in rows)
            {
                if (row.isExpanded == expanded) continue;
                row.setExpanded(expanded);
                changed = true;
            }
        }
        finally
        {
            batching = false;
        }
        if (changed) startTransition();
    }

    private void rowExpandedChanged(object? sender, EventArgs e)
    {
        if (!batching) startTransition();
    }

    private void startTransition()
    {
        float[] initial = new float[rows.Count];
        float[] target = new float[rows.Count];
        float maxDistance = 0;
        for (int index = 0; index < rows.Count; index++)
        {
            initial[index] = rows[index].animationFraction;
            if (rows[index].isExpanded) target[index] = 1;
            maxDistance = Math.Max(maxDistance, Math.Abs(target[index] - initial[index]));
        }
        expandedChanged?.Invoke(this, EventArgs.Empty);
        if (maxDistance == 0)
        {
            motion.stop();
            arrangeRows();
            return;
        }

        int duration = Math.Max(90, (int)Math.Round(transitionDuration * maxDistance));
        motion.start(duration, progress =>
        {
            for (int index = 0; index < rows.Count; index++)
            {
                float value = initial[index] + (target[index] - initial[index]) * progress;
                if (progress >= 1) value = target[index];
                rows[index].setFraction(value);
            }
            arrangeRows();
        }, true);
    }

    private void arrangeRows()
    {
        if (!ready || arranging || Width <= 0) return;
        arranging = true;
        try
        {
            int width = ClientSize.Width;
            arrangedWidth = width;
            int top = 0;
            // The rows are not individually managed by an auto-sizing table.
            SuspendLayout();
            try
            {
                foreach (PolicyAccordionAnimation row in rows)
                {
                    if (row.Width != width) row.Width = width;
                    Rectangle bounds = new(0, top, width, row.animatedHeight);
                    if (row.Bounds != bounds) row.Bounds = bounds;
                    top += bounds.Height + rowGap;
                }
            }
            finally
            {
                ResumeLayout(false);
            }

            int height = Math.Max(0, top - rowGap);
            if (Height != height) Height = height;
        }
        finally
        {
            arranging = false;
        }
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (ready && arrangedWidth != ClientSize.Width) arrangeRows();
    }
}
