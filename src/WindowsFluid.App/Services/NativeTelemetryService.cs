using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using WindowsFluid.Models;

namespace WindowsFluid.Services
{
    public sealed class NativeTelemetryService : IDisposable
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus;
            public byte BatteryFlag;
            public byte BatteryLifePercent;
            public byte SystemStatusFlag;
            public int BatteryLifeTime;
            public int BatteryFullLifeTime;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME { public uint dwLowDateTime; public uint dwHighDateTime; }

        [StructLayout(LayoutKind.Sequential)]
        private struct IO_COUNTERS
        {
            public ulong ReadOperationCount;
            public ulong WriteOperationCount;
            public ulong OtherOperationCount;
            public ulong ReadTransferCount;
            public ulong WriteTransferCount;
            public ulong OtherTransferCount;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);

        [DllImport("kernel32.dll")]
        private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetProcessIoCounters(IntPtr hProcess, out IO_COUNTERS lpIoCounters);

        private ulong _prevIdle, _prevKernel, _prevUser;
        private ulong _prevIoBytes;
        private DateTime _prevIoTime = DateTime.MinValue;

        private readonly Dictionary<int, TimeSpan> _prevProcCpu = new Dictionary<int, TimeSpan>();
        private readonly Dictionary<string, string> _publisherCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private DateTime _prevProcSampleTime = DateTime.MinValue;
        private bool _disposed;

        public NativeTelemetryService()
        {
            // Prime CPU and I/O baselines so the very first UI sample has a real delta
            try { Sample(true); } catch { }
        }

        private static ulong ToUInt64(FILETIME ft)
        {
            return ((ulong)ft.dwHighDateTime << 32) | ft.dwLowDateTime;
        }

        public LiveTelemetrySnapshot Sample(bool includeIoRate = true)
        {
            var snap = new LiveTelemetrySnapshot { Timestamp = DateTime.Now };

            FILETIME ftIdle, ftKernel, ftUser;
            if (GetSystemTimes(out ftIdle, out ftKernel, out ftUser))
            {
                ulong idle = ToUInt64(ftIdle), kernel = ToUInt64(ftKernel), user = ToUInt64(ftUser);
                if (_prevKernel + _prevUser > 0)
                {
                    ulong dIdle = idle - _prevIdle;
                    ulong dTotal = (kernel - _prevKernel) + (user - _prevUser);
                    if (dTotal > 0)
                    {
                        double pct = (1.0 - ((double)dIdle / dTotal)) * 100.0;
                        snap.CpuPercent = Math.Round(Math.Max(0, Math.Min(100, pct)), 1);
                    }
                }
                _prevIdle = idle; _prevKernel = kernel; _prevUser = user;
            }

            var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
            if (GlobalMemoryStatusEx(ref mem))
            {
                snap.RamTotalGiB = Math.Round(mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0), 2);
                snap.RamAvailableGiB = Math.Round(mem.ullAvailPhys / (1024.0 * 1024.0 * 1024.0), 2);
                snap.RamUsedGiB = Math.Round(Math.Max(0, snap.RamTotalGiB - snap.RamAvailableGiB), 2);
            }

            if (includeIoRate)
            {
                try
                {
                    ulong totalIo = 0;
                    foreach (var p in Process.GetProcesses())
                    {
                        try
                        {
                            IO_COUNTERS io;
                            if (p.Id > 4 && GetProcessIoCounters(p.Handle, out io))
                                totalIo += io.ReadTransferCount + io.WriteTransferCount;
                        }
                        catch { }
                        finally { p.Dispose(); }
                    }
                    DateTime now = DateTime.UtcNow;
                    if (_prevIoTime != DateTime.MinValue && totalIo >= _prevIoBytes)
                    {
                        double sec = Math.Max(0.2, (now - _prevIoTime).TotalSeconds);
                        double mbPerSec = ((totalIo - _prevIoBytes) / (1024.0 * 1024.0)) / sec;
                        snap.DiskActivePercent = Math.Round(Math.Min(100, mbPerSec * 2.0), 1);
                        snap.DiskQueue = Math.Round(mbPerSec, 1);
                    }
                    _prevIoBytes = totalIo;
                    _prevIoTime = now;
                }
                catch { }
            }

            SYSTEM_POWER_STATUS sps;
            if (GetSystemPowerStatus(out sps))
            {
                bool noBat = (sps.BatteryFlag & 128) != 0;
                snap.HasBattery = !noBat;
                snap.IsCharging = (sps.ACLineStatus == 1);
                bool knownPct = sps.BatteryLifePercent <= 100;
                snap.BatteryPercent = knownPct ? sps.BatteryLifePercent : 0;
                if (!snap.HasBattery)
                    snap.BatterySummary = "Plugged in (no battery)";
                else if (!knownPct)
                    snap.BatterySummary = snap.IsCharging ? "Charging (level unavailable)" : "On battery (level unavailable)";
                else if (snap.IsCharging)
                    snap.BatterySummary = string.Format("Charging ({0}%)", snap.BatteryPercent);
                else
                    snap.BatterySummary = string.Format("On battery ({0}%)", snap.BatteryPercent);
            }

