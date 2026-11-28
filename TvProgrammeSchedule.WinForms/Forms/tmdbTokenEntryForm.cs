namespace TvProgrammeSchedule.WinForms.Forms;

internal sealed class tmdbTokenEntryForm : Form
{
    private readonly TextBox tokenInput = Ui.TextBox("Paste your TMDB API Read Access Token");

    public tmdbTokenEntryForm()
    {
        Text = "Configure TMDB token";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ClientSize = new Size(500, 240);
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        BackColor = Ui.Background;
        Font = new Font("Segoe UI", 10);

        Label heading = Ui.Label("TMDB API Read Access Token", 14, true);
        heading.Location = new Point(20, 18);
        Label instructions = Ui.Label("Paste your Read Access Token from TMDB API settings.", 9, false);
        instructions.Location = new Point(20, 52);

        tokenInput.Location = new Point(20, 80);
        tokenInput.Size = new Size(460, 30);
        tokenInput.UseSystemPasswordChar = true;
        tokenInput.AutoCompleteMode = AutoCompleteMode.None;
        tokenInput.AutoCompleteSource = AutoCompleteSource.None;

        Label securityNote = Ui.Label("Used only for this running application. Not saved to disk.\nDo not share your token. Clear your clipboard after pasting.", 9, false);
        securityNote.Location = new Point(20, 122);
        securityNote.MaximumSize = new Size(460, 0);

        Button cancelButton = Ui.Button("Cancel", false);
        cancelButton.Size = new Size(140, 36);
        cancelButton.Location = new Point(180, 182);
        cancelButton.DialogResult = DialogResult.Cancel;
        Button validateButton = Ui.Button("Validate token", true);
        validateButton.Size = new Size(150, 36);
        validateButton.Location = new Point(330, 182);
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

        Controls.AddRange(new Control[] { heading, instructions, tokenInput, securityNote, cancelButton, validateButton });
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
