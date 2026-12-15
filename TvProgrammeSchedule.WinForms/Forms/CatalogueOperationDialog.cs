namespace TvProgrammeSchedule.WinForms.Forms;

// Keep the operation visible until it settles, then let the administrator review the result.
internal sealed class CatalogueOperationDialog : Form
{
    // The heading text, for example "Importing".
    private readonly Label heading;

    // The read-only box that shows progress messages.
    private readonly TextBox message;

    // The progress bar.
    private readonly CatalogueProgressTrack progress;

    // The button that cancels the running operation.
    private readonly Button cancel;

    // The button that closes the dialog when the operation has finished.
    private readonly Button dismiss = Ui.Button("Close", true);

    // The icon next to the heading.
    private readonly PictureBox icon;

    // The animated tick shown when the operation succeeds.
    private readonly CheckmarkAnimation successIcon;

    // The action that asks the running operation to stop.
    private readonly Action requestCancellation;

    // True while the operation is running. The dialog cannot be closed then.
    private bool running;

    // Ticks about every 16 ms to spin the loading icon.
    private readonly System.Windows.Forms.Timer spinnerTimer = new() { Interval = 16 };

    // Measures the time for the spinner.
    private readonly System.Diagnostics.Stopwatch spinnerClock = new();

    // The window grows with the message up to this height; only longer text scrolls.
    private const int minimumMessageHeight = 44;

    // The tallest the message box may grow, in pixels.
    private const int maximumMessageHeight = 220;

    // The height of the header, in pixels.
    private const int headerHeight = 64;
    
    // The height of the footer, in pixels.
    private const int footerHeight = 66;

    // Creates the dialog around the controls the Catalogue Manager provides.
    internal CatalogueOperationDialog(Label heading, TextBox message, CatalogueProgressTrack progress,
        Button cancel, Action requestCancellation)
    {
        this.heading = heading;
        this.message = message;
        this.progress = progress;
        this.cancel = cancel;
        this.requestCancellation = requestCancellation;
        PopupStyle.configure(this, "ChannelGuru — Catalogue Manager", new Size(540, 322));
        DoubleBuffered = true;
        TableLayoutPanel rows = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1, Margin = Padding.Empty };
        rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        rows.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        rows.Controls.Add(PopupStyle.createHeader("Catalogue operation"), 0, 0);

