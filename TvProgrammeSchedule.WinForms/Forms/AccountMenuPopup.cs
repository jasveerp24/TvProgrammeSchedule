using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace TvProgrammeSchedule.WinForms.Forms;

// The drop-down menu under the account button with My Profile, Settings and Log Out. It slides open and has a soft
// shadow.
internal sealed class AccountMenuPopup : Form
{
    // The width of the menu, in pixels.
    private const int menuWidth = 248;

    // The height of one menu row, in pixels.
    private const int rowHeight = 46;

    // The space around the rows inside the menu, in pixels.
    private const int padding = 9;

    // The space around the menu for the shadow, in pixels.
    private const int shadowMargin = 14;

    // The height of the menu: three rows plus the padding.
    private const int menuHeight = rowHeight * 3 + padding * 2;

    // The width of the whole picture including the shadow.
    private const int surfaceWidth = menuWidth + shadowMargin * 2;

    // The height of the whole picture including the shadow.
    private const int surfaceHeight = menuHeight + shadowMargin * 2;

    // The account button that opens this menu.
    private readonly AccountMenu trigger;

    // The text of the three menu rows.
    private readonly string[] titles = { "My Profile", "Settings", "Log Out" };

    // The icons of the three menu rows.
    private readonly Image?[] icons;

    // What each row does when it is chosen.
    private readonly Action[] actions;

    // Runs the slide animation.
    private readonly UiMotion movement;

    // Runs the row highlight animation.
    private readonly UiMotion hoverMotion;

    // A plain menu used when the fancy menu cannot be drawn.
    private readonly ContextMenuStrip fallback;

    // How strongly each row is highlighted, from 0 to 1.
    private readonly float[] hoverLevels = new float[3];

    // The see-through window that draws the menu and its shadow.
    private LayeredAccountSurface? surface;

    // Where the menu is placed on the screen.
    private Point destination;

    // How far open the menu is, from 0 (closed) to 1 (open).
    private float openAmount;

    // True when the menu should be open.
    private bool wantsOpen;

    // True while the menu is closing.
    private bool closing;

    // True when the focus should go back to the account button after closing.
    private bool restoreFocus;

    // True when drawing the fancy menu failed and the plain menu is used instead.
    private bool renderingFailed;

    // True once the menu has been disposed.
    private bool disposed;

    // The row the mouse or keyboard is on, or -1 for none.
    private int selectedIndex = -1;

    // The row the mouse button was pressed on, or -1 for none.
    private int pressedIndex = -1;

    // The action to run once the menu has closed.
    private Action? pendingAction;

    // The window the menu belongs to, watched so the menu closes when it moves.
    private Form? observedOwner;

    // True while the menu is open or about to open.
    internal bool isOpen => wantsOpen || fallback.Visible;
    // True while the menu is closing and still visible.
    internal bool isClosing => closing && Visible;

