using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using grapher.Setup;

internal static class SetupCoordinatorTests
{
    private static int checks;

    public static int Run()
    {
        checks = 0;
        VcDetectionTests();
        CoordinatorTests();
        DriverProbeTests();
        BootIdTests();
        PendingRestartTests();
        ExitCodeTests();
        StagingTests();
        HashRejectionTests();
        return checks;
    }

    public static SetupCoordinator CreateMissingSetupCoordinator()
    {
        var vc = new MutableVcProbe(VcMissing());
        var driver = new MutableDriverProbe(DriverMissing());
        return new SetupCoordinator(vc, driver, new FakeRunner(), TimeSpan.Zero);
    }

    private static void VcDetectionTests()
    {
        Check(Probe(Both(Value(false, false, 0, false, null))).Status == VcRuntimeStatus.Missing,
            "Missing VC key was not reported as missing");
        Check(Probe(Both(Value(true, true, 0, true, "14.44.35211.0"))).Status == VcRuntimeStatus.Missing,
            "Installed=0 was not reported as missing");
        Check(Probe(Both(Value(true, true, 1, true, "14.38.33130.0"))).Status == VcRuntimeStatus.Older,
            "Older VC version was not reported as older");
        Check(Probe(Both(Value(true, true, 1, true, "14.44.35211.0"))).Status == VcRuntimeStatus.Ready,
            "Exact VC version was not ready");
        Check(Probe(Both(Value(true, true, 1, true, "14.50.0.0"))).Status == VcRuntimeStatus.Ready,
            "Newer VC version was not ready");
        Check(Probe(Both(Value(true, true, 1, false, null))).Status == VcRuntimeStatus.Invalid,
            "Missing VC version value was not treated conservatively");
        Check(Probe(Both(Value(true, true, 1, true, "not-a-version"))).Status == VcRuntimeStatus.Invalid,
            "Invalid VC version value was not treated conservatively");
        Check(Probe(Both(Value(true, false, 1, true, "14.44.35211.0"))).Status == VcRuntimeStatus.Invalid,
            "Missing Installed value was not treated conservatively");
        Check(Probe(Both(new VcRegistryValue { Error = "denied" })).Status == VcRuntimeStatus.Invalid,
            "Registry read error was not treated conservatively");

        var mixed = new FakeVcRegistryReader();
        mixed.Values[RegistryView.Registry64] = Value(true, true, 1, true, "14.38.33130.0");
        mixed.Values[RegistryView.Registry32] = Value(true, true, 1, true, "14.50.0.0");
        VcRuntimeInfo newer = Probe(mixed);
        Check(newer.Status == VcRuntimeStatus.Ready && newer.Version == new Version(14, 50, 0, 0),
            "32-bit view newer version was not selected");

        var broken64 = new FakeVcRegistryReader();
        broken64.Values[RegistryView.Registry64] = Value(true, true, 1, true, "broken");
        broken64.Values[RegistryView.Registry32] = Value(true, true, 1, true, "14.44.35211.0");
        Check(Probe(broken64).Status == VcRuntimeStatus.Ready,
            "A valid 32-bit view was discarded because the 64-bit view was invalid");

        var broken32 = new FakeVcRegistryReader();
        broken32.Values[RegistryView.Registry64] = Value(true, true, 1, true, "14.44.35211.0");
        broken32.Values[RegistryView.Registry32] = Value(true, true, 1, true, "broken");
        Check(Probe(broken32).Status == VcRuntimeStatus.Ready,
            "A valid 64-bit view was discarded because the 32-bit view was invalid");
    }

