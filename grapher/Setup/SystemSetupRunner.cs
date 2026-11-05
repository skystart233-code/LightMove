using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading;

namespace grapher.Setup
{
    [DataContract]
    public sealed class DriverInstallResult
    {
        [DataMember(Name = "Success")]
        public bool Success { get; set; }

        [DataMember(Name = "Message")]
        public string Message { get; set; }

        [DataMember(Name = "NeedsRestart")]
        public bool NeedsRestart { get; set; }

        [DataMember(Name = "ExitCode")]
        public int ExitCode { get; set; }

        [DataMember(Name = "Cancelled")]
        public bool Cancelled { get; set; }
    }

    /// <summary>
    /// Real process bridge used by the launcher and by the first-run fallback.
    /// It only starts the pinned Microsoft installer or this application's
    /// elevated driver helper; arguments are fixed in code.
    /// </summary>
    public sealed class SystemSetupRunner : ISetupRunner
    {
        private static readonly TimeSpan VcTimeout = TimeSpan.FromMinutes(60);
        private static readonly TimeSpan HelperTimeout = TimeSpan.FromMinutes(15);

        private readonly string appRoot;
        private readonly string lightMoveExecutable;

        public SystemSetupRunner(string appRoot, string lightMoveExecutable)
        {
            if (string.IsNullOrWhiteSpace(appRoot)) throw new ArgumentNullException("appRoot");
            if (string.IsNullOrWhiteSpace(lightMoveExecutable)) throw new ArgumentNullException("lightMoveExecutable");
            this.appRoot = appRoot;
            this.lightMoveExecutable = lightMoveExecutable;
        }

        public SetupResult RunVcInstaller(CancellationToken token)
        {
            string staged = null;
            try
            {
                string source = Path.Combine(appRoot, VcRedistInfo.FileName);
                staged = VcRedistPackage.StageVerifiedCopy(source);

                // FileShare.Read denies write/delete while allowing the image
                // loader and installer to read the already verified file.
                using (var hold = new FileStream(staged, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    // Re-check the exact file while the read lock is held, so
                    // the launched path cannot be swapped after the copy check.
                    VcRedistPackage.VerifyFile(staged);
                    var start = new ProcessStartInfo(staged)
                    {
                        UseShellExecute = true,
                        Arguments = "/install /norestart",
                        WorkingDirectory = Path.GetDirectoryName(staged)
                    };
                    using (var process = System.Diagnostics.Process.Start(start))
                    {
                        if (process == null) return SetupResult.Failed(0, "无法启动 Microsoft Visual C++ 运行库安装程序。");
                        if (!process.WaitForExit((int)VcTimeout.TotalMilliseconds))
                            return SetupResult.Failed(0, "Microsoft Visual C++ 安装仍在进行。请完成安装窗口后重试；本次没有把安装标记为成功。");

                        return ClassifyVcExitCode(SafeExitCode(process));
                    }
                }
            }
            catch (Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223 || ex.NativeErrorCode == 1602)
                    return SetupResult.Cancelled(ex.NativeErrorCode, "已取消 Windows 管理员授权。");
                return SetupResult.Failed(ex.NativeErrorCode, "无法启动 Microsoft Visual C++ 安装程序：" + ex.Message);
            }
            catch (Exception ex)
            {
                return SetupResult.Failed(0, ex.Message);
            }
            finally
            {
                if (staged != null) VcRedistPackage.TryDeleteStaging(staged);
            }
        }

        public SetupResult RunDriverInstaller(CancellationToken token)
        {
            string resultPath = Path.Combine(appRoot, "driver-install-result.json");
            try
            {
                if (File.Exists(resultPath)) File.Delete(resultPath);
                var start = new ProcessStartInfo(lightMoveExecutable)
                {
                    UseShellExecute = true,
                    Verb = "runas",
                    Arguments = "--install-driver-helper",
                    WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden,
                    WorkingDirectory = appRoot
                };
                using (var process = System.Diagnostics.Process.Start(start))
                {
                    if (process == null) return SetupResult.Failed(0, "无法启动官方鼠标驱动安装助手。");
                    bool exited = process.WaitForExit((int)HelperTimeout.TotalMilliseconds);
                    DriverInstallResult result = ReadDriverResult(resultPath);
                    if (result == null)
                        return SetupResult.Failed(0, exited
                            ? "驱动安装助手没有返回结果，请重启后重新运行。"
                            : "驱动安装仍在进行。请完成安装窗口后重试；本次没有把安装标记为成功。");

                    if (result.Cancelled || InstallerExitCodes.IsCancelled(result.ExitCode))
                        return SetupResult.Cancelled(result.ExitCode, string.IsNullOrWhiteSpace(result.Message) ? "已取消官方鼠标驱动安装。" : result.Message);
                    if (result.Success)
                        return result.NeedsRestart ? SetupResult.SuccessRebootRequired(0) : SetupResult.Success(0);
                    if (InstallerExitCodes.IsAlreadyInstalled(result.ExitCode)) return SetupResult.AlreadyInstalled(result.ExitCode);
                    return SetupResult.Failed(result.ExitCode,
                        string.IsNullOrWhiteSpace(result.Message) ? "官方鼠标驱动安装未完成。" : result.Message);
                }
            }
            catch (Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223 || ex.NativeErrorCode == 1602)
                    return SetupResult.Cancelled(ex.NativeErrorCode, "已取消 Windows 管理员授权。");
                return SetupResult.Failed(ex.NativeErrorCode, "无法启动驱动安装助手：" + ex.Message);
            }
            catch (Exception ex)
            {
                return SetupResult.Failed(0, ex.Message);
            }
        }

        public static SetupResult ClassifyVcExitCode(int code)
        {
            int normalized = InstallerExitCodes.Normalize(code);
            switch (normalized)
            {
                case InstallerExitCodes.Success:
                    return SetupResult.Success(code);
                case InstallerExitCodes.RebootRequired:
                    return SetupResult.SuccessRebootRequired(code);
                case InstallerExitCodes.AlreadyInstalled:
                    return SetupResult.AlreadyInstalled(code);
                case InstallerExitCodes.UserCancelled:
                case InstallerExitCodes.ElevationCancelled:
                    return SetupResult.Cancelled(code,
                        "已取消 Microsoft Visual C++ 运行库安装（退出代码 " + InstallerExitCodes.Format(code) + "）。");
                default:
                    return SetupResult.Failed(code,
                        "Microsoft Visual C++ 运行库安装未完成（退出代码 " + InstallerExitCodes.Format(code) + "）。");
            }
        }

        private static DriverInstallResult ReadDriverResult(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                using (var stream = File.OpenRead(path))
                {
                    var serializer = new DataContractJsonSerializer(typeof(DriverInstallResult));
                    return serializer.ReadObject(stream) as DriverInstallResult;
                }
            }
            catch
            {
                return null;
            }
        }

        private static int SafeExitCode(System.Diagnostics.Process process)
        {
            try { return process.ExitCode; }
            catch { return -1; }
        }
    }
}