    // Creates the menu with what each row does.
    internal AccountMenuPopup(AccountMenu trigger, Action openProfile, Action openSettings, Action logout)
    {
        this.trigger = trigger;
        actions = new[] { openProfile, openSettings, logout };
        icons = new[] { Ui.SmallIcon("user", "blue", 24), Ui.SmallIcon("settings", "blue", 24), Ui.SmallIcon("log-out", "red", 24) };
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(surfaceWidth, surfaceHeight);
        AccessibleName = "Account menu";
        AccessibleRole = AccessibleRole.MenuPopup;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        movement = new UiMotion(trigger);
        hoverMotion = new UiMotion(this);
        fallback = new ContextMenuStrip { ShowImageMargin = true, Font = Ui.SharedFont("Segoe UI", 10) };
        for (int index = 0; index < titles.Length; index++)
        {
            int itemIndex = index;
            ToolStripMenuItem item = new(titles[index], icons[index]);
            if (index == 2 && !SystemInformation.HighContrast) item.ForeColor = Ui.Red;
            item.Click += delegate { actions[itemIndex](); };
            fallback.Items.Add(item);
        }
        fallback.Opened += delegate { trigger.setMenuOpen(true); };
        fallback.Closed += delegate(object? sender, ToolStripDropDownClosedEventArgs args)
        {
            if (args.CloseReason == ToolStripDropDownCloseReason.AppClicked &&
                trigger.RectangleToScreen(trigger.ClientRectangle).Contains(Cursor.Position) && leftButtonPressed())
            {
                trigger.suppressTriggerClick();
            }
            trigger.setMenuOpen(false);
        };
        trigger.LocationChanged += triggerMoved;
        trigger.VisibleChanged += triggerMoved;
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams parameters = base.CreateParams;
            parameters.ExStyle |= 0x00080000 | 0x00000080;
            parameters.ExStyle &= ~0x00040000;
            return parameters;
        }
    }

    // Opens the menu under the account button. Uses the plain menu when the fancy one cannot be drawn.
    internal void open(bool keyboard)
    {
        if (disposed || pendingAction != null || wantsOpen || fallback.Visible) return;
        Form? owner = trigger.FindForm();
        if (owner == null || owner.IsDisposed || !trigger.Visible) return;
        if (SystemInformation.HighContrast || renderingFailed)
        {
            showFallback();
            return;
        }
        wantsOpen = true;
        closing = false;
        restoreFocus = false;
        selectedIndex = -1;
        pressedIndex = -1;
        trigger.setMenuOpen(true);
        calculateDestination();
        if (!Visible)
        {
            openAmount = 0;
            Array.Clear(hoverLevels);
            if (keyboard)
            {
                selectedIndex = 0;
                hoverLevels[0] = 1;
            }
            Owner = owner;
            Location = destination;
            observeOwner(owner);
            if (!prepareSurface()) return;
            if (!present()) return;
            Show();
            Activate();
        }
        else
        {
            Activate();
            selectRow(-1);
            if (keyboard) selectRow(0);
        }
        animateMovement(1);
    }

    // Shows the plain menu.
    private void showFallback()
    {
        wantsOpen = false;
        closing = false;
        fallback.ShowItemToolTips = PreferencesService.account.showTooltips;
        fallback.Show(trigger, new Point(trigger.Width, trigger.Height), ToolStripDropDownDirection.BelowLeft);
    }

    // Works out where the menu goes on the screen, flipped or shifted so it stays visible.
    private void calculateDestination()
    {
        Rectangle anchor = trigger.RectangleToScreen(trigger.ClientRectangle);
        Rectangle screen = Screen.FromRectangle(anchor).WorkingArea;
        int left = anchor.Right - menuWidth - shadowMargin;
        int top = anchor.Bottom + 3 - shadowMargin;
        if (top + surfaceHeight > screen.Bottom && anchor.Top - surfaceHeight >= screen.Top)
        {
            top = anchor.Top - surfaceHeight + shadowMargin - 3;
        }
        destination = new Point(
            Math.Clamp(left, screen.Left, Math.Max(screen.Left, screen.Right - surfaceWidth)),
            Math.Clamp(top, screen.Top, Math.Max(screen.Top, screen.Bottom - surfaceHeight)));
    }

    // Starts watching the owner window, so the menu closes when the window moves.
    private void observeOwner(Form owner)
    {
        stopObservingOwner();
        observedOwner = owner;
        owner.Move += triggerMoved;
        owner.Resize += triggerMoved;
    }

    // Stops watching the owner window.
    private void stopObservingOwner()
    {
        if (observedOwner == null) return;
        observedOwner.Move -= triggerMoved;
        observedOwner.Resize -= triggerMoved;
        observedOwner = null;
    }

    // Closes the menu when the owner window or the button moves.
    private void triggerMoved(object? sender, EventArgs e)
    {
        if (Visible && !disposed) hideImmediately(pendingAction != null);
    }

    // Closes the menu, optionally giving the focus back to the account button.
    internal void dismiss(bool focusTrigger)
    {
        if (disposed) return;
        if (fallback.Visible)
        {
            fallback.Close();
            if (focusTrigger && trigger.CanFocus) trigger.Focus();
            return;
        }
        if (!wantsOpen && closing) return;
        if (!Visible) return;
        wantsOpen = false;
        closing = true;
        restoreFocus = focusTrigger;
        pressedIndex = -1;
        trigger.setMenuOpen(false);
        animateMovement(0);
    }

    // Slides the menu open or closed.
    private void animateMovement(float target)
    {
        float initial = openAmount;
        int duration = Math.Max(65, (int)(190 * Math.Abs(target - initial)));
        movement.start(duration, progress =>
        {
            if (disposed) return;
            openAmount = initial + (target - initial) * progress;
            if (!present()) return;
            if (target == 0 && progress >= 1) hideImmediately(true);
        }, true);
    }

    // Hides the menu at once, optionally running the chosen action.
    private void hideImmediately(bool invokePendingAction)
    {
        movement.stop();
        hoverMotion.stop();
        wantsOpen = false;
        closing = false;
        openAmount = 0;
        Action? action = pendingAction;
        pendingAction = null;
        if (Visible) Hide();
        stopObservingOwner();
        if (!trigger.IsDisposed)
        {
            trigger.setMenuOpen(false);
            if (restoreFocus && trigger.CanFocus) trigger.Focus();
        }
        restoreFocus = false;
        if (invokePendingAction && action != null && !trigger.IsDisposed) action();
    }

    // Creates the see-through drawing surface. Returns false when it cannot be created.
    private bool prepareSurface()
    {
        try
        {
            surface ??= new LayeredAccountSurface(surfaceWidth, surfaceHeight);
            renderSurface();
            return true;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            useFallback();
            return false;
        }
    }

    // Draws the menu in its current position and opacity. Returns false when it fails.
    private bool present()
    {
        if (surface == null || disposed) return false;
        int slide = (int)Math.Round(7 * (1 - openAmount));
        Point position = new(destination.X, destination.Y - slide);
        byte opacity = (byte)Math.Clamp((int)Math.Round(255 * openAmount), 1, 255);
        if (!PreferencesService.animationsEnabled)
        {
            position = destination;
            opacity = 255;
        }
        if (surface.show(Handle, position, opacity)) return true;
        useFallback();
        return false;
    }

    // Switches to the plain menu after the fancy one failed.
    private void useFallback()
    {
        bool reopen = wantsOpen;
        renderingFailed = true;
        hideImmediately(!reopen);
        surface?.Dispose();
        surface = null;
        if (reopen && !trigger.IsDisposed && trigger.Visible) showFallback();
    }

    // Returns the area of the menu body, inside the shadow margin.
    private Rectangle bodyBounds() => new(shadowMargin, shadowMargin, menuWidth, menuHeight);

    // Returns the area of one row.
    private Rectangle rowBounds(int index)
    {
        return new Rectangle(shadowMargin + padding, shadowMargin + padding + index * rowHeight,
            menuWidth - padding * 2, rowHeight);
    }

    // Returns the row under a point, or -1 when there is none.
    private int rowAt(Point position)
    {
        for (int index = 0; index < titles.Length; index++)
        {
            if (rowBounds(index).Contains(position)) return index;
        }
        return -1;
    }

    // Draws the menu, its shadow and its rows into a picture.
    private void renderSurface()
    {
        if (surface == null) return;
        using Bitmap bitmap = new(surfaceWidth, surfaceHeight, PixelFormat.Format32bppPArgb);
        using (Graphics graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(Color.Transparent);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            Rectangle body = bodyBounds();
            for (int spread = 10; spread >= 1; spread--)
            {
                Rectangle shadow = new(body.X - spread, body.Y - spread + 3, body.Width + spread * 2, body.Height + spread * 2);
                using GraphicsPath shadowPath = Ui.RoundedPath(shadow, 14 + spread);
                using SolidBrush shadowBrush = new(Color.FromArgb(4, Ui.Navy));
                graphics.FillPath(shadowBrush, shadowPath);
            }
            using GraphicsPath path = Ui.RoundedPath(new Rectangle(body.X, body.Y, body.Width - 1, body.Height - 1), 14);
            using SolidBrush background = new(Color.White);
            using Pen border = new(ColorTranslator.FromHtml("#DCE4EF"));
            graphics.FillPath(background, path);
            graphics.DrawPath(border, path);
            using StringFormat format = new() { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
            for (int index = 0; index < titles.Length; index++)
            {
                Rectangle row = rowBounds(index);
                Color colour = Ui.Ink;
                Color highlight = ColorTranslator.FromHtml("#EFF6FF");
                if (index == 2)
                {
                    colour = Ui.Red;
                    highlight = ColorTranslator.FromHtml("#FFF1F2");
                }
                using GraphicsPath rowPath = Ui.RoundedPath(new Rectangle(row.X, row.Y + 1, row.Width, row.Height - 2), 9);
                using SolidBrush rowBrush = new(UiMotion.blend(Color.White, highlight, hoverLevels[index]));
                graphics.FillPath(rowBrush, rowPath);
                if (icons[index] is Image image)
                {
                    drawIcon(graphics, image, new Rectangle(row.X + 13, row.Y + (row.Height - 19) / 2, 19, 19), colour);
                }
                using SolidBrush text = new(colour);
                graphics.DrawString(titles[index], Ui.SharedFont("Segoe UI", 10), text,
                    new RectangleF(row.X + 44, row.Y, row.Width - 50, row.Height), format);
            }
        }
        surface.copy(bitmap);
    }

    // Draws an icon in a single colour.
    private static void drawIcon(Graphics graphics, Image image, Rectangle area, Color colour)
    {
        using ImageAttributes attributes = new();
        attributes.SetColorMatrix(new ColorMatrix(new[]
        {
            new float[] { 0, 0, 0, 0, 0 }, new float[] { 0, 0, 0, 0, 0 },
            new float[] { 0, 0, 0, 0, 0 }, new float[] { 0, 0, 0, 1, 0 },
            new float[] { colour.R / 255f, colour.G / 255f, colour.B / 255f, 0, 1 }
        }));
        graphics.DrawImage(image, area, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attributes);
    }

    // Highlights a row.
    private void selectRow(int index)
    {
        if (index == selectedIndex || closing || disposed) return;
        selectedIndex = index;
        float[] initial = (float[])hoverLevels.Clone();
        hoverMotion.start(150, progress =>
        {
            for (int row = 0; row < hoverLevels.Length; row++)
            {
                float target = 0;
                if (row == index) target = 1;
                hoverLevels[row] = initial[row] + (target - initial[row]) * progress;
            }
            if (prepareSurface()) present();
        });
        if (index >= 0) AccessibilityNotifyClients(AccessibleEvents.Focus, index);
    }

    // Chooses a row: closes the menu and then runs the row's action.
    private void chooseRow(int index)
    {
        if (!wantsOpen || index < 0 || index >= actions.Length) return;
        pendingAction = actions[index];
        dismiss(true);
    }

    // Handles raw Windows messages so the shadow area does not receive clicks.
    protected override void WndProc(ref Message message)
    {
        // The Windows code that asks which part of the window the mouse is over.
        const int nonClientHitTest = 0x0084;
        if (message.Msg == nonClientHitTest)
        {
            long coordinates = message.LParam.ToInt64();
            Point screenPoint = new(unchecked((short)coordinates), unchecked((short)(coordinates >> 16)));
            // The soft shadow overlaps the trigger during the slide, but must not receive clicks.
            if (!bodyBounds().Contains(PointToClient(screenPoint)))
            {
                message.Result = new IntPtr(-1);
                return;
            }
        }
        base.WndProc(ref message);
    }

    // Does not paint a background, because the see-through surface draws everything.
    protected override void OnPaintBackground(PaintEventArgs e) { }

    // Does not paint, because the see-through surface draws everything.
    protected override void OnPaint(PaintEventArgs e) { }

    // Highlights the row under the mouse.
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int index = rowAt(e.Location);
        if (index >= 0) Cursor = Cursors.Hand;
        else Cursor = Cursors.Default;
        selectRow(index);
    }

    // Removes the highlight when the mouse leaves.
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); selectRow(-1); }

    // Remembers which row the mouse button went down on.
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left) pressedIndex = rowAt(e.Location);
    }
    // Chooses the row when the mouse button is released on the same row it went down on.
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        int index = rowAt(e.Location);
        if (index >= 0 && index == pressedIndex) chooseRow(index);
        else if (!bodyBounds().Contains(e.Location)) dismiss(false);
        pressedIndex = -1;
    }

    // Closes the menu on Escape or Alt+F4, and moves the highlight with the arrow keys and Enter.
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape || keyData == (Keys.Alt | Keys.F4))
        {
            dismiss(true);
            return true;
        }
        if (keyData == Keys.Down || keyData == Keys.Tab)
        {
            selectRow((selectedIndex + 1) % titles.Length);
            return true;
        }
        if (keyData == Keys.Up || keyData == (Keys.Shift | Keys.Tab))
        {
            int previous = selectedIndex - 1;
            if (previous < 0) previous = titles.Length - 1;
            selectRow(previous);
            return true;
        }
        if (keyData == Keys.Home) { selectRow(0); return true; }
        if (keyData == Keys.End) { selectRow(titles.Length - 1); return true; }
        if (keyData == Keys.Enter || keyData == Keys.Space)
        {
            int index = Math.Max(0, selectedIndex);
            chooseRow(index);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // Returns true while the left mouse button is held down.
    private static bool leftButtonPressed()
    {
        // Native activation can precede the managed mouse-down event.
        int primaryButton = 0x01;
        if (SystemInformation.MouseButtonsSwapped) primaryButton = 0x02;
        return (Control.MouseButtons & MouseButtons.Left) != 0 || (GetAsyncKeyState(primaryButton) & 0x8000) != 0;
    }

    // The Windows function that tells whether a key or mouse button is down.
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    // Closes the menu when another window is clicked.
    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (!wantsOpen || disposed) return;
        if (trigger.RectangleToScreen(trigger.ClientRectangle).Contains(Cursor.Position) && leftButtonPressed())
        {
            trigger.suppressTriggerClick();
        }
        dismiss(false);
    }

    // Stops the menu being closed by the user in the normal way. Only the code closes it.
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!disposed && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            dismiss(true);
        }
        base.OnFormClosing(e);
    }

    // Creates the object that screen readers use to read the menu.
    protected override AccessibleObject CreateAccessibilityInstance() => new PopupAccessibleObject(this);

    // Describes the menu to screen readers.
    private sealed class PopupAccessibleObject : Control.ControlAccessibleObject
    {
        // The menu being described.
        private readonly AccountMenuPopup popup;

        // Creates the description for a menu.
        internal PopupAccessibleObject(AccountMenuPopup popup) : base(popup) { this.popup = popup; }

        // Tells screen readers this is a pop-up menu.
        public override AccessibleRole Role => AccessibleRole.MenuPopup;

        // Tells screen readers how many rows there are.
        public override int GetChildCount() => popup.titles.Length;

        // Returns the description of one row.
        public override AccessibleObject? GetChild(int index)
        {
            if (index < 0 || index >= GetChildCount()) return null;
            return new RowAccessibleObject(popup, this, index);
        }
        // Returns the row that has the focus.
        public override AccessibleObject? GetFocused() => GetChild(popup.selectedIndex);

        // Returns the row that is selected.
        public override AccessibleObject? GetSelected() => GetChild(popup.selectedIndex);
    }

    // Describes one menu row to screen readers.
    private sealed class RowAccessibleObject : AccessibleObject
    {
        // The menu the row belongs to.
        private readonly AccountMenuPopup popup;

        // The description of the whole menu.
        private readonly AccessibleObject parent;

        // The position of the row.
        private readonly int index;

        // Creates the description of one row.
        internal RowAccessibleObject(AccountMenuPopup popup, AccessibleObject parent, int index)
        { this.popup = popup; this.parent = parent; this.index = index; }

        // The row's text.
        public override string? Name { get => popup.titles[index]; set { } }

        // Tells screen readers this is a menu item.
        public override AccessibleRole Role => AccessibleRole.MenuItem;

        // The description of the whole menu.
        public override AccessibleObject Parent => parent;

        // The row's area on the screen.
        public override Rectangle Bounds => popup.RectangleToScreen(popup.rowBounds(index));

        // The action the row does for screen reader users.
        public override string DefaultAction => "Open";
        public override AccessibleStates State
        {
            get
            {
                if (!popup.Visible) return AccessibleStates.Invisible;
                AccessibleStates state = AccessibleStates.Focusable | AccessibleStates.Selectable;
                if (popup.selectedIndex == index) state |= AccessibleStates.Focused | AccessibleStates.Selected;
                return state;
            }
        }
        // Chooses the row for a screen reader user.
        public override void DoDefaultAction() { popup.chooseRow(index); }
    }

    // Stops the animations, frees the pictures and the see-through surface when the menu is closed.
    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            trigger.LocationChanged -= triggerMoved;
            trigger.VisibleChanged -= triggerMoved;
            stopObservingOwner();
            pendingAction = null;
            movement.Dispose();
            hoverMotion.Dispose();
            fallback.Dispose();
            surface?.Dispose();
        }
        base.Dispose(disposing);
    }
}

