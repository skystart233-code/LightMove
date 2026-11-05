using System;

namespace grapher.Setup
{
    public enum VcRuntimeStatus
    {
        Missing,
        Invalid,
        Older,
        Ready
    }

    public enum DriverRuntimeStatus
    {
        Missing,
        Invalid,
        InstalledPendingRestart,
        Ready
    }

    public enum SetupRunStatus
    {
        Success,
        SuccessRebootRequired,
        AlreadyInstalled,
        Cancelled,
        Failed,
        Busy
    }

    public enum SetupOutcomeKind
    {
        ReadyToLaunch,
        NeedsRestart,
        Cancelled,
        Failed,
        Busy
    }

    public sealed class VcRuntimeInfo
    {
        public VcRuntimeInfo(VcRuntimeStatus status, Version version, string rawVersion, string detail)
        {
            Status = status;
            Version = version;
            RawVersion = rawVersion;
            Detail = detail ?? string.Empty;
        }

        public VcRuntimeStatus Status { get; private set; }
        public Version Version { get; private set; }
        public string RawVersion { get; private set; }
        public string Detail { get; private set; }
        public bool IsReady { get { return Status == VcRuntimeStatus.Ready; } }
    }

    public sealed class DriverRuntimeInfo
    {
        public DriverRuntimeInfo(DriverRuntimeStatus status, string detail)
        {
            Status = status;
            Detail = detail ?? string.Empty;
        }

        public DriverRuntimeStatus Status { get; private set; }
        public string Detail { get; private set; }
        public bool IsInstalled
        {
            get { return Status == DriverRuntimeStatus.Ready || Status == DriverRuntimeStatus.InstalledPendingRestart; }
        }
        public bool IsReady { get { return Status == DriverRuntimeStatus.Ready; } }
    }

    public sealed class SetupSnapshot
    {
        public SetupSnapshot(VcRuntimeInfo vc, DriverRuntimeInfo driver)
            : this(vc, driver, false, false)
        {
        }

        public SetupSnapshot(VcRuntimeInfo vc, DriverRuntimeInfo driver, bool vcPendingRestart, bool driverPendingRestart)
        {
            Vc = vc;
            Driver = driver;
            VcPendingRestart = vcPendingRestart;
            DriverPendingRestart = driverPendingRestart || (driver != null && driver.Status == DriverRuntimeStatus.InstalledPendingRestart);
        }

        public VcRuntimeInfo Vc { get; private set; }
        public DriverRuntimeInfo Driver { get; private set; }
        public bool VcPendingRestart { get; private set; }
        public bool DriverPendingRestart { get; private set; }
        public bool PendingRestart { get { return VcPendingRestart || DriverPendingRestart; } }
        public bool CanLaunch
        {
            get
            {
                return !PendingRestart && Vc != null && Vc.IsReady && Driver != null && Driver.IsReady;
            }
        }
    }

    public sealed class SetupResult
    {
        private SetupResult(SetupRunStatus status, int exitCode, string message, bool rebootRequired)
        {
            Status = status;
            ExitCode = exitCode;
            Message = message ?? string.Empty;
            RebootRequired = rebootRequired;
        }

        public SetupRunStatus Status { get; private set; }
        public int ExitCode { get; private set; }
        public string Message { get; private set; }
        public bool RebootRequired { get; private set; }

        public static SetupResult Success(int exitCode)
        {
            return new SetupResult(SetupRunStatus.Success, exitCode, string.Empty, false);
        }

        public static SetupResult SuccessRebootRequired(int exitCode)
        {
            return new SetupResult(SetupRunStatus.SuccessRebootRequired, exitCode, string.Empty, true);
        }

        public static SetupResult AlreadyInstalled(int exitCode)
        {
            return new SetupResult(SetupRunStatus.AlreadyInstalled, exitCode, string.Empty, false);
        }

        public static SetupResult Cancelled(int exitCode, string message)
        {
            return new SetupResult(SetupRunStatus.Cancelled, exitCode, message, false);
        }

        public static SetupResult Failed(int exitCode, string message)
        {
            return new SetupResult(SetupRunStatus.Failed, exitCode, message, false);
        }

        public static SetupResult Busy()
        {
            return new SetupResult(SetupRunStatus.Busy, 0, "另一个安装步骤正在进行。", false);
        }
    }

    public sealed class SetupOutcome
    {
        private SetupOutcome(SetupOutcomeKind kind, string message, bool rebootRequired, SetupSnapshot snapshot)
        {
            Kind = kind;
            Message = message ?? string.Empty;
            RebootRequired = rebootRequired;
            Snapshot = snapshot;
        }

        public SetupOutcomeKind Kind { get; private set; }
        public string Message { get; private set; }
        public bool RebootRequired { get; private set; }
        public SetupSnapshot Snapshot { get; private set; }

        public static SetupOutcome Ready(SetupSnapshot snapshot)
        {
            return new SetupOutcome(SetupOutcomeKind.ReadyToLaunch, "运行环境和鼠标驱动已就绪。", false, snapshot);
        }

        public static SetupOutcome NeedsRestart(SetupSnapshot snapshot, string message)
        {
            return new SetupOutcome(SetupOutcomeKind.NeedsRestart, message, true, snapshot);
        }

        public static SetupOutcome Cancelled(string message)
        {
            return new SetupOutcome(SetupOutcomeKind.Cancelled, message, false, null);
        }

        public static SetupOutcome Failed(string message)
        {
            return new SetupOutcome(SetupOutcomeKind.Failed, message, false, null);
        }

        public static SetupOutcome Busy()
        {
            return new SetupOutcome(SetupOutcomeKind.Busy, "另一个安装步骤正在进行。", false, null);
        }
    }

    public interface IVcRuntimeProbe
    {
        VcRuntimeInfo Probe();
    }

    public interface IDriverRuntimeProbe
    {
        DriverRuntimeInfo Probe();
    }

    public interface ISetupRunner
    {
        SetupResult RunVcInstaller(System.Threading.CancellationToken token);
        SetupResult RunDriverInstaller(System.Threading.CancellationToken token);
    }
}
