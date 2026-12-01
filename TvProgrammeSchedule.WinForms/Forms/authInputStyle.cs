using System.Drawing.Drawing2D;
using System.Diagnostics;

namespace TvProgrammeSchedule.WinForms.Forms;

internal sealed class authInputStyle : Panel
{
    private readonly Control input;
    private readonly Image? leadingIcon;
    private readonly Button? toggle;
    private readonly System.Windows.Forms.Timer focusTimer = new() { Interval = 15 };
    private readonly Stopwatch focusClock = new();
    private float focusAmount;
    private float startAmount;
    private float targetAmount;
    private bool hovered;
    private float shakeOffset;
    private float invalidPulse;
    private readonly uiMotion shakeMotion;

    public authInputStyle(Control input, string iconName, Button? toggle = null)
    {
        this.input = input;
        shakeMotion = new uiMotion(this);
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

    private void updateFocus(object? sender, EventArgs e)
    {
        if (IsDisposed || !IsHandleCreated) return;
        // Focus can move from the text box to its eye button in the same message.
        BeginInvoke(new Action(() =>
        {
            if (IsDisposed) return;
            targetAmount = 0;
            if (ContainsFocus) targetAmount = 1;
            if (!SystemInformation.IsMenuAnimationEnabled || SystemInformation.HighContrast)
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

    private void updateFrame(object? sender, EventArgs e)
    {
        float progress = Math.Min(1f, (float)focusClock.Elapsed.TotalMilliseconds / 100f);
        focusAmount = startAmount + (targetAmount - startAmount) * progress;
        Invalidate();
        if (progress >= 1) focusTimer.Stop();
    }

    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
        if (Parent != null) BackColor = Parent.BackColor;
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        arrangeInput();
    }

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

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Width < 24 || Height < 8) return;
        Graphics graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath halo = Ui.RoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), 11))
        using (SolidBrush haloBrush = new SolidBrush(Color.FromArgb((int)(Math.Max(focusAmount * 190, invalidPulse * 220)),
            uiMotion.blend(Ui.PaleBlue, Ui.LightRed, invalidPulse))))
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

    protected override void Dispose(bool disposing)
    {
        if (disposing) focusTimer.Dispose();
        base.Dispose(disposing);
    }
}
