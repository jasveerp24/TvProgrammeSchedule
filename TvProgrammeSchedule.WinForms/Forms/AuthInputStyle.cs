using System.Drawing.Drawing2D;
using System.Diagnostics;

namespace TvProgrammeSchedule.WinForms.Forms;

// Wraps a text box in a rounded box with an icon, a focus highlight and a "shake" for invalid input. Used on the
// sign-in and password screens.
internal sealed class AuthInputStyle : Panel
{
    // The text box inside the wrapper.
    private readonly Control input;

    // The icon shown at the left.
    private readonly Image? leadingIcon;

    // The button that shows or hides the password, or null when there is none.
    private readonly Button? toggle;

    // Ticks about every 15 ms to fade the focus highlight.
    private readonly System.Windows.Forms.Timer focusTimer = new() { Interval = 15 };

    // Measures the time for the focus fade.
    private readonly Stopwatch focusClock = new();

    // How strong the focus highlight is now, from 0 to 1.
    private float focusAmount;

    // The highlight strength when the fade started.
    private float startAmount;

    // The highlight strength the fade is moving towards.
    private float targetAmount;

    // True while the mouse is over the box.
    private bool hovered;

    // How far the box is shifted sideways during the shake, in pixels.
    private float shakeOffset;

    // How strong the red "invalid" outline is, from 0 to 1.
    private float invalidPulse;
    
    // Runs the shake animation.
    private readonly UiMotion shakeMotion;

    // Creates the wrapper for a text box, with its icon and an optional show-password button.
    public AuthInputStyle(Control input, string iconName, Button? toggle = null)
    {
        this.input = input;
        shakeMotion = new UiMotion(this);
        this.toggle = toggle;
        leadingIcon = Ui.SmallIcon(iconName, "muted", 18);
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Ui.Background;
        Size = new Size(390, 46);
        Margin = new Padding(0, 0, 0, 12);
        TabStop = false;
        input.Dock = DockStyle.None;
        input.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        input.BackColor = Color.White;
        input.ForeColor = Ui.Ink;
        input.Font = Ui.SharedFont("Segoe UI", 10);
        input.TabIndex = 0;
        if (input is TextBox textBox)
        {
            textBox.BorderStyle = BorderStyle.None;
        }
        Controls.Add(input);
        if (toggle != null)
        {
            toggle.Dock = DockStyle.None;
            toggle.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            toggle.TabIndex = 1;
            Controls.Add(toggle);
            toggle.Enter += updateFocus;
            toggle.Leave += updateFocus;
        }
        input.Enter += updateFocus;
        input.Leave += updateFocus;
        input.EnabledChanged += delegate { Invalidate(); };
        EventHandler hoverOn = delegate { hovered = true; Invalidate(); };
        EventHandler hoverOff = delegate
        {
            hovered = ClientRectangle.Contains(PointToClient(Cursor.Position));
            Invalidate();
        };
        MouseEnter += hoverOn;
        MouseLeave += hoverOff;
        input.MouseEnter += hoverOn;
        input.MouseLeave += hoverOff;
        if (toggle != null)
        {
            toggle.MouseEnter += hoverOn;
            toggle.MouseLeave += hoverOff;
        }
        Click += delegate { input.Focus(); };
        focusTimer.Tick += updateFrame;
    }

    // Creates the button that shows or hides the characters of a password box.
    public static Button createPasswordToggle(TextBox input)
    {
        Button toggle = new Button
        {
            FlatStyle = FlatStyle.Flat, BackColor = Color.White,
            UseVisualStyleBackColor = false, Cursor = Cursors.Hand,
            TabStop = true, AccessibleName = "Show " + input.AccessibleName,
            Image = Ui.SmallIcon("eye", "muted", 20)
        };
        toggle.FlatAppearance.BorderSize = 0;
        input.UseSystemPasswordChar = true;
        toggle.Click += delegate
        {
            int start = input.SelectionStart;
            int length = input.SelectionLength;
            input.UseSystemPasswordChar = !input.UseSystemPasswordChar;
            updateEye(input, toggle);
            input.Focus();
            input.Select(start, length);
        };
        input.TextChanged += delegate
        {
            if (input.TextLength == 0)
            {
                input.UseSystemPasswordChar = true;
                updateEye(input, toggle);
            }
        };
        input.EnabledChanged += delegate { toggle.Enabled = input.Enabled; };
        return toggle;
    }

    // Changes the show-password button's icon to match whether the password is hidden or shown.
    private static void updateEye(TextBox input, Button toggle)
    {
        if (input.UseSystemPasswordChar)
        {
            toggle.Image = Ui.SmallIcon("eye", "muted", 20);
            toggle.AccessibleName = "Show " + input.AccessibleName;
        }
        else
        {
            toggle.Image = Ui.SmallIcon("eye-off", "blue", 20);
            toggle.AccessibleName = "Hide " + input.AccessibleName;
        }
    }