    private static void CoordinatorTests()
    {
        var ready = new MutableVcProbe(VcReady());
        var driverReady = new MutableDriverProbe(DriverReady());
        var noCalls = new FakeRunner();
        SetupOutcome both = Run(ready, driverReady, noCalls);
        Check(both.Kind == SetupOutcomeKind.ReadyToLaunch && noCalls.Calls.Count == 0,
            "Ready environment did not launch directly or invoked an installer");

        var vc = new MutableVcProbe(VcMissing());
        var driver = new MutableDriverProbe(DriverReady());
        var runner = new FakeRunner();
        runner.VcAction = () => { vc.Info = VcReady(); return SetupResult.Success(0); };
        SetupOutcome installed = Run(vc, driver, runner);
        Check(installed.Kind == SetupOutcomeKind.ReadyToLaunch && runner.Calls.Count == 1 && runner.Calls[0] == "vc",
            "Missing VC did not install first or did not open after success");

        vc = new MutableVcProbe(VcOlder());
        driver = new MutableDriverProbe(DriverReady());
        runner = new FakeRunner();
        runner.VcAction = () => { vc.Info = VcReady(); return SetupResult.Success(0); };
        installed = Run(vc, driver, runner);
        Check(installed.Kind == SetupOutcomeKind.ReadyToLaunch && runner.Calls[0] == "vc",
            "Older VC was not updated");

        vc = new MutableVcProbe(VcInvalid());
        driver = new MutableDriverProbe(DriverReady());
        runner = new FakeRunner();
        runner.VcAction = () => { vc.Info = VcReady(); return SetupResult.Success(0); };
        installed = Run(vc, driver, runner);
        Check(installed.Kind == SetupOutcomeKind.ReadyToLaunch,
            "Invalid VC registry state was not repaired");

        vc = new MutableVcProbe(VcMissing());
        driver = new MutableDriverProbe(DriverReady());
        runner = new FakeRunner();
        runner.VcAction = () => SetupResult.Success(0);
        SetupOutcome notReady = Run(vc, driver, runner);
        Check(notReady.Kind == SetupOutcomeKind.Failed && runner.Calls.Count == 1,
            "Exit code 0 without a ready runtime was incorrectly reported as success");

        vc = new MutableVcProbe(VcMissing());
        driver = new MutableDriverProbe(DriverMissing());
        runner = new FakeRunner();
        runner.VcAction = () => SetupResult.SuccessRebootRequired(3010);
        SetupOutcome reboot = Run(vc, driver, runner);
        Check(reboot.Kind == SetupOutcomeKind.NeedsRestart && reboot.RebootRequired,
            "3010 did not produce a restart-required outcome");
        Check(runner.Calls.Count == 1 && runner.Calls[0] == "vc",
            "3010 continued to the driver before the VC runtime restart");
        Check(reboot.Snapshot != null && !reboot.Snapshot.CanLaunch,
            "3010 exposed a launchable snapshot before restart");

        vc = new MutableVcProbe(VcMissing());
        driver = new MutableDriverProbe(DriverMissing());
        runner = new FakeRunner();
        runner.VcAction = () => SetupResult.Cancelled(1223, "cancelled");
        SetupOutcome cancelled = Run(vc, driver, runner);
        Check(cancelled.Kind == SetupOutcomeKind.Cancelled && runner.Calls.Count == 1 && runner.Calls[0] == "vc",
            "Cancelled VC install touched the driver or was reported as success");

        vc = new MutableVcProbe(VcMissing());
        driver = new MutableDriverProbe(DriverMissing());
        runner = new FakeRunner();
        runner.VcAction = () => SetupResult.Failed(5, "failed");
        SetupOutcome failed = Run(vc, driver, runner);
        Check(failed.Kind == SetupOutcomeKind.Failed && runner.Calls.Count == 1,
            "Failed VC install was not stopped before the driver");

        vc = new MutableVcProbe(VcMissing());
        driver = new MutableDriverProbe(DriverReady());
        runner = new FakeRunner();
        runner.VcAction = () => { vc.Info = VcReady(); return SetupResult.AlreadyInstalled(1638); };
        installed = Run(vc, driver, runner);
        Check(installed.Kind == SetupOutcomeKind.ReadyToLaunch,
            "1638 was not accepted after the installed version re-check passed");

        vc = new MutableVcProbe(VcMissing());
        driver = new MutableDriverProbe(DriverReady());
        runner = new FakeRunner();
        runner.VcAction = () => SetupResult.AlreadyInstalled(1638);
        notReady = Run(vc, driver, runner);
        Check(notReady.Kind == SetupOutcomeKind.Failed,
            "1638 was accepted without a ready installed version");

        vc = new MutableVcProbe(VcReady());
        driver = new MutableDriverProbe(DriverMissing());
        runner = new FakeRunner();
        runner.DriverAction = () => { driver.Info = DriverReady(); return SetupResult.SuccessRebootRequired(0); };
        SetupOutcome driverReboot = Run(vc, driver, runner);
        Check(driverReboot.Kind == SetupOutcomeKind.NeedsRestart && driverReboot.RebootRequired,
            "Driver install did not require a restart");
        Check(runner.Calls.Count == 1 && runner.Calls[0] == "driver",
            "Driver install ran the VC installer again");

        vc = new MutableVcProbe(VcReady());
        driver = new MutableDriverProbe(DriverMissing());
        runner = new FakeRunner();
        runner.DriverAction = () => SetupResult.Cancelled(1223, "cancelled");
        cancelled = Run(vc, driver, runner);
        Check(cancelled.Kind == SetupOutcomeKind.Cancelled,
            "Cancelled driver install was not reported as cancelled");

        vc = new MutableVcProbe(VcReady());
        driver = new MutableDriverProbe(DriverMissing());
        runner = new FakeRunner();
        runner.DriverAction = () => SetupResult.Failed(5, "failed");
        failed = Run(vc, driver, runner);
        Check(failed.Kind == SetupOutcomeKind.Failed,
            "Failed driver install was not reported as failed");

        vc = new MutableVcProbe(VcReady());
        driver = new MutableDriverProbe(DriverMissing());
        runner = new FakeRunner();
        runner.DriverAction = () => SetupResult.Success(0);
        notReady = Run(vc, driver, runner);
        Check(notReady.Kind == SetupOutcomeKind.Failed,
            "Driver success without a ready probe was incorrectly accepted");

        vc = new MutableVcProbe(VcMissing());
        driver = new MutableDriverProbe(DriverMissing());
        runner = new FakeRunner();
        runner.VcAction = () => { vc.Info = VcReady(); return SetupResult.Success(0); };
        runner.DriverAction = () => { driver.Info = DriverReady(); return SetupResult.SuccessRebootRequired(0); };
        reboot = Run(vc, driver, runner);
        Check(reboot.Kind == SetupOutcomeKind.NeedsRestart, "Both installers did not end in a restart prompt");
        Check(runner.Calls.Count == 2 && runner.Calls[0] == "vc" && runner.Calls[1] == "driver",
            "Both installers did not run VC before driver");

        vc = new MutableVcProbe(VcMissing());
        driver = new MutableDriverProbe(DriverReady());
        runner = new FakeRunner { Block = true };
        runner.VcAction = () => { vc.Info = VcReady(); return SetupResult.Success(0); };
        var coordinator = new SetupCoordinator(vc, driver, runner, TimeSpan.Zero);
        Task<SetupOutcome> first = coordinator.InstallAndOpenAsync(CancellationToken.None);
        Check(runner.Entered.Wait(5000), "Blocked runner was not entered");
        Task<SetupOutcome> second = coordinator.InstallAndOpenAsync(CancellationToken.None);
        Check(second.Wait(5000) && second.Result.Kind == SetupOutcomeKind.Busy,
            "Repeated click was not rejected while an install was active");
        runner.Release.Set();
        Check(first.Wait(5000) && first.Result.Kind == SetupOutcomeKind.ReadyToLaunch,
            "First install did not finish after the repeated-click check");
        Check(runner.Calls.Count == 1, "Repeated click launched the installer twice");

        var throwing = new SetupCoordinator(new ThrowingVcProbe(), driver, new FakeRunner(), TimeSpan.Zero);
        Check(throwing.Refresh().Vc.Status == VcRuntimeStatus.Invalid,
            "A throwing probe escaped instead of being treated conservatively");
    }

