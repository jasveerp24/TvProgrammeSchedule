using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace TvProgrammeSchedule.WinForms.Forms;

internal sealed class AccountMenuPopup : Form
{
    private const int menuWidth = 248;
    private const int rowHeight = 46;
    private const int padding = 9;
    private const int shadowMargin = 14;
    private const int menuHeight = rowHeight * 3 + padding * 2;
    private const int surfaceWidth = menuWidth + shadowMargin * 2;
    private const int surfaceHeight = menuHeight + shadowMargin * 2;
    private readonly AccountMenu trigger;
    private readonly string[] titles = { "My Profile", "Settings", "Log Out" };
    private readonly Image?[] icons;
    private readonly Action[] actions;
    private readonly UiMotion movement;
    private readonly UiMotion hoverMotion;
    private readonly ContextMenuStrip fallback;
    private readonly float[] hoverLevels = new float[3];
    private LayeredAccountSurface? surface;
    private Point destination;
    private float openAmount;
    private bool wantsOpen;
    private bool closing;
    private bool restoreFocus;
    private bool renderingFailed;
    private bool disposed;
    private int selectedIndex = -1;
    private int pressedIndex = -1;
    private Action? pendingAction;
    private Form? observedOwner;

    internal bool isOpen => wantsOpen || fallback.Visible;
    internal bool isClosing => closing && Visible;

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

    private void showFallback()
    {
        wantsOpen = false;
        closing = false;
        fallback.ShowItemToolTips = PreferencesService.account.showTooltips;
        fallback.Show(trigger, new Point(trigger.Width, trigger.Height), ToolStripDropDownDirection.BelowLeft);
    }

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

    private void observeOwner(Form owner)
    {
        stopObservingOwner();
        observedOwner = owner;
        owner.Move += triggerMoved;
        owner.Resize += triggerMoved;
    }

    private void stopObservingOwner()
    {
        if (observedOwner == null) return;
        observedOwner.Move -= triggerMoved;
        observedOwner.Resize -= triggerMoved;
        observedOwner = null;
    }

    private void triggerMoved(object? sender, EventArgs e)
    {
        if (Visible && !disposed) hideImmediately(pendingAction != null);
    }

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

    private void useFallback()
    {
        bool reopen = wantsOpen;
        renderingFailed = true;
        hideImmediately(!reopen);
        surface?.Dispose();
        surface = null;
        if (reopen && !trigger.IsDisposed && trigger.Visible) showFallback();
    }

    private Rectangle bodyBounds() => new(shadowMargin, shadowMargin, menuWidth, menuHeight);

    private Rectangle rowBounds(int index)
    {
        return new Rectangle(shadowMargin + padding, shadowMargin + padding + index * rowHeight,
            menuWidth - padding * 2, rowHeight);
    }

    private int rowAt(Point position)
    {
        for (int index = 0; index < titles.Length; index++)
        {
            if (rowBounds(index).Contains(position)) return index;
        }
        return -1;
    }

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

    private void chooseRow(int index)
    {
        if (!wantsOpen || index < 0 || index >= actions.Length) return;
        pendingAction = actions[index];
        dismiss(true);
    }

    protected override void WndProc(ref Message message)
    {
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

    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e) { }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int index = rowAt(e.Location);
        if (index >= 0) Cursor = Cursors.Hand;
        else Cursor = Cursors.Default;
        selectRow(index);
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); selectRow(-1); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left) pressedIndex = rowAt(e.Location);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        int index = rowAt(e.Location);
        if (index >= 0 && index == pressedIndex) chooseRow(index);
        else if (!bodyBounds().Contains(e.Location)) dismiss(false);
        pressedIndex = -1;
    }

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

    private static bool leftButtonPressed()
    {
        // Native activation can precede the managed mouse-down event.
        int primaryButton = 0x01;
        if (SystemInformation.MouseButtonsSwapped) primaryButton = 0x02;
        return (Control.MouseButtons & MouseButtons.Left) != 0 || (GetAsyncKeyState(primaryButton) & 0x8000) != 0;
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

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

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!disposed && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            dismiss(true);
        }
        base.OnFormClosing(e);
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new PopupAccessibleObject(this);

    private sealed class PopupAccessibleObject : Control.ControlAccessibleObject
    {
        private readonly AccountMenuPopup popup;
        internal PopupAccessibleObject(AccountMenuPopup popup) : base(popup) { this.popup = popup; }
        public override AccessibleRole Role => AccessibleRole.MenuPopup;
        public override int GetChildCount() => popup.titles.Length;
        public override AccessibleObject? GetChild(int index)
        {
            if (index < 0 || index >= GetChildCount()) return null;
            return new RowAccessibleObject(popup, this, index);
        }
        public override AccessibleObject? GetFocused() => GetChild(popup.selectedIndex);
        public override AccessibleObject? GetSelected() => GetChild(popup.selectedIndex);
    }

    private sealed class RowAccessibleObject : AccessibleObject
    {
        private readonly AccountMenuPopup popup;
        private readonly AccessibleObject parent;
        private readonly int index;
        internal RowAccessibleObject(AccountMenuPopup popup, AccessibleObject parent, int index)
        { this.popup = popup; this.parent = parent; this.index = index; }
        public override string? Name { get => popup.titles[index]; set { } }
        public override AccessibleRole Role => AccessibleRole.MenuItem;
        public override AccessibleObject Parent => parent;
        public override Rectangle Bounds => popup.RectangleToScreen(popup.rowBounds(index));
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
        public override void DoDefaultAction() { popup.chooseRow(index); }
    }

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

internal sealed class LayeredAccountSurface : IDisposable
{
    private readonly int width;
    private readonly int height;
    private readonly byte[] pixels;
    private IntPtr memoryDc;
    private IntPtr bitmap;
    private IntPtr previousBitmap;
    private IntPtr bits;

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

    internal bool show(IntPtr window, Point location, byte opacity)
    {
        NativePoint destination = new() { x = location.X, y = location.Y };
        NativePoint source = new();
        NativeSize size = new() { width = width, height = height };
        BlendFunction blend = new() { sourceConstantAlpha = opacity, alphaFormat = 1 };
        return UpdateLayeredWindow(window, IntPtr.Zero, ref destination, ref size, memoryDc, ref source, 0, ref blend, 2);
    }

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

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int x; public int y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize { public int width; public int height; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct BlendFunction { public byte blendOp; public byte blendFlags; public byte sourceConstantAlpha; public byte alphaFormat; }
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
    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo { public BitmapInfoHeader header; public uint colours; }

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr destinationDc, ref NativePoint destination,
        ref NativeSize size, IntPtr sourceDc, ref NativePoint source, uint colourKey, ref BlendFunction blend, uint flags);
}