    // Shakes the box and flashes its outline red to show that the input is invalid.
    public void shakeInvalid()
    {
        Tag = true;
        shakeMotion.start(460, fraction =>
        {
            // Keep the hit target fixed while moving the field contents and frame together.
            shakeOffset = (float)(Math.Sin(fraction * Math.PI * 7) * (1 - fraction) * 6);
            invalidPulse = 1 - fraction;
            arrangeInput();
            Invalidate();
        }, true);
    }

    // Starts the focus highlight fade when the text box or its button gains or loses focus.
    private void updateFocus(object? sender, EventArgs e)
    {
        if (IsDisposed || !IsHandleCreated) return;
        // Focus can move from the text box to its eye button in the same message.
        BeginInvoke(new Action(() =>
        {
            if (IsDisposed) return;
            targetAmount = 0;
            if (ContainsFocus) targetAmount = 1;
            if (!PreferencesService.animationsEnabled)
            {
                focusTimer.Stop();
                focusAmount = targetAmount;
                Invalidate();
                return;
            }
            startAmount = focusAmount;
            focusClock.Restart();
            focusTimer.Start();
        }));
    }

    // Moves the focus highlight one step and stops the timer when it has arrived.
    private void updateFrame(object? sender, EventArgs e)
    {
        float progress = Math.Min(1f, (float)focusClock.Elapsed.TotalMilliseconds / 100f);
        focusAmount = startAmount + (targetAmount - startAmount) * progress;
        Invalidate();
        if (progress >= 1) focusTimer.Stop();
    }

    // Uses the parent's background colour.
    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
        if (Parent != null) BackColor = Parent.BackColor;
    }

    // Places the text box again when the layout changes.
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        arrangeInput();
    }

    // Places the text box and button inside the wrapper, shifted by the shake offset.
    private void arrangeInput()
    {
        if (input == null) return;
        int offset = (int)Math.Round(shakeOffset);
        int trailingInset = 16;
        if (toggle != null)
        {
            trailingInset = 52;
            toggle.SetBounds(Math.Max(38, Width - 48 + offset), 5, 34, Math.Max(20, Height - 10));
        }
        int inputHeight = input.Height;
        if (input is TextBox textBox && !textBox.Multiline) inputHeight = textBox.PreferredHeight;
        input.SetBounds(38 + offset, Math.Max(0, (Height - inputHeight) / 2),
            Math.Max(1, Width - 38 - trailingInset), inputHeight);
    }

    // Draws the rounded box, its border, the highlight and the icon.
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Width < 24 || Height < 8) return;
        Graphics graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath halo = Ui.RoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), 11))
        using (SolidBrush haloBrush = new SolidBrush(Color.FromArgb((int)(Math.Max(focusAmount * 190, invalidPulse * 220)),
            UiMotion.blend(Ui.PaleBlue, Ui.LightRed, invalidPulse))))
        {
            graphics.FillPath(haloBrush, halo);
        }
        Color borderColour = Ui.InputBorder;
        if (hovered) borderColour = Ui.Blue;
        if (focusAmount > 0)
        {
            borderColour = Color.FromArgb(
                (int)(borderColour.R + (Ui.Blue.R - borderColour.R) * focusAmount),
                (int)(borderColour.G + (Ui.Blue.G - borderColour.G) * focusAmount),
                (int)(borderColour.B + (Ui.Blue.B - borderColour.B) * focusAmount));
        }
        float borderWidth = 1.2f + Math.Max(focusAmount, invalidPulse);
        if (Tag is true)
        {
            borderColour = Ui.Red;
            borderWidth = Math.Max(2f, borderWidth);
        }
        using (GraphicsPath outline = Ui.RoundedPath(new Rectangle(7 + (int)Math.Round(shakeOffset), 2, Width - 15, Height - 5), 9))
        using (SolidBrush fill = new SolidBrush(Color.White))
        using (Pen border = new Pen(borderColour, borderWidth))
        {
            graphics.FillPath(fill, outline);
            graphics.DrawPath(border, outline);
        }
        if (leadingIcon != null)
        {
            graphics.DrawImage(leadingIcon, 12 + (int)Math.Round(shakeOffset), (Height - 18) / 2, 18, 18);
        }
    }

    // Stops the timer when the control is closed.
    protected override void Dispose(bool disposing)
    {
        if (disposing) focusTimer.Dispose();
        base.Dispose(disposing);
    }
}
