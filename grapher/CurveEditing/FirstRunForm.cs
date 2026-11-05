using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using grapher.Setup;
using Newtonsoft.Json;

namespace grapher.CurveEditing
{
    /// <summary>
    /// Fallback shown only when the mixed-mode backend cannot start. The normal
    /// first-run path is the standalone launcher; this page reuses the same
    /// setup coordinator and the bundled offline Microsoft runtime.
    /// </summary>
    public sealed class FirstRunForm : StudioForm
    {
        private readonly SetupPanel panel;
        private static string ResultPath { get { return Path.Combine(Application.StartupPath, "driver-install-result.json"); } }
        public bool ReadyToOpen { get; private set; }

        public FirstRunForm(string reason) : this(reason, CreateDefaultCoordinator())
        {
        }

        public FirstRunForm(string reason, SetupCoordinator coordinator)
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

            panel = new SetupPanel(coordinator, reason) { Dock = DockStyle.Fill, Name = "SetupPanel" };
            panel.ReadyToLaunch += () =>
            {
                ReadyToOpen = true;
                Close();
            };
            Controls.Add(panel);

            using (var display = CreateGraphics())
                Scale(new SizeF(display.DpiX / 96f, display.DpiY / 96f));
            ResumeLayout(true);
        }

        private static SetupCoordinator CreateDefaultCoordinator()
        {
            var vc = new VcRuntimeProbe(new RegistryVcRegistryReader(), VcRedistInfo.MinimumVersion);
            var driver = new DriverRuntimeProbe(new RegistryDriverRegistryReader(), new SystemDriverFileProbe(), new ServiceControllerDriverStateReader());
            var runner = new SystemSetupRunner(Application.StartupPath, Application.ExecutablePath);
            return new SetupCoordinator(vc, driver, runner, TimeSpan.FromSeconds(10),
                new WindowsBootIdProvider(), new FileSetupStateStore(Application.StartupPath));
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

        /// <summary>
        /// Elevated helper entry point. Every path and both binaries are fixed
        /// by this assembly; the helper never accepts a command from JSON.
        /// </summary>
        public static void InstallDriverHelper()
        {
            var result = new DriverInstallResult();
            using (var mutex = new Mutex(false, "Local\\LightMoveDriverInstall"))
            {
                bool acquired = false;
                try { acquired = mutex.WaitOne(0); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired)
                {
                    result.Message = "另一个驱动安装步骤正在进行。";
                    WriteResult(result);
                    return;
                }

                try
                {
                    InstallDriverCore(result);
                }
                catch (Exception ex)
                {
                    result.Success = false;
                    result.Message = ex.Message;
                }
                finally
                {
                    WriteResult(result);
                    try { mutex.ReleaseMutex(); }
                    catch (ApplicationException) { }
                }
            }
        }

        private static void InstallDriverCore(DriverInstallResult result)
        {
            string root = Application.StartupPath;
            string installer = Path.Combine(root, OfficialPackageHashes.InstallerFileName);
            string source = Path.Combine(root, OfficialPackageHashes.DriverRelativePath);

            if (!File.Exists(source) || !File.Exists(installer))
                throw new ApplicationException("随附的官方驱动或安装器缺失，请重新获取完整软件包。");
            if (!string.Equals(Hash(source), OfficialPackageHashes.DriverSha256, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Hash(installer), OfficialPackageHashes.InstallerSha256, StringComparison.OrdinalIgnoreCase))
                throw new ApplicationException("驱动或安装器与官方 v1.7.1 发布包不一致，请重新获取完整软件包。");

            // Keep read locks on both verified files until the elevated
            // installer exits. This narrows the writable-directory replacement
            // window without asking the user for a second authorization.
            using (var installerLock = new FileStream(installer, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var driverLock = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                // Re-hash the exact files while the read locks are held.
                if (!string.Equals(Hash(source), OfficialPackageHashes.DriverSha256, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(Hash(installer), OfficialPackageHashes.InstallerSha256, StringComparison.OrdinalIgnoreCase))
                    throw new ApplicationException("驱动或安装器在安装前发生变化，已拒绝执行。");

                var output = new StringBuilder();
                var start = new ProcessStartInfo(installer)
                {
                    WorkingDirectory = root,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (var process = Process.Start(start))
                {
                    if (process == null) throw new ApplicationException("无法启动官方驱动安装器。");
                    process.OutputDataReceived += (s, e) => { if (e.Data != null) lock (output) output.AppendLine(e.Data); };
                    process.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (output) output.AppendLine(e.Data); };
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();

                    var probe = new DriverRuntimeProbe(new RegistryDriverRegistryReader(), new SystemDriverFileProbe(), new ServiceControllerDriverStateReader());
                    bool installed = false;
                    DateTime deadline = DateTime.UtcNow.AddMinutes(30);
                    while (DateTime.UtcNow < deadline)
                    {
                        installed = probe.Probe().IsInstalled;
                        if (installed) break;
                        if (process.HasExited) break;
                        Thread.Sleep(500);
                    }

                    if (installed)
                    {
                        result.Success = true;
                        result.NeedsRestart = true;
                        result.Message = "官方鼠标驱动已安装，需要重启后生效。";
                        if (!process.HasExited)
                        {
                            try { process.Kill(); process.WaitForExit(1500); }
                            catch (Exception) { }
                        }
                        return;
                    }

                    if (process.HasExited)
                    {
                        // Give the installer a short settle window, then check
                        // again. A zero exit code is never accepted on its own.
                        for (int i = 0; i < 10 && !installed; i++)
                        {
                            Thread.Sleep(500);
                            installed = probe.Probe().IsInstalled;
                        }
                        if (installed)
                        {
                            result.Success = true;
                            result.NeedsRestart = true;
                            result.Message = "官方鼠标驱动已安装，需要重启后生效。";
                            return;
                        }

                        result.ExitCode = SafeExitCode(process);
                        if (InstallerExitCodes.IsCancelled(result.ExitCode))
                        {
                            result.Cancelled = true;
                            result.Message = "已取消官方鼠标驱动安装。";
                        }
                        else if (InstallerExitCodes.IsAlreadyInstalled(result.ExitCode))
                        {
                            result.Message = "系统报告已有其他版本的官方驱动，但当前版本未就绪。请重启后重新检测。";
                        }
                        else
                        {
                            string text = OutputText(output);
                            result.Message = string.IsNullOrWhiteSpace(text)
                                ? "官方鼠标驱动安装未完成（退出代码 " + InstallerExitCodes.Format(result.ExitCode) + "）。"
                                : text;
                        }
                        return;
                    }

                    result.Message = "官方鼠标驱动安装时间较长，仍在进行。请完成安装窗口后重新检测；本次没有把安装标记为成功。";
                }
            }
        }

        private static void WriteResult(DriverInstallResult result)
        {
            try { File.WriteAllText(ResultPath, JsonConvert.SerializeObject(result)); }
            catch (Exception) { }
        }

        private static int SafeExitCode(Process process)
        {
            try { return process.ExitCode; }
            catch (Exception) { return -1; }
        }

        private static string OutputText(StringBuilder output)
        {
            lock (output)
            {
                string text = output.ToString().Trim();
                if (text.Length > 800) text = text.Substring(0, 800) + "…";
                return text;
            }
        }

        private static string Hash(string path)
        {
            using (var sha = SHA256.Create())
            using (var file = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToUpperInvariant();
        }
    }
}
