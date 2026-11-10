using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace TvProgrammeSchedule.WinForms.Forms
{
    // Task 23: Simple, consistent feedback windows made with built-in WinForms controls.
    public static class Feedback
    {
        public static void Success(string message)
        {
            ShowNotice("Action completed", message, false);
        }

        public static void Error(Exception error)
        {
            // Do not reveal database connection strings, passwords or stack traces.
            string message = error is UnauthorizedAccessException || error is ArgumentException
                ? error.Message
                : "Something went wrong. Please try again or contact an administrator.";
<<<<<<< HEAD
            Debug.WriteLine(error.ToString());
=======
            Debug.WriteLine(error.GetType().Name);
>>>>>>> origin/feature-preetish
            ShowNotice("Action not completed", message, true);
        }

        public static bool ConfirmLogout(IWin32Window owner)
        {
            return Confirm(owner, "Log out of ChannelGuru?",
                "You will return to the sign-in screen and must sign in again to access your dashboard.",
                "Log Out", true);
        }

        public static bool Confirm(IWin32Window owner, string heading, string message, string action, bool danger)
        {
            using (Form dialog = MakeDialog(heading, message, danger))
            {
                Button confirm = Ui.Button(action, true);
                confirm.BackColor = danger ? Ui.Red : Ui.Blue;
                confirm.FlatAppearance.MouseOverBackColor = danger ? Color.FromArgb(185, 28, 28) : Ui.HoverBlue;
                confirm.Size = new Size(118, 39);
                if (danger)
                {
                    confirm.Image = Ui.SmallIcon("log-out", "white", 15);
                    confirm.ImageAlign = ContentAlignment.MiddleLeft;
                    confirm.TextImageRelation = TextImageRelation.ImageBeforeText;
                    confirm.Padding = new Padding(5, 0, 0, 0);
                }
                confirm.Location = new Point(288, 178);
                confirm.DialogResult = DialogResult.Yes;
                dialog.Controls.Add(confirm);

                Button cancel = Ui.Button("Cancel", false);
                cancel.Size = new Size(118, 39);
                cancel.Location = new Point(159, 178);
                cancel.DialogResult = DialogResult.No;
                dialog.Controls.Add(cancel);
                dialog.AcceptButton = cancel; // Enter should not accidentally log out.
                dialog.CancelButton = cancel;
                return owner == null ? dialog.ShowDialog() == DialogResult.Yes : dialog.ShowDialog(owner) == DialogResult.Yes;
            }
        }

        private static void ShowNotice(string heading, string message, bool danger)
        {
            using (Form dialog = MakeDialog(heading, message, danger))
            {
                Button ok = Ui.Button("OK", true);
                ok.Size = new Size(113, 39);
                ok.Location = new Point(293, 178);
                ok.DialogResult = DialogResult.OK;
                dialog.Controls.Add(ok);
                dialog.AcceptButton = ok;
                dialog.ShowDialog();
            }
        }

        private static Form MakeDialog(string heading, string message, bool danger)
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
            Panel top = new Panel { Dock = DockStyle.Top, Height = 52, BackColor = Ui.Navy };
            Label brand = Ui.Label("ChannelGuru", 11, true);
            brand.ForeColor = Color.White;
            brand.Location = new Point(20, 14);
            top.Controls.Add(brand);
            dialog.Controls.Add(top);
            PictureBox symbol = new PictureBox
            {
                Image = Ui.SmallIcon(danger ? "log-out" : "check", danger ? "red" : "green", 24),
                Location = new Point(20, 77), Size = new Size(44, 44),
                BackColor = danger ? Ui.LightRed : Ui.LightGreen,
                SizeMode = PictureBoxSizeMode.CenterImage
            };
            Ui.RoundCorners(symbol, 12);
            dialog.Controls.Add(symbol);
            Label title = Ui.Label(heading, 15, true);
            title.ForeColor = Ui.Ink;
            title.Location = new Point(78, 75);
            dialog.Controls.Add(title);
            Label text = Ui.Label(message, 10, false);
            text.ForeColor = Ui.Muted;
            text.Location = new Point(78, 119);
            text.AutoSize = false;
            text.Size = new Size(321, 53);
            dialog.Controls.Add(text);
            return dialog;
        }
    }
}
