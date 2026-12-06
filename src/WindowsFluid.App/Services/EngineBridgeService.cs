using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;
using WindowsFluid.Models;

namespace WindowsFluid.Services
{
    public sealed class EngineBridgeService
    {
        public string EngineRoot { get; private set; }
        public string ReportsDir { get { return Path.Combine(EngineRoot, "reports"); } }
        public string BackupsDir { get { return Path.Combine(EngineRoot, "backups"); } }
        public string LogsDir { get { return Path.Combine(EngineRoot, "logs"); } }
        public string ProfilesDir { get { return Path.Combine(EngineRoot, "profiles"); } }

        private readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
        private readonly SemaphoreSlim _opLock = new SemaphoreSlim(1, 1);

        public EngineBridgeService()
        {
            EngineRoot = ResolveEngineRoot();
        }

        private static string ResolveEngineRoot()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            var candidates = new[]
            {
                baseDir,
                Path.GetFullPath(Path.Combine(baseDir, "..")),
                Path.GetFullPath(Path.Combine(baseDir, "..", "..")),
                Directory.GetCurrentDirectory()
            };
            foreach (var c in candidates)
            {
                string subEngine = Path.Combine(c, "engine");
                if (File.Exists(Path.Combine(subEngine, "Optimize.ps1")) && File.Exists(Path.Combine(subEngine, "Audit.ps1")))
                {
                    return subEngine;
                }
                if (File.Exists(Path.Combine(c, "Optimize.ps1")) && File.Exists(Path.Combine(c, "Audit.ps1")))
                {
                    return c;
                }
            }
            return baseDir;
        }

        public bool IsEngineAvailable()
        {
            return File.Exists(Path.Combine(EngineRoot, "Optimize.ps1")) &&
                   File.Exists(Path.Combine(EngineRoot, "Audit.ps1"));
        }

