using System.Drawing.Drawing2D;

namespace TvProgrammeSchedule.WinForms.Forms;

// The button in the top corner that shows the user's name and role and opens the account menu (profile, settings,
// sign out).
internal sealed class AccountMenu : Button
{
    // The user's name.
    private readonly string displayName;

    // The user's role, such as "Administrator".
    private readonly string role;

    // Runs the hover animation.
    private readonly UiMotion hoverMotion;

    // Runs the open and close animation of the arrow.
    private readonly UiMotion openMotion;

    // The drop-down menu that opens under the button.
    private readonly AccountMenuPopup popup;

    // The colour of the role label.
    private readonly Color roleColour;

    // The colour of the round avatar.
    private readonly Color avatarColour;

    // How strongly the button is highlighted by the mouse, from 0 to 1.
    private float hover;

    // How far open the menu is, from 0 (closed) to 1 (open).
    private float openAmount;

    // True when the profile page is the page being shown.
    private bool profileSelected;

    // A time (in ticks) before which a click on the button is ignored, so closing the menu with a click does not open
    // it again.
    private long suppressClickUntil;

    // True while a mouse press that started on the button is being handled.
    private bool mouseGestureActive;

    // True when that press closed the menu.
    private bool mouseGestureCloses;

    // Creates the button with the user's details and what each menu item does.
    public AccountMenu(string displayName, string role, Action openProfile, Action openSettings, Action logout)
    {
        this.displayName = displayName;
        this.role = role;
        roleColour = Ui.Blue;
        avatarColour = Ui.PaleBlue;
        if (role == "Administrator")
        {
            roleColour = ColorTranslator.FromHtml("#6D28D9");
            avatarColour = ColorTranslator.FromHtml("#EDE9FE");
        }
        else if (role == "Viewer")
        {
            roleColour = Ui.Muted;
            avatarColour = ColorTranslator.FromHtml("#E2E8F0");
        }
        AccessibleName = displayName + ", " + role + ", account menu";
        AccessibleDescription = "Open My Profile, Settings or Log Out";
        Text = displayName;
        BackColor = Ui.Background;
        Font nameFont = Ui.SharedFont("Segoe UI", 10, FontStyle.Bold);
        Font roleFont = Ui.SharedFont("Segoe UI", 9);
        TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        int nameWidth = TextRenderer.MeasureText(displayName, nameFont, Size.Empty, flags).Width;
        int roleWidth = TextRenderer.MeasureText(role, roleFont, Size.Empty, flags).Width;
        Size = new Size(Math.Clamp(Math.Max(nameWidth, roleWidth) + 92, 220, 340), 58);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        hoverMotion = new UiMotion(this);
        openMotion = new UiMotion(this);
        popup = new AccountMenuPopup(this, openProfile, openSettings, logout);
        Click += delegate { toggleMenu(); };
    }

    // Opens the menu, or closes it when it is open.
    private void toggleMenu()
    {
        if (mouseGestureActive && mouseGestureCloses)
        {
            popup.dismiss(true);
            return;
        }
        if (popup.isOpen) popup.dismiss(true);
        else popup.open(false);
    }

    // Marks that the profile page is being shown, so the avatar looks selected.
    internal void setProfileSelected(bool value)
    {
        profileSelected = value;
        Invalidate();
    }

    // Plays the open or close animation of the arrow.
    internal void setMenuOpen(bool value)
    {
        float target = 0;
        if (value) target = 1;
        float initial = openAmount;
        openMotion.start(190, progress =>
        {
            openAmount = initial + (target - initial) * progress;
            Invalidate();
        });
    }

    // Ignores the click that follows a press which closed the menu.
    internal void suppressTriggerClick()
    {
        if (mouseGestureActive)
        {
            mouseGestureCloses = true;
        }
        else
        {
            suppressClickUntil = Environment.TickCount64 + 300;
        }
    }

    // Handles raw Windows messages so a click on the button while the menu is open closes it instead of opening it
    // again.
    protected override void WndProc(ref Message message)
    {
        // The Windows code for a left mouse button press.
        const int leftButtonDown = 0x0201;

        // The Windows code for a left mouse button release.
        const int leftButtonUp = 0x0202;

        // The Windows code for a left mouse button double-click.
        const int leftButtonDoubleClick = 0x0203;

        // The Windows code sent when another window takes over the mouse.
        const int cancelMode = 0x001F;

        if ((message.Msg == leftButtonDown || message.Msg == leftButtonDoubleClick) && popup != null)
        {
            // Keep the intent of this press even if the popup finishes closing before mouse-up.
            mouseGestureActive = true;
            mouseGestureCloses = popup.isOpen || popup.isClosing || Environment.TickCount64 < suppressClickUntil;
            suppressClickUntil = 0;
        }

        if (message.Msg == leftButtonUp || message.Msg == cancelMode)
        {
            try
            {
                base.WndProc(ref message);
            }
            finally
            {
                mouseGestureActive = false;
                mouseGestureCloses = false;
            }
        }
        else
        {
            base.WndProc(ref message);
        }
    }

