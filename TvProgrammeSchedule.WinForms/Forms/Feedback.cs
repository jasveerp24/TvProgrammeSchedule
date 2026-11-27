using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace TvProgrammeSchedule.WinForms.Forms
{
    // Dialog utilities used by the existing WinForms pages.
    public static class Feedback
    {
        // The notice or confirmation currently on screen. A new one replaces it, because they are never related.
        // Editor dialogs (add broadcast, add user) are not tracked, so their own messages open on top of them.
        private static Form? openDialog;

        // Public method names are retained for compatibility with the team's code.
        public static void Success(string message)
        {
            showNotice("Action completed", message, false);
        }

        // Input problems found by an editor dialog before anything is saved
        public static void Warning(string message)
        {
            showNotice("Action not completed", message, true);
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
            showNotice("Action not completed", message, true);
        }

        public static bool ConfirmLogout(IWin32Window owner)
        {
            return Confirm(owner, "Log out of ChannelGuru?",
                "You will return to the sign-in screen and must sign in again to access your dashboard.",
                "Log Out", true, "log-out");
        }

        // icon: shown in the dialog and on the action button (e.g. "log-out"); null uses the default warning/check symbol
        public static bool Confirm(IWin32Window owner, string heading, string message, string action, bool danger,
            string? icon = null)
        {
            using (Form dialog = createDialog(heading, message, danger, icon))
            {
                Button confirmButton = Ui.Button(action, true);
                if (danger)
                {
                    confirmButton.BackColor = Ui.Red;
                    confirmButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(185, 28, 28);
                    if (icon != null)
                    {
                        confirmButton.Image = Ui.SmallIcon(icon, "white", 15);
                        confirmButton.ImageAlign = ContentAlignment.MiddleLeft;
                        confirmButton.TextImageRelation = TextImageRelation.ImageBeforeText;
                        confirmButton.Padding = new Padding(5, 0, 0, 0);
                    }
                }
                else
                {
                    confirmButton.BackColor = Ui.Blue;
                    confirmButton.FlatAppearance.MouseOverBackColor = Ui.HoverBlue;
                }

                confirmButton.Size = new Size(118, 39);
                confirmButton.Location = new Point(288, dialog.ClientSize.Height - 60);
                confirmButton.DialogResult = DialogResult.Yes;
                dialog.Controls.Add(confirmButton);

                Button cancelButton = Ui.Button("Cancel", false);
                cancelButton.Size = new Size(118, 39);
                cancelButton.Location = new Point(159, dialog.ClientSize.Height - 60);
                cancelButton.DialogResult = DialogResult.No;
                dialog.Controls.Add(cancelButton);
                dialog.AcceptButton = cancelButton;
                dialog.CancelButton = cancelButton;

                closeOpenDialog(dialog);
                try
                {
                    if (owner == null)
                    {
                        return dialog.ShowDialog() == DialogResult.Yes;
                    }
                    else
                    {
                        return dialog.ShowDialog(owner) == DialogResult.Yes;
                    }
                }
                finally
                {
                    if (openDialog == dialog) openDialog = null;
                }
            }
        }

        private static void showNotice(string heading, string message, bool danger)
        {
            using (Form dialog = createDialog(heading, message, danger, null))
            {
                Button okButton = Ui.Button("OK", true);
                okButton.Size = new Size(113, 39);
                okButton.Location = new Point(293, dialog.ClientSize.Height - 60);
                okButton.DialogResult = DialogResult.OK;
                dialog.Controls.Add(okButton);
                dialog.AcceptButton = okButton;

                closeOpenDialog(dialog);
                // Own the notice by the app's top window so it cannot open behind the app
                Form? owner = Form.ActiveForm ?? Application.OpenForms.Cast<Form>()
                    .LastOrDefault(form => form != dialog && form.Visible && form.TopLevel);
                try
                {
                    if (owner == null)
                    {
                        dialog.ShowDialog();
                    }
                    else
                    {
                        dialog.StartPosition = FormStartPosition.CenterParent;
                        dialog.ShowDialog(owner);
                    }
                }
                finally
                {
                    if (openDialog == dialog) openDialog = null;
                }
            }
        }

        // Closes the previous notice or confirmation (a confirmation closed this way counts as Cancel)
        private static void closeOpenDialog(Form next)
        {
            if (openDialog != null && !openDialog.IsDisposed && openDialog.Visible)
            {
                openDialog.DialogResult = DialogResult.Cancel;
                openDialog.Hide();
            }
            openDialog = next;
        }

        private static Form createDialog(string heading, string message, bool danger, string? icon)
        {
            Form dialog = new Form
            {
                Text = "ChannelGuru",
                BackColor = Color.White,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterScreen,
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

            string iconName;
            string iconColour;
            Color iconBackground;
            if (danger)
            {
                iconName = icon ?? "info";
                iconColour = "red";
                iconBackground = Ui.LightRed;
            }
            else
            {
                iconName = "check";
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
            // Taller dialog for long messages so the last line is not cut off; buttons sit 60px from the bottom
            int textHeight = TextRenderer.MeasureText(message, messageLabel.Font, new Size(321, int.MaxValue),
                TextFormatFlags.WordBreak).Height;
            int extra = Math.Max(0, textHeight - 53);
            messageLabel.Size = new Size(321, 53 + extra);
            dialog.ClientSize = new Size(426, 238 + extra);
            dialog.Controls.Add(messageLabel);
            return dialog;
        }
    }
}
