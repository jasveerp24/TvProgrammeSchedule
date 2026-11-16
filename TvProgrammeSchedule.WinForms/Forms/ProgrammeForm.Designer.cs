namespace TvProgrammeSchedule.WinForms.Forms
{
    partial class ProgrammeForm
    {
        private System.ComponentModel.IContainer components = null;
        private void InitializeComponent()
        {
            SuspendLayout();
            // 
            // ProgrammeForm
            // 
            ClientSize = new Size(282, 253);
            Name = "ProgrammeForm";
            Load += ProgrammeForm_Load;
            ResumeLayout(false);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && components != null) components.Dispose();
            base.Dispose(disposing);
        }
    }
}
