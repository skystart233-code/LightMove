using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.ServiceProcess;
using Microsoft.Win32;

namespace grapher.Setup
{
    public interface IDriverRegistryReader
    {
        bool ServiceExists();
        string[] ReadUpperFilters();
    }

    public interface IDriverFileProbe
    {
        string SystemDirectory { get; }
        bool FileExists(string path);
        string ComputeSha256(string path);
    }

    public enum DriverServiceState
    {
        Missing,
        Stopped,
        StartPending,
        StopPending,
        Running,
        Unknown
    }

    public interface IDriverServiceStateReader
    {
        DriverServiceState Read();
    }

    public sealed class RegistryDriverRegistryReader : IDriverRegistryReader
    {
        public bool ServiceExists()
        {
            using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\rawaccel"))
                return key != null;
        }

        public string[] ReadUpperFilters()
        {
            using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e96f-e325-11ce-bfc1-08002be10318}"))
            {
                if (key == null) return null;
                object value = key.GetValue("UpperFilters");
                string[] filters = value as string[];
                if (filters != null) return filters;
                string text = value as string;
                if (!string.IsNullOrEmpty(text)) return text.Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
                return null;
            }
        }
    }

    public sealed class SystemDriverFileProbe : IDriverFileProbe
    {
        public string SystemDirectory { get { return Environment.SystemDirectory; } }

        public bool FileExists(string path)
        {
            return File.Exists(path);
        }

        public string ComputeSha256(string path)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToUpperInvariant();
        }
    }

    /// <summary>
    /// Queries the SCM only. A kernel filter driver can be installed and still
    /// be stopped until Windows restarts; that is not a launchable state.
    /// </summary>
    public sealed class ServiceControllerDriverStateReader : IDriverServiceStateReader
    {
        public DriverServiceState Read()
        {
            try
            {
                using (var service = new ServiceController("rawaccel"))
                {
                    switch (service.Status)
                    {
                        case ServiceControllerStatus.Running: return DriverServiceState.Running;
                        case ServiceControllerStatus.Stopped: return DriverServiceState.Stopped;
                        case ServiceControllerStatus.StartPending: return DriverServiceState.StartPending;
                        case ServiceControllerStatus.StopPending: return DriverServiceState.StopPending;
                        case ServiceControllerStatus.Paused: return DriverServiceState.Stopped;
                        default: return DriverServiceState.Unknown;
                    }
                }
            }
            catch (InvalidOperationException)
            {
                return DriverServiceState.Missing;
            }
            catch (Win32Exception ex)
            {
                return ex.NativeErrorCode == 1060 ? DriverServiceState.Missing : DriverServiceState.Unknown;
            }
            catch (Exception)
            {
                return DriverServiceState.Unknown;
            }
        }
    }

    public sealed class DriverRuntimeProbe : IDriverRuntimeProbe
    {
        private readonly IDriverRegistryReader registry;
        private readonly IDriverFileProbe files;
        private readonly IDriverServiceStateReader service;

        public DriverRuntimeProbe(IDriverRegistryReader registry, IDriverFileProbe files)
            : this(registry, files, new ServiceControllerDriverStateReader())
        {
        }

        public DriverRuntimeProbe(IDriverRegistryReader registry, IDriverFileProbe files, IDriverServiceStateReader service)
        {
            if (registry == null) throw new ArgumentNullException("registry");
            if (files == null) throw new ArgumentNullException("files");
            if (service == null) throw new ArgumentNullException("service");
            this.registry = registry;
            this.files = files;
            this.service = service;
        }

        public DriverRuntimeInfo Probe()
        {
            try
            {
                if (!registry.ServiceExists())
                    return new DriverRuntimeInfo(DriverRuntimeStatus.Missing, "尚未安装官方鼠标驱动。");

                string[] filters = registry.ReadUpperFilters();
                if (filters == null || !filters.Contains("rawaccel") || !filters.Contains("mouclass"))
                    return new DriverRuntimeInfo(DriverRuntimeStatus.Missing, "鼠标筛选器尚未启用官方驱动。");

                string path = Path.Combine(files.SystemDirectory, "drivers", "rawaccel.sys");
                if (!files.FileExists(path))
                    return new DriverRuntimeInfo(DriverRuntimeStatus.Missing, "系统驱动文件不存在。");

                string hash = files.ComputeSha256(path);
                if (!string.Equals(hash, OfficialPackageHashes.DriverSha256, StringComparison.OrdinalIgnoreCase))
                    return new DriverRuntimeInfo(DriverRuntimeStatus.Invalid, "系统驱动文件与官方 v1.7.1 版本不一致。");

                DriverServiceState state = service.Read();
                if (state == DriverServiceState.Running)
                    return new DriverRuntimeInfo(DriverRuntimeStatus.Ready, "官方鼠标驱动已启用。");
                if (state == DriverServiceState.Missing)
                    return new DriverRuntimeInfo(DriverRuntimeStatus.Invalid, "驱动文件存在，但 Windows 服务管理器找不到 rawaccel 服务。");

                return new DriverRuntimeInfo(DriverRuntimeStatus.InstalledPendingRestart,
                    "官方鼠标驱动已安装，重启后才会启用。");
            }
            catch (Exception ex)
            {
                return new DriverRuntimeInfo(DriverRuntimeStatus.Invalid, "驱动检测失败：" + ex.Message);
            }
        }
    }
}
