using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using WindowsFluid.Models;
using WindowsFluid.Services;

namespace WindowsFluid
{
    public static class Program
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength, dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        private static double GetTotalPhysicalRamGiB()
        {
            try
            {
                var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
                if (GlobalMemoryStatusEx(ref m)) return m.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
            }
            catch { }
            return 8.0;
        }

        public static void LogFatalOrUiError(string source, Exception ex)
        {
            try
            {
                string logDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs");
                Directory.CreateDirectory(logDir);
                string line = string.Format("[{0:yyyy-MM-dd HH:mm:ss}] [{1}] {2}{3}",
                    DateTime.Now, source, ex != null ? ex.ToString() : "Unknown error", Environment.NewLine);
                File.AppendAllText(Path.Combine(logDir, "ui_errors.log"), line, new UTF8Encoding(false));
            }
            catch { }
        }

        [STAThread]
        public static int Main(string[] args)
        {
            bool verifyOnly = args != null && args.Any(a => string.Equals(a, "--verify", StringComparison.OrdinalIgnoreCase));

            // Use hardware-accelerated DWM composition on 6+ GB laptops for 144Hz tear-free scrolling;
            // automatically use SoftwareOnly on < 6 GB low-spec laptops or headless --verify.
            if (verifyOnly || GetTotalPhysicalRamGiB() < 6.0)
            {
                System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
            }

            var app = new Application();
            ThemeManager.ApplyTheme(ThemeMode.FollowWindows);

            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                LogFatalOrUiError("AppDomain", e.ExceptionObject as Exception);
            };
            TaskScheduler.UnobservedTaskException += (s, e) =>
            {
                LogFatalOrUiError("UnobservedTask", e.Exception);
                e.SetObserved();
            };

            if (verifyOnly)
            {
                string logDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs");
                Directory.CreateDirectory(logDir);
                try
                {
                    var sw = Stopwatch.StartNew();
                    var win = new MainWindow();
                    win.LoadInitialDataSync();
                    foreach (NavPage p in Enum.GetValues(typeof(NavPage)))
                    {
                        win.Navigate(p);
                    }
                    ThemeManager.ApplyTheme(ThemeMode.Dark, win);
                    ThemeManager.ApplyTheme(ThemeMode.Light, win);
                    ThemeManager.ApplyTheme(ThemeMode.FollowWindows, win);
                    sw.Stop();

                    var proc = Process.GetCurrentProcess();
                    double wsMb = Math.Round(proc.WorkingSet64 / (1024.0 * 1024.0), 2);
                    double pmMb = Math.Round(proc.PrivateMemorySize64 / (1024.0 * 1024.0), 2);
                    string summary = string.Format("VERIFY_OK|InitMs={0}|WorkingSetMiB={1}|PrivateMiB={2}|Pages={3}",
                        sw.ElapsedMilliseconds, wsMb, pmMb, Enum.GetValues(typeof(NavPage)).Length);
                    File.WriteAllText(Path.Combine(logDir, "ui_verify.txt"), summary);
                    Console.WriteLine(summary);
                    win.Close();
                    return 0;
                }
                catch (Exception ex)
                {
                    LogFatalOrUiError("Verify", ex);
                    File.WriteAllText(Path.Combine(logDir, "ui_verify.txt"), "VERIFY_ERR|" + ex);
                    return 2;
                }
            }

            bool createdNew;
            using (var singleInstance = new Mutex(true, @"Local\WindowsFluid.UniversalOptimizer.UI", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("Windows Fluid is already open.", "Windows Fluid", MessageBoxButton.OK, MessageBoxImage.Information);
                    return 0;
                }

                var mainWindow = new MainWindow();
                app.DispatcherUnhandledException += (s, e) =>
                {
                    LogFatalOrUiError("Dispatcher", e.Exception);
                    e.Handled = true;
                    mainWindow.ReportRecoverableError("An unexpected interface error occurred, but the app stayed open safely.", e.Exception.Message);
                };

                if (args != null && args.Length >= 2 && string.Equals(args[0], "--page", StringComparison.OrdinalIgnoreCase))
                {
                    NavPage requested;
                    if (Enum.TryParse<NavPage>(args[1], true, out requested))
                        mainWindow.SetInitialPage(requested);
                }
                return app.Run(mainWindow);
            }
        }
    }
}