    private static void DriverProbeTests()
    {
        Check(DriverProbe(false, null, true, OfficialPackageHashes.DriverSha256).Status == DriverRuntimeStatus.Missing,
            "Missing service was not reported");
        Check(DriverProbe(true, null, true, OfficialPackageHashes.DriverSha256).Status == DriverRuntimeStatus.Missing,
            "Missing upper filters were not reported");
        Check(DriverProbe(true, new[] { "mouclass" }, true, OfficialPackageHashes.DriverSha256).Status == DriverRuntimeStatus.Missing,
            "Missing rawaccel filter was not reported");
        Check(DriverProbe(true, new[] { "rawaccel", "mouclass" }, false, OfficialPackageHashes.DriverSha256).Status == DriverRuntimeStatus.Missing,
            "Missing driver file was not reported");
        Check(DriverProbe(true, new[] { "rawaccel", "mouclass" }, true, "BAD").Status == DriverRuntimeStatus.Invalid,
            "Driver hash mismatch was not treated conservatively");
        Check(DriverProbe(true, new[] { "rawaccel", "mouclass" }, true, OfficialPackageHashes.DriverSha256).Status == DriverRuntimeStatus.Ready,
            "Correct official driver was not ready");
        Check(DriverProbe(true, new[] { "rawaccel", "mouclass" }, true, OfficialPackageHashes.DriverSha256, DriverServiceState.Stopped).Status == DriverRuntimeStatus.InstalledPendingRestart,
            "Stopped driver service was not treated as pending restart");
        Check(DriverProbe(true, new[] { "rawaccel", "mouclass" }, true, OfficialPackageHashes.DriverSha256, DriverServiceState.StartPending).Status == DriverRuntimeStatus.InstalledPendingRestart,
            "Start-pending driver service was not treated as not ready");
        Check(DriverProbe(true, new[] { "rawaccel", "mouclass" }, true, OfficialPackageHashes.DriverSha256, DriverServiceState.Missing).Status == DriverRuntimeStatus.Invalid,
            "Missing SCM service was not treated conservatively");
        Check(DriverProbe(true, new[] { "rawaccel", "mouclass" }, true, OfficialPackageHashes.DriverSha256, DriverServiceState.Running).Status == DriverRuntimeStatus.Ready,
            "Running SCM service was not ready");
        Check(DriverPendingRestart().IsInstalled && !DriverPendingRestart().IsReady,
            "Pending driver was not installed-but-not-ready");
    }