        public DeviceSummaryModel LoadLatestAuditSummary(out GraphicsDisplaySummary gfxOut, out BatteryHeatingSummary batOut)
        {
            gfxOut = new GraphicsDisplaySummary();
            batOut = new BatteryHeatingSummary();
            var summary = new DeviceSummaryModel
            {
                LastScanTime = "Not scanned yet"
            };

            string auditPath = Path.Combine(ReportsDir, "latest-audit.json");
            if (!File.Exists(auditPath)) return summary;

            try
            {
                var root = DeserializeDict(auditPath);
                string gen = GetStr(root, "generatedAt");
                summary.LastScanTime = FormatIndianDateTime(gen);

                var sys = GetDict(root, "system");
                var dev = GetDict(sys, "Device");
                var os = GetDict(sys, "OS");
                var cpu = GetDict(sys, "CPU");
                var mem = GetDict(sys, "Memory");
                var gfx = GetDict(sys, "Graphics");
                var sto = GetDict(sys, "Storage");
                var pwr = GetDict(sys, "Power");
                var cls = GetDict(sys, "Classification");

                summary.ManufacturerModel = (GetStr(dev, "Manufacturer") + " " + GetStr(dev, "Model")).Trim();
                summary.Processor = string.Format("{0} ({1} cores / {2} threads)", GetStr(cpu, "Name"), GetStr(cpu, "Cores"), GetStr(cpu, "Logical"));
                summary.Ram = string.Format("{0} GB total ({1} GB free)", GetStr(mem, "TotalGiB"), GetStr(mem, "FreeGiB"));
                summary.WindowsVersion = string.Format("{0} ({1}, Build {2})", GetStr(os, "Caption"), GetStr(os, "DisplayVersion"), GetStr(os, "BuildNumber"));
                summary.DeviceTier = GetStr(cls, "Tier");
                summary.RecommendedProfile = GetStr(cls, "RecommendedProfile");
                summary.IsOrgManaged = GetBool(os, "IsOrgManaged");
                summary.IsAdmin = GetBool(os, "IsElevated");

                var pr = GetDict(os, "PendingReboot");
                summary.PendingReboot = GetBool(pr, "cbsRebootPending") || GetBool(pr, "wuRebootRequired") || GetBool(pr, "pendingFileRename");

                var scheme = GetDict(pwr, "ActiveScheme");
                summary.ActivePowerPlan = GetStr(scheme, "name");
                summary.ActivePowerGuid = GetStr(scheme, "guid");

                // Storage
                var disks = GetList(sto, "PhysicalDisks");
                if (disks.Count > 0)
                {
                    var d0 = disks[0] as Dictionary<string, object>;
                    summary.StorageType = string.Format("{0} ({1} GB, {2})", GetStr(d0, "type"), GetStr(d0, "sizeGiB"), GetStr(d0, "health"));
                }

                // Graphics & Display
                var adapters = GetList(gfx, "Adapters");
                var gpuNames = new List<string>();
                int extCount = 0;
                foreach (var aObj in adapters)
                {
                    var a = aObj as Dictionary<string, object>;
                    if (a == null) continue;
                    string gName = GetStr(a, "name");
                    string drv = GetStr(a, "driver");
                    bool isDisc = GetBool(a, "isDiscrete");
                    gpuNames.Add(gName);
                    gfxOut.AdapterDetails.Add(string.Format("{0} — Driver {1}", gName, drv));
                    if (isDisc) gfxOut.DiscreteGpu = gName + " (Driver " + drv + ")";
                    else if (string.IsNullOrEmpty(gfxOut.PrimaryGpu)) gfxOut.PrimaryGpu = gName + " (Driver " + drv + ")";

                    string w = GetStr(a, "width");
                    string h = GetStr(a, "height");
                    string hz = GetStr(a, "refreshHz");
                    if (!string.IsNullOrEmpty(w) && !string.IsNullOrEmpty(hz))
                    {
                        if (string.IsNullOrEmpty(gfxOut.CurrentResolution))
                        {
                            gfxOut.CurrentResolution = w + " × " + h;
                            int parsedHz;
                            if (int.TryParse(hz, out parsedHz)) gfxOut.CurrentRefreshHz = parsedHz;
                        }
                        else
                        {
                            extCount++;
                        }
                    }
                }
                gfxOut.ExternalDisplayCount = extCount;
                gfxOut.HybridStatus = GetBool(gfx, "IsHybrid") ? "Hybrid graphics active (Integrated + Discrete)" : (GetBool(gfx, "HasDiscreteGpu") ? "Dedicated GPU" : "Integrated GPU only");
                summary.Graphics = string.Join(" + ", gpuNames.Distinct());

                foreach (var rObj in GetArray(gfx, "SupportedRefreshRates"))
                {
                    int hzVal;
                    if (int.TryParse(Convert.ToString(rObj), out hzVal)) gfxOut.SupportedRefreshRates.Add(hzVal);
                }
                object hagsVal = gfx != null && gfx.ContainsKey("HagsValue") ? gfx["HagsValue"] : null;
                gfxOut.HagsStatus = Convert.ToString(hagsVal) == "2" ? "Enabled (HwSchMode = 2)" : "Default / Disabled";
                object mpoVal = gfx != null && gfx.ContainsKey("MpoOverride") ? gfx["MpoOverride"] : null;
                gfxOut.MpoStatus = Convert.ToString(mpoVal) == "5" ? "Disabled for troubleshooting (OverlayTestMode = 5)" : "Enabled (Windows default)";

                var rootGfx = GetDict(root, "graphics");
                gfxOut.DwmMemory = GetStr(rootGfx, "DwmWorkingMiB") + " MB";
                foreach (var rec in GetArray(rootGfx, "Recommendations"))
                {
                    gfxOut.Recommendations.Add(Convert.ToString(rec));
                }

                // Battery
                bool hasBat = GetBool(pwr, "HasBattery");
                batOut.HasBattery = hasBat;
                if (hasBat)
                {
                    int pct;
                    int.TryParse(GetStr(pwr, "BatteryChargePct"), out pct);
                    batOut.ChargePercent = pct;
                    batOut.ChargingStatus = GetBool(pwr, "OnAcPower") ? "Charging / On AC power" : "Running on battery";
                    batOut.ActivePowerMode = summary.ActivePowerPlan ?? "Balanced";

                    var bh = GetDict(pwr, "BatteryHealth");
                    if (bh != null)
                    {
                        string hp = GetStr(bh, "healthPercent");
                        string des = GetStr(bh, "designCapacityMWh");
                        string full = GetStr(bh, "fullChargeMWh");
                        batOut.HealthPercentText = hp + "%";
                        batOut.HealthExplanation = string.Format("Your battery can now hold around {0}% of the charge it could hold when it was new.", hp);
                        batOut.DesignCapacityText = des + " mWh";
                        batOut.FullChargeCapacityText = full + " mWh";
                        double hpD;
                        if (double.TryParse(hp, NumberStyles.Any, CultureInfo.InvariantCulture, out hpD))
                            batOut.WearText = Math.Round(Math.Max(0, 100.0 - hpD), 1).ToString("0.0") + "% wear";
                        summary.BatteryCondition = string.Format("{0}% ({1}% health)", pct, hp);
                    }
                    else
                    {
                        batOut.HealthPercentText = "Not measured yet";
                        batOut.HealthExplanation = "Run a scan to read full battery capacity.";
                        summary.BatteryCondition = pct + "%";
                    }

                    var nv = GetDict(rootGfx, "NvidiaLive");
                    if (nv != null && nv.Count > 0)
                    {
                        batOut.TemperatureText = string.Format("Dedicated GPU: {0} °C (CPU ACPI temp requires elevated/OEM sensor)", GetStr(nv, "tempC"));
                        batOut.PowerDrawText = string.Format("Dedicated GPU idle draw: {0} ({1})", GetStr(nv, "powerDraw"), GetStr(nv, "pstate"));
                    }
                    else
                    {
                        batOut.TemperatureText = "Not reliably exposed by this laptop's user-mode sensors";
                        batOut.PowerDrawText = "Not measured directly";
                    }

                    if (!string.IsNullOrEmpty(summary.ActivePowerGuid) && summary.ActivePowerGuid.StartsWith("8c5e7fda", StringComparison.OrdinalIgnoreCase))
                    {
                        batOut.PowerFindingHeadline = "Your laptop is using more power than usual";
                        batOut.PowerFindingDetail = "The High performance plan keeps minimum CPU speed elevated and disables PCIe link power savings.";
                    }
                    else
                    {
                        batOut.PowerFindingHeadline = "Power scaling is configured for balanced efficiency";
                        batOut.PowerFindingDetail = "Processor and PCIe links can scale down smoothly when idle.";
                    }
                }
                else
                {
                    summary.BatteryCondition = "AC powered (no battery)";
                    batOut.ChargingStatus = "AC powered";
                    batOut.TemperatureText = "Not reliably exposed";
                }
            }
            catch { }

            return summary;
        }

