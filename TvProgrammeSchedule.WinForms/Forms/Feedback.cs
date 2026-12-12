using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using TvProgrammeSchedulingSystem.Services;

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

        // Shows a success message in a dialog.
        public static void Success(string heading, string message)
        {
            showNotice(heading, message, false);
        }

        // Input problems found by an editor dialog before anything is saved
        public static void Warning(string message)
        {
            showNotice("Action not completed", message, true, true);
        }

        // Shows an error dialog. The message is always a safe, friendly one: raw database or system text is never
        // shown.
        public static void Error(Exception error)
        {
            // UserFacingErrors exposes only validated application messages. Raw SQL/EF
            // provider messages are replaced with a generic notice before reaching the UI.
            string message = UserFacingErrors.GetMessage(error);

            Debug.WriteLine(error.GetType().Name + ": " + error.Message);
            showNotice("Action not completed", message, true);
        }

        // Asks the user to confirm signing out. Returns true when they agree.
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
            using (Form dialog = createDialog(heading, message, danger, getConfirmationIcon(action, icon), out FlowLayoutPanel footer))
            {
                Button confirmButton = Ui.Button(action, true);
                if (danger)
                {
                    confirmButton.BackColor = Ui.Red;
                    confirmButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(185, 28, 28);
                    confirmButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(153, 27, 27);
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

                confirmButton.DialogResult = DialogResult.Yes;
                PopupStyle.addAction(footer, confirmButton, 1);

                Button cancelButton = Ui.Button("Cancel", false);
                cancelButton.DialogResult = DialogResult.No;
                PopupStyle.addAction(footer, cancelButton, 0);
                dialog.AcceptButton = cancelButton;
                dialog.CancelButton = cancelButton;

                closeOpenDialog(dialog);
                try
                {
                    if (owner == null)
                    {
                        dialog.StartPosition = FormStartPosition.CenterScreen;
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

        // Shows a message dialog with a heading, a message and an OK button.
        private static void showNotice(string heading, string message, bool danger, bool warning = false)
        {
            using (Form dialog = createDialog(heading, message, danger, null, out FlowLayoutPanel footer, warning))
            {
                Button okButton = Ui.Button("OK", true);
                okButton.DialogResult = DialogResult.OK;
                PopupStyle.addAction(footer, okButton, 0);
                dialog.AcceptButton = okButton;

                closeOpenDialog(dialog);
                // Own the notice by the app's top window so it cannot open behind the app
                Form? owner = Form.ActiveForm ?? Application.OpenForms.Cast<Form>()
                    .LastOrDefault(form => form != dialog && form.Visible && form.TopLevel);
                try
                {
                    if (owner == null)
                    {
                        dialog.StartPosition = FormStartPosition.CenterScreen;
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

        // Returns the icon name to show on a confirmation dialog: the given icon, or one that fits the action.
        private static string? getConfirmationIcon(string action, string? icon)
        {
            if (!string.IsNullOrWhiteSpace(icon))
            {
                return icon;
            }
            else if (string.Equals(action, "Disable", StringComparison.OrdinalIgnoreCase))
            {
                return "user-x";
            }
            else if (string.Equals(action, "Delete", StringComparison.OrdinalIgnoreCase))
            {
                return "trash-2";
            }
            else if (string.Equals(action, "Enable", StringComparison.OrdinalIgnoreCase))
            {
                return "user-check";
            }
            return null;
        }

        // Builds a dialog with an icon, a heading, a message and an empty footer for buttons.
        private static Form createDialog(string heading, string message, bool danger, string? icon,
            out FlowLayoutPanel footer, bool warning = false)
        {
            const int dialogWidth = 480;
            const int textWidth = 350;
            Label headingLabel = Ui.Label(heading, 15, true);
            headingLabel.Font = Ui.DisplayFont(15);
            headingLabel.AutoSize = false;
            headingLabel.Location = new Point(88, 22);
            headingLabel.Size = new Size(textWidth, measureTextHeight(headingLabel, textWidth));

            Label messageLabel = Ui.Label(message, 10, false);
            messageLabel.ForeColor = Ui.LabelInk;
            messageLabel.AutoSize = false;
            messageLabel.Location = new Point(88, headingLabel.Bottom + 10);
            messageLabel.Size = new Size(textWidth, measureTextHeight(messageLabel, textWidth));

            int contentHeight = Math.Max(138, messageLabel.Bottom + 24);
            int visibleHeight = Math.Min(contentHeight, 360);
            Form dialog = new Form();
            PopupStyle.configure(dialog, "ChannelGuru", new Size(dialogWidth, 64 + visibleHeight + 68));

            string iconName;
            string iconColour;
            Color iconBackground;
            if (warning)
            {
                iconName = "triangle-alert";
                iconColour = "amber";
                iconBackground = ColorTranslator.FromHtml("#FEF3C7");
            }
            else if (danger)
            {
                iconName = "x";
                iconColour = "red";
                iconBackground = Ui.LightRed;
            }
            else if (icon == "rotate-ccw" || icon == "clipboard-check")
            {
                iconName = icon;
                iconColour = "blue";
                iconBackground = Ui.PaleBlue;
            }
            else
            {
                iconName = "check";
                iconColour = "green";
                iconBackground = Ui.LightGreen;
            }
            if (icon != null && Ui.Icon(icon, iconColour) != null)
            {
                iconName = icon;
            }

            Panel body = new Panel
            {
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                BackColor = Color.White,
                AutoScroll = contentHeight > visibleHeight
            };
            if (body.AutoScroll)
            {
                body.AutoScrollMinSize = new Size(0, contentHeight);
            }
            Panel symbol = PopupStyle.createIconTile(iconName, iconColour, iconBackground);
            if (!danger && iconName == "check")
            {
                symbol.Size = new Size(56, 56);
                foreach (Control child in symbol.Controls.Cast<Control>().ToArray()) child.Dispose();
                CheckmarkAnimation checkmark = new CheckmarkAnimation { Size = new Size(44, 44) };
                symbol.Controls.Add(checkmark);
                Ui.centreChild(symbol, checkmark);
                dialog.Shown += delegate { checkmark.start(); };
            }
            symbol.Location = new Point(22, 22);
            body.Controls.AddRange(new Control[] { symbol, headingLabel, messageLabel });

            TableLayoutPanel layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                ColumnCount = 1,
                RowCount = 3
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
            footer = PopupStyle.createFooter();
            layout.Controls.Add(PopupStyle.createHeader("ChannelGuru"), 0, 0);
            layout.Controls.Add(body, 0, 1);
            layout.Controls.Add(footer, 0, 2);
            dialog.Controls.Add(layout);
            return dialog;
        }

        // Returns how tall the label's text will be at the given width.
        private static int measureTextHeight(Label label, int width)
        {
            return TextRenderer.MeasureText(label.Text, label.Font, new Size(width, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 6;
        }
    }
}
