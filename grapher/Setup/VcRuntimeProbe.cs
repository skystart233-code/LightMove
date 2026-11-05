using System;
using System.Globalization;
using Microsoft.Win32;

namespace grapher.Setup
{
    public sealed class VcRegistryValue
    {
        public bool KeyExists { get; set; }
        public bool InstalledPresent { get; set; }
        public int Installed { get; set; }
        public bool VersionPresent { get; set; }
        public string Version { get; set; }
        public string Error { get; set; }
    }

    public interface IVcRegistryReader
    {
        VcRegistryValue Read(RegistryView view);
    }

    public sealed class RegistryVcRegistryReader : IVcRegistryReader
    {
        private const string RuntimeKey = @"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64";

        public VcRegistryValue Read(RegistryView view)
        {
            var value = new VcRegistryValue();
            try
            {
                using (var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                using (var key = baseKey.OpenSubKey(RuntimeKey))
                {
                    if (key == null) return value;
                    value.KeyExists = true;
                    object installed = key.GetValue("Installed", null);
                    if (installed != null)
                    {
                        value.InstalledPresent = true;
                        value.Installed = Convert.ToInt32(installed, CultureInfo.InvariantCulture);
                    }
                    string version = key.GetValue("Version", null) as string;
                    if (!string.IsNullOrWhiteSpace(version))
                    {
                        value.VersionPresent = true;
                        value.Version = version.Trim();
                    }
                }
            }
            catch (Exception ex)
            {
                value.Error = ex.Message;
            }
            return value;
        }
    }

    public sealed class VcRuntimeProbe : IVcRuntimeProbe
    {
        private readonly IVcRegistryReader reader;
        private readonly Version minimum;

        public VcRuntimeProbe(IVcRegistryReader reader, Version minimum)
        {
            if (reader == null) throw new ArgumentNullException("reader");
            if (minimum == null) throw new ArgumentNullException("minimum");
            this.reader = reader;
            this.minimum = minimum;
        }

        public VcRuntimeInfo Probe()
        {
            VcRegistryValue x64 = SafeRead(RegistryView.Registry64);
            VcRegistryValue x86 = SafeRead(RegistryView.Registry32);
            Candidate x64Candidate = Evaluate(x64, "64 位视图");
            Candidate x86Candidate = Evaluate(x86, "32 位视图");

            Candidate ready = Higher(ReadyOrNull(x64Candidate), ReadyOrNull(x86Candidate));
            if (ready != null)
                return new VcRuntimeInfo(VcRuntimeStatus.Ready, ready.Version, ready.RawVersion,
                    "已安装 Visual C++ x64 运行库 " + ready.RawVersion + "（" + ready.View + "）。");

            Candidate older = Higher(OlderOrNull(x64Candidate), OlderOrNull(x86Candidate));
            if (older != null)
                return new VcRuntimeInfo(VcRuntimeStatus.Older, older.Version, older.RawVersion,
                    "已安装 " + older.RawVersion + "，低于随附的 " + VcRedistInfo.Version + "（" + older.View + "）。");

            if (x64Candidate.Status == VcRuntimeStatus.Invalid || x86Candidate.Status == VcRuntimeStatus.Invalid)
            {
                Candidate invalid = x64Candidate.Status == VcRuntimeStatus.Invalid ? x64Candidate : x86Candidate;
                return new VcRuntimeInfo(VcRuntimeStatus.Invalid, null, null, invalid.Detail);
            }

            return new VcRuntimeInfo(VcRuntimeStatus.Missing, null, null, "未检测到 Visual C++ x64 运行库。");
        }

        private VcRegistryValue SafeRead(RegistryView view)
        {
            try
            {
                return reader.Read(view) ?? new VcRegistryValue { Error = "没有返回注册表数据。" };
            }
            catch (Exception ex)
            {
                return new VcRegistryValue { Error = ex.Message };
            }
        }

        private Candidate Evaluate(VcRegistryValue value, string view)
        {
            if (value == null) return Candidate.Invalid(view, "读取失败。");
            if (!string.IsNullOrEmpty(value.Error)) return Candidate.Invalid(view, "读取失败：" + value.Error);
            if (!value.KeyExists) return Candidate.Missing(view, "未安装。");
            if (value.InstalledPresent && value.Installed != 1) return Candidate.Missing(view, "Installed 不是 1。");
            if (!value.InstalledPresent) return Candidate.Invalid(view, "缺少 Installed 值。");
            if (!value.VersionPresent) return Candidate.Invalid(view, "缺少 Version 值。");

            Version version;
            if (!TryParseVersion(value.Version, out version))
                return Candidate.Invalid(view, "Version 值无效：" + value.Version);

            string raw = value.Version.Trim();
            if (version < minimum) return Candidate.Older(view, version, raw);
            return Candidate.Ready(view, version, raw);
        }

        internal static bool TryParseVersion(string raw, out Version version)
        {
            version = null;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string text = raw.Trim();
            if (text.StartsWith("v", StringComparison.OrdinalIgnoreCase)) text = text.Substring(1);
            return Version.TryParse(text, out version);
        }

        private static Candidate ReadyOrNull(Candidate candidate)
        {
            return candidate.Status == VcRuntimeStatus.Ready ? candidate : null;
        }

        private static Candidate OlderOrNull(Candidate candidate)
        {
            return candidate.Status == VcRuntimeStatus.Older ? candidate : null;
        }

        private static Candidate Higher(Candidate first, Candidate second)
        {
            if (first == null) return second;
            if (second == null) return first;
            return second.Version > first.Version ? second : first;
        }

        private sealed class Candidate
        {
            private Candidate(VcRuntimeStatus status, Version version, string rawVersion, string view, string detail)
            {
                Status = status;
                Version = version;
                RawVersion = rawVersion;
                View = view;
                Detail = detail;
            }

            public VcRuntimeStatus Status { get; private set; }
            public Version Version { get; private set; }
            public string RawVersion { get; private set; }
            public string View { get; private set; }
            public string Detail { get; private set; }

            public static Candidate Missing(string view, string detail)
            {
                return new Candidate(VcRuntimeStatus.Missing, null, null, view, view + "：" + detail);
            }

            public static Candidate Invalid(string view, string detail)
            {
                return new Candidate(VcRuntimeStatus.Invalid, null, null, view, view + "：" + detail);
            }

            public static Candidate Older(string view, Version version, string raw)
            {
                return new Candidate(VcRuntimeStatus.Older, version, raw, view, view + "：版本 " + raw + " 低于随附版本。");
            }

            public static Candidate Ready(string view, Version version, string raw)
            {
                return new Candidate(VcRuntimeStatus.Ready, version, raw, view, view + "：版本 " + raw + "。");
            }
        }
    }
}