    private static void PendingRestartTests()
    {
        var boot = new FakeBootIdProvider { Id = "boot-A" };
        var store = new MemorySetupStateStore();
        var vc = new MutableVcProbe(VcMissing());
        var driver = new MutableDriverProbe(DriverMissing());
        var runner = new FakeRunner();
        runner.VcAction = () => SetupResult.SuccessRebootRequired(3010);
        var coordinator = new SetupCoordinator(vc, driver, runner, TimeSpan.Zero, boot, store);
        SetupOutcome first = coordinator.InstallAndOpenAsync(CancellationToken.None).Result;
        Check(first.Kind == SetupOutcomeKind.NeedsRestart, "3010 did not request restart");
        Check(runner.Calls.Count == 1 && runner.Calls[0] == "vc", "3010 reached the driver runner");
        Check(store.State != null && store.State.Vc && store.State.BootId == "boot-A",
            "3010 did not persist the boot-bound pending state");
        Check(!coordinator.Refresh().CanLaunch, "3010 snapshot became launchable");

        var sameBootRunner = new FakeRunner();
        var sameBoot = new SetupCoordinator(vc, driver, sameBootRunner, TimeSpan.Zero, boot, store);
        SetupSnapshot reopened = sameBoot.Refresh();
        Check(reopened.PendingRestart && reopened.VcPendingRestart && !reopened.CanLaunch,
            "new coordinator in the same boot lost the pending restart");
        vc.Info = VcReady();
        driver.Info = DriverReady();
        SetupSnapshot stillPending = sameBoot.Refresh();
        Check(stillPending.PendingRestart && !stillPending.CanLaunch,
            "same-boot ready probes bypassed the pending restart");
        SetupOutcome sameOutcome = sameBoot.InstallAndOpenAsync(CancellationToken.None).Result;
        Check(sameOutcome.Kind == SetupOutcomeKind.NeedsRestart && sameBootRunner.Calls.Count == 0,
            "same-boot reopen reinstalled or launched");

        vc.Info = VcReady();
        driver.Info = DriverReady();
        boot.Id = "boot-B";
        var nextBootRunner = new FakeRunner();
        var nextBoot = new SetupCoordinator(vc, driver, nextBootRunner, TimeSpan.Zero, boot, store);
        SetupSnapshot afterReboot = nextBoot.Refresh();
        Check(!afterReboot.PendingRestart && afterReboot.CanLaunch, "new boot did not clear the pending restart");
        Check(store.State == null, "new boot did not clear the persisted pending state");
        Check(nextBoot.InstallAndOpenAsync(CancellationToken.None).Result.Kind == SetupOutcomeKind.ReadyToLaunch && nextBootRunner.Calls.Count == 0,
            "ready environment after reboot invoked an installer");

        var driverPending = new MutableDriverProbe(DriverPendingRestart());
        var pendingRunner = new FakeRunner();
        var pendingCoordinator = new SetupCoordinator(new MutableVcProbe(VcReady()), driverPending, pendingRunner, TimeSpan.Zero,
            new FakeBootIdProvider { Id = "boot-C" }, new MemorySetupStateStore());
        Check(pendingCoordinator.Refresh().DriverPendingRestart && !pendingCoordinator.Refresh().CanLaunch,
            "installed but not running driver was treated as launchable");
        Check(pendingCoordinator.InstallAndOpenAsync(CancellationToken.None).Result.Kind == SetupOutcomeKind.NeedsRestart && pendingRunner.Calls.Count == 0,
            "installed but not running driver was reinstalled");

        var installBoot = new FakeBootIdProvider { Id = "boot-D" };
        var installStore = new MemorySetupStateStore();
        var installDriver = new MutableDriverProbe(DriverMissing());
        var installRunner = new FakeRunner();
        installRunner.DriverAction = () => { installDriver.Info = DriverPendingRestart(); return SetupResult.SuccessRebootRequired(0); };
        var installCoordinator = new SetupCoordinator(new MutableVcProbe(VcReady()), installDriver, installRunner, TimeSpan.Zero, installBoot, installStore);
        SetupOutcome installedOutcome = installCoordinator.InstallAndOpenAsync(CancellationToken.None).Result;
        Check(installedOutcome.Kind == SetupOutcomeKind.NeedsRestart && installRunner.Calls.Count == 1,
            "new driver install did not stop at restart");
        Check(installStore.State != null && installStore.State.Driver && !installStore.State.Vc,
            "new driver install did not persist a driver pending state");
        Check(!installCoordinator.Refresh().CanLaunch, "new driver install became launchable before restart");
    }

