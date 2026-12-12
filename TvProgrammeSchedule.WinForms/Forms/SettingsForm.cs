using System.Drawing.Drawing2D;

namespace TvProgrammeSchedule.WinForms.Forms;

// The Settings window. Changes are saved as soon as a switch or choice is changed.
internal sealed class SettingsForm : Form
{
    // Called after a setting has been saved, so the screens can update.
    private readonly Action preferencesChanged;

    // Actions that set each control to the saved value.
    private readonly List<Action> refreshControls = new();

    // The text that says whether the settings were saved.
    private readonly Label saveStatus = Ui.Label("Changes are saved automatically on this computer.", 9, false);
    
    // True while the controls are being set by code, so the changes are not saved again.
    private bool updating;

    // Creates the window and builds its sections.
    public SettingsForm(Action preferencesChanged)
    {
        this.preferencesChanged = preferencesChanged;
        BackColor = Ui.Background;
        DoubleBuffered = true;
        Panel scroll = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Ui.Background };
        TableLayoutPanel content = createStack(Ui.Background, new Padding(28, 14, 28, 24));
        content.Dock = DockStyle.None;
        scroll.Controls.Add(content);
        Controls.Add(scroll);
        scroll.Resize += delegate { fitContent(scroll, content); };
        addRow(content, buildHeading(), 12);
        addRow(content, buildAppearance(), 18);
        addRow(content, buildSchedule(), 18);
        addRow(content, buildWorkspace(), 18);
        addRow(content, buildRestore(), 0);
        fitContent(scroll, content);
        syncControls();
        if (PreferencesService.loadNotice != null)
        {
            saveStatus.Text = PreferencesService.loadNotice;
            saveStatus.ForeColor = Ui.Red;
        }
    }

    // Sizes the content to the window width, between 520 and 1120 pixels.
    private static void fitContent(Panel scroll, TableLayoutPanel content)
    {
        int width = Math.Max(520, Math.Min(1120, scroll.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 4));
        if (content.MinimumSize.Width != width)
        {
            content.MinimumSize = Size.Empty;
            content.MaximumSize = new Size(width, 0);
            content.MinimumSize = new Size(width, 0);
            content.Width = width;
        }
        int left = Math.Max(0, (scroll.ClientSize.Width - width - SystemInformation.VerticalScrollBarWidth) / 2);
        if (content.Left != left) content.Left = left;
    }

    // Builds the heading at the top of the window.
    private Panel buildHeading()
    {
        Panel heading = new() { Height = 92, BackColor = Ui.Background };
        Panel tile = PopupStyle.createIconTile("settings", "blue", Ui.PaleBlue);
        tile.Location = new Point(0, 4);
        Label title = Ui.Label("Settings", 20, true);
        title.Font = Ui.DisplayFont(20);
        title.Location = new Point(58, 0);
        Label description = Ui.Label("Personalise your ChannelGuru workspace.", 10, false);
        description.ForeColor = Ui.Muted;
        description.Location = new Point(60, 37);
        saveStatus.ForeColor = Ui.Muted;
        saveStatus.AutoSize = false;
        saveStatus.Height = 34;
        saveStatus.Location = new Point(60, 57);
        saveStatus.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        heading.Controls.AddRange(new Control[] { tile, title, description, saveStatus });
        saveStatus.Width = Math.Max(80, heading.Width - 65);
        heading.Resize += delegate { saveStatus.Width = Math.Max(80, heading.Width - 65); };
        return heading;
    }

    // Builds the Appearance section: animations, login background and logo glow.
    private TableLayoutPanel buildAppearance()
    {
        TableLayoutPanel section = createSection("Appearance & animations", "palette", "Device preferences · apply to everyone using this Windows account.");
        addToggle(section, "Enable interface animations", "Use animated transitions, hover effects and decorative motion.",
            () => PreferencesService.device.enableAnimations,
            value => save(PreferencesService.device with { enableAnimations = value }, PreferencesService.account));
        addToggle(section, "Animated login background", "Display moving broadcast signal waves when signing in.",
            () => PreferencesService.device.animatedLoginBackground,
            value => save(PreferencesService.device with { animatedLoginBackground = value }, PreferencesService.account),
            () => PreferencesService.device.enableAnimations);
        addToggle(section, "Logo glow", "Animate the TV symbol on Login and About / Credits.",
            () => PreferencesService.device.logoGlow,
            value => save(PreferencesService.device with { logoGlow = value }, PreferencesService.account),
            () => PreferencesService.device.enableAnimations);
        return section;
    }

    // Builds the Schedule section: current-time marker, live highlight, jump to current time and clock format.
    private TableLayoutPanel buildSchedule()
    {
        TableLayoutPanel section = createSection("Schedule preferences", "calendar-clock", "Personal preferences · for your signed-in account on this computer.");
        addToggle(section, "Show current-time marker", "Display the red time bar in the schedule and Home timeline.",
            () => PreferencesService.account.showCurrentTimeMarker,
            value => save(PreferencesService.device, PreferencesService.account with { showCurrentTimeMarker = value }));
        addToggle(section, "Highlight live broadcasts", "Use stronger colours on the schedule for currently airing programmes.",
            () => PreferencesService.account.highlightLiveBroadcasts,
            value => save(PreferencesService.device, PreferencesService.account with { highlightLiveBroadcasts = value }));
        addToggle(section, "Jump to current time automatically", "Open today's schedule at the current hour.",
            () => PreferencesService.account.jumpToCurrentTime,
            value => save(PreferencesService.device, PreferencesService.account with { jumpToCurrentTime = value }));
        addChoice(section, "Time format", "Choose the clock and broadcast time display.",
            new[] { "24-hour (18:30)", "12-hour (6:30 PM)" }, new[] { "24", "12" },
            () => PreferencesService.account.timeFormat,
            value => save(PreferencesService.device, PreferencesService.account with { timeFormat = value }));
        return section;
    }

    // Builds the Workspace section: the landing page, the card or list views and tooltips.
    private TableLayoutPanel buildWorkspace()
    {
        TableLayoutPanel section = createSection("Workspace preferences", "layout-dashboard", "Personal preferences · saved for your account.");
        addChoice(section, "Default landing page", "Choose the page displayed after signing in.",
            new[] { "Home", "TV Schedule", "Programmes", "Series", "Genres", "Channels" },
            new[] { "welcome", "schedule", "programmes", "series", "genres", "channels" },
            () => PreferencesService.account.defaultLandingPage,
            value => save(PreferencesService.device, PreferencesService.account with { defaultLandingPage = value }));
        addChoice(section, "Programme view", "Choose how the Programme catalogue opens.",
            new[] { "Cards", "Table" }, new[] { "cards", "table" },
            () => viewPreference(PreferencesService.account.programmeCards),
            value => save(PreferencesService.device, PreferencesService.account with { programmeCards = value == "cards" }));
        addChoice(section, "Series view", "Choose how the Series catalogue opens.",
            new[] { "Cards", "Table" }, new[] { "cards", "table" },
            () => viewPreference(PreferencesService.account.seriesCards),
            value => save(PreferencesService.device, PreferencesService.account with { seriesCards = value == "cards" }));
        addToggle(section, "Show tooltips", "Display additional information when hovering over controls.",
            () => PreferencesService.account.showTooltips,
            value => save(PreferencesService.device, PreferencesService.account with { showTooltips = value }));
        return section;
    }

    // Converts the card or table choice into its saved text value.
    private static string viewPreference(bool cards)
    {
        if (cards) return "cards";
        return "table";
    }

    // Builds the Restore section with the button that resets the preferences.
    private TableLayoutPanel buildRestore()
    {
        TableLayoutPanel section = createSection("Restore preferences", "rotate-ccw", "Reset this device's visual preferences and your account's personal settings. Other accounts’ personal settings and database records are not affected.");
        Button reset = Ui.IconButton("Restore defaults", "rotate-ccw", false, "muted");
        reset.Size = new Size(175, 38);
        reset.Anchor = AnchorStyles.Right;
        reset.Click += delegate
        {
            if (Feedback.Confirm(this, "Restore default preferences?",
                "This resets animations for this Windows account and personal preferences for your signed-in ChannelGuru account. Other accounts’ personal settings and database records are not affected.",
                "Restore", false, "rotate-ccw"))
            {
                if (save(new DevicePreferences(), new AccountPreferences()))
                {
                    Feedback.Success("Preferences restored", "Default preferences have been restored successfully on this computer.");
                }
            }
        };
        addRow(section, reset, 0);
        return section;
    }

    // Builds an empty vertical stack of rows.
    private static TableLayoutPanel createStack(Color background, Padding padding)
    {
        TableLayoutPanel stack = new RoundedSurfaceTable
        {
            ColumnCount = 1, RowCount = 0, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            GrowStyle = TableLayoutPanelGrowStyle.AddRows, BackColor = background, Padding = padding, Margin = Padding.Empty
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return stack;
    }

    // Adds a control to the bottom of a stack.
    private static void addRow(TableLayoutPanel stack, Control control, int bottom)
    {
        int row = stack.RowCount++;
        stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        control.Margin = new Padding(0, 0, 0, bottom);
        if (control is not Button) control.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        stack.Controls.Add(control, 0, row);
    }

    // Builds a section card with an icon, a title and a summary.
    private static TableLayoutPanel createSection(string title, string icon, string summary)
    {
        TableLayoutPanel section = createStack(Color.White, new Padding(22));
        Ui.RoundCorners(section, 14);
        if (section is RoundedSurfaceTable surface) surface.cornerBorder = Ui.Border;
        Panel header = new() { Height = 68, BackColor = Color.White };
        PictureBox tile = new RoundedSurfacePictureBox
        {
            BackColor = Ui.PaleBlue, Image = Ui.SmallIcon(icon, "blue", 23) ?? Ui.SmallIcon(icon, "muted", 23),
            SizeMode = PictureBoxSizeMode.CenterImage, Size = new Size(42, 42), Location = Point.Empty
        };
        Ui.RoundCorners(tile, 9);
        Label heading = Ui.Label(title, 14, true);
        heading.Location = new Point(54, 0);
        Label description = Ui.Label(summary, 9, false);
        description.ForeColor = Ui.Muted;
        description.AutoSize = false;
        description.Height = 38;
        description.Location = new Point(54, 27);
        header.Controls.AddRange(new Control[] { tile, heading, description });
        description.Width = Math.Max(60, header.Width - 55);
        header.Resize += delegate { description.Width = Math.Max(60, header.Width - 55); };
        addRow(section, header, 3);
        return section;
    }

    // Builds one row of a section: a title and description on the left and a control on the right.
    private static Panel preferenceRow(TableLayoutPanel section, string title, string description, Control editor)
    {
        Panel separator = new() { Height = 1, BackColor = Ui.Border };
        addRow(section, separator, 0);
        Panel row = new() { Height = 72, BackColor = Color.White };
        Label heading = Ui.Label(title, 10, true);
        heading.Location = new Point(0, 12);
        Label detail = Ui.Label(description, 9, false);
        detail.ForeColor = Ui.Muted;
        detail.AutoSize = false;
        detail.Height = 34;
        detail.Location = new Point(0, 34);
        editor.AccessibleName = title;
        editor.AccessibleDescription = description;
        row.Controls.AddRange(new Control[] { heading, detail, editor });
        void arrange()
        {
            editor.Location = new Point(Math.Max(0, row.Width - editor.Width - 2), (row.Height - editor.Height) / 2);
            detail.Width = Math.Max(60, editor.Left - 12);
        }
        row.Resize += delegate { arrange(); };
        addRow(section, row, 0);
        arrange();
        return row;
    }

    // Adds a row with an on/off switch.
    private void addToggle(TableLayoutPanel section, string title, string description, Func<bool> read, Action<bool> write, Func<bool>? enabled = null)
    {
        PreferenceToggle toggle = new();
        preferenceRow(section, title, description, toggle);
        refreshControls.Add(() => { toggle.Checked = read(); toggle.Enabled = enabled == null || enabled(); });
        toggle.CheckedChanged += delegate { if (!updating) write(toggle.Checked); };
    }

    // Adds a row with a drop-down choice.
    private void addChoice(TableLayoutPanel section, string title, string description, string[] labels, string[] values, Func<string> read, Action<string> write)
    {
        ComboBox choice = new()
        {
            DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat,
            Font = Ui.SharedFont("Segoe UI", 10), Width = 158, BackColor = Ui.Surface, ForeColor = Ui.Ink
        };
        choice.Items.AddRange(labels);
        Ui.LimitDropDown(choice);
        preferenceRow(section, title, description, choice);
        refreshControls.Add(() => { choice.SelectedIndex = Math.Max(0, Array.IndexOf(values, read())); });
        choice.SelectedIndexChanged += delegate { if (!updating && choice.SelectedIndex >= 0) write(values[choice.SelectedIndex]); };
    }

    // Sets every control to the saved value without saving again.
    private void syncControls()
    {
        updating = true;
        try
        {
            foreach (Action refresh in refreshControls) refresh();
        }
        finally
        {
            updating = false;
        }
    }

    // Saves the preferences and updates the status text. Returns true on success.
    private bool save(DevicePreferences device, AccountPreferences account)
    {
        bool saved = PreferencesService.trySave(device, account, out string message);
        if (saved)
        {
            saveStatus.Text = "Preferences saved on this computer.";
            saveStatus.ForeColor = Ui.Green;
            preferencesChanged();
        }
        else
        {
            saveStatus.Text = message;
            saveStatus.ForeColor = Ui.Red;
            Feedback.Warning(message);
        }
        syncControls();
        return saved;
    }
}

