using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using grapher.CurveEditing;
using grapher.Setup;

[assembly: AssemblyTitle("轻移 LightMove")]
[assembly: AssemblyDescription("轻移离线单文件启动器，内含官方驱动与 Microsoft VC++ 运行库")]
#if LIGHTMOVE_RUST
[assembly: AssemblyVersion("0.7.0.0")]
[assembly: AssemblyFileVersion("0.7.0.0")]
[assembly: AssemblyInformationalVersion("0.7.0-preview")]
#else
[assembly: AssemblyVersion("0.6.0.0")]
[assembly: AssemblyFileVersion("0.6.0.0")]
[assembly: AssemblyInformationalVersion("0.6.0-preview")]
#endif

internal static class LightMoveLauncher
{
    [DllImport("user32.dll")]
    private static extern bool SetProcessDPIAware();

    private static Stream Payload()
    {
        Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("LightMove.Payload.zip");
        if (stream == null) throw new InvalidOperationException("软件包缺少内置负载。");
        return stream;
    }

    private static string PayloadHash()
    {
        using (var sha = SHA256.Create())
        using (var stream = Payload())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }

    private static void Extract(string destination)
    {
        string root = Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(root);
        using (var payload = Payload())
        using (var archive = new ZipArchive(payload, ZipArchiveMode.Read))
        {
            foreach (var entry in archive.Entries)
            {
                string relative = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                if (relative.IndexOf(':') >= 0 || relative.StartsWith(Path.DirectorySeparatorChar.ToString()))
                    throw new IOException("软件包路径无效。");
                string path = Path.GetFullPath(Path.Combine(root, relative));
                if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("软件包路径无效。");
                if (string.IsNullOrEmpty(entry.Name)) { Directory.CreateDirectory(path); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (var input = entry.Open())
                using (var output = File.Create(path))
                    input.CopyTo(output);
            }
        }
        VerifyPayload(root);
    }

    private static void VerifyPayload(string root)
    {
        string[] required =
        {
            "LightMove.exe",
#if LIGHTMOVE_RUST
            "lightmove_core.dll",
#endif
            Path.Combine("driver", "rawaccel.sys"),
            "installer.exe",
            "uninstaller.exe",
            "LICENSE",
            Path.Combine("third-party", "ShakeToFindCursor", "LICENSE"),
            Path.Combine("third-party", "Newtonsoft.Json", "LICENSE.md")
        };
        foreach (string name in required)
            if (!File.Exists(Path.Combine(root, name)))
                throw new IOException("软件包不完整：" + name);

        string vc = Path.Combine(root, VcRedistInfo.FileName);
        if (!File.Exists(vc)) throw new IOException("软件包缺少 Microsoft VC++ 运行库。");
        VcRedistPackage.VerifyFile(vc);
    }

    private static string Prepare()
    {
        string hash = PayloadHash();
        string parent = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "LightMove");
#if LIGHTMOVE_RUST
        string legacyParent = parent;
        parent += "-Rust";
#endif
        string destination = Path.Combine(parent, "preview-" + hash.Substring(0, 12));
        using (var mutex = new Mutex(false, "Local\\LightMoveUnpack"))
        {
            bool acquired = false;
            try { acquired = mutex.WaitOne(TimeSpan.FromMinutes(5)); }
            catch (AbandonedMutexException) { acquired = true; }
            if (!acquired) throw new IOException("另一个轻移实例正在准备文件，请稍后重试。");
            try
            {
                string marker = Path.Combine(destination, ".package-ready");
                if (!File.Exists(marker) || File.ReadAllText(marker) != hash || !File.Exists(Path.Combine(destination, "LightMove.exe")))
                {
                    string previous = null;
                    if (Directory.Exists(parent))
                        previous = Directory.GetDirectories(parent)
                            .Where(d => !string.Equals(d, destination, StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(d, ".package-ready")))
                            .OrderByDescending(Directory.GetLastWriteTimeUtc)
                            .FirstOrDefault();

#if LIGHTMOVE_RUST
                    if (previous == null && Directory.Exists(legacyParent))
                        previous = Directory.GetDirectories(legacyParent)
                            .Where(d => File.Exists(Path.Combine(d, ".package-ready")))
                            .OrderByDescending(Directory.GetLastWriteTimeUtc)
                            .FirstOrDefault();
#endif
                    Extract(destination);

                    if (previous != null)
                    {
                        foreach (var name in new[] { "settings.json", ".config", ".curve-editor.json", ".curve-editor.json.comparison", ".curve-editor.json.presets", ".curve-editor.json.home", "setup-pending-restart.json" })
                        {
                            string source = Path.Combine(previous, name);
                            if (File.Exists(source)) File.Copy(source, Path.Combine(destination, name), true);
                        }
                    }
                    File.WriteAllText(marker, hash);
                }
                Directory.SetLastWriteTimeUtc(destination, DateTime.UtcNow);
                return destination;
            }
            finally
            {
                try { mutex.ReleaseMutex(); }
                catch (ApplicationException) { }
            }
        }
    }