    private static void ExitCodeTests()
    {
        Check(SystemSetupRunner.ClassifyVcExitCode(0).Status == SetupRunStatus.Success, "0 was not classified as success");
        Check(SystemSetupRunner.ClassifyVcExitCode(3010).Status == SetupRunStatus.SuccessRebootRequired, "3010 was not classified as reboot-required success");
        Check(SystemSetupRunner.ClassifyVcExitCode(1638).Status == SetupRunStatus.AlreadyInstalled, "1638 was not classified as already installed");
        Check(SystemSetupRunner.ClassifyVcExitCode(1602).Status == SetupRunStatus.Cancelled, "1602 was not classified as cancelled");
        Check(SystemSetupRunner.ClassifyVcExitCode(1223).Status == SetupRunStatus.Cancelled, "1223 was not classified as cancelled");
        Check(SystemSetupRunner.ClassifyVcExitCode(5).Status == SetupRunStatus.Failed, "unexpected code was not classified as failed");

        int h1602 = unchecked((int)0x80070642);
        int h1223 = unchecked((int)0x800704C7);
        int h1638 = unchecked((int)0x80070666);
        Check(InstallerExitCodes.Normalize(h1602) == 1602, "0x80070642 did not normalize to 1602");
        Check(InstallerExitCodes.Normalize(h1223) == 1223, "0x800704C7 did not normalize to 1223");
        Check(InstallerExitCodes.Normalize(h1638) == 1638, "0x80070666 did not normalize to 1638");
        SetupResult hCancel = SystemSetupRunner.ClassifyVcExitCode(h1602);
        Check(hCancel.Status == SetupRunStatus.Cancelled && hCancel.ExitCode == h1602,
            "HRESULT 0x80070642 lost its diagnostic code or classification");
        Check(SystemSetupRunner.ClassifyVcExitCode(h1223).Status == SetupRunStatus.Cancelled,
            "HRESULT 0x800704C7 was not classified as cancelled");
        SetupResult hAlready = SystemSetupRunner.ClassifyVcExitCode(h1638);
        Check(hAlready.Status == SetupRunStatus.AlreadyInstalled && hAlready.ExitCode == h1638,
            "HRESULT 0x80070666 was not classified as already installed");
        Check(InstallerExitCodes.IsCancelled(h1602) && InstallerExitCodes.IsAlreadyInstalled(h1638),
            "helper classification helpers did not accept HRESULT forms");
    }

