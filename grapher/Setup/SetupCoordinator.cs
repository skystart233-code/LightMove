using System;
using System.Threading;
using System.Threading.Tasks;

namespace grapher.Setup
{
    /// <summary>
    /// Pure orchestration for the two prerequisites. It never starts the app,
    /// never restarts Windows and never changes registry state directly; all
    /// process, registry and boot-state access is behind injectable interfaces.
    /// </summary>
    public sealed class SetupCoordinator
    {
        private readonly IVcRuntimeProbe vcProbe;
        private readonly IDriverRuntimeProbe driverProbe;
        private readonly ISetupRunner runner;
        private readonly TimeSpan readinessTimeout;
        private readonly IBootIdProvider bootIds;
        private readonly ISetupStateStore stateStore;
        private readonly object gate = new object();
        private bool busy;

        public SetupCoordinator(IVcRuntimeProbe vcProbe, IDriverRuntimeProbe driverProbe, ISetupRunner runner)
            : this(vcProbe, driverProbe, runner, TimeSpan.FromSeconds(10), null, null)
        {
        }

        public SetupCoordinator(IVcRuntimeProbe vcProbe, IDriverRuntimeProbe driverProbe, ISetupRunner runner, TimeSpan readinessTimeout)
            : this(vcProbe, driverProbe, runner, readinessTimeout, null, null)
        {
        }

        public SetupCoordinator(IVcRuntimeProbe vcProbe, IDriverRuntimeProbe driverProbe, ISetupRunner runner,
            TimeSpan readinessTimeout, IBootIdProvider bootIds, ISetupStateStore stateStore)
        {
            if (vcProbe == null) throw new ArgumentNullException("vcProbe");
            if (driverProbe == null) throw new ArgumentNullException("driverProbe");
            if (runner == null) throw new ArgumentNullException("runner");
            this.vcProbe = vcProbe;
            this.driverProbe = driverProbe;
            this.runner = runner;
            this.readinessTimeout = readinessTimeout < TimeSpan.Zero ? TimeSpan.Zero : readinessTimeout;
            this.bootIds = bootIds ?? new NullBootIdProvider();
            this.stateStore = stateStore ?? new NullSetupStateStore();
        }

        public bool IsBusy
        {
            get { lock (gate) return busy; }
        }

        public SetupSnapshot Refresh()
        {
            VcRuntimeInfo vc = ReadVc();
            DriverRuntimeInfo driver = ReadDriver();
            PendingRestartState state = ReadState();
            bool vcPending = state != null && state.Vc;
            bool driverPending = (state != null && state.Driver) || driver.Status == DriverRuntimeStatus.InstalledPendingRestart;
            return new SetupSnapshot(vc, driver, vcPending, driverPending);
        }

        public Task<SetupOutcome> InstallAndOpenAsync(CancellationToken token)
        {
            lock (gate)
            {
                if (busy) return Task.FromResult(SetupOutcome.Busy());
                busy = true;
            }

            return Task.Run(() =>
            {
                try
                {
                    return InstallCore(token);
                }
                finally
                {
                    lock (gate) busy = false;
                }
            });
        }

