using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace TvProgrammeSchedule.WinForms.Forms
{
    // Dialog utilities used by the existing WinForms pages.
    public static class Feedback
    {
        // Public method names are retained for compatibility with the team's code.
        public static void Success(string message)
        {
            showNotice("Action completed", message, false, "check");
        }

        public static void Error(Exception error)
        {
            string message;
            if (error is UnauthorizedAccessException)
            {
                message = error.Message;
            }
            else if (error is ArgumentException)
            {
                message = error.Message;
            }
            else
            {
                message = "Something went wrong. Please try again or contact an administrator.";
            }

            Debug.WriteLine(error.GetType().Name + ": " + error.Message);
            showNotice("Action not completed", message, true, "info");
        }

        public static bool ConfirmLogout(IWin32Window owner)
        {
            return Confirm(owner, "Log out of ChannelGuru?",
                "You will return to the sign-in screen and must sign in again to access your dashboard.",
                "Log Out", true, "log-out");
        }

        // iconName is optional: red dialogs default to "minus" (delete), others to "check"
        public static bool Confirm(IWin32Window owner, string heading, string message, string action, bool danger,
            string iconName = "")
        {
            if (iconName == "")
            {
                if (danger)
                {
                    iconName = "minus";
                }
                else
                {
                    iconName = "check";
                }
            }

            using (Form dialog = createDialog(heading, message, danger, iconName))
            {
                Button confirmButton = Ui.Button(action, true);
                if (danger)
                {
                    confirmButton.BackColor = Ui.Red;
                    confirmButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(185, 28, 28);
                    confirmButton.Image = Ui.SmallIcon(iconName, "white", 15);
                    confirmButton.ImageAlign = ContentAlignment.MiddleLeft;
                    confirmButton.TextImageRelation = TextImageRelation.ImageBeforeText;
                    confirmButton.Padding = new Padding(5, 0, 0, 0);
                }
                else
                {
                    confirmButton.BackColor = Ui.Blue;
                    confirmButton.FlatAppearance.MouseOverBackColor = Ui.HoverBlue;
                }

                confirmButton.Size = new Size(118, 39);
                confirmButton.Location = new Point(288, 178);
                confirmButton.DialogResult = DialogResult.Yes;
                dialog.Controls.Add(confirmButton);

                Button cancelButton = Ui.Button("Cancel", false);
                cancelButton.Size = new Size(118, 39);
                cancelButton.Location = new Point(159, 178);
                cancelButton.DialogResult = DialogResult.No;
                dialog.Controls.Add(cancelButton);
                dialog.AcceptButton = cancelButton;
                dialog.CancelButton = cancelButton;

                if (owner == null)
                {
                    return dialog.ShowDialog() == DialogResult.Yes;
                }
                else
                {
                    return dialog.ShowDialog(owner) == DialogResult.Yes;
                }
            }
        }

        private static void showNotice(string heading, string message, bool danger, string iconName)
        {
            using (Form dialog = createDialog(heading, message, danger, iconName))
            {
                Button okButton = Ui.Button("OK", true);
                okButton.Size = new Size(113, 39);
                okButton.Location = new Point(293, 178);
                okButton.DialogResult = DialogResult.OK;
                dialog.Controls.Add(okButton);
                dialog.AcceptButton = okButton;
                dialog.ShowDialog();
            }
        }

        private static Form createDialog(string heading, string message, bool danger, string iconName)
        {
            Form dialog = new Form
            {
                Text = "ChannelGuru",
                BackColor = Color.White,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                ClientSize = new Size(426, 238),
                MaximizeBox = false,
                MinimizeBox = false,
                ShowInTaskbar = false,
                Font = new Font("Segoe UI", 10)
            };

            Panel headerPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 52,
                BackColor = Ui.Navy
            };
            Label brandLabel = Ui.Label("ChannelGuru", 11, true);
            brandLabel.ForeColor = Color.White;
            brandLabel.Location = new Point(20, 14);
            headerPanel.Controls.Add(brandLabel);
            dialog.Controls.Add(headerPanel);

            string iconColour;
            Color iconBackground;
            if (danger)
            {
                iconColour = "red";
                iconBackground = Ui.LightRed;
            }
            else
            {
                iconColour = "green";
                iconBackground = Ui.LightGreen;
            }

            PictureBox symbol = new PictureBox
            {
                Image = Ui.SmallIcon(iconName, iconColour, 24),
                Location = new Point(20, 77),
                Size = new Size(44, 44),
                BackColor = iconBackground,
                SizeMode = PictureBoxSizeMode.CenterImage
            };
            Ui.RoundCorners(symbol, 12);
            dialog.Controls.Add(symbol);

            Label headingLabel = Ui.Label(heading, 15, true);
            headingLabel.ForeColor = Ui.Ink;
            headingLabel.Location = new Point(78, 75);
            dialog.Controls.Add(headingLabel);

            Label messageLabel = Ui.Label(message, 10, false);
            messageLabel.ForeColor = Ui.Muted;
            messageLabel.Location = new Point(78, 119);
            messageLabel.AutoSize = false;
            messageLabel.Size = new Size(321, 53);
            dialog.Controls.Add(messageLabel);
            return dialog;
        }
    }
}
