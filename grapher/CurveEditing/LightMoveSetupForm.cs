using System;
using System.Drawing;
using System.Windows.Forms;
using grapher.Setup;

namespace grapher.CurveEditing
{
    public sealed class LightMoveSetupForm : StudioForm
    {
        private readonly SetupPanel panel;

        public bool LaunchRequested { get; private set; }

        public LightMoveSetupForm(SetupCoordinator coordinator, string technicalDetail)
        {
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.None;
            Text = "轻移 LightMove";
            ClientSize = new Size(640, 430);
            Font = new Font(LightTheme.FontFamily, 11);
            BackColor = LightTheme.Surface;
            ForeColor = LightTheme.Ink;
            StartPosition = FormStartPosition.CenterScreen;
            Resizable = false;
            MaximizeBox = false;
            MinimizeBox = true;
            ModernWindow.Attach(this);

            try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch (Exception) { }

            panel = new SetupPanel(coordinator, technicalDetail)
            {
                Dock = DockStyle.Fill,
                Name = "SetupPanel"
            };
            panel.ReadyToLaunch += () =>
            {
                LaunchRequested = true;
                Close();
            };
            Controls.Add(panel);

            using (var display = CreateGraphics())
                Scale(new SizeF(display.DpiX / 96f, display.DpiY / 96f));
            ResumeLayout(true);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (panel != null && panel.IsBusy)
            {
                e.Cancel = true;
                MessageBox.Show(this, "安装仍在进行。请先完成 Windows 安装窗口，或等待当前步骤结束。",
                    "安装进行中", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            base.OnFormClosing(e);
        }
    }
}