    private static void StagingTests()
    {
        string expected = Path.Combine(Path.GetTempPath(), "LightMove-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(expected);
        string expectedFile = Path.Combine(expected, VcRedistInfo.FileName);
        File.WriteAllText(expectedFile, "staging");
        try
        {
            VcRedistPackage.TryDeleteStaging(expectedFile);
            Check(!Directory.Exists(expected), "exact staging directory was not deleted");

            string other = Path.Combine(Path.GetTempPath(), "LightMoveTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(other);
            string otherFile = Path.Combine(other, VcRedistInfo.FileName);
            File.WriteAllText(otherFile, "keep");
            try
            {
                VcRedistPackage.TryDeleteStaging(otherFile);
                Check(Directory.Exists(other), "non-matching temp directory was deleted");
            }
            finally
            {
                try { Directory.Delete(other, true); }
                catch (Exception) { }
            }
        }
        finally
        {
            try { if (Directory.Exists(expected)) Directory.Delete(expected, true); }
            catch (Exception) { }
        }
    }

    private static void BootIdTests()
    {
        DateTime boot = new DateTime(2026, 10, 15, 8, 30, 12, 345, DateTimeKind.Utc);
        string first = WindowsBootIdProvider.FormatBootId(boot);
        string second = WindowsBootIdProvider.FormatBootId(boot.AddMilliseconds(1));
        Check(first != second, "boot ID truncates sub-minute precision");
        DateTimeOffset east = new DateTimeOffset(2026, 10, 15, 16, 30, 12, 345, TimeSpan.FromHours(8));
        DateTimeOffset west = new DateTimeOffset(2026, 10, 15, 3, 30, 12, 345, TimeSpan.FromHours(-5));
        Check(WindowsBootIdProvider.FormatBootId(east) == WindowsBootIdProvider.FormatBootId(west),
            "same boot instant with different local offsets produced different IDs");
    }
    private static void HashRejectionTests()
    {
        string directory = Path.Combine(Path.GetTempPath(), "LightMoveTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string missing = Path.Combine(directory, "missing.exe");
            Check(Throws<FileNotFoundException>(() => VcRedistPackage.VerifyFile(missing)),
                "Missing VC installer did not throw");

            string wrongSize = Path.Combine(directory, "wrong-size.exe");
            File.WriteAllText(wrongSize, "not the redistributable");
            Check(Throws<InvalidDataException>(() => VcRedistPackage.VerifyFile(wrongSize)),
                "Wrong-size VC installer was not rejected");

            string wrongHash = Path.Combine(directory, "wrong-hash.exe");
            using (var stream = File.Create(wrongHash)) stream.SetLength(VcRedistInfo.Size);
            Check(Throws<InvalidDataException>(() => VcRedistPackage.VerifyFile(wrongHash)),
                "Wrong-hash VC installer was not rejected");
        }
        finally
        {
            try { Directory.Delete(directory, true); }
            catch (Exception) { }
        }
    }

    private static bool Throws<T>(Action action) where T : Exception
    {
        try { action(); return false; }
        catch (T) { checks++; return true; }
        catch (Exception) { return false; }
    }

    private static SetupOutcome Run(MutableVcProbe vc, MutableDriverProbe driver, FakeRunner runner)
    {
        return new SetupCoordinator(vc, driver, runner, TimeSpan.Zero).InstallAndOpenAsync(CancellationToken.None).Result;
    }

    private static VcRuntimeInfo Probe(IVcRegistryReader reader)
    {
        return new VcRuntimeProbe(reader, VcRedistInfo.MinimumVersion).Probe();
    }

    private static VcRuntimeInfo Probe(FakeVcRegistryReader reader)
    {
        return Probe((IVcRegistryReader)reader);
    }

    private static FakeVcRegistryReader Both(VcRegistryValue value)
    {
        var reader = new FakeVcRegistryReader();
        reader.Values[RegistryView.Registry64] = value;
        reader.Values[RegistryView.Registry32] = value;
        return reader;
    }

    private static VcRegistryValue Value(bool key, bool installedPresent, int installed, bool versionPresent, string version)
    {
        return new VcRegistryValue
        {
            KeyExists = key,
            InstalledPresent = installedPresent,
            Installed = installed,
            VersionPresent = versionPresent,
            Version = version
        };
    }

    private static VcRuntimeInfo VcReady()
    {
        return new VcRuntimeInfo(VcRuntimeStatus.Ready, new Version(14, 44, 35211, 0), "14.44.35211.0", "ready");
    }

    private static VcRuntimeInfo VcMissing()
    {
        return new VcRuntimeInfo(VcRuntimeStatus.Missing, null, null, "missing");
    }

    private static VcRuntimeInfo VcOlder()
    {
        return new VcRuntimeInfo(VcRuntimeStatus.Older, new Version(14, 38, 33130, 0), "14.38.33130.0", "older");
    }

    private static VcRuntimeInfo VcInvalid()
    {
        return new VcRuntimeInfo(VcRuntimeStatus.Invalid, null, null, "invalid");
    }

    private static DriverRuntimeInfo DriverReady()
    {
        return new DriverRuntimeInfo(DriverRuntimeStatus.Ready, "ready");
    }

    private static DriverRuntimeInfo DriverMissing()
    {
        return new DriverRuntimeInfo(DriverRuntimeStatus.Missing, "missing");
    }

    private static DriverRuntimeInfo DriverPendingRestart()
    {
        return new DriverRuntimeInfo(DriverRuntimeStatus.InstalledPendingRestart, "pending restart");
    }

    private static DriverRuntimeInfo DriverProbe(bool service, string[] filters, bool fileExists, string hash, DriverServiceState state = DriverServiceState.Running)
    {
        return new DriverRuntimeProbe(new FakeDriverRegistry(service, filters), new FakeDriverFiles(fileExists, hash), new FakeDriverService(state)).Probe();
    }

    private sealed class FakeVcRegistryReader : IVcRegistryReader
    {
        public readonly Dictionary<RegistryView, VcRegistryValue> Values = new Dictionary<RegistryView, VcRegistryValue>();

        public VcRegistryValue Read(RegistryView view)
        {
            VcRegistryValue value;
            return Values.TryGetValue(view, out value) ? value : new VcRegistryValue();
        }
    }

    private sealed class MutableVcProbe : IVcRuntimeProbe
    {
        public MutableVcProbe(VcRuntimeInfo info) { Info = info; }
        public VcRuntimeInfo Info;
        public VcRuntimeInfo Probe() { return Info; }
    }

    private sealed class ThrowingVcProbe : IVcRuntimeProbe
    {
        public VcRuntimeInfo Probe() { throw new InvalidOperationException("probe failed"); }
    }

    private sealed class MutableDriverProbe : IDriverRuntimeProbe
    {
        public MutableDriverProbe(DriverRuntimeInfo info) { Info = info; }
        public DriverRuntimeInfo Info;
        public DriverRuntimeInfo Probe() { return Info; }
    }

    private sealed class FakeRunner : ISetupRunner
    {
        public readonly List<string> Calls = new List<string>();
        public readonly ManualResetEventSlim Entered = new ManualResetEventSlim(false);
        public readonly ManualResetEventSlim Release = new ManualResetEventSlim(false);
        public bool Block;
        public Func<SetupResult> VcAction;
        public Func<SetupResult> DriverAction;

        public SetupResult RunVcInstaller(CancellationToken token)
        {
            Calls.Add("vc");
            if (Block)
            {
                Entered.Set();
                if (!Release.Wait(5000)) throw new TimeoutException("test runner was not released");
            }
            return VcAction == null ? SetupResult.Success(0) : VcAction();
        }

        public SetupResult RunDriverInstaller(CancellationToken token)
        {
            Calls.Add("driver");
            return DriverAction == null ? SetupResult.Success(0) : DriverAction();
        }
    }

    private sealed class FakeDriverRegistry : IDriverRegistryReader
    {
        private readonly bool service;
        private readonly string[] filters;

        public FakeDriverRegistry(bool service, string[] filters)
        {
            this.service = service;
            this.filters = filters;
        }

        public bool ServiceExists() { return service; }
        public string[] ReadUpperFilters() { return filters; }
    }

    private sealed class FakeDriverFiles : IDriverFileProbe
    {
        private readonly bool exists;
        private readonly string hash;

        public FakeDriverFiles(bool exists, string hash)
        {
            this.exists = exists;
            this.hash = hash;
        }

        public string SystemDirectory { get { return @"C:\Windows"; } }
        public bool FileExists(string path) { return exists; }
        public string ComputeSha256(string path) { return hash; }
    }

    private sealed class FakeDriverService : IDriverServiceStateReader
    {
        private readonly DriverServiceState state;

        public FakeDriverService(DriverServiceState state)
        {
            this.state = state;
        }

        public DriverServiceState Read() { return state; }
    }

    private sealed class FakeBootIdProvider : IBootIdProvider
    {
        public string Id;
        public string GetBootId() { return Id; }
    }

    private sealed class MemorySetupStateStore : ISetupStateStore
    {
        public PendingRestartState State;
        public PendingRestartState Read() { return State; }
        public bool Write(PendingRestartState state) { State = state; return true; }
        public void Clear() { State = null; }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        checks++;
    }
}
