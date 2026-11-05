using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace grapher.Setup
{
    public static class VcRedistPackage
    {
        public static void VerifyFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                throw new FileNotFoundException("找不到随附的 Microsoft Visual C++ 运行库安装程序。", path);

            var file = new FileInfo(path);
            if (file.Length != VcRedistInfo.Size)
                throw new InvalidDataException("Visual C++ 运行库安装程序大小与固定清单不一致，已拒绝执行。");

            string hash = ComputeSha256(path);
            if (!string.Equals(hash, VcRedistInfo.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Visual C++ 运行库安装程序哈希与固定清单不一致，已拒绝执行。");

            FileVersionInfo versionInfo = FileVersionInfo.GetVersionInfo(path);
            string text = versionInfo.FileVersion;
            if (string.IsNullOrWhiteSpace(text)) text = versionInfo.ProductVersion;
            Version version;
            if (!VcRuntimeProbe.TryParseVersion(text, out version) || version != VcRedistInfo.MinimumVersion)
                throw new InvalidDataException("Visual C++ 运行库安装程序版本与固定清单不一致，已拒绝执行。");
        }

        /// <summary>
        /// Copy the verified installer into a fresh per-user temp directory and
        /// verify the copy again. The caller keeps a read lock on that file
        /// until the elevated process exits, so the launched path cannot be
        /// swapped between verification and execution.
        /// </summary>
        public static string StageVerifiedCopy(string sourcePath)
        {
            VerifyFile(sourcePath);
            string directory = Path.Combine(Path.GetTempPath(), "LightMove-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string destination = Path.Combine(directory, VcRedistInfo.FileName);
            try
            {
                File.Copy(sourcePath, destination, false);
                VerifyFile(destination);
                return destination;
            }
            catch
            {
                TryDeleteStaging(destination);
                throw;
            }
        }

        public static void TryDeleteStaging(string filePath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(filePath)) return;
                string fullFile = Path.GetFullPath(filePath);
                string directory = Path.GetDirectoryName(fullFile);
                if (string.IsNullOrWhiteSpace(directory)) return;
                string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                string normalizedDirectory = Path.GetFullPath(directory);
                if (!normalizedDirectory.StartsWith(temp, StringComparison.OrdinalIgnoreCase)) return;
                string relative = normalizedDirectory.Substring(temp.Length);
                if (relative.IndexOf(Path.DirectorySeparatorChar) >= 0) return;
                if (!Regex.IsMatch(relative, @"^LightMove-[0-9a-fA-F]{32}$")) return;
                if (!string.Equals(Path.GetFileName(fullFile), VcRedistInfo.FileName, StringComparison.OrdinalIgnoreCase)) return;
                if (Directory.Exists(normalizedDirectory)) Directory.Delete(normalizedDirectory, true);
            }
            catch
            {
                // Staging cleanup is best-effort. Never hide the installer result.
            }
        }

        public static string ComputeSha256(string path)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
    }
}