        public List<ProposedChangeItem> LoadProposedChanges(string profileId, bool includeConditional)
        {
            var list = new List<ProposedChangeItem>();
            try
            {
                string profilePath = Path.Combine(ProfilesDir, ValidateProfileId(profileId) + ".json");
                if (!File.Exists(profilePath)) return list;

                var root = DeserializeDict(profilePath);
            var pwr = GetDict(root, "power");
            if (pwr != null)
            {
                list.Add(new ProposedChangeItem
                {
                    Id = "power.activeScheme",
                    GroupTitle = "Improve power efficiency",
                    Title = "Use Balanced power scaling (" + GetStr(pwr, "schemeName") + ")",
                    CurrentValue = "Current active Windows power plan",
                    ProposedValue = GetStr(pwr, "schemeName"),
                    Reason = "Allows processor speeds to scale dynamically with your workload instead of locking high power.",
                    ExpectedBenefit = "Lower heat, quieter fans, and smoother sustained laptop behaviour.",
                    PossibleDisadvantage = "Minimal; full performance remains available under load.",
                    SafetyClassification = "Safe",
                    RestartRequirement = "No restart needed",
                    UndoAvailable = "Yes",
                    TechnicalCommand = "powercfg /setactive " + GetStr(pwr, "schemeGuid"),
                    IsConditional = false,
                    IsSelected = true
                });

                foreach (var sObj in GetList(pwr, "settings"))
                {
                    var s = sObj as Dictionary<string, object>;
                    if (s == null) continue;
                    string sub = GetStr(s, "subgroup");
                    string set = GetStr(s, "setting");
                    string ac = GetStr(s, "ac");
                    string dc = GetStr(s, "dc");
                    list.Add(new ProposedChangeItem
                    {
                        Id = "power." + sub + "." + set,
                        GroupTitle = "Improve power efficiency",
                        Title = GetStr(s, "description"),
                        CurrentValue = "Current OEM / Windows setting",
                        ProposedValue = string.Format("Plugged in: {0}, On battery: {1}", ac, dc),
                        Reason = "Balances responsiveness on charger with lower idle draw on battery.",
                        ExpectedBenefit = "Better thermal stability and battery efficiency.",
                        PossibleDisadvantage = "Minor wake latency trade-off only in Battery Efficiency mode.",
                        SafetyClassification = "Safe",
                        RestartRequirement = "No restart needed",
                        UndoAvailable = "Yes",
                        TechnicalCommand = string.Format("powercfg /setacvalueindex {0} {1} {2} {3}", GetStr(pwr, "schemeGuid"), sub, set, ac),
                        IsConditional = false,
                        IsSelected = true
                    });
                }
            }

            foreach (var rObj in GetList(root, "registry"))
            {
                var r = rObj as Dictionary<string, object>;
                if (r == null) continue;
                string id = GetStr(r, "id");
                string cat = GetStr(r, "category");
                string group = cat == "UI" ? "Improve desktop responsiveness" :
                               (cat == "WindowsShell" ? "Improve File Explorer & shell" : "Review background activity");
                string path = GetStr(r, "path");
                string name = GetStr(r, "name");
                string targetVal = GetStr(r, "value");
                string curVal = ReadRegistryDisplay(path, name);
                bool signOut = GetBool(r, "signOutRecommended");

                list.Add(new ProposedChangeItem
                {
                    Id = id,
                    GroupTitle = group,
                    Title = FriendlyChangeTitle(id, GetStr(r, "description")),
                    CurrentValue = curVal,
                    ProposedValue = FriendlyValueLabel(name, targetVal),
                    Reason = GetStr(r, "description"),
                    ExpectedBenefit = cat == "UI" ? "Smoother, more immediate Windows transitions without stripping animations." : "Cleaner interface with fewer promotional distractions.",
                    PossibleDisadvantage = "None for normal usage.",
                    SafetyClassification = GetStr(r, "classification") == "Optional" ? "Optional" : "Safe",
                    RestartRequirement = signOut ? "May require signing out" : "No restart needed",
                    UndoAvailable = "Yes",
                    TechnicalCommand = string.Format("{0}\\{1} = {2} ({3})", path, name, targetVal, GetStr(r, "type")),
                    IsConditional = false,
                    IsSelected = GetStr(r, "classification") != "Optional"
                });
            }

            foreach (var svObj in GetList(root, "services"))
            {
                var sv = svObj as Dictionary<string, object>;
                if (sv == null) continue;
                list.Add(new ProposedChangeItem
                {
                    Id = GetStr(sv, "id"),
                    GroupTitle = "Check storage & app launch performance",
                    Title = "Enable SysMain app preloading (" + GetStr(sv, "name") + ")",
                    CurrentValue = "Service startup checked at apply time",
                    ProposedValue = GetStr(sv, "startupType") + " (" + GetStr(sv, "targetState") + ")",
                    Reason = GetStr(sv, "description"),
                    ExpectedBenefit = "Faster repeat launching for frequently used apps and IDEs.",
                    PossibleDisadvantage = "Automatically skipped on low-RAM HDD laptops.",
                    SafetyClassification = "Safe",
                    RestartRequirement = "No restart needed",
                    UndoAvailable = "Yes",
                    TechnicalCommand = string.Format("Set-Service -Name {0} -StartupType {1}", GetStr(sv, "name"), GetStr(sv, "startupType")),
                    IsConditional = false,
                    IsSelected = true
                });
            }

            if (includeConditional)
            {
                var cond = GetDict(root, "conditional");
                foreach (var tObj in GetList(cond, "scheduledTasks"))
                {
                    var t = tObj as Dictionary<string, object>;
                    if (t == null) continue;
                    string prefix = GetStr(t, "pathPrefix");
                    list.Add(new ProposedChangeItem
                    {
                        Id = "cond.task." + prefix.Trim('\\'),
                        GroupTitle = "Reduce unnecessary background tasks",
                        Title = GetStr(t, "description"),
                        CurrentValue = "Enabled (if present)",
                        ProposedValue = "Disabled",
                        Reason = "Stops non-essential background scheduled tasks from waking the CPU.",
                        ExpectedBenefit = "Slightly quieter background activity.",
                        PossibleDisadvantage = "Promotional tips or helper telemetry won't run automatically.",
                        SafetyClassification = "Conditional",
                        RestartRequirement = "No restart needed",
                        UndoAvailable = "Yes",
                        TechnicalCommand = "Disable-ScheduledTask -TaskPath " + prefix + "*",
                        IsConditional = true,
                        IsSelected = false
                    });
                }
            }
            }
            catch (Exception ex) { Program.LogFatalOrUiError("LoadProposedChanges", ex); }

            return list;
        }

