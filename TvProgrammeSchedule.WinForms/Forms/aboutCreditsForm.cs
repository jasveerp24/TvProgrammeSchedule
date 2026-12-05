namespace TvProgrammeSchedule.WinForms.Forms;

internal sealed class aboutCreditsForm : Form
{
    private const int creditIconColumnWidth = 94;
    private readonly Panel scroll = new bufferedAboutPanel() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Ui.Background };
    private readonly List<(Label label, int inset)> wrappingLabels = new();
    private TableLayoutPanel? sections;

    public aboutCreditsForm()
    {
        Dock = DockStyle.Fill;
        BackColor = Ui.Background;
        DoubleBuffered = true;
        TableLayoutPanel page = new bufferedAboutStack()
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            Padding = new Padding(32, 10, 32, 20), BackColor = Ui.Background
        };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.Controls.Add(buildHeading(), 0, 0);
        page.Controls.Add(scroll, 0, 1);

        sections = createStack(Ui.Background, Padding.Empty);
        sections.Dock = DockStyle.None;
        sections.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        sections.Padding = new Padding(0, 0, 12, 18);
        scroll.Controls.Add(sections);
        addRow(sections, buildHero(), 24);
        addRow(sections, buildAbout(), 24);
        addRow(sections, buildCredits(), 24);
        addRow(sections, buildPolicies(), 0);
        Controls.Add(page);
        scroll.SizeChanged += delegate { fitText(); };
        Load += delegate { fitText(); };
        fitText();
    }

    private static Panel buildHeading()
    {
        Panel heading = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
        Panel tile = popupStyle.createIconTile("info", "white", Ui.Blue);
        tile.Location = new Point(0, 8);
        Label title = Ui.Label("About / Credits", 18, true);
        title.Font = Ui.DisplayFont(18);
        title.Location = new Point(58, 4);
        Label subtitle = Ui.Label("Learn about ChannelGuru, its technology and data practices.", 9, false);
        subtitle.ForeColor = Ui.Muted;
        subtitle.Location = new Point(60, 40);
        heading.Controls.AddRange(new Control[] { tile, title, subtitle });
        return heading;
    }

    private TableLayoutPanel buildHero()
    {
        TableLayoutPanel hero = createStack(Ui.Navy, new Padding(26));
        Ui.RoundCorners(hero, 15);
        Panel brand = new() { Height = 96, Dock = DockStyle.Top, BackColor = Ui.Navy };
        glowAnimation tile = new(Ui.SmallIcon("tv", "white", 38), Ui.Blue, ColorTranslator.FromHtml("#BFE8FF"), 60, 3600, 0, iconOnly: true)
        { BackColor = Ui.Navy, Location = new Point(-10, 0) };
        tile.VisibleChanged += delegate { if (tile.Visible) tile.start(); };
        Load += delegate { tile.start(); };
        Label title = Ui.Label("ChannelGuru", 21, true);
        title.Font = Ui.DisplayFont(21);
        title.ForeColor = Color.White;
        title.Location = new Point(96, 12);
        Label subtitle = Ui.Label("TV Programme Scheduling System", 10, false);
        subtitle.ForeColor = ColorTranslator.FromHtml("#BFDBFE");
        subtitle.Location = new Point(98, 52);
        brand.Controls.AddRange(new Control[] { tile, title, subtitle });
        addRow(hero, brand, 12);
        addText(hero, "Plan broadcasts, manage television catalogues and monitor schedules in one workspace.", 10, false, Color.White, 14);
        addText(hero, "Version " + Application.ProductVersion.Split('+')[0] + "  •  Middlesex University · CST2550", 9, false,
            ColorTranslator.FromHtml("#BFDBFE"), 0);
        return hero;
    }

    private TableLayoutPanel buildAbout()
    {
        TableLayoutPanel section = createSection("About ChannelGuru", "info", "muted");
        addText(section, "A desktop scheduling and catalogue workspace developed for CST2550 group coursework.", 10, false, Ui.Ink, 12);
        TableLayoutPanel features = new()
        {
            ColumnCount = 2, RowCount = 3, Dock = DockStyle.Top, Height = 420, Margin = Padding.Empty
        };
        features.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        features.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        for (int index = 0; index < 3; index++) features.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / 3));
        addFeature(features, 0, 0, "calendar-days", "blue", "Broadcast scheduling", "Plan and organise daily broadcasts.");
        addFeature(features, 1, 0, "clapperboard", "blue", "Programme & series management", "Maintain your programme library.");
        addFeature(features, 0, 1, "radio-tower", "blue", "Channel & genre management", "Organise channels and genres.");
        addFeature(features, 1, 1, "users", "blue", "Role-based access", "Manage authorised user access.");
        addFeature(features, 0, 2, "database", "blue", "Catalogue integration", "Import and maintain metadata.");
        addFeature(features, 1, 2, "clock", "blue", "Live broadcast monitoring", "Track currently airing programmes.");
        addRow(section, features, 0);
        return section;
    }

    private static void addFeature(TableLayoutPanel features, int column, int row, string icon, string colour, string text, string description)
    {
        Color background = ColorTranslator.FromHtml("#F1F6FD");
        if (column == 1) background = ColorTranslator.FromHtml("#F0FAFB");
        cardHoverAnimation tile = new(text, description, icon, null, background, 4);
        features.Controls.Add(tile, column, row);
    }

    private TableLayoutPanel buildCredits()
    {
        TableLayoutPanel section = createSection("Credits & acknowledgements", "award", "blue");
        Image? logo = Ui.Icon("tmdb", "square");
        Panel provider = new() { Size = new Size(84, 68), BackColor = Color.White };
        PictureBox providerLogo = new()
        {
            Image = logo, SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(80, 65),
            AccessibleName = "The Movie Database logo"
        };
        provider.Controls.Add(providerLogo);
        Ui.centreChild(provider, providerLogo);
        addCredit(section, provider, "The Movie Database (TMDB)",
            "Catalogue metadata and audience ratings. This product uses the TMDB API but is not endorsed or certified by TMDB.",
            "https://www.themoviedb.org");
        addDivider(section);
        addCredit(section, creditIcon("shapes", "blue"), "Lucide Icons",
            "Interface icons by Lucide contributors, with portions derived from Feather by Cole Bemis. See Lucide for its open-source license.",
            "https://lucide.dev");
        addDivider(section);
        addCredit(section, creditIcon("monitor", "blue"), "Microsoft .NET & Windows Forms",
            "Desktop application framework.", null);
        addDivider(section);
        addCredit(section, creditIcon("database", "blue"), "Entity Framework Core & SQL Server",
            "Data access and application record storage.", null);
        addDivider(section);
        addCredit(section, creditIcon("graduation-cap", "blue"), "ChannelGuru development team",
            "Middlesex University · CST2550 Software Engineering Management and Development.", null);
        return section;
    }

    private static Panel creditIcon(string icon, string colour)
    {
        Color background = Ui.PaleBlue;
        if (colour == "white") background = Ui.Blue;
        Panel tile = popupStyle.createIconTile(icon, colour, background);
        tile.Size = new Size(48, 48);
        return tile;
    }

    private void addCredit(TableLayoutPanel section, Control icon, string title, string description, string? url)
    {
        TableLayoutPanel row = new()
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2,
            RowCount = 1, Margin = Padding.Empty, Dock = DockStyle.Top
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, creditIconColumnWidth));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        icon.Anchor = AnchorStyles.Top;
        icon.Margin = new Padding(0, 1, 10, 0);
        row.Controls.Add(icon, 0, 0);
        TableLayoutPanel body = createStack(Color.White, Padding.Empty);
        addText(body, title, 12, true, Ui.Navy, 8, creditIconColumnWidth);
        addText(body, description, 10, false, Ui.Muted, 8, creditIconColumnWidth);
        if (url != null) addRow(body, createCreditLink(url), 0);
        row.Controls.Add(body, 1, 0);
        addRow(section, row, 8);
    }

    private TableLayoutPanel buildPolicies()
    {
        TableLayoutPanel section = createSection("Data & privacy policies", "shield-check", "blue");
        addText(section, "Coursework data-handling notice, not a production privacy policy or guarantee of legal compliance.", 10, false, Ui.Muted, 18);
        policyAccordionHost policyRows = new();
        Button toggleAll = Ui.Button("Expand all", false);
        toggleAll.Height = 34;
        toggleAll.Click += delegate
        {
            policyRows.setAllExpanded(!policyRows.allExpanded);
        };
        addRow(section, toggleAll, 14);
        addPolicy(policyRows, "Data collection and usage", "Account and scheduling records.", "ChannelGuru stores account identifiers, usernames, roles, account status and creation dates, along with password hashes. Programme, series, genre, channel and broadcast records support scheduling. Broadcasts also record the account that created them.", "database", "blue");
        addPolicy(policyRows, "Account security", "Password protection and login lockout.", "Passwords are verified using salted PBKDF2-SHA256 hashes. Repeated incorrect login attempts trigger a temporary lockout.", "lock-keyhole", "blue");
        addPolicy(policyRows, "Access control", "Responsibilities and role-based permissions.", "Signed-in users can view schedules; administrators and schedulers have management permissions as defined by their roles. User and channel administration is restricted to administrators.", "shield-check", "blue");
        addPolicy(policyRows, "Storage and retention", "SQL Server storage and account management.", "Application records are stored in the configured SQL Server database. Administrators can manage accounts using the existing user management tools, subject to database constraints. This coursework version does not define a fixed retention period or automated data erasure policy. Contact the project or database administrator about account data and retention.", "server", "blue");
        addPolicy(policyRows, "Third-party services", "Catalogue data and responsible token handling.", "Catalogue operations request metadata from TMDB over HTTPS using a bearer access token. The catalogue requests do not include ChannelGuru login passwords. A replacement token entered in Catalogue Manager is configured for the current application process after validation. Do not share API tokens or include them in source control. TMDB handles its own service data under its policies.", "globe", "blue");
        addPolicy(policyRows, "Acceptable use", "Protect credentials and respect access restrictions.", "Use only your authorised account. Protect your password and API credentials, respect third-party content and attribution requirements, and do not attempt to bypass permissions or interfere with other users' schedules. Report suspected problems to the project team or administrator.", "file-check", "blue");
        addPolicy(policyRows, "Privacy and data enquiries", "Contact the project team or system administrator.", "Contact the ChannelGuru project team or your system administrator. No new data collection or external service is introduced by this page.", "message-square", "blue");
        policyRows.expandedChanged += delegate
        {
            toggleAll.Text = "Expand all";
            if (policyRows.allExpanded) toggleAll.Text = "Collapse all";
        };
        addRow(section, policyRows, 0);
        return section;
    }

    private static void addPolicy(policyAccordionHost host, string title, string summary, string description, string iconName, string iconColour)
    {
        policyAccordionAnimation row = new(title, summary, description, iconName, iconColour);
        host.addPolicy(row);
    }

    private static LinkLabel createCreditLink(string url)
    {
        LinkLabel link = new() { Text = url + "  ↗", AutoSize = true, LinkColor = Ui.Blue,
            ActiveLinkColor = Ui.HoverBlue, Font = Ui.SharedFont("Segoe UI", 10), LinkBehavior = LinkBehavior.HoverUnderline };
        link.LinkClicked += delegate
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception) { Feedback.Warning("Unable to open the website. Copy the address into your browser."); }
        };
        link.ContextMenuStrip = new ContextMenuStrip();
        link.ContextMenuStrip.Items.Add("Copy website address", null, delegate
        {
            try { Clipboard.SetText(url); }
            catch (Exception) { Feedback.Warning("Unable to copy the address. Please try again."); }
        });
        link.Disposed += delegate { link.ContextMenuStrip?.Dispose(); };
        return link;
    }

    private static TableLayoutPanel createStack(Color colour, Padding padding)
    {
        TableLayoutPanel stack = new bufferedAboutStack()
        {
            Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1, RowCount = 0, BackColor = colour, Padding = padding, Margin = Padding.Empty
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return stack;
    }

    private static TableLayoutPanel createSection(string title, string iconName, string iconColour)
    {
        TableLayoutPanel section = createStack(Color.White, new Padding(26));
        Ui.RoundCorners(section, 14);
        ((roundedSurfaceTable)section).cornerBorder = Ui.Border;
        Panel heading = new() { Height = 48, BackColor = Color.White };
        Panel tile = popupStyle.createIconTile(iconName, iconColour, Ui.PaleBlue);
        if (iconColour == "white") tile.BackColor = Ui.Blue;
        tile.Size = new Size(34, 34);
        tile.Location = new Point(0, 0);
        Label label = Ui.Label(title, 15, true);
        label.Font = Ui.DisplayFont(14);
        label.Location = new Point(46, 4);
        heading.Controls.AddRange(new Control[] { tile, label });
        addRow(section, heading, 18);
        return section;
    }

    private static void addRow(TableLayoutPanel stack, Control control, int spacing)
    {
        int index = stack.RowCount++;
        stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        control.Margin = new Padding(0, 0, 0, spacing);
        control.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        stack.Controls.Add(control, 0, index);
    }

    private void addText(TableLayoutPanel stack, string text, int size, bool bold, Color colour, int spacing, int inset = 0)
    {
        Label label = Ui.Label(text, size, bold);
        label.ForeColor = colour;
        wrappingLabels.Add((label, inset));
        addRow(stack, label, spacing);
    }

    private static void addDivider(TableLayoutPanel stack)
    {
        Panel line = new() { Height = 1, BackColor = Ui.Border };
        line.Margin = new Padding(0, 16, 0, 16);
        int index = stack.RowCount++;
        stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        line.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        stack.Controls.Add(line, 0, index);
    }

    private void fitText()
    {
        if (sections == null) return;
        int available = Math.Max(100, scroll.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 8);
        int contentWidth = Math.Min(1120, available);
        sections.MinimumSize = Size.Empty;
        sections.MaximumSize = new Size(contentWidth, 0);
        sections.MinimumSize = new Size(contentWidth, 0);
        sections.Width = contentWidth;
        sections.Left = Math.Max(0, (available - contentWidth) / 2);
        int width = Math.Max(100, contentWidth - 78);
        foreach (var item in wrappingLabels)
        {
            int textWidth = Math.Max(80, width - item.inset);
            if (item.label.MaximumSize.Width != textWidth) item.label.MaximumSize = new Size(textWidth, 0);
        }
    }
}

internal sealed class bufferedAboutPanel : Panel
{
    public bufferedAboutPanel()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
}

internal sealed class bufferedAboutStack : roundedSurfaceTable
{
    public bufferedAboutStack()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
}
