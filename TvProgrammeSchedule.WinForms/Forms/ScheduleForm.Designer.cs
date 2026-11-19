namespace TvProgrammeSchedule.WinForms.Forms
{
    partial class ScheduleForm
    {
        private System.ComponentModel.IContainer components = null;
        private void InitializeComponent()
        {
            SuspendLayout();
            // 
            // ScheduleForm
            // 
            ClientSize = new Size(282, 253);
            Name = "ScheduleForm";
            Load += ScheduleForm_Load;
            ResumeLayout(false);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && components != null) components.Dispose();
            base.Dispose(disposing);
        }
    }
}