            snap.CpuDescription = snap.CpuPercent > 75 ? "Busy right now" : (snap.CpuPercent > 35 ? "Moderate load" : "Normal usage");
            double ramRatio = snap.RamTotalGiB > 0 ? snap.RamUsedGiB / snap.RamTotalGiB : 0;
            snap.RamDescription = ramRatio > 0.85 ? "Getting full" : (ramRatio > 0.65 ? "Moderate usage" : "Plenty available");
            snap.DiskDescription = snap.DiskQueue > 25 ? "Busy" : (snap.DiskQueue > 2 ? "Active" : "Mostly idle");
            snap.GpuDescription = "Ready (normal)";
            return snap;
        }

        public List<ProcessItem> SampleProcesses(bool includeAllSystem)
        {
            var list = new List<ProcessItem>();
            DateTime now = DateTime.UtcNow;
            double elapsedMs = (_prevProcSampleTime == DateTime.MinValue) ? 0 : (now - _prevProcSampleTime).TotalMilliseconds;
            int cpuCount = Math.Max(1, Environment.ProcessorCount);

            var currentCpu = new Dictionary<int, TimeSpan>();
            foreach (var proc in Process.GetProcesses())
            {
                try
                {
                    if (proc.Id <= 4) continue;
                    string name = proc.ProcessName;
                    bool isSys = IsCoreSystemName(name);
                    if (!includeAllSystem && isSys) continue;

                    double ramMb = Math.Round(proc.WorkingSet64 / (1024.0 * 1024.0), 1);
                    double cpuPct = 0;
                    TimeSpan totalCpu = proc.TotalProcessorTime;
                    currentCpu[proc.Id] = totalCpu;
                    TimeSpan prev;
                    if (elapsedMs > 100 && _prevProcCpu.TryGetValue(proc.Id, out prev))
                    {
                        double deltaMs = (totalCpu - prev).TotalMilliseconds;
                        cpuPct = Math.Round(Math.Max(0, Math.Min(100, (deltaMs / (elapsedMs * cpuCount)) * 100.0)), 1);
                    }

                    bool hasWindow = proc.MainWindowHandle != IntPtr.Zero;
                    string publisher;
                    if (!_publisherCache.TryGetValue(name, out publisher))
                    {
                        publisher = isSys ? "Microsoft Windows" : "Installed app";
                        try
                        {
                            string exePath = proc.MainModule != null ? proc.MainModule.FileName : null;
                            if (!string.IsNullOrEmpty(exePath))
                            {
                                var fvi = FileVersionInfo.GetVersionInfo(exePath);
                                if (!string.IsNullOrWhiteSpace(fvi.CompanyName)) publisher = fvi.CompanyName.Trim();
                            }
                        }
                        catch { }
                        _publisherCache[name] = publisher;
                    }

                    list.Add(new ProcessItem
                    {
                        Pid = proc.Id,
                        Name = name,
                        DisplayName = FriendlyAppName(name),
                        Publisher = publisher,
                        CpuPercent = cpuPct,
                        RamMb = ramMb,
                        GpuPercent = 0,
                        IsBackground = !hasWindow,
                        IsSystemProcess = isSys
                    });
                }
                catch { }
                finally { proc.Dispose(); }
            }

            _prevProcCpu.Clear();
            foreach (var kv in currentCpu) _prevProcCpu[kv.Key] = kv.Value;
            _prevProcSampleTime = now;
            list.Sort((a, b) => b.RamMb.CompareTo(a.RamMb));
            return list;
        }

        public List<StartupAppItem> ReadStartupApps()
        {
            var items = new List<StartupAppItem>();
            ReadRunKey(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", "Current User Run", items, true, true);
            ReadRunKey(Registry.CurrentUser, @"Software\WindowsFluid\DisabledStartup", "Disabled by Windows Fluid", items, true, false);
            ReadRunKey(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "All Users Run", items, false, true);

            try
            {
                string startupDir = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
                if (Directory.Exists(startupDir))
                {
                    foreach (var file in Directory.GetFiles(startupDir, "*.lnk"))
                    {
                        string title = Path.GetFileNameWithoutExtension(file);
                        items.Add(BuildStartupItem("folder:" + title, title, "Startup folder", file, "Startup Folder", null, null, false, true));
                    }
                }
            }
            catch { }

            return items;
        }

        private static void ReadRunKey(RegistryKey root, string subKey, string locationLabel, List<StartupAppItem> items, bool canToggle, bool isEnabled)
        {
            string fullRegPath = isEnabled
                ? ((root == Registry.CurrentUser ? "HKCU:\\" : "HKLM:\\") + subKey)
                : @"HKCU:\Software\Microsoft\Windows\CurrentVersion\Run";
            try
            {
                using (var k = root.OpenSubKey(subKey, false))
                {
                    if (k == null) return;
                    foreach (var valName in k.GetValueNames())
                    {
                        if (string.IsNullOrWhiteSpace(valName)) continue;
                        string cmd = Convert.ToString(k.GetValue(valName)) ?? "";
                        items.Add(BuildStartupItem("run:" + fullRegPath + "\\" + valName, valName, locationLabel, cmd, fullRegPath, fullRegPath, valName, canToggle, isEnabled));
                    }
                }
            }
            catch { }
        }

        private static StartupAppItem BuildStartupItem(string id, string name, string publisherHint, string cmd, string location, string regPath, string regVal, bool canToggle, bool isEnabled)
        {
            string lower = (name + " " + cmd).ToLowerInvariant();
            string group;
            string why;
            bool essential = lower.Contains("securityhealth") || lower.Contains("defender") || lower.Contains("rtkaud") ||
                             lower.Contains("realtek") || lower.Contains("intel") || lower.Contains("nvidia") ||
                             lower.Contains("amd") || lower.Contains("synaptics") || lower.Contains("elan");
            bool browserOrUpdater = lower.Contains("edgeautolaunch") || lower.Contains("chromeautolaunch") ||
                                    lower.Contains("updater") || lower.Contains("autoupdate");

            if (essential)
            {
                group = "Recommended to keep";
                why = "Hardware driver or Windows security helper required for audio, input, or protection.";
                canToggle = false;
            }
            else if (browserOrUpdater)
            {
                group = "Consider turning off";
                why = "Pre-launches browser background processes or update checks at sign-in.";
            }
            else if (lower.Contains("spotify") || lower.Contains("discord") || lower.Contains("steam") || lower.Contains("fdm") || lower.Contains("gemini") || lower.Contains("pastepaw"))
            {
                group = "Optional startup apps";
                why = name + " opens automatically when you sign in to Windows.";
            }
            else
            {
                group = "Unknown — review manually";
                why = "Registered to run automatically at sign-in.";
            }

            return new StartupAppItem
            {
                Id = id,
                Name = FriendlyAppName(name),
                Publisher = publisherHint,
                Command = cmd,
                Location = location,
                RegistryPath = regPath,
                RegistryValueName = regVal,
                Group = group,
                WhyItStarts = why,
                DisableNote = "You can turn this off and still open " + FriendlyAppName(name) + " whenever you want.",
                ImpactEstimate = browserOrUpdater ? "Medium" : (essential ? "System" : "Low"),
                CanToggle = canToggle,
                IsEnabled = isEnabled
            };
        }

        private static bool IsCoreSystemName(string name)
        {
            string l = name.ToLowerInvariant();
            return l == "svchost" || l == "csrss" || l == "smss" || l == "services" || l == "lsass" ||
                   l == "wininit" || l == "winlogon" || l == "fontdrvhost" || l == "conhost" ||
                   l == "sihost" || l == "ctfmon" || l == "runtimebroker" || l == "dllhost" ||
                   l == "taskhostw" || l == "searchhost" || l == "shellexperiencehost" || l == "startmenuexperiencehost" ||
                   l == "dwm" || l == "audiodg" || l == "spoolsv" || l == "wudfhost" || l == "dashost" ||
                   l == "registry" || l == "memory compression" || l == "system" || l == "idle";
        }

        private static string FriendlyAppName(string raw)
        {
            if (raw.StartsWith("MicrosoftEdgeAutoLaunch", StringComparison.OrdinalIgnoreCase)) return "Microsoft Edge (Auto-Launch)";
            if (raw.StartsWith("GoogleChromeAutoLaunch", StringComparison.OrdinalIgnoreCase)) return "Google Chrome (Auto-Launch)";
            if (raw.Equals("SecurityHealth", StringComparison.OrdinalIgnoreCase)) return "Windows Security Tray";
            if (raw.Equals("RtkAudUService", StringComparison.OrdinalIgnoreCase)) return "Realtek Audio Service";
            if (raw.Equals("MsMpEng", StringComparison.OrdinalIgnoreCase)) return "Microsoft Defender Antivirus";
            if (raw.Equals("explorer", StringComparison.OrdinalIgnoreCase)) return "Windows File Explorer";
            if (raw.Equals("chrome", StringComparison.OrdinalIgnoreCase)) return "Google Chrome";
            if (raw.Equals("msedge", StringComparison.OrdinalIgnoreCase)) return "Microsoft Edge";
            if (raw.Equals("Code", StringComparison.OrdinalIgnoreCase)) return "Visual Studio Code";
            return raw;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _prevProcCpu.Clear();
            _publisherCache.Clear();
        }
    }
}
