namespace TvProgrammeSchedule.WinForms.Forms;

internal static class popupLinks
{
    public static TextBox createUrl(string url)
    {
        return new TextBox
        {
            Text = url,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            BackColor = Color.White,
            ForeColor = Ui.Blue,
            Font = Ui.SharedFont("Segoe UI", 9)
        };
    }
}
