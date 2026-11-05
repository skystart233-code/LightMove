using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using grapher.Setup;

namespace grapher.CurveEditing
{
    /// <summary>
    /// Shared one-screen setup guide used by the launcher and by the main
    /// application's fallback page. It never starts an installer on its own;
    /// only the primary button is allowed to do that.
    /// </summary>
    public sealed class SetupPanel : UserControl
    {
        private readonly SetupCoordinator coordinator;
        private readonly string technicalDetail;
        private readonly Label headline;
        private readonly Label subtitle;
        private readonly Label vcTitle;
        private readonly Label vcStatus;
        private readonly Label driverTitle;
        private readonly Label driverStatus;
        private readonly Label message;
        private readonly StudioButton primary;
        private readonly LinkLabel later;
        private readonly LinkLabel details;
        private readonly ProgressBar progress;
        private readonly ToolTip tooltip = new ToolTip();
        private bool busy;
        private bool restartPending;

        public event Action ReadyToLaunch;

        public SetupPanel(SetupCoordinator coordinator, string technicalDetail)
        {
            if (coordinator == null) throw new ArgumentNullException("coordinator");
            this.coordinator = coordinator;
            this.technicalDetail = technicalDetail ?? string.Empty;

            SuspendLayout();
            AutoScaleMode = AutoScaleMode.None;
            BackColor = LightTheme.Surface;
            ForeColor = LightTheme.Ink;
            Font = new Font(LightTheme.FontFamily, 10.5f);
            Padding = new Padding(36, 28, 36, 22);

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 11,
                BackColor = LightTheme.Surface,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 12));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 1));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 1));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 1));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            Controls.Add(layout);

            headline = MakeLabel("安装轻移", 20f, FontStyle.Bold, LightTheme.Ink);
            headline.Dock = DockStyle.Fill;
            headline.TextAlign = ContentAlignment.MiddleLeft;
            layout.Controls.Add(headline, 0, 0);

            subtitle = MakeLabel("所需组件已随安装包提供，无需另行下载。", 10f, FontStyle.Regular, LightTheme.Secondary);
            subtitle.Dock = DockStyle.Fill;
            subtitle.TextAlign = ContentAlignment.MiddleLeft;
            layout.Controls.Add(subtitle, 0, 1);
            layout.Controls.Add(MakeSeparator(), 0, 3);

            var vcRow = StatusRow("运行环境", out vcTitle, out vcStatus);
            layout.Controls.Add(vcRow, 0, 4);
            layout.Controls.Add(MakeSeparator(), 0, 5);

            var driverRow = StatusRow("鼠标驱动", out driverTitle, out driverStatus);
            layout.Controls.Add(driverRow, 0, 6);
            layout.Controls.Add(MakeSeparator(), 0, 7);

            message = MakeLabel(string.Empty, 10f, FontStyle.Regular, LightTheme.Secondary);
            message.Dock = DockStyle.Fill;
            message.TextAlign = ContentAlignment.TopLeft;
            layout.Controls.Add(message, 0, 8);

            var actions = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                BackColor = LightTheme.Surface,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            primary = new StudioButton
            {
                Text = "安装并打开",
                Width = 190,
                Height = 42,
                FlatStyle = FlatStyle.Flat,
                BackColor = LightTheme.Accent,
                ForeColor = LightTheme.AccentInk,
                Margin = new Padding(0, 0, 16, 0),
                AccessibleName = "安装并打开轻移"
            };
            primary.Click += (s, e) => PrimaryClick();
            actions.Controls.Add(primary);

            later = new LinkLabel
            {
                Text = "稍后",
                AutoSize = true,
                LinkColor = LightTheme.Secondary,
                Margin = new Padding(0, 14, 16, 0),
                TabStop = true
            };
            later.LinkClicked += (s, e) => { var form = FindForm(); if (form != null) form.Close(); };
            actions.Controls.Add(later);

            details = new LinkLabel
            {
                Text = "检测详情",
                AutoSize = true,
                LinkColor = LightTheme.Muted,
                Visible = !string.IsNullOrWhiteSpace(this.technicalDetail),
                Margin = new Padding(0, 14, 16, 0),
                TabStop = true
            };
            details.LinkClicked += (s, e) =>
                MessageBox.Show(FindForm(), DetailsText,
                    "运行环境检测详情", MessageBoxButtons.OK, MessageBoxIcon.Information);
            actions.Controls.Add(details);

            progress = new ProgressBar
            {
                Style = ProgressBarStyle.Marquee,
                MarqueeAnimationSpeed = 24,
                Size = new Size(120, 5),
                Visible = false,
                Margin = new Padding(8, 19, 0, 0)
            };
            actions.Controls.Add(progress);
            layout.Controls.Add(actions, 0, 10);

            RefreshState();
            ResumeLayout(true);
        }

        public bool IsBusy { get { return busy; } }

        private string DetailsText
        {
            get
            {
                string text = string.IsNullOrWhiteSpace(technicalDetail) ? "没有更多检测信息。" : technicalDetail;
                return text + "\r\n\r\n系统前提：Windows 10/11 x64、.NET Framework 4.7.2+。"
                    + "本单文件包含 Microsoft VC++ 运行库，但不包含 .NET Framework。";
            }
        }

        public void RefreshState()
        {
            SetupSnapshot snapshot = coordinator.Refresh();
            if (snapshot.PendingRestart) restartPending = true;
            else if (!busy) restartPending = false;
            ApplySnapshot(snapshot);
        }

        private void ApplySnapshot(SetupSnapshot snapshot)
        {
            vcStatus.Text = VcStatusText(snapshot.Vc.Status);
            vcStatus.ForeColor = VcStatusColor(snapshot.Vc.Status);
            tooltip.SetToolTip(vcStatus, snapshot.Vc.Detail);
            tooltip.SetToolTip(vcTitle, snapshot.Vc.Detail);

            driverStatus.Text = DriverStatusText(snapshot.Driver.Status);
            driverStatus.ForeColor = DriverStatusColor(snapshot.Driver.Status);
            tooltip.SetToolTip(driverStatus, snapshot.Driver.Detail);
            tooltip.SetToolTip(driverTitle, snapshot.Driver.Detail);

            if (restartPending)
            {
                if (snapshot.VcPendingRestart)
                {
                    vcStatus.Text = "等待重启";
                    vcStatus.ForeColor = LightTheme.Preview;
                }
                if (snapshot.DriverPendingRestart)
                {
                    driverStatus.Text = "等待重启";
                    driverStatus.ForeColor = LightTheme.Preview;
                }
                primary.Text = "保存工作后重启";
                message.Text = "安装已完成。保存工作后重启，运行环境和驱动才会完全生效。";
                return;
            }

            if (snapshot.CanLaunch)
            {
                primary.Text = "打开轻移";
                message.Text = "运行环境和鼠标驱动已就绪。";
            }
            else if (!snapshot.Vc.IsReady)
            {
                primary.Text = "安装并打开";
                message.Text = snapshot.Driver.IsReady
                    ? "将安装 Microsoft Visual C++ x64 运行库。"
                    : "将先安装 Microsoft Visual C++ x64 运行库，再安装官方鼠标驱动。";
            }
            else
            {
                primary.Text = "安装驱动并打开";
                message.Text = "运行环境已就绪，接着安装官方鼠标驱动。";
            }
        }

        private async void PrimaryClick()
        {
            if (busy) return;
            if (restartPending)
            {
                ConfirmRestart();
                return;
            }

            SetupSnapshot before = coordinator.Refresh();
            if (before.CanLaunch)
            {
                RaiseReady();
                return;
            }

            SetBusy(true, !before.Vc.IsReady);
            SetupOutcome outcome;
            try
            {
                outcome = await coordinator.InstallAndOpenAsync(CancellationToken.None);
            }
            catch (Exception ex)
            {
                outcome = SetupOutcome.Failed(ex.Message);
            }

            if (IsDisposed) return;
            SetBusy(false, false);
            ApplyOutcome(outcome);
        }

        private void ApplyOutcome(SetupOutcome outcome)
        {
            if (outcome == null) return;
            switch (outcome.Kind)
            {
                case SetupOutcomeKind.ReadyToLaunch:
                    restartPending = false;
                    if (outcome.Snapshot != null) ApplySnapshot(outcome.Snapshot);
                    message.Text = outcome.Message;
                    RaiseReady();
                    break;
                case SetupOutcomeKind.NeedsRestart:
                    restartPending = true;
                    if (outcome.Snapshot != null) ApplySnapshot(outcome.Snapshot);
                    message.Text = outcome.Message;
                    primary.Text = "保存工作后重启";
                    later.Visible = true;
                    later.Enabled = true;
                    break;
                case SetupOutcomeKind.Cancelled:
                    restartPending = false;
                    ApplySnapshot(coordinator.Refresh());
                    primary.Text = "重试";
                    message.Text = outcome.Message + " 可以重试。";
                    later.Visible = true;
                    later.Enabled = true;
                    break;
                case SetupOutcomeKind.Failed:
                    restartPending = false;
                    ApplySnapshot(coordinator.Refresh());
                    primary.Text = "重试";
                    message.Text = outcome.Message;
                    later.Visible = true;
                    later.Enabled = true;
                    break;
                default:
                    break;
            }
        }

        private void SetBusy(bool value, bool vcStep)
        {
            busy = value;
            primary.Enabled = !value;
            later.Enabled = !value;
            progress.Visible = value;
            if (!value) return;
            if (vcStep)
            {
                vcStatus.Text = "正在安装…";
                vcStatus.ForeColor = LightTheme.Accent;
            }
            else
            {
                driverStatus.Text = "正在安装…";
                driverStatus.ForeColor = LightTheme.Accent;
            }
            message.Text = "正在安装，请完成 Windows 安装窗口。不会自动重启。";
        }

        private void ConfirmRestart()
        {
            Form owner = FindForm();
            DialogResult answer = MessageBox.Show(owner,
                "请先保存所有工作。现在重启电脑以完成安装吗？",
                "重启以完成安装", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes) return;

            try
            {
                Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /t 0")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
                if (owner != null) owner.Close();
            }
            catch (Exception ex)
            {
                message.Text = "无法启动重启：" + ex.Message;
            }
        }

        private void RaiseReady()
        {
            Action handler = ReadyToLaunch;
            if (handler != null) handler();
        }

        private static string VcStatusText(VcRuntimeStatus status)
        {
            switch (status)
            {
                case VcRuntimeStatus.Ready: return "已就绪";
                case VcRuntimeStatus.Older: return "需要更新";
                case VcRuntimeStatus.Invalid: return "需要修复";
                default: return "需要安装";
            }
        }

        private static Color VcStatusColor(VcRuntimeStatus status)
        {
            switch (status)
            {
                case VcRuntimeStatus.Ready: return LightTheme.Success;
                case VcRuntimeStatus.Older:
                case VcRuntimeStatus.Invalid: return LightTheme.Preview;
                default: return LightTheme.Secondary;
            }
        }

        private static string DriverStatusText(DriverRuntimeStatus status)
        {
            switch (status)
            {
                case DriverRuntimeStatus.Ready: return "已就绪";
                case DriverRuntimeStatus.Invalid: return "需要修复";
                default: return "需要安装";
            }
        }

        private static Color DriverStatusColor(DriverRuntimeStatus status)
        {
            switch (status)
            {
                case DriverRuntimeStatus.Ready: return LightTheme.Success;
                case DriverRuntimeStatus.Invalid: return LightTheme.Preview;
                default: return LightTheme.Secondary;
            }
        }

        private static Label MakeLabel(string text, float size, FontStyle style, Color color)
        {
            return new Label
            {
                Text = text,
                AutoSize = false,
                Font = new Font(LightTheme.FontFamily, size, style),
                ForeColor = color,
                BackColor = LightTheme.Surface,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
        }

        private static Panel MakeSeparator()
        {
            return new Panel { Dock = DockStyle.Fill, BackColor = LightTheme.Rule, Margin = Padding.Empty };
        }

        private static TableLayoutPanel StatusRow(string title, out Label titleLabel, out Label statusLabel)
        {
            var row = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = LightTheme.Surface,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            titleLabel = MakeLabel(title, 12f, FontStyle.Bold, LightTheme.Ink);
            titleLabel.Dock = DockStyle.Fill;
            titleLabel.TextAlign = ContentAlignment.MiddleLeft;
            row.Controls.Add(titleLabel, 0, 0);

            statusLabel = MakeLabel(string.Empty, 11f, FontStyle.Regular, LightTheme.Secondary);
            statusLabel.Dock = DockStyle.Fill;
            statusLabel.TextAlign = ContentAlignment.MiddleRight;
            row.Controls.Add(statusLabel, 1, 0);
            return row;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) tooltip.Dispose();
            base.Dispose(disposing);
        }
    }
}