// A see-through window surface that is drawn once and shown with soft edges. It uses Windows functions to draw with
// transparency.
internal sealed class LayeredAccountSurface : IDisposable
{
    // The surface width in pixels.
    private readonly int width;

    // The surface height in pixels.
    private readonly int height;

    // The picture's pixels.
    private readonly byte[] pixels;

    // The Windows drawing context in memory.
    private IntPtr memoryDc;

    // The Windows bitmap that holds the picture.
    private IntPtr bitmap;

    // The bitmap that was in the drawing context before.
    private IntPtr previousBitmap;

    // A pointer to the bitmap's pixels.
    private IntPtr bits;

    // Creates the surface with its size.
    internal LayeredAccountSurface(int width, int height)
    {
        this.width = width;
        this.height = height;
        pixels = new byte[width * height * 4];
        memoryDc = CreateCompatibleDC(IntPtr.Zero);
        if (memoryDc == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        BitmapInfo info = new()
        {
            header = new BitmapInfoHeader
            {
                size = (uint)Marshal.SizeOf<BitmapInfoHeader>(), width = width, height = -height,
                planes = 1, bitCount = 32
            }
        };
        bitmap = CreateDIBSection(memoryDc, ref info, 0, out bits, IntPtr.Zero, 0);
        if (bitmap == IntPtr.Zero || bits == IntPtr.Zero)
        {
            int error = Marshal.GetLastWin32Error();
            Dispose();
            throw new System.ComponentModel.Win32Exception(error);
        }
        previousBitmap = SelectObject(memoryDc, bitmap);
        if (previousBitmap == IntPtr.Zero || previousBitmap == new IntPtr(-1))
        {
            int error = Marshal.GetLastWin32Error();
            previousBitmap = IntPtr.Zero;
            Dispose();
            throw new System.ComponentModel.Win32Exception(error);
        }
    }

    // Copies a picture onto the surface.
    internal void copy(Bitmap source)
    {
        BitmapData data = source.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            int rowBytes = width * 4;
            for (int row = 0; row < height; row++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0, row * data.Stride), pixels, row * rowBytes, rowBytes);
            }
            Marshal.Copy(pixels, 0, bits, pixels.Length);
        }
        finally
        {
            source.UnlockBits(data);
        }
    }

    // Shows the surface in the window at a place and with an opacity. Returns false when it fails.
    internal bool show(IntPtr window, Point location, byte opacity)
    {
        NativePoint destination = new() { x = location.X, y = location.Y };
        NativePoint source = new();
        NativeSize size = new() { width = width, height = height };
        BlendFunction blend = new() { sourceConstantAlpha = opacity, alphaFormat = 1 };
        return UpdateLayeredWindow(window, IntPtr.Zero, ref destination, ref size, memoryDc, ref source, 0, ref blend, 2);
    }

    // Frees the Windows drawing objects.
    public void Dispose()
    {
        if (memoryDc != IntPtr.Zero && previousBitmap != IntPtr.Zero) SelectObject(memoryDc, previousBitmap);
        if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
        if (memoryDc != IntPtr.Zero) DeleteDC(memoryDc);
        previousBitmap = IntPtr.Zero;
        bitmap = IntPtr.Zero;
        memoryDc = IntPtr.Zero;
        bits = IntPtr.Zero;
    }

    // A point on the screen, as Windows expects it.
    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int x; public int y; }

    // A width and a height, as Windows expects them.
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize { public int width; public int height; }

    // The settings for blending the picture with what is behind it.
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct BlendFunction { public byte blendOp; public byte blendFlags; public byte sourceConstantAlpha; public byte alphaFormat; }

    // The header that describes a bitmap to Windows.
    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint size;
        public int width, height;
        public ushort planes, bitCount;
        public uint compression, sizeImage;
        public int xPixelsPerMeter, yPixelsPerMeter;
        public uint coloursUsed, coloursImportant;
    }
    // The description of a bitmap, as Windows expects it.
    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo { public BitmapInfoHeader header; public uint colours; }

    // The Windows function that creates a drawing context in memory.
    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateCompatibleDC(IntPtr dc);

    // The Windows function that creates a bitmap with direct access to its pixels.
    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage, out IntPtr bits, IntPtr section, uint offset);

    // The Windows function that selects an object into a drawing context.
    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);

    // The Windows function that deletes a bitmap.
    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr obj);

    // The Windows function that deletes a drawing context.
    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(IntPtr dc);
    
    // The Windows function that draws a window with per-pixel transparency.
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr destinationDc, ref NativePoint destination,
        ref NativeSize size, IntPtr sourceDc, ref NativePoint source, uint colourKey, ref BlendFunction blend, uint flags);
}
