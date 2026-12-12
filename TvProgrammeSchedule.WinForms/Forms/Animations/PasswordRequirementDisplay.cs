using System.Drawing.Drawing2D;
using System.Text.RegularExpressions;
using TvProgrammeSchedule.Core.Security;

namespace TvProgrammeSchedule.WinForms.Forms;

// Presentation only: the existing PasswordValidator still decides whether a password is valid.
internal sealed class PasswordRequirementDisplay : Label
{
    // Runs the fade animations.
    private readonly UiMotion motion;

    // How strongly each rule is shown as met, from 0 to 1.
    private readonly float[] levels = new float[5];

    // Whether each rule is met by the password typed so far.
    private readonly bool[] met = new bool[5];
    
    // The five password rules shown to the user.
    private readonly string[] rules = { "At least 8 characters", "Uppercase letter", "Lowercase letter", "One digit", "Special character" };

    // Creates the display with its font and colours.
    public PasswordRequirementDisplay()
    {
        Font = Ui.SharedFont("Segoe UI", 9);
        BackColor = Color.White;
        AutoSize = false;
        DoubleBuffered = true;
        ResizeRedraw = true;
        rules[0] = "At least " + PasswordValidator.MinimumPasswordLength + " characters";
        motion = new UiMotion(this);
    }

    // Checks the password against each rule and fades the ticks in or out.
    internal void setPassword(string password)
    {
        bool[] next = { password.Length >= PasswordValidator.MinimumPasswordLength,
            Regex.IsMatch(password, @"[A-Z]"), Regex.IsMatch(password, @"[a-z]"), Regex.IsMatch(password, @"\d"),
            Regex.IsMatch(password, @"[!@#$%^&*(),.?""':{}|<>]") };
        if (next.SequenceEqual(met)) return;
        Array.Copy(next, met, met.Length);
        AccessibleName = "Password requirements: " + met.Count(value => value) + " of 5 met";
        AccessibleDescription = string.Join("; ", rules.Select((rule, index) =>
        {
            if (met[index]) return rule + " met";
            return rule + " not met";
        }));
        float[] initial = levels.ToArray();
        motion.start(180, progress =>
        {
            for (int index = 0; index < met.Length; index++)
            {
                float target = 0;
                if (met[index]) target = 1;
                levels[index] = initial[index] + (target - initial[index]) * progress;
            }
            Invalidate();
        });
    }

    // Draws the list of rules with a tick or a cross for each.
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics graphics = e.Graphics;
        graphics.Clear(BackColor);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        int segmentWidth = Math.Max(1, (Width - 16) / 5);
        int count = met.Count(value => value);
        TextRenderer.DrawText(graphics, "Requirements: " + count + "/5", Ui.SharedFont("Segoe UI", 8, FontStyle.Bold),
            new Rectangle(0, 0, Width, 17), Ui.Muted, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        int rowHeight = Math.Max(14, Font.Height + 1);
        for (int index = 0; index < met.Length; index++)
        {
            Color colour = UiMotion.blend(Ui.Muted, Ui.Green, levels[index]);
            using SolidBrush segment = new(UiMotion.blend(Ui.Border, Ui.Green, levels[index]));
            using GraphicsPath bar = Ui.RoundedPath(new Rectangle(index * (segmentWidth + 3), 19, segmentWidth, 4), 2);
            graphics.FillPath(segment, bar);
            int y = 27 + index * rowHeight;
            using Pen pen = new(colour, 1.35f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            graphics.DrawEllipse(pen, 2, y + 2, 10, 10);
            if (met[index]) graphics.DrawLines(pen, new Point[] { new(4, y + 7), new(6, y + 9), new(10, y + 5) });
            TextRenderer.DrawText(graphics, rules[index], Font, new Rectangle(17, y, Math.Max(1, Width - 17), rowHeight), colour,
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter);
        }
    }
}