        private SetupOutcome InstallCore(CancellationToken token)
        {
            SetupSnapshot snapshot = Refresh();
            if (snapshot.VcPendingRestart)
                return SetupOutcome.NeedsRestart(snapshot, "Visual C++ 运行库已安装，需要重启后才会完全生效。本次不会继续安装驱动。");
            if (snapshot.CanLaunch) return SetupOutcome.Ready(snapshot);

            if (!snapshot.Vc.IsReady)
            {
                if (token.IsCancellationRequested) return SetupOutcome.Cancelled("已取消安装。");

                SetupResult result = runner.RunVcInstaller(token);
                if (result.Status == SetupRunStatus.Busy) return SetupOutcome.Busy();
                if (result.Status == SetupRunStatus.Cancelled)
                    return SetupOutcome.Cancelled(MessageOr(result, "已取消 Visual C++ 运行库安装。"));
                if (result.Status == SetupRunStatus.Failed)
                    return SetupOutcome.Failed(MessageOr(result, "Visual C++ 运行库安装未完成。"));

                if (result.Status == SetupRunStatus.SuccessRebootRequired)
                {
                    // 3010 is success-with-reboot. Never run the driver helper or
                    // the mixed-mode app before that restart.
                    WritePending(true, snapshot.DriverPendingRestart, "Visual C++ 运行库已安装，需要重启后生效。");
                    return SetupOutcome.NeedsRestart(Refresh(),
                        "Visual C++ 运行库已安装，需要重启后才会完全生效。本次不会继续安装驱动。");
                }

                if (result.Status == SetupRunStatus.AlreadyInstalled)
                {
                    VcRuntimeInfo installed = ReadVc();
                    if (!installed.IsReady)
                        return SetupOutcome.Failed("系统报告已有其他版本的 Visual C++ 运行库，但同版本或更新版本尚未就绪。请重启后重试。");
                }
                else
                {
                    VcRuntimeInfo after = WaitForVcReady();
                    if (!after.IsReady)
                        return SetupOutcome.Failed("Visual C++ 运行库安装程序已结束，但系统仍未报告可用版本。请重启后重试。");
                }
            }

            snapshot = Refresh();
            if (snapshot.VcPendingRestart)
                return SetupOutcome.NeedsRestart(snapshot, "Visual C++ 运行库已安装，需要重启后才会完全生效。本次不会继续安装驱动。");
            if (snapshot.DriverPendingRestart)
                return SetupOutcome.NeedsRestart(snapshot, "官方鼠标驱动已安装，需要重启后才会启用。");

            if (!snapshot.Driver.IsReady)
            {
                if (token.IsCancellationRequested) return SetupOutcome.Cancelled("已取消安装。");

                SetupResult result = runner.RunDriverInstaller(token);
                if (result.Status == SetupRunStatus.Busy) return SetupOutcome.Busy();
                if (result.Status == SetupRunStatus.Cancelled)
                    return SetupOutcome.Cancelled(MessageOr(result, "已取消官方鼠标驱动安装。"));
                if (result.Status == SetupRunStatus.Failed)
                    return SetupOutcome.Failed(MessageOr(result, "官方鼠标驱动安装未完成。"));

                DriverRuntimeInfo after = WaitForDriverInstalled();
                if (!after.IsInstalled)
                    return SetupOutcome.Failed("官方鼠标驱动安装程序已结束，但系统检测仍未通过。请重启后重新运行。");

                if (result.Status == SetupRunStatus.SuccessRebootRequired || after.Status == DriverRuntimeStatus.InstalledPendingRestart)
                {
                    WritePending(false, true, "官方鼠标驱动已安装，需要重启后启用。");
                    return SetupOutcome.NeedsRestart(Refresh(), "官方鼠标驱动已安装，需要重启后才会启用。");
                }

                // A helper that reported plain success without a new driver
                // change means the driver was already enabled; do not force a
                // redundant restart.
            }

            SetupSnapshot final = Refresh();
            if (final.CanLaunch) return SetupOutcome.Ready(final);
            if (final.PendingRestart)
                return SetupOutcome.NeedsRestart(final, "安装已完成，需要重启后才会完全生效。");
            return SetupOutcome.Failed("组件已安装，但环境检测仍未全部通过。请重启后重新运行。");
        }

        private VcRuntimeInfo WaitForVcReady()
        {
            DateTime deadline = DateTime.UtcNow + readinessTimeout;
            VcRuntimeInfo last = null;
            while (true)
            {
                last = ReadVc();
                if (last.IsReady) return last;
                if (DateTime.UtcNow >= deadline) break;
                Thread.Sleep(250);
            }
            return last;
        }

        private DriverRuntimeInfo WaitForDriverInstalled()
        {
            DateTime deadline = DateTime.UtcNow + readinessTimeout;
            DriverRuntimeInfo last = null;
            while (true)
            {
                last = ReadDriver();
                if (last.IsInstalled) return last;
                if (DateTime.UtcNow >= deadline) break;
                Thread.Sleep(250);
            }
            return last;
        }

        private PendingRestartState ReadState()
        {
            try
            {
                PendingRestartState state = stateStore.Read();
                if (state == null) return null;
                string bootId = bootIds.GetBootId();
                if (string.IsNullOrEmpty(state.BootId) || !string.Equals(state.BootId, bootId, StringComparison.Ordinal))
                {
                    stateStore.Clear();
                    return null;
                }
                return state;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private void WritePending(bool vc, bool driver, string message)
        {
            try
            {
                stateStore.Write(new PendingRestartState
                {
                    BootId = bootIds.GetBootId(),
                    Vc = vc,
                    Driver = driver,
                    Message = message,
                    CreatedUtc = DateTime.UtcNow.ToString("O")
                });
            }
            catch (Exception)
            {
                // The probe state still prevents a second install of an
                // already-installed driver; VC 3010 remains a restart prompt.
            }
        }

        private VcRuntimeInfo ReadVc()
        {
            try
            {
                VcRuntimeInfo info = vcProbe.Probe();
                return info ?? new VcRuntimeInfo(VcRuntimeStatus.Invalid, null, null, "运行库检测没有返回结果。");
            }
            catch (Exception ex)
            {
                return new VcRuntimeInfo(VcRuntimeStatus.Invalid, null, null, "运行库检测失败：" + ex.Message);
            }
        }

        private DriverRuntimeInfo ReadDriver()
        {
            try
            {
                DriverRuntimeInfo info = driverProbe.Probe();
                return info ?? new DriverRuntimeInfo(DriverRuntimeStatus.Invalid, "驱动检测没有返回结果。");
            }
            catch (Exception ex)
            {
                return new DriverRuntimeInfo(DriverRuntimeStatus.Invalid, "驱动检测失败：" + ex.Message);
            }
        }

        private static string MessageOr(SetupResult result, string fallback)
        {
            return string.IsNullOrWhiteSpace(result.Message) ? fallback : result.Message;
        }
    }
}
