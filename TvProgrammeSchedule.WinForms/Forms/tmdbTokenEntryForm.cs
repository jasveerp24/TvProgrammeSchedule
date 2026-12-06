namespace TvProgrammeSchedule.WinForms.Forms;

internal sealed class tmdbTokenEntryForm : Form
{
    private readonly TextBox tokenInput = Ui.TextBox("Enter TMDB access token");

    public tmdbTokenEntryForm()
    {
        popupStyle.configure(this, "ChannelGuru - Configure TMDB token", new Size(590, 350));
        BackColor = Ui.Background;
        DoubleBuffered = true;

        TableLayoutPanel layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        layout.Controls.Add(popupStyle.createHeader("ChannelGuru"), 0, 0);

        Panel body = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Margin = Padding.Empty };
        Panel icon = popupStyle.createIconTile("shield-check", "blue", Ui.PaleBlue);
        icon.Location = new Point(20, 18);
        Label heading = Ui.Label("TMDB API Read Access Token", 16, true);
        heading.Font = Ui.DisplayFont(16);
        heading.Location = new Point(80, 16);
        Label instructions = Ui.Label("Paste your Read Access Token from TMDB API settings.", 9, false);
        instructions.ForeColor = Ui.Muted;
        instructions.Location = new Point(81, 47);

        Panel tokenField = new roundedSurfacePanel
        {
            Location = new Point(20, 82), Size = new Size(550, 42), BackColor = Color.White
        };
        Ui.RoundCorners(tokenField, 8);
        PictureBox lockIcon = new PictureBox
        {
            Location = new Point(12, 12), Size = new Size(18, 18),
            Image = Ui.SmallIcon("key-round", "muted", 18), SizeMode = PictureBoxSizeMode.CenterImage
        };
        tokenInput.Location = new Point(40, 11);
        tokenInput.Width = 455;
        tokenInput.BorderStyle = BorderStyle.None;
        tokenInput.Font = Ui.SharedFont("Segoe UI", 10);
        tokenInput.UseSystemPasswordChar = true;
        tokenInput.AutoCompleteMode = AutoCompleteMode.None;
        tokenInput.AutoCompleteSource = AutoCompleteSource.None;
        tokenInput.AccessibleName = "TMDB API Read Access Token";
        tokenInput.TabIndex = 0;

        Button visibilityButton = Ui.Button("", false);
        visibilityButton.Location = new Point(510, 3);
        visibilityButton.Size = new Size(36, 36);
        visibilityButton.FlatAppearance.BorderSize = 0;
        visibilityButton.Image = Ui.SmallIcon("eye", "muted", 20);
        visibilityButton.AccessibleName = "Show token";
        visibilityButton.TabIndex = 1;
        ToolTip visibilityHint = preferencesService.createToolTip();
        visibilityHint.SetToolTip(visibilityButton, "Show token");
        visibilityButton.Click += delegate
        {
            if (tokenInput.UseSystemPasswordChar)
            {
                tokenInput.UseSystemPasswordChar = false;
                visibilityButton.Image = Ui.SmallIcon("eye-off", "blue", 20);
                visibilityButton.AccessibleName = "Hide token";
            }
            else
            {
                tokenInput.UseSystemPasswordChar = true;
                visibilityButton.Image = Ui.SmallIcon("eye", "muted", 20);
                visibilityButton.AccessibleName = "Show token";
            }
            visibilityHint.SetToolTip(visibilityButton, visibilityButton.AccessibleName);
        };
        tokenField.Paint += (sender, args) =>
        {
            Color borderColour = Ui.InputBorder;
            if (tokenInput.Focused || visibilityButton.Focused)
            {
                borderColour = Ui.Blue;
            }
            using (Pen border = new Pen(borderColour))
            using (System.Drawing.Drawing2D.GraphicsPath path = roundedSurfacePainter.outline(tokenField, 8))
            {
                args.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                args.Graphics.DrawPath(border, path);
            }
        };
        tokenInput.Enter += delegate { tokenField.Invalidate(); };
        tokenInput.Leave += delegate { tokenField.Invalidate(); };
        visibilityButton.Enter += delegate { tokenField.Invalidate(); };
        visibilityButton.Leave += delegate { tokenField.Invalidate(); };
        tokenField.Controls.AddRange(new Control[] { tokenInput, visibilityButton, lockIcon });
        tokenInput.SetBounds(40, Math.Max(0, (tokenField.Height - tokenInput.PreferredHeight) / 2),
            visibilityButton.Left - 48, tokenInput.PreferredHeight);

        Label securityNote = Ui.Label("Used only for this running application. Not saved to disk.\nDo not share your token. Clear your clipboard after pasting.", 9, false);
        securityNote.ForeColor = Ui.LabelInk;
        securityNote.Location = new Point(20, 137);
        securityNote.MaximumSize = new Size(550, 0);
        TextBox helpLink = popupLinks.createUrl("https://www.themoviedb.org/settings/api");
        Label helpLabel = Ui.Label("Get your API token (copy the address into your browser)", 9, false);
        helpLabel.Location = new Point(20, 173);
        helpLink.Location = new Point(20, 193);
        helpLink.Width = 550;
        helpLink.TabIndex = 2;
        helpLink.AccessibleName = "Get your API token: copy this address into your browser";
        body.Controls.AddRange(new Control[] { icon, heading, instructions, tokenField, securityNote, helpLabel, helpLink });
        layout.Controls.Add(body, 0, 1);
        FlowLayoutPanel footer = popupStyle.createFooter();
        Disposed += delegate { visibilityHint.Dispose(); };

        Button cancelButton = Ui.Button("Cancel", false);
        cancelButton.DialogResult = DialogResult.Cancel;
        Button validateButton = Ui.Button("Validate token", true);
        validateButton.Enabled = false;
        tokenInput.TextChanged += delegate
        {
            validateButton.Enabled = !string.IsNullOrWhiteSpace(tokenInput.Text);
        };
        validateButton.Click += delegate
        {
            if (!string.IsNullOrWhiteSpace(tokenInput.Text))
            {
                DialogResult = DialogResult.OK;
            }
        };

        popupStyle.addAction(footer, validateButton, 0);
        validateButton.Width = 150;
        popupStyle.addAction(footer, cancelButton, 1);
        layout.Controls.Add(footer, 0, 2);
        Controls.Add(layout);
        AcceptButton = validateButton;
        CancelButton = cancelButton;
        Shown += delegate { tokenInput.Focus(); };
    }

    public string takeToken()
    {
        string token = tokenInput.Text.Trim();
        tokenInput.Clear();
        return token;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !tokenInput.IsDisposed)
        {
            tokenInput.Clear();
        }
        base.Dispose(disposing);
    }
}