        // Start at the final size (540 x 322 minus the 64 header and 66 footer) so the anchored
        // children below keep their right and bottom edges inside the window.
        Panel body = new Panel { Size = new Size(540, 192), Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Color.White };
        Panel tile = new RoundedSurfacePanel { Location = new Point(20, 20), Size = new Size(48, 48), BackColor = Ui.PaleBlue, cornerRadius = 10 };
        icon = new PictureBox { Size = new Size(26, 26), SizeMode = PictureBoxSizeMode.CenterImage, Location = new Point(11, 11), Image = Ui.SmallIcon("loader-circle", "blue", 25) };
        successIcon = new CheckmarkAnimation { Size = new Size(40, 40), Location = new Point(4, 4), Visible = false };
        tile.Controls.AddRange(new Control[] { icon, successIcon });
        icon.Paint += delegate(object? sender, PaintEventArgs e)
        {
            if (!running || !PreferencesService.animationsEnabled || SystemInformation.HighContrast) return;
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using Pen pen = new Pen(Ui.Blue, 2.3f)
            {
                StartCap = System.Drawing.Drawing2D.LineCap.Round,
                EndCap = System.Drawing.Drawing2D.LineCap.Round
            };
            float angle = (float)(spinnerClock.Elapsed.TotalMilliseconds % 900 / 900 * 360);
            e.Graphics.DrawArc(pen, 4, 4, 18, 18, angle, 270);
        };
        spinnerTimer.Tick += delegate
        {
            if (!running || !Visible || !PreferencesService.animationsEnabled)
            {
                spinnerTimer.Stop();
                if (running) icon.Image = Ui.SmallIcon("loader-circle", "blue", 25);
            }
            icon.Invalidate();
        };
        Disposed += delegate { spinnerTimer.Dispose(); spinnerClock.Stop(); };
        heading.AutoSize = false;
        heading.Font = Ui.DisplayFont(13);
        heading.SetBounds(84, 17, 434, 48);
        heading.TextAlign = ContentAlignment.MiddleLeft;
        heading.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        progress.Dock = DockStyle.None;
        progress.SetBounds(22, 83, 496, 8);
        progress.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        message.Dock = DockStyle.None;
        message.SetBounds(22, 105, 496, 80);
        message.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
        message.Font = Ui.SharedFont("Segoe UI", 10);
        message.ForeColor = Ui.LabelInk;
        message.BorderStyle = BorderStyle.None;
        message.ScrollBars = ScrollBars.None;
        message.TabStop = false;
        message.TextChanged += delegate { if (Visible) fitMessage(); };
        body.Controls.AddRange(new Control[] { tile, heading, progress, message });
        rows.Controls.Add(body, 0, 1);
        FlowLayoutPanel footer = PopupStyle.createFooter();
        PopupStyle.addAction(footer, dismiss, 0);
        PopupStyle.addAction(footer, cancel, 1);
        cancel.Width = 160;
        dismiss.Width = 148;
        cancel.Image = Ui.SmallIcon("x", "muted", 15);
        cancel.TextImageRelation = TextImageRelation.ImageBeforeText;
        dismiss.Click += delegate { Hide(); };
        rows.Controls.Add(footer, 0, 2);
        Controls.Add(rows);
        heading.ForeColorChanged += delegate
        {
            if (IsDisposed) return;
            progress.setTone(heading.ForeColor);
            if (heading.ForeColor == Ui.Red)
            {
                icon.Image = Ui.SmallIcon("info", "red", 25);
            }
            else
            {
                icon.Image = Ui.SmallIcon("loader-circle", "blue", 25);
            }
        };
    }

    // Shows the dialog in its "running" state, with the spinner and the Cancel button.
    internal void begin(Form? owner)
    {
        if (IsDisposed) return;
        running = true;
        successIcon.Visible = false;
        icon.Visible = true;
        icon.Image = Ui.SmallIcon("loader-circle", "blue", 25);
        if (icon.Parent != null) icon.Parent.BackColor = Ui.PaleBlue;
        progress.setTone(Ui.Blue);
        progress.Visible = true;
        cancel.Visible = true;
        dismiss.Visible = false;
        AcceptButton = null;
        CancelButton = null;
        dismiss.DialogResult = DialogResult.None;
        DialogResult = DialogResult.None;
        if (!Visible)
        {
            if (owner != null && !owner.IsDisposed)
            {
                Location = new Point(owner.Left + (owner.Width - Width) / 2, owner.Top + (owner.Height - Height) / 2);
                StartPosition = FormStartPosition.Manual;
                Show(owner);
            }
            else
            {
                StartPosition = FormStartPosition.CenterScreen;
                Show();
            }
        }
        Activate();
        fitMessage();
        if (PreferencesService.animationsEnabled && !SystemInformation.HighContrast)
        {
            icon.Image = null;
            spinnerClock.Restart();
            spinnerTimer.Start();
        }
    }

    // Switches the dialog to its "finished" state: a success tick or an error icon, and a Close button.
    internal void finish(bool proposalReady, bool success)
    {
        if (IsDisposed) return;
        running = false;
        spinnerTimer.Stop();
        spinnerClock.Stop();
        cancel.Visible = false;
        dismiss.Text = "Close";
        if (proposalReady)
        {
            dismiss.Text = "Review selection";
            icon.Image = Ui.SmallIcon("clipboard-check", "blue", 25);
            progress.setTone(Ui.Blue);
        }
        else if (success)
        {
            if (icon.Parent != null) icon.Parent.BackColor = Ui.LightGreen;
            icon.Visible = false;
            successIcon.Visible = true;
            successIcon.start();
        }
        else if (heading.ForeColor == Ui.Red)
        {
            icon.Image = Ui.SmallIcon("info", "red", 25);
            if (icon.Parent != null) icon.Parent.BackColor = Ui.LightRed;
        }
        else
        {
            icon.Image = Ui.SmallIcon("info", "blue", 25);
        }
        // An empty bar under a failure says nothing, so the message moves up into its place.
        progress.Visible = success || proposalReady;
        fitMessage();
        dismiss.Visible = true;
        AcceptButton = dismiss;
        CancelButton = dismiss;
        dismiss.Focus();
    }

    // Sizes the window to the message, keeping it centred where it was.
    private void fitMessage()
    {
        if (IsDisposed) return;
        int top = 105;
        if (!progress.Visible) top = 83;
        Size needed = TextRenderer.MeasureText(message.Text, message.Font, new Size(message.Width, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
        int textHeight = Math.Max(minimumMessageHeight, needed.Height + 8);
        message.ScrollBars = ScrollBars.None;
        if (textHeight > maximumMessageHeight)
        {
            textHeight = maximumMessageHeight;
            message.ScrollBars = ScrollBars.Vertical;
        }
        int height = headerHeight + top + textHeight + 18 + footerHeight;
        if (ClientSize.Height != height)
        {
            int oldHeight = Height;
            ClientSize = new Size(ClientSize.Width, height);
            if (Visible) Top += (oldHeight - Height) / 2;
        }
        message.SetBounds(message.Left, top, message.Width, textHeight);
    }

    // Stops the user from closing the dialog while the operation is still running.
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            if (running)
            {
                requestCancellation();
            }
            else
            {
                Hide();
            }
        }
        base.OnFormClosing(e);
    }
}