        public BenchmarkReportBundle LoadBenchmarkComparison(bool pendingReboot)
        {
            var bundle = new BenchmarkReportBundle { NeedsRestartNotice = pendingReboot };
            try
            {
                if (!Directory.Exists(ReportsDir)) return bundle;

                var files = Directory.GetFiles(ReportsDir, "benchmark_*.json").OrderBy(f => f).ToArray();
                if (files.Length == 0) return bundle;

                var baseline = DeserializeDict(files[0]);
                var latest = DeserializeDict(files[files.Length - 1]);
                bool hasSecond = files.Length > 1;

            bundle.BaselineTimestamp = FormatIndianDateTime(GetStr(baseline, "timestamp"));
            bundle.LatestTimestamp = hasSecond ? FormatIndianDateTime(GetStr(latest, "timestamp")) : "Not measured yet";

            var bScheme = GetDict(baseline, "powerScheme");
            var lScheme = GetDict(latest, "powerScheme");
            bundle.ConditionsSummary = string.Format(
                "Plan: {0}{1} | Tier: {2}",
                GetStr(lScheme, "name"),
                latest.ContainsKey("onAcPower") ? (GetBool(latest, "onAcPower") ? " (Plugged in)" : " (On battery)") : "",
                GetStr(latest, "tier"));

            AddBenchRow(bundle.Rows, "CPU usage (average)", GetCounterAvg(baseline, "% processor time"), hasSecond ? GetCounterAvg(latest, "% processor time") : null, "%", true);
            AddBenchRow(bundle.Rows, "Available memory", GetCounterAvg(baseline, "available mbytes"), hasSecond ? GetCounterAvg(latest, "available mbytes") : null, "MB", false);
            AddBenchRow(bundle.Rows, "Memory paging activity", GetCounterAvg(baseline, "pages/sec"), hasSecond ? GetCounterAvg(latest, "pages/sec") : null, "/s", true);
            AddBenchRow(bundle.Rows, "DWM graphics memory", GetDouble(baseline, "dwmWorkingMiB"), hasSecond ? GetDouble(latest, "dwmWorkingMiB") : null, "MB", true);

            var bLaunch = GetDict(baseline, "launches");
            var lLaunch = GetDict(latest, "launches");
            AddBenchRow(bundle.Rows, "Win32 app launch (charmap.exe)", GetNestedDouble(bLaunch, "win32GuiUiReady", "avgMs"), hasSecond ? GetNestedDouble(lLaunch, "win32GuiUiReady", "avgMs") : null, "ms", true);
            AddBenchRow(bundle.Rows, "PowerShell startup", GetNestedDouble(bLaunch, "powershellExit", "avgMs"), hasSecond ? GetNestedDouble(lLaunch, "powershellExit", "avgMs") : null, "ms", true);

            bundle.Rows.Add(new BenchmarkComparisonRow
            {
                Metric = "Active power plan",
                BeforeDisplay = GetStr(bScheme, "name"),
                AfterDisplay = hasSecond ? GetStr(lScheme, "name") : "Not measured yet",
                ResultLabel = hasSecond ? (GetStr(bScheme, "guid") == GetStr(lScheme, "guid") ? "Unchanged" : "Updated") : "Baseline only",
                StatusTone = "Neutral",
                BeforeRatio = 0.5,
                AfterRatio = 0.5
            });

            bundle.Rows.Add(new BenchmarkComparisonRow
            {
                Metric = "Windows startup duration",
                BeforeDisplay = "Not measured yet",
                AfterDisplay = "Not measured yet",
                ResultLabel = "Restart and re-benchmark to track boot time",
                StatusTone = "Neutral",
                BeforeRatio = 0,
                AfterRatio = 0
            });
            }
            catch (Exception ex) { Program.LogFatalOrUiError("LoadBenchmarkComparison", ex); }

            return bundle;
        }

