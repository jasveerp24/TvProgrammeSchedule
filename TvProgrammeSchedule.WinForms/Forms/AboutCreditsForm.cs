namespace TvProgrammeSchedule.WinForms.Forms;

// The About / Credits page: what ChannelGuru is, who made it, the sources it uses and its policies.
internal sealed class AboutCreditsForm : Form
{
    // The width of the icon column in the credits list, in pixels.
    private const int creditIconColumnWidth = 94;

    // The scrolling area that holds the page.
    private readonly Panel scroll = new BufferedAboutPanel() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Ui.Background };
    private readonly List<(Label label, int inset)> wrappingLabels = new();

    // The panel inside the scroll area that holds the sections.
    private readonly Panel content = new BufferedAboutPanel { BackColor = Ui.Background };

    // The stack of sections.
    private TableLayoutPanel? sections;

    // The section that holds the policies.
    private RoundedSurfacePanel? policySection;

    // The header row of the policies section.
    private TableLayoutPanel? policyHeader;

    // The list of policies that open and close.
    private PolicyAccordionHost? policyRows;

    // True while the text is being fitted to the width, to stop a repeat.
    private bool fitting;
    
    // True while the content is being arranged, to stop a repeat.
    private bool arranging;

    // Creates the page and builds its sections.
    public AboutCreditsForm()
    {
        Dock = DockStyle.Fill;
        BackColor = Ui.Background;
        DoubleBuffered = true;
        sections = createStack(Ui.Background, Padding.Empty);
        sections.Dock = DockStyle.None;
        sections.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        scroll.Controls.Add(content);
        content.Controls.Add(sections);
        addRow(sections, buildHeading(), 12);
        addRow(sections, buildHero(), 24);
        addRow(sections, buildAbout(), 24);
        addRow(sections, buildCredits(), 0);
        policySection = buildPolicies();
        content.Controls.Add(policySection);
        sections.SizeChanged += delegate { arrangeContent(); };
        Controls.Add(scroll);
        scroll.SizeChanged += delegate { fitText(); };
        Load += delegate { fitText(); };
        fitText();
    }

    // Builds the page heading.
    private static Panel buildHeading()
    {
        Panel heading = new() { Height = 70, BackColor = Ui.Background, Margin = Padding.Empty };
        Panel tile = PopupStyle.createIconTile("info", "blue", Ui.PaleBlue);
        tile.Location = new Point(0, 4);
        Label title = Ui.Label("About / Credits", 20, true);
        title.Font = Ui.DisplayFont(20);
        title.Location = new Point(58, 0);
        Label subtitle = Ui.Label("Learn about ChannelGuru, its technology and data practices.", 10, false);
        subtitle.ForeColor = Ui.Muted;
        subtitle.Location = new Point(60, 37);
        heading.Controls.AddRange(new Control[] { tile, title, subtitle });
        return heading;
    }

    // Builds the dark introduction banner at the top.
    private TableLayoutPanel buildHero()
    {
        TableLayoutPanel hero = createStack(Ui.Navy, new Padding(26));
        Ui.RoundCorners(hero, 15);
        Panel brand = new() { Height = 96, Dock = DockStyle.Top, BackColor = Ui.Navy };
        GlowAnimation tile = new(Ui.SmallIcon("tv", "white", 38), Ui.Blue, ColorTranslator.FromHtml("#BFE8FF"), 60, 3600, 0, iconOnly: true)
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

    // Builds the "About ChannelGuru" section.
    private TableLayoutPanel buildAbout()
    {
        TableLayoutPanel section = createSection("About ChannelGuru", "info", "blue");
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
        addFeature(features, 0, 2, "layers", "blue", "Catalogue integration", "Import and maintain metadata.");
        addFeature(features, 1, 2, "activity", "blue", "Live broadcast monitoring", "Track currently airing programmes.");
        addRow(section, features, 0);
        return section;
    }

    // Adds one feature tile to the grid of features.
    private static void addFeature(TableLayoutPanel features, int column, int row, string icon, string colour, string text, string description)
    {
        Color background = ColorTranslator.FromHtml("#F1F6FD");
        if (column == 1) background = ColorTranslator.FromHtml("#F0FAFB");
        CardHoverAnimation tile = new(text, description, icon, null, background, 4);
        features.Controls.Add(tile, column, row);
    }

    // Builds the credits and acknowledgements, including the TMDB attribution.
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
            "Catalogue metadata, audience ratings and artwork. This product uses the TMDB API but is not endorsed or certified by TMDB.",
            "https://www.themoviedb.org");
        addDivider(section);
        addCredit(section, creditIcon("sparkles", "blue"), "Google Gemini & Semantic Kernel",
            "AI-assisted catalogue criteria interpretation and tool orchestration.", "https://ai.google.dev");
        addDivider(section);
        addCredit(section, creditIcon("palette", "blue"), "Lucide Icons",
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

    // Builds the round icon tile for a credit.
    private static Panel creditIcon(string icon, string colour)
    {
        Color background = Ui.PaleBlue;
        if (colour == "white") background = Ui.Blue;
        Panel tile = PopupStyle.createIconTile(icon, colour, background);
        tile.Size = new Size(48, 48);
        return tile;
    }

    // Adds one credit row with an icon, a title, a description and an optional link.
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

    // Builds the policies section with its "expand all" control.
    private RoundedSurfacePanel buildPolicies()
    {
        RoundedSurfacePanel section = new() { BackColor = Color.White, cornerRadius = 14, cornerBorder = Ui.Border };
        TableLayoutPanel header = createSection("Data & privacy policies", "shield-check", "blue");
        ((RoundedSurfaceTable)header).cornerRadius = 0;
        ((RoundedSurfaceTable)header).cornerBorder = Color.Empty;
        header.Padding = Padding.Empty;
        header.Dock = DockStyle.None;
        header.Location = new Point(26, 26);
        header.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        section.Controls.Add(header);
        policyHeader = header;
        addText(header, "Coursework data-handling notice, not a production privacy policy or guarantee of legal compliance.", 10, false, Ui.Muted, 18);
        PolicyAccordionHost rows = new();
        policyRows = rows;
        Button toggleAll = Ui.Button("Expand all", false);
        toggleAll.Height = 34;
        toggleAll.Click += delegate
        {
            rows.setAllExpanded(!rows.allExpanded);
        };
        addRow(header, toggleAll, 14);
        addPolicy(rows, "Data collection and usage", "Account and scheduling records.", "ChannelGuru stores account identifiers, usernames, roles, account status and creation dates, along with password hashes. Programme, series, genre, channel and broadcast records support scheduling. Broadcasts also record the account that created them.", "database", "blue");
        addPolicy(rows, "Account security", "Password protection and login lockout.", "Passwords are verified using salted PBKDF2-SHA256 hashes. Repeated incorrect login attempts trigger a temporary lockout.", "lock-keyhole", "blue");
        addPolicy(rows, "Access control", "Responsibilities and role-based permissions.", "Signed-in users can view schedules; administrators and schedulers have management permissions as defined by their roles. User and channel administration is restricted to administrators.", "shield-check", "blue");
        addPolicy(rows, "Storage and retention", "SQL Server storage and account management.", "Application records are stored in the configured SQL Server database. Administrators can manage accounts using the existing user management tools, subject to database constraints. Visual preferences are stored in a local JSON file for this Windows account, with personal settings scoped to the signed-in account and configured database. The preferences file contains no passwords or API tokens. Imported artwork references and custom artwork are stored with catalogue data in SQL Server; downloaded TMDB images may be cached on this computer. This coursework version does not define a fixed retention period or automated data erasure policy. Contact the project or database administrator about account data and retention.", "server", "blue");
        addPolicy(rows, "Third-party services", "Catalogue data, AI instructions and credential handling.", "Catalogue operations request metadata and artwork from TMDB over HTTPS. When the AI agent is used, import criteria and optional instructions are sent to Google Gemini. Do not include personal or confidential information in those instructions. API credentials are read from local environment configuration, not entered in Catalogue Manager. Do not share API keys or commit them to source control. TMDB and Google handle their service data under their own policies.", "globe", "blue");
        addPolicy(rows, "Acceptable use", "Protect credentials and respect access restrictions.", "Use only your authorised account. Protect your password and API credentials, respect third-party content and attribution requirements, and do not attempt to bypass permissions or interfere with other users' schedules. Report suspected problems to the project team or administrator.", "file-check", "blue");
        PolicyAccordionAnimation contactRow = addPolicy(rows, "Privacy and data enquiries", "Contact ChannelGuru management or your system administrator.", "Contact the ChannelGuru project team or your system administrator. No new data collection or external service is introduced by this page.\n\nManagement contact: Tommy\nEmail: tommy2550@gmail.com\nTelephone: +230 58286755", "message-square", "blue");
        ContextMenuStrip contactMenu = new();
        contactMenu.Items.Add("Copy email address", null, delegate { copyContactDetail("tommy2550@gmail.com"); });
        contactMenu.Items.Add("Copy telephone number", null, delegate { copyContactDetail("+230 58286755"); });
        contactRow.ContextMenuStrip = contactMenu;
        contactRow.Disposed += delegate { contactMenu.Dispose(); };
        rows.expandedChanged += delegate
        {
            toggleAll.Text = "Expand all";
            if (rows.allExpanded) toggleAll.Text = "Collapse all";
        };
        section.Controls.Add(rows);
        rows.Location = new Point(26, header.Bottom);
        rows.SizeChanged += delegate { arrangeContent(); };
        header.SizeChanged += delegate { arrangeContent(); };
        return section;
    }

    // Adds one policy row to the list.
    private static PolicyAccordionAnimation addPolicy(PolicyAccordionHost host, string title, string summary, string description, string iconName, string iconColour)
    {
        PolicyAccordionAnimation row = new(title, summary, description, iconName, iconColour);
        host.addPolicy(row);
        return row;
    }

    // Copies a contact detail to the clipboard. Does nothing when the clipboard is busy.
    private static void copyContactDetail(string value)
    {
        try
        {
            Clipboard.SetText(value);
        }
        catch (Exception)
        {
            Feedback.Warning("Unable to copy the contact detail. Please try again.");
        }
    }

    // Creates a clickable link that opens the address in the browser.
    private static LinkLabel createCreditLink(string url)
    {
        LinkLabel link = new() { Text = url + "  ↗", AutoSize = true, LinkColor = Ui.Blue,
            ActiveLinkColor = Ui.HoverBlue, Font = Ui.SharedFont("Segoe UI", 10), LinkBehavior = LinkBehavior.HoverUnderline };
        link.LinkClicked += delegate
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception)
            {
                Feedback.Warning("Unable to open the website. Copy the address into your browser.");
            }
        };
        link.ContextMenuStrip = new ContextMenuStrip();
        link.ContextMenuStrip.Items.Add("Copy website address", null, delegate
        {
            try
            {
                Clipboard.SetText(url);
            }
            catch (Exception)
            {
                Feedback.Warning("Unable to copy the address. Please try again.");
            }
        });
        link.Disposed += delegate { link.ContextMenuStrip?.Dispose(); };
        return link;
    }

    // Creates an empty vertical stack with a background colour and padding.
    private static TableLayoutPanel createStack(Color colour, Padding padding)
    {
        TableLayoutPanel stack = new BufferedAboutStack()
        {
            Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1, RowCount = 0, BackColor = colour, Padding = padding, Margin = Padding.Empty
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return stack;
    }

    // Creates a section card with an icon and a title.
    private static TableLayoutPanel createSection(string title, string iconName, string iconColour)
    {
        TableLayoutPanel section = createStack(Color.White, new Padding(26));
        Ui.RoundCorners(section, 14);
        ((RoundedSurfaceTable)section).cornerBorder = Ui.Border;
        Panel heading = new() { Height = 48, BackColor = Color.White };
        Panel tile = PopupStyle.createIconTile(iconName, iconColour, Ui.PaleBlue);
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

    // Adds a control to the bottom of a stack.
    private static void addRow(TableLayoutPanel stack, Control control, int spacing)
    {
        int index = stack.RowCount++;
        stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        control.Margin = new Padding(0, 0, 0, spacing);
        control.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        stack.Controls.Add(control, 0, index);
    }

    // Adds a paragraph of text to a stack.
    private void addText(TableLayoutPanel stack, string text, int size, bool bold, Color colour, int spacing, int inset = 0)
    {
        Label label = Ui.Label(text, size, bold);
        label.ForeColor = colour;
        wrappingLabels.Add((label, inset));
        addRow(stack, label, spacing);
    }

    // Adds a thin dividing line to a stack.
    private static void addDivider(TableLayoutPanel stack)
    {
        Panel line = new() { Height = 1, BackColor = Ui.Border };
        line.Margin = new Padding(0, 16, 0, 16);
        int index = stack.RowCount++;
        stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        line.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        stack.Controls.Add(line, 0, index);
    }

    // Sizes the text blocks so they wrap correctly at the current width.
    private void fitText()
    {
        if (sections == null || policySection == null || policyHeader == null || policyRows == null || fitting) return;
        fitting = true;
        try
        {
            // Match the Settings page's centred column and outer padding.
            int available = Math.Max(0, scroll.ClientSize.Width - SystemInformation.VerticalScrollBarWidth);
            int pageWidth = Math.Max(520, Math.Min(1120, available - 4));
            int contentWidth = pageWidth - 56;
            int width = Math.Max(100, contentWidth - 66);
            sections.SuspendLayout();
            policyHeader.SuspendLayout();
            try
            {
                foreach (var item in wrappingLabels)
                {
                    int textWidth = Math.Max(80, width - item.inset);
                    if (item.label.MaximumSize.Width != textWidth) item.label.MaximumSize = new Size(textWidth, 0);
                }
                content.Width = contentWidth;
                sections.MinimumSize = Size.Empty;
                sections.MaximumSize = new Size(contentWidth, 0);
                sections.MinimumSize = new Size(contentWidth, 0);
                sections.Width = contentWidth;
                int policyWidth = contentWidth;
                policySection.Width = policyWidth;
                policyHeader.MinimumSize = Size.Empty;
                int innerWidth = Math.Max(28, policyWidth - 52);
                policyHeader.MaximumSize = new Size(innerWidth, 0);
                policyHeader.MinimumSize = new Size(innerWidth, 0);
                policyHeader.Width = innerWidth;
                policyRows.Width = innerWidth;
            }
            finally
            {
                policyHeader.ResumeLayout(true);
                sections.ResumeLayout(true);
            }
            int left = Math.Max(0, (available - pageWidth) / 2) + 28;
            content.Location = new Point(left + scroll.AutoScrollPosition.X, 14 + scroll.AutoScrollPosition.Y);
        }
        finally
        {
            fitting = false;
        }
        arrangeContent();
    }

    // Places the sections one under the other for the current width.
    private void arrangeContent()
    {
        if (fitting || arranging || sections == null || policySection == null || policyHeader == null || policyRows == null) return;
        arranging = true;
        try
        {
            // Only the last section changes height during accordion animation.
            int policyTop = sections.Bottom + 24;
            if (policySection.Top != policyTop) policySection.Top = policyTop;
            int rowsTop = policyHeader.Bottom;
            if (policyRows.Top != rowsTop) policyRows.Top = rowsTop;
            int policyHeight = policyRows.Bottom + 26;
            if (policySection.Height != policyHeight) policySection.Height = policyHeight;
            int contentHeight = policySection.Bottom + 24;
            if (content.Height != contentHeight) content.Height = contentHeight;
        }
        finally
        {
            arranging = false;
        }
    }

}

// A panel that paints without flicker.
internal sealed class BufferedAboutPanel : Panel
{
    // Creates the panel with double buffering switched on.
    public BufferedAboutPanel()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
}

// A section stack that paints without flicker.
internal sealed class BufferedAboutStack : RoundedSurfaceTable
{
    // Creates the stack with double buffering switched on.
    public BufferedAboutStack()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
}
