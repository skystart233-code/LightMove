using System;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace grapher.Setup
{
    [DataContract]
    public sealed class PendingRestartState
    {
        [DataMember(Name = "BootId")]
        public string BootId { get; set; }

        [DataMember(Name = "Vc")]
        public bool Vc { get; set; }

        [DataMember(Name = "Driver")]
        public bool Driver { get; set; }

        [DataMember(Name = "Message")]
        public string Message { get; set; }

        [DataMember(Name = "CreatedUtc")]
        public string CreatedUtc { get; set; }
    }

    public interface ISetupStateStore
    {
        PendingRestartState Read();
        bool Write(PendingRestartState state);
        void Clear();
    }

    public sealed class NullSetupStateStore : ISetupStateStore
    {
        public PendingRestartState Read() { return null; }
        public bool Write(PendingRestartState state) { return false; }
        public void Clear() { }
    }

    /// <summary>
    /// The only production location is the extracted application directory.
    /// It never reads or writes user preferences or installed-package state.
    /// </summary>
    public sealed class FileSetupStateStore : ISetupStateStore
    {
        private readonly string path;

        public FileSetupStateStore(string appRoot)
        {
            if (string.IsNullOrWhiteSpace(appRoot)) throw new ArgumentNullException("appRoot");
            path = Path.Combine(appRoot, "setup-pending-restart.json");
        }

        public PendingRestartState Read()
        {
            try
            {
                if (!File.Exists(path)) return null;
                using (var stream = File.OpenRead(path))
                {
                    var serializer = new DataContractJsonSerializer(typeof(PendingRestartState));
                    return serializer.ReadObject(stream) as PendingRestartState;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        public bool Write(PendingRestartState state)
        {
            try
            {
                var serializer = new DataContractJsonSerializer(typeof(PendingRestartState));
                using (var memory = new MemoryStream())
                {
                    serializer.WriteObject(memory, state);
                    File.WriteAllBytes(path, memory.ToArray());
                }
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public void Clear()
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception) { }
        }
    }

    public interface IBootIdProvider
    {
        string GetBootId();
    }

    public sealed class NullBootIdProvider : IBootIdProvider
    {
        public string GetBootId() { return "0"; }
    }

    public sealed class WindowsBootIdProvider : IBootIdProvider
    {
        private string cached;

        public string GetBootId()
        {
            if (cached == null) cached = ReadBootId();
            return cached;
        }

        public static string FormatBootId(DateTime bootTime)
        {
            return FormatBootId(new DateTimeOffset(bootTime));
        }

        public static string FormatBootId(DateTimeOffset bootTime)
        {
            return bootTime.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture);
        }
        private static string ReadBootId()
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher("SELECT LastBootUpTime FROM Win32_OperatingSystem"))
                {
                    foreach (ManagementObject item in searcher.Get())
                    {
                        object value = item["LastBootUpTime"];
                        if (value is DateTime)
                            return FormatBootId((DateTime)value);
                        if (value != null)
                        {
                            DateTime boot = ManagementDateTimeConverter.ToDateTime(value.ToString());
                            return FormatBootId(boot);
                        }
                    }
                }
            }
            catch (Exception)
            {
                // WMI can be unavailable in constrained environments.
            }

            long ticks = 0;
            try { ticks = (long)GetTickCount64(); }
            catch (Exception) { }
            return DateTime.UtcNow.AddMilliseconds(-ticks).ToString("yyyyMMddHHmm");
        }

        [DllImport("kernel32.dll")]
        private static extern ulong GetTickCount64();
    }
}