        public List<HistorySessionItem> LoadHistorySessions()
        {
            var sessions = new List<HistorySessionItem>();
            if (!Directory.Exists(BackupsDir)) return sessions;

            string baselineManifest = null;
            string baselinePtr = Path.Combine(BackupsDir, "baseline.json");
            if (File.Exists(baselinePtr))
            {
                var bp = DeserializeDict(baselinePtr);
                baselineManifest = GetStr(bp, "manifestPath");
            }

            foreach (var dir in Directory.GetDirectories(BackupsDir).OrderByDescending(d => d))
            {
                string mp = Path.Combine(dir, "manifest.json");
                if (!File.Exists(mp)) continue;
                try
                {
                    var m = DeserializeDict(mp);
                    var item = new HistorySessionItem
                    {
                        SessionId = GetStr(m, "sessionId"),
                        ManifestPath = mp,
                        DisplayTime = FormatIndianDateTime(GetStr(m, "createdAt")),
                        Profile = GetStr(m, "profile"),
                        Status = GetStr(m, "status"),
                        IsBaseline = string.Equals(mp, baselineManifest, StringComparison.OrdinalIgnoreCase)
                    };

                    var entries = GetList(m, "entries");
                    item.EntryCount = entries.Count;
                    foreach (var eObj in entries)
                    {
                        var e = eObj as Dictionary<string, object>;
                        if (e == null) continue;
                        string kind = GetStr(e, "kind");
                        string id = GetStr(e, "id");
                        var orig = GetDict(e, "original");
                        var targ = GetDict(e, "target");

                        string beforeVal = kind == "Registry" ? (GetBool(orig, "existed") ? GetStr(orig, "value") : "(Not set)") :
                                           (kind == "Service" ? GetStr(orig, "startMode") + " / " + GetStr(orig, "state") :
                                           (kind == "ActivePowerScheme" ? GetStr(orig, "name") : GetStr(orig, "ac")));
                        string afterVal = kind == "Registry" ? GetStr(targ, "value") :
                                          (kind == "Service" ? GetStr(targ, "startupType") + " / " + GetStr(targ, "targetState") :
                                          (kind == "ActivePowerScheme" ? GetStr(targ, "name") : GetStr(targ, "ac")));

                        bool conflict = false;
                        string conflictDetail = null;
                        if (kind == "Registry" && item.Status == "Committed")
                        {
                            string cur = ReadRegistryRawValue(GetStr(targ, "path"), GetStr(targ, "name"));
                            if (!string.Equals(cur ?? "", afterVal ?? "", StringComparison.OrdinalIgnoreCase))
                            {
                                conflict = true;
                                conflictDetail = string.Format("Modified externally since optimisation (current value: {0}).", cur ?? "Not set");
                            }
                        }

                        item.Changes.Add(new HistoryChangeItem
                        {
                            Id = id,
                            Kind = kind,
                            Category = GetStr(e, "category"),
                            Title = FriendlyChangeTitle(id, GetStr(targ, "description")),
                            BeforeValue = beforeVal,
                            AfterValue = afterVal,
                            Reason = string.IsNullOrEmpty(GetStr(targ, "description")) ? id : GetStr(targ, "description"),
                            Status = item.Status == "Committed" ? "Applied successfully" : item.Status,
                            HasConflict = conflict,
                            ConflictDetail = conflictDetail
                        });
                    }
                    sessions.Add(item);
                }
                catch { }
            }
            return sessions;
        }

        public async Task<string> RunReadOnlyScriptAsync(string scriptName, string[] args, CancellationToken ct)
        {
            if (!await _opLock.WaitAsync(0, ct))
                throw new InvalidOperationException("Another scan, benchmark, or optimisation is already running.");
            try
            {
                string scriptPath = Path.Combine(EngineRoot, ValidateScriptName(scriptName));
                if (!File.Exists(scriptPath))
                    throw new FileNotFoundException("Could not locate engine script: " + scriptName, scriptPath);
                return await RunPowerShellProcessAsync(scriptPath, args, false, null, ct);
            }
            finally { _opLock.Release(); }
        }