// An on/off switch whose knob slides when it changes.
internal sealed class PreferenceToggle : CheckBox
{
    // Runs the slide animation.
    private readonly UiMotion motion;
    // How far the knob has moved, from 0 (off) to 1 (on).
    private float amount;

    // Creates the switch with its size and animation.
    public PreferenceToggle()
    {
        AutoSize = false;
        Size = new Size(46, 28);
        Text = string.Empty;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        motion = new UiMotion(this);
        CheckedChanged += delegate
        {
            float start = amount;
            float target = 0;
            if (Checked) target = 1;
            motion.start(180, progress => { amount = start + (target - start) * progress; Invalidate(); });
        };
    }

    // Draws the track and the knob.
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics graphics = e.Graphics;
        graphics.Clear(Parent?.BackColor ?? Color.White);
        if (Width < 28 || Height < 22) return;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Color track = UiMotion.blend(Ui.InputBorder, Ui.Blue, amount);
        if (!Enabled) track = UiMotion.blend(track, Color.White, .5f);
        if (SystemInformation.HighContrast)
        {
            track = SystemColors.ControlDark;
            if (Checked) track = SystemColors.Highlight;
        }
        using GraphicsPath path = Ui.RoundedPath(new Rectangle(2, 3, Width - 5, Height - 7), 12);
        using SolidBrush brush = new(track);
        graphics.FillPath(brush, path);
        using SolidBrush thumb = new(Color.White);
        graphics.FillEllipse(thumb, 5 + amount * (Width - 27), 6, 15, 15);
        if (Focused && ShowFocusCues)
        {
            using Pen focus = new(Ui.Blue, 1.3f);
            using GraphicsPath outline = Ui.RoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), 13);
            graphics.DrawPath(focus, outline);
        }
    }
}
