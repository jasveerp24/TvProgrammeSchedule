using System.Drawing;
using System.Windows.Forms;

namespace TvProgrammeSchedule.WinForms.Forms;

// Gives every popup dialog the same look.
internal static class PopupStyle
{
    // Sets the title, size and fixed dialog style of a popup window.
    public static void configure(Form dialog, string title, Size clientSize)
    {
        dialog.Text = title;
        dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
        dialog.ClientSize = clientSize;
        dialog.BackColor = Color.White;
        dialog.StartPosition = FormStartPosition.CenterParent;
        dialog.MaximizeBox = false;
        dialog.MinimizeBox = false;
        dialog.ShowInTaskbar = false;
        dialog.Font = Ui.SharedFont("Segoe UI", 10);
    }

    // Builds the header panel with the dialog's title.
    public static Panel createHeader(string title)
    {
        Panel header = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            BackColor = Ui.Navy
        };
        PictureBox logo = new RoundedSurfacePictureBox
        {
            Image = Ui.SmallIcon("tv", "white", 23),
            Location = new Point(20, 16),
            Size = new Size(32, 32),
            BackColor = Ui.Blue,
            SizeMode = PictureBoxSizeMode.CenterImage
        };
        Ui.RoundCorners(logo, 8);
        Label titleLabel = Ui.Label(title, 12, true);
        titleLabel.ForeColor = Color.White;
        titleLabel.Location = new Point(64, 20);
        header.Controls.AddRange(new Control[] { logo, titleLabel });
        return header;
    }

    // Builds the footer row that holds the action buttons.
    public static FlowLayoutPanel createFooter()
    {
        FlowLayoutPanel footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Padding = new Padding(20, 13, 14, 10),
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = Ui.Surface
        };
        footer.Paint += (sender, args) =>
        {
            using (Pen border = new Pen(Ui.Border))
            {
                args.Graphics.DrawLine(border, 0, 0, footer.Width, 0);
            }
        };
        return footer;
    }

    // Adds a button to the footer with the standard size and spacing.
    public static void addAction(FlowLayoutPanel footer, Button button, int tabIndex)
    {
        button.Size = new Size(124, 40);
        button.Margin = new Padding(6, 0, 6, 0);
        button.TabIndex = tabIndex;
        footer.Controls.Add(button);
    }

    // Builds a rounded square tile holding an icon.
    public static Panel createIconTile(string iconName, string iconColour, Color background)
    {
        Panel tile = new RoundedSurfacePanel
        {
            Size = new Size(48, 48),
            BackColor = background
        };
        Ui.RoundCorners(tile, 10);
        PictureBox icon = new PictureBox
        {
            Image = Ui.SmallIcon(iconName, iconColour, 25),
            Size = new Size(25, 25),
            SizeMode = PictureBoxSizeMode.Zoom
        };
        tile.Controls.Add(icon);
        Ui.centreChild(tile, icon);
        return tile;
    }
}