        public async Task<bool> RunOptimizeAsync(
            string profileId,
            string[] selectedIds,
            bool includeConditional,
            string flickerMode,
            Action<string, string, string> onProgress,
            CancellationToken ct)
        {
            if (!await _opLock.WaitAsync(0, ct))
                throw new InvalidOperationException("Another scan, benchmark, or optimisation is already running.");
            try
            {
                string safeProfile = ValidateProfileId(profileId);
                string scriptPath = Path.Combine(EngineRoot, "Optimize.ps1");
                if (!File.Exists(scriptPath))
                    throw new FileNotFoundException("Could not locate Optimize.ps1.", scriptPath);
                var argList = new List<string> { "-Profile", safeProfile, "-NonInteractive", "-AutoEnableRestorePoint" };
                if (includeConditional) argList.Add("-IncludeConditional");
                if (!string.IsNullOrEmpty(flickerMode) && flickerMode != "None")
                {
                    argList.Add("-FlickerMode");
                    argList.Add(flickerMode == "DisableMPO" ? "DisableMPO" : "RestoreMPO");
                    if (selectedIds == null || selectedIds.Length == 0)
                    {
                        selectedIds = new[] { "gfx.mpoOverride" };
                    }
                }
                if (selectedIds != null && selectedIds.Length > 0)
                {
                    argList.Add("-SelectedIds");
                    argList.Add(string.Join(",", selectedIds.Select(ValidateIdToken)));
                }

                bool isElevated = new System.Security.Principal.WindowsPrincipal(
                    System.Security.Principal.WindowsIdentity.GetCurrent())
                    .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);

                if (isElevated)
                {
                    await RunPowerShellProcessAsync(scriptPath, argList.ToArray(), false, line =>
                    {
                        if (line != null && line.StartsWith("@@PROGRESS|", StringComparison.Ordinal) && onProgress != null)
                        {
                            try
                            {
                                var obj = _json.Deserialize<Dictionary<string, object>>(line.Substring(11));
                                onProgress(GetStr(obj, "step"), GetStr(obj, "status"), GetStr(obj, "detail"));
                            }
                            catch { }
                        }
                    }, ct);
                    return true;
                }
                else
                {
                    if (onProgress != null) onProgress("Checking system compatibility", "Running", "Waiting for Windows administrator approval...");
                    DateTime startedUtc = DateTime.UtcNow.AddSeconds(-2);
                    int code = await RunElevatedPowerShellAsync(scriptPath, argList.ToArray(), ct);
                    if (code != 0)
                    {
                        string detail = ExtractLatestLogError("optimize_", startedUtc);
                        string message = string.IsNullOrEmpty(detail)
                            ? "Optimisation did not complete (exit code " + code + "). Review the latest log in Changes & History."
                            : "Optimisation did not complete: " + detail;
                        throw new InvalidOperationException(message);
                    }
                    return true;
                }
            }
            finally { _opLock.Release(); }
        }

        public async Task<bool> RunRestoreAsync(string scope, string sessionId, string category, string entryId, CancellationToken ct)
        {
            if (!await _opLock.WaitAsync(0, ct))
                throw new InvalidOperationException("Another scan, benchmark, or optimisation is already running.");
            try
            {
                string scriptPath = Path.Combine(EngineRoot, "Restore.ps1");
                if (!File.Exists(scriptPath))
                    throw new FileNotFoundException("Could not locate Restore.ps1.", scriptPath);
                var args = new List<string> { "-Scope", ValidateScope(scope) };
                if (!string.IsNullOrEmpty(sessionId)) { args.Add("-SessionId"); args.Add(ValidateIdToken(sessionId)); }
                if (!string.IsNullOrEmpty(category)) { args.Add("-Category"); args.Add(ValidateIdToken(category)); }
                if (!string.IsNullOrEmpty(entryId)) { args.Add("-EntryId"); args.Add(ValidateIdToken(entryId)); }

                bool isElevated = new System.Security.Principal.WindowsPrincipal(
                    System.Security.Principal.WindowsIdentity.GetCurrent())
                    .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);

                if (isElevated)
                {
                    await RunPowerShellProcessAsync(scriptPath, args.ToArray(), false, null, ct);
                    return true;
                }
                DateTime startedUtc = DateTime.UtcNow.AddSeconds(-2);
                int code = await RunElevatedPowerShellAsync(scriptPath, args.ToArray(), ct);
                if (code != 0)
                {
                    string detail = ExtractLatestLogError("restore_", startedUtc);
                    string message = string.IsNullOrEmpty(detail)
                        ? "Restore did not complete (exit code " + code + ")."
                        : "Restore did not complete: " + detail;
                    throw new InvalidOperationException(message);
                }
                return true;
            }
            finally { _opLock.Release(); }
        }

        public bool ToggleStartupRunEntry(StartupAppItem item, bool enable)
        {
            if (item == null || !item.CanToggle || string.IsNullOrEmpty(item.RegistryPath) || string.IsNullOrEmpty(item.RegistryValueName))
                return false;

            string subKey = item.RegistryPath.Replace("HKCU:\\", "");
            string disabledBackupSubKey = @"Software\WindowsFluid\DisabledStartup";
            if (!enable)
            {
                using (var src = Registry.CurrentUser.OpenSubKey(subKey, true))
                using (var dst = Registry.CurrentUser.CreateSubKey(disabledBackupSubKey))
                {
                    if (src == null) return false;
                    object val = src.GetValue(item.RegistryValueName);
                    if (val != null)
                    {
                        dst.SetValue(item.RegistryValueName, val, RegistryValueKind.String);
                        src.DeleteValue(item.RegistryValueName, false);
                    }
                }
                item.IsEnabled = false;
                return true;
            }
            else
            {
                using (var src = Registry.CurrentUser.OpenSubKey(disabledBackupSubKey, true))
                using (var dst = Registry.CurrentUser.CreateSubKey(subKey))
                {
                    if (src == null) return false;
                    object val = src.GetValue(item.RegistryValueName);
                    if (val != null)
                    {
                        dst.SetValue(item.RegistryValueName, val, RegistryValueKind.String);
                        src.DeleteValue(item.RegistryValueName, false);
                    }
                }
                item.IsEnabled = true;
                return true;
            }
        }

        public string ExportRedactedDiagnosticsReport()
        {
            string exportPath = Path.Combine(ReportsDir, "WindowsFluid_Export_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt");
            var sb = new StringBuilder();
            sb.AppendLine("Windows Fluid — Redacted Local Diagnostics Report");
            sb.AppendLine("Exported: " + DateTime.Now.ToString("dd MMM yyyy, hh:mm tt", CultureInfo.InvariantCulture));
            sb.AppendLine(new string('-', 60));

            string auditMd = Directory.GetFiles(ReportsDir, "audit_*.md").OrderByDescending(f => f).FirstOrDefault();
            if (auditMd != null)
            {
                string raw = File.ReadAllText(auditMd);
                raw = raw.Replace(Environment.UserName, "[USER]").Replace(Environment.MachineName, "[DEVICE]");
                sb.AppendLine(raw);
            }
            else
            {
                sb.AppendLine("No audit report has been generated yet.");
            }
            File.WriteAllText(exportPath, sb.ToString(), new UTF8Encoding(false));
            return exportPath;
        }

        private async Task<string> RunPowerShellProcessAsync(string scriptPath, string[] args, bool elevated, Action<string> onLine, CancellationToken ct)
        {
            string psExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
            if (!File.Exists(psExe))
                throw new FileNotFoundException("Windows PowerShell is unavailable or restricted on this laptop.", psExe);

            string argStr = "-NoProfile -ExecutionPolicy Bypass -File \"" + scriptPath + "\" " + string.Join(" ", args.Select(QuoteArg));

            var psi = new ProcessStartInfo
            {
                FileName = psExe,
                Arguments = argStr,
                UseShellExecute = elevated,
                CreateNoWindow = !elevated,
                RedirectStandardOutput = !elevated,
                RedirectStandardError = !elevated,
                WorkingDirectory = EngineRoot
            };

            var sbOut = new StringBuilder();
            var sbErr = new StringBuilder();

            using (var proc = new Process { StartInfo = psi, EnableRaisingEvents = true })
            {
                var tcs = new TaskCompletionSource<int>();
                proc.Exited += (s, e) => tcs.TrySetResult(proc.ExitCode);
                if (!elevated)
                {
                    proc.OutputDataReceived += (s, e) => { if (e.Data != null) { sbOut.AppendLine(e.Data); if (onLine != null) onLine(e.Data); } };
                    proc.ErrorDataReceived += (s, e) => { if (e.Data != null) sbErr.AppendLine(e.Data); };
                }

                if (!proc.Start()) throw new InvalidOperationException("Could not start Windows PowerShell.");
                if (!elevated) { proc.BeginOutputReadLine(); proc.BeginErrorReadLine(); }

                using (ct.Register(() => { try { if (!proc.HasExited) proc.Kill(); } catch { } tcs.TrySetCanceled(); }))
                {
                    int code = await tcs.Task;
                    if (!elevated) proc.WaitForExit();
                    if (code != 0)
                    {
                        string errText = sbErr.Length > 0 ? sbErr.ToString().Trim() : sbOut.ToString().Trim();
                        throw new InvalidOperationException(string.IsNullOrEmpty(errText) ? "Operation failed with exit code " + code : errText);
                    }
                }
                return sbOut.ToString();
            }
        }

        private async Task<int> RunElevatedPowerShellAsync(string scriptPath, string[] args, CancellationToken ct)
        {
            string psExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
            if (!File.Exists(psExe))
                throw new FileNotFoundException("Windows PowerShell is unavailable or restricted on this laptop.", psExe);

            string argStr = "-NoProfile -ExecutionPolicy Bypass -File \"" + scriptPath + "\" " + string.Join(" ", args.Select(QuoteArg));
            var psi = new ProcessStartInfo
            {
                FileName = psExe,
                Arguments = argStr,
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = EngineRoot
            };
            using (var proc = new Process { StartInfo = psi, EnableRaisingEvents = true })
            {
                var tcs = new TaskCompletionSource<int>();
                proc.Exited += (s, e) => tcs.TrySetResult(proc.ExitCode);
                try
                {
                    if (!proc.Start()) throw new InvalidOperationException("Elevation could not start.");
                }
                catch (System.ComponentModel.Win32Exception wex)
                {
                    if (wex.NativeErrorCode == 1223)
                        throw new OperationCanceledException("Administrator permission was declined in the Windows prompt. No changes were made.");
                    throw;
                }
                using (ct.Register(() => { try { if (!proc.HasExited) proc.Kill(); } catch { } tcs.TrySetCanceled(); }))
                {
                    return await tcs.Task;
                }
            }
        }

        private string ExtractLatestLogError(string filePrefix, DateTime sinceUtc)
        {
            try
            {
                if (!Directory.Exists(LogsDir)) return null;
                var newest = Directory.GetFiles(LogsDir, filePrefix + "*.log")
                    .Select(p => new FileInfo(p))
                    .Where(fi => fi.LastWriteTimeUtc >= sinceUtc)
                    .OrderByDescending(fi => fi.LastWriteTimeUtc)
                    .FirstOrDefault();
                if (newest == null) return null;
                string[] lines = File.ReadAllLines(newest.FullName, Encoding.UTF8);
                for (int i = lines.Length - 1; i >= 0; i--)
                {
                    int idx = lines[i].IndexOf("[ERROR]", StringComparison.OrdinalIgnoreCase);
                    if (idx >= 0)
                        return lines[i].Substring(idx + 7).Trim();
                }
            }
            catch { }
            return null;
        }

        private static string QuoteArg(string a)
        {
            if (string.IsNullOrEmpty(a)) return "\"\"";
            if (a.StartsWith("-", StringComparison.Ordinal)) return a;
            return "\"" + a.Replace("\"", "") + "\"";
        }

        private static string ValidateProfileId(string id)
        {
            switch ((id ?? "auto").ToLowerInvariant())
            {
                case "auto": case "balanced": case "responsiveness": case "battery": case "low-spec": case "gaming": return id.ToLowerInvariant();
                default: throw new ArgumentException("Invalid profile ID.");
            }
        }

        private static string ValidateScriptName(string s)
        {
            switch (s)
            {
                case "Audit.ps1": case "Diagnostics.ps1": case "Benchmark.ps1": return s;
                default: throw new ArgumentException("Unsupported script.");
            }
        }

        private static string ValidateScope(string s)
        {
            switch (s)
            {
                case "Baseline": case "Latest": case "Session": case "Category": case "Entry": return s;
                default: throw new ArgumentException("Invalid rollback scope.");
            }
        }

        private static string ValidateIdToken(string t)
        {
            if (string.IsNullOrWhiteSpace(t)) return "";
            foreach (char ch in t)
            {
                if (!char.IsLetterOrDigit(ch) && ch != '.' && ch != '_' && ch != '-')
                    throw new ArgumentException("Invalid identifier character.");
            }
            return t;
        }

        private Dictionary<string, object> DeserializeDict(string path)
        {
            string raw = File.ReadAllText(path, Encoding.UTF8);
            return _json.Deserialize<Dictionary<string, object>>(raw) ?? new Dictionary<string, object>();
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key)) return null;
            return d[key] as Dictionary<string, object>;
        }

        private static ArrayList GetList(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key)) return new ArrayList();
            return (d[key] as ArrayList) ?? new ArrayList();
        }

        private static object[] GetArray(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return new object[0];
            var al = d[key] as ArrayList;
            if (al != null) return al.ToArray();
            var arr = d[key] as object[];
            return arr ?? new object[0];
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return "";
            return Convert.ToString(d[key], CultureInfo.InvariantCulture) ?? "";
        }

        private static bool GetBool(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return false;
            bool b;
            return bool.TryParse(Convert.ToString(d[key]), out b) && b;
        }

        private static double? GetDouble(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return null;
            double v;
            return double.TryParse(Convert.ToString(d[key], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out v) ? (double?)v : null;
        }

        private static double? GetCounterAvg(Dictionary<string, object> root, string counterKey)
        {
            var counters = GetDict(root, "counters");
            var item = GetDict(counters, counterKey);
            return GetDouble(item, "avg");
        }

        private static double? GetNestedDouble(Dictionary<string, object> d, string subKey, string leafKey)
        {
            return GetDouble(GetDict(d, subKey), leafKey);
        }

        private static void AddBenchRow(List<BenchmarkComparisonRow> rows, string label, double? beforeVal, double? afterVal, string unit, bool lowerIsBetter)
        {
            string bStr = beforeVal.HasValue ? string.Format("{0:0.##} {1}", beforeVal.Value, unit) : "Not measured yet";
            string aStr = afterVal.HasValue ? string.Format("{0:0.##} {1}", afterVal.Value, unit) : "Not measured yet";
            string res = "Not measured yet";
            string tone = "Neutral";
            double bRatio = 0, aRatio = 0;

            if (beforeVal.HasValue && afterVal.HasValue)
            {
                double max = Math.Max(1.0, Math.Max(beforeVal.Value, afterVal.Value));
                bRatio = beforeVal.Value / max;
                aRatio = afterVal.Value / max;
                double diff = afterVal.Value - beforeVal.Value;
                if (Math.Abs(diff) < 0.5)
                {
                    res = "Unchanged";
                    tone = "Unchanged";
                }
                else
                {
                    bool improved = lowerIsBetter ? (diff < 0) : (diff > 0);
                    tone = improved ? "Improved" : "Regressed";
                    res = string.Format("{0:0.##} {1} {2}", Math.Abs(diff), unit, improved ? "better" : "higher");
                }
            }
            else if (beforeVal.HasValue)
            {
                bRatio = 0.7;
                res = "Baseline recorded";
            }

            rows.Add(new BenchmarkComparisonRow
            {
                Metric = label,
                BeforeDisplay = bStr,
                AfterDisplay = aStr,
                ResultLabel = res,
                StatusTone = tone,
                BeforeRatio = bRatio,
                AfterRatio = aRatio
            });
        }

        private static string ReadRegistryDisplay(string psPath, string name)
        {
            string raw = ReadRegistryRawValue(psPath, name);
            if (raw == null) return "Not set";
            return FriendlyValueLabel(name, raw);
        }

        private static string ReadRegistryRawValue(string psPath, string name)
        {
            try
            {
                RegistryKey root = psPath.StartsWith("HKCU:\\", StringComparison.OrdinalIgnoreCase) ? Registry.CurrentUser : Registry.LocalMachine;
                string sub = psPath.Substring(6);
                using (var k = root.OpenSubKey(sub, false))
                {
                    if (k == null) return null;
                    object v = k.GetValue(name);
                    return v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : null;
                }
            }
            catch { return null; }
        }

        private static string FriendlyChangeTitle(string id, string fallback)
        {
            if (id == "ui.menuDelay") return "Reduce menu opening delay";
            if (id == "ui.dragFull") return "Show full window contents while dragging";
            if (id == "ui.minAnimate") return "Keep smooth minimise and maximise transitions";
            if (id == "ui.taskbarAnim") return "Keep smooth taskbar animations";
            if (id == "ui.transparency") return "Desktop transparency effects";
            if (id == "shell.syncBanner") return "Hide promotional banners in File Explorer";
            if (id == "svc.sysmain") return "Enable SysMain predictive app preloading";
            return string.IsNullOrEmpty(fallback) ? id : fallback;
        }

        private static string FriendlyValueLabel(string name, string raw)
        {
            if (name == "MenuShowDelay") return raw + " milliseconds";
            if (raw == "1" && (name == "DragFullWindows" || name == "MinAnimate" || name == "TaskbarAnimations" || name == "EnableTransparency"))
                return "Enabled";
            if (raw == "0" && (name == "DragFullWindows" || name == "MinAnimate" || name == "TaskbarAnimations" || name == "EnableTransparency"))
                return "Disabled";
            return raw;
        }

        public static string FormatIndianDateTime(string iso)
        {
            DateTime dt;
            if (DateTime.TryParse(iso, out dt))
                return dt.ToString("dd MMM yyyy, hh:mm tt", CultureInfo.InvariantCulture);
            return string.IsNullOrEmpty(iso) ? "Not measured yet" : iso;
        }
    }
}