    // Fades the hover highlight in or out.
    private void animateHover(float target)
    {
        float initial = hover;
        hoverMotion.start(180, progress =>
        {
            hover = initial + (target - initial) * progress;
            Invalidate();
        });
    }

    // Starts the hover animation.
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); animateHover(1); }

    // Starts the reverse animation.
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); animateHover(0); }

    // Redraws the button to show the focus outline.
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }

    // Redraws the button to hide the focus outline.
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    
    // Opens the menu when Up or Down is pressed.
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        suppressClickUntil = 0;
        if (keyData == Keys.Down || keyData == Keys.Up)
        {
            popup.open(true);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // Draws the avatar, the name, the role and the arrow.
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics graphics = e.Graphics;
        graphics.Clear(Parent?.BackColor ?? Ui.Background);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        if (Width < 100 || Height < 45) return;
        float emphasis = Math.Max(hover, openAmount);
        if (profileSelected) emphasis = Math.Max(0.25f, emphasis);
        Color fill = UiMotion.blend(ColorTranslator.FromHtml("#EFF6FF"), ColorTranslator.FromHtml("#DFEDFF"), emphasis);
        Color border = UiMotion.blend(ColorTranslator.FromHtml("#BFDBFE"), ColorTranslator.FromHtml("#60A5FA"), emphasis);
        if (Focused && ShowFocusCues) border = Ui.Blue;
        Color nameColour = Ui.Ink;
        Color subtitleColour = Ui.Muted;
        Color initialColour = roleColour;
        Color avatarFill = avatarColour;
        bool highContrast = SystemInformation.HighContrast;
        if (highContrast)
        {
            fill = SystemColors.Window;
            border = SystemColors.WindowText;
            nameColour = SystemColors.WindowText;
            subtitleColour = SystemColors.WindowText;
            initialColour = SystemColors.WindowText;
            avatarFill = SystemColors.Window;
        }
        int lift = (int)Math.Round(hover);
        if (highContrast || !PreferencesService.animationsEnabled) lift = 0;
        if (!highContrast && emphasis > 0)
        {
            using GraphicsPath glow = Ui.RoundedPath(new Rectangle(0, 1, Width - 1, Height - 2), 15);
            using SolidBrush glowBrush = new(Color.FromArgb((int)(34 * emphasis), Ui.Blue));
            graphics.FillPath(glowBrush, glow);
        }
        using GraphicsPath path = Ui.RoundedPath(new Rectangle(2, 2 - lift, Width - 5, Height - 5), 14);
        using SolidBrush brush = new(fill);
        using Pen edge = new(border, 1.2f);
        graphics.FillPath(brush, path);
        graphics.DrawPath(edge, path);
        Rectangle avatar = new(12, (Height - 36) / 2 - lift, 36, 36);
        using SolidBrush avatarBrush = new(avatarFill);
        graphics.FillEllipse(avatarBrush, avatar);
        string initial = "?";
        if (displayName.Length > 0) initial = displayName[..1].ToUpperInvariant();
        TextRenderer.DrawText(graphics, initial, Ui.SharedFont("Segoe UI", 12, FontStyle.Bold), avatar, initialColour,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        TextFormatFlags flags = TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
            TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter;
        TextRenderer.DrawText(graphics, displayName, Ui.SharedFont("Segoe UI", 10, FontStyle.Bold),
            new Rectangle(60, 8 - lift, Width - 90, 22), nameColour, flags);
        TextRenderer.DrawText(graphics, role, Ui.SharedFont("Segoe UI", 9),
            new Rectangle(60, 30 - lift, Width - 90, 20), subtitleColour, flags);
        GraphicsState state = graphics.Save();
        graphics.TranslateTransform(Width - 17, Height / 2f - lift);
        graphics.RotateTransform(180 * openAmount);
        using Pen arrow = new(UiMotion.blend(subtitleColour, border, emphasis), 1.8f)
            { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        graphics.DrawLines(arrow, new[] { new Point(-4, -2), new Point(0, 2), new Point(4, -2) });
        graphics.Restore(state);
    }

    // Frees the menu when the button is closed.
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            popup?.Dispose();
            hoverMotion?.Dispose();
            openMotion?.Dispose();
        }
        base.Dispose(disposing);
    }
}
