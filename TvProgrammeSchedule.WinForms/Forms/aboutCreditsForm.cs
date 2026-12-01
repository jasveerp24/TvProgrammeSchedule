namespace TvProgrammeSchedule.WinForms.Forms;

internal sealed class aboutCreditsForm : Form
{
    public aboutCreditsForm()
    {
        popupStyle.configure(this, "ChannelGuru - About / Credits", new Size(580, 438));
        DoubleBuffered = true;

        TableLayoutPanel layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 92));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));

        Panel header = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Navy, Margin = Padding.Empty };
        Panel appIcon = popupStyle.createIconTile("tv", "white", Ui.Blue);
        appIcon.Location = new Point(22, 22);
        Label appName = Ui.Label("ChannelGuru", 20, true);
        appName.Font = Ui.DisplayFont(20);
        appName.ForeColor = Color.White;
        appName.Location = new Point(82, 15);
        Label appSubtitle = Ui.Label("TV Programme Scheduling System", 10, false);
        appSubtitle.ForeColor = Color.White;
        appSubtitle.Location = new Point(84, 51);
        header.Controls.AddRange(new Control[] { appIcon, appName, appSubtitle });
        layout.Controls.Add(header, 0, 0);

        Panel body = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Margin = Padding.Empty };
        Label description = Ui.Label("A television programme scheduling and catalogue management application.", 10, false);
        description.MaximumSize = new Size(536, 0);
        description.Location = new Point(22, 18);
        Label version = Ui.Label("Version " + Application.ProductVersion, 9, false);
        version.ForeColor = Ui.Muted;
        version.Location = new Point(22, 58);
        Label servicesTitle = Ui.Label("External services and attribution", 12, true);
        servicesTitle.Location = new Point(22, 91);

        Panel attribution = Ui.Card();
        attribution.Location = new Point(22, 120);
        attribution.Size = new Size(536, 113);
        Image? providerLogo = Ui.Icon("tmdb", "official");
        if (providerLogo != null)
        {
            PictureBox logo = new PictureBox
            {
                Image = providerLogo, SizeMode = PictureBoxSizeMode.Zoom,
                Location = new Point(12, 12), Size = new Size(106, 44),
                AccessibleName = "The Movie Database logo"
            };
            attribution.Controls.Add(logo);
        }
        else
        {
            Label providerName = Ui.Label("TMDB", 12, true);
            providerName.ForeColor = Ui.Navy;
            providerName.Location = new Point(12, 20);
            attribution.Controls.Add(providerName);
        }
        Label providerDescription = Ui.Label("Catalogue data and audience ratings provided by The Movie Database (TMDB).", 9, false);
        providerDescription.MaximumSize = new Size(396, 0);
        providerDescription.Location = new Point(130, 10);
        Label notice = Ui.Label("This product uses the TMDB API but is not endorsed or certified by TMDB.", 9, false);
        notice.MaximumSize = new Size(396, 0);
        notice.Location = new Point(130, 46);
        TextBox website = popupLinks.createUrl("https://www.themoviedb.org");
        website.Location = new Point(130, 86);
        website.Width = 396;
        website.AccessibleName = "TMDB website: copy this address into your browser";
        attribution.Controls.AddRange(new Control[] { providerDescription, notice, website });
        Label credits = Ui.Label("Developed by the ChannelGuru development team.", 9, false);
        credits.ForeColor = Ui.Muted;
        credits.Location = new Point(22, 246);
        body.Controls.AddRange(new Control[] { description, version, servicesTitle, attribution, credits });
        layout.Controls.Add(body, 0, 1);

        FlowLayoutPanel footer = popupStyle.createFooter();
        Button closeButton = Ui.Button("OK", true);
        closeButton.DialogResult = DialogResult.OK;
        popupStyle.addAction(footer, closeButton, 0);
        layout.Controls.Add(footer, 0, 2);
        Controls.Add(layout);
        AcceptButton = closeButton;
        CancelButton = closeButton;
    }
}