    private static string PrepareWithSplash()
    {
        string prepared = null;
        Exception failure = null;
        using (var splash = new Form())
        {
            splash.SuspendLayout();
            splash.AutoScaleMode = AutoScaleMode.None;
            splash.Text = "轻移 LightMove";
            splash.ClientSize = new Size(410, 190);
            splash.BackColor = LightTheme.Surface;
            splash.ForeColor = LightTheme.Ink;
            splash.Font = new Font(LightTheme.FontFamily, 11);
            splash.StartPosition = FormStartPosition.CenterScreen;
            splash.FormBorderStyle = FormBorderStyle.FixedDialog;
            splash.ControlBox = false;
            splash.Controls.Add(new Label
            {
                Text = "轻移 LightMove",
                Font = new Font(splash.Font.FontFamily, 23, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(28, 26)
            });
            splash.Controls.Add(new Label
            {
                Text = "正在准备离线运行环境…",
                AutoSize = true,
                Location = new Point(30, 87),
                ForeColor = LightTheme.Secondary
            });
            splash.Controls.Add(new ProgressBar
            {
                Location = new Point(30, 133),
                Size = new Size(350, 6),
                Style = ProgressBarStyle.Marquee,
                MarqueeAnimationSpeed = 24
            });
            using (var display = splash.CreateGraphics())
                splash.Scale(new SizeF(display.DpiX / 96f, display.DpiY / 96f));
            splash.ResumeLayout(true);
            splash.Shown += async (s, e) =>
            {
                try { prepared = await Task.Run(() => Prepare()); }
                catch (Exception ex) { failure = ex; }
                finally { splash.Close(); }
            };
            Application.Run(splash);
        }
        if (failure != null) throw new InvalidOperationException(failure.Message, failure);
        if (string.IsNullOrWhiteSpace(prepared)) throw new IOException("无法准备轻移文件。");
        return prepared;
    }

    private static SetupCoordinator CreateCoordinator(string root)
    {
        var vc = new VcRuntimeProbe(new RegistryVcRegistryReader(), VcRedistInfo.MinimumVersion);
        var driver = new DriverRuntimeProbe(new RegistryDriverRegistryReader(), new SystemDriverFileProbe(), new ServiceControllerDriverStateReader());
        var runner = new SystemSetupRunner(root, Path.Combine(root, "LightMove.exe"));
        return new SetupCoordinator(vc, driver, runner, TimeSpan.FromSeconds(10),
            new WindowsBootIdProvider(), new FileSetupStateStore(root));
    }

    private static string TechnicalDetail(SetupSnapshot snapshot)
    {
        return "运行环境：" + snapshot.Vc.Detail + "\r\n"
            + "鼠标驱动：" + snapshot.Driver.Detail + "\r\n\r\n"
            + "随附 Microsoft VC++ 运行库：" + VcRedistInfo.Version + "\r\n"
            + "固定 SHA-256：" + VcRedistInfo.Sha256 + "\r\n"
            + "软件不会自动重启；只有你在引导页确认后才会执行重启。";
    }

    private static void Launch(string root, string[] args)
    {
        string launchArguments = string.Join(" ", args.Where(a => a == "--check-live" || a == "--background"));
        var start = new ProcessStartInfo(Path.Combine(root, "LightMove.exe"))
        {
            WorkingDirectory = root,
            UseShellExecute = true
        };
        if (!string.IsNullOrWhiteSpace(launchArguments)) start.Arguments = launchArguments;
        Process.Start(start);
    }

    [STAThread]
    private static int Main(string[] args)
    {
        bool extractOnly = args.Length == 2 && args[0] == "--extract-only";
        if (extractOnly)
        {
            try { Extract(args[1]); return 0; }
            catch (Exception) { return 1; }
        }

        try
        {
            if (args.Length == 1 && args[0] == "--prepare-only")
            {
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "lightmove-prepared-path.txt"), Prepare());
                return 0;
            }

            try { SetProcessDPIAware(); }
            catch (Exception) { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string root = PrepareWithSplash();
            SetupCoordinator coordinator = CreateCoordinator(root);
            SetupSnapshot snapshot = coordinator.Refresh();
            if (snapshot.CanLaunch)
            {
                Launch(root, args);
                return 0;
            }

            using (var setup = new LightMoveSetupForm(coordinator, TechnicalDetail(snapshot)))
            {
                Application.Run(setup);
                if (setup.LaunchRequested) Launch(root, args);
            }
            return 0;
        }
        catch (Exception ex)
        {
            try
            {
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "lightmove-launcher-error.txt"), ex.ToString());
            }
            catch (Exception) { }
            MessageBox.Show(ex.Message, "轻移暂时无法打开", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
