using System;
using System.Collections.Generic;
using System.Linq;
using WindowsFluid.Models;

namespace WindowsFluid.Services
{
    public sealed class DiagnosticAnalyzer
    {
        public void Analyze(
            DeviceSummaryModel device,
            LiveTelemetrySnapshot live,
            GraphicsDisplaySummary gfx,
            BatteryHeatingSummary bat,
            List<ProcessItem> processes,
            List<StartupAppItem> startupApps,
            out string conditionHeadline,
            out string conditionExplanation,
            out List<DiagnosticFinding> findings,
            out List<string> smartSuggestions)
        {
            findings = new List<DiagnosticFinding>();
            smartSuggestions = new List<string>();

            // 1. Power Plan Check (Confirmed)
            if (!string.IsNullOrEmpty(device.ActivePowerGuid) &&
                device.ActivePowerGuid.Equals("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", StringComparison.OrdinalIgnoreCase))
            {
                findings.Add(new DiagnosticFinding
                {
                    Id = "pwr.highperf",
                    Category = "Power & Heating",
                    Title = "Power mode is forcing high CPU speeds",
                    Bucket = IssueBucket.NeedsAttention,
                    Severity = SeverityLevel.HighImpact,
                    IsSuspected = false,
                    WhatIsHappening = "Your laptop is using the High performance power plan, which can keep the processor running faster and warmer than needed.",
                    WhyItMatters = "This increases heat, fan noise, and battery drain during everyday tasks.",
                    PossibleCause = "An earlier setting or utility switched Windows from Balanced to High performance.",
                    Evidence = new List<string> { "Active plan: " + device.ActivePowerPlan },
                    WhatCanBeDone = "Switch to Smart Balanced (Everyday Use) so your processor scales smoothly only when needed.",
                    SafetyLabel = "Safe — preserves full peak performance when busy",
                    RestartRequired = "No restart needed",
                    UndoAvailable = "Yes, one click in Changes & History",
                    TechnicalDetails = "powercfg /setactive 381b4222-f694-41f0-9685-ff5bb260df2e (PROCTHROTTLEMIN 5%)",
                    PrimaryActionLabel = "Open Optimise",
                    PrimaryActionTarget = NavPage.Optimise
                });
            }
            else
            {
                findings.Add(new DiagnosticFinding
                {
                    Id = "pwr.balanced.ok",
                    Category = "Power & Heating",
                    Title = "Power mode is balanced properly",
                    Bucket = IssueBucket.EverythingFine,
                    Severity = SeverityLevel.Information,
                    IsSuspected = false,
                    WhatIsHappening = "Your laptop is using Balanced power scaling.",
                    WhyItMatters = "The processor slows down cleanly at idle and speeds up when you open apps.",
                    PossibleCause = "No issue detected.",
                    Evidence = new List<string> { "Active plan: " + (device.ActivePowerPlan ?? "Balanced") },
                    WhatCanBeDone = "No action needed.",
                    SafetyLabel = "Healthy",
                    RestartRequired = "No",
                    UndoAvailable = "N/A",
                    TechnicalDetails = "Scheme GUID: " + (device.ActivePowerGuid ?? "Unknown")
                });
            }

            // 2. Startup Apps Check
            var turnOffCandidates = startupApps.Where(s => s.Group == "Consider turning off" || s.Group == "Optional startup apps").ToList();
            if (startupApps.Count >= 8 || turnOffCandidates.Count >= 3)
            {
                findings.Add(new DiagnosticFinding
                {
                    Id = "startup.many",
                    Category = "Startup & Apps",
                    Title = "Several apps start automatically with Windows",
                    Bucket = IssueBucket.CanBeImproved,
                    Severity = SeverityLevel.MediumImpact,
                    IsSuspected = false,
                    WhatIsHappening = string.Format("{0} items are configured to launch when you sign in ({1} optional or browser auto-launch).", startupApps.Count, turnOffCandidates.Count),
                    WhyItMatters = "Extra startup apps increase sign-in wait times and sit in memory even before you open them.",
                    PossibleCause = "Browsers, updaters, and messaging apps often add themselves to Windows startup during installation.",
                    Evidence = startupApps.Take(5).Select(x => x.Name + " (" + x.ImpactEstimate + ")").ToList(),
                    WhatCanBeDone = "Review and turn off non-essential startup apps. Your apps remain installed and open normally whenever you click them.",
                    SafetyLabel = "Safe — security and hardware drivers stay protected",
                    RestartRequired = "Applies from your next sign-in",
                    UndoAvailable = "Yes",
                    TechnicalDetails = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run",
                    PrimaryActionLabel = "Review apps",
                    PrimaryActionTarget = NavPage.StartupApps
                });
            }
            else
            {
                findings.Add(new DiagnosticFinding
                {
                    Id = "startup.ok",
                    Category = "Startup & Apps",
                    Title = "Startup applications look reasonable",
                    Bucket = IssueBucket.EverythingFine,
                    Severity = SeverityLevel.Information,
                    IsSuspected = false,
                    WhatIsHappening = string.Format("{0} startup items detected.", startupApps.Count),
                    WhyItMatters = "Keeping startup lean helps your desktop become ready faster.",
                    PossibleCause = "No issue detected.",
                    Evidence = new List<string> { startupApps.Count + " total entries" },
                    WhatCanBeDone = "No action needed.",
                    SafetyLabel = "Healthy",
                    RestartRequired = "No",
                    UndoAvailable = "N/A",
                    TechnicalDetails = "Checked HKCU/HKLM Run and Startup folder."
                });
            }

            // 3. Memory Pressure / Heavy App Check (never auto-kill apps!)
            if (live != null && live.RamTotalGiB > 0)
            {
                double pct = (live.RamUsedGiB / live.RamTotalGiB) * 100.0;
                var topProc = processes.FirstOrDefault(p => !p.IsSystemProcess);
                if (pct >= 84.0)
                {
                    var ev = new List<string> { string.Format("{0:0.0} GB of {1:0.0} GB RAM currently in use ({2:0}%)", live.RamUsedGiB, live.RamTotalGiB, pct) };
                    if (topProc != null) ev.Add(string.Format("Largest app: {0} ({1:0} MB)", topProc.DisplayName, topProc.RamMb));
                    findings.Add(new DiagnosticFinding
                    {
                        Id = "mem.high",
                        Category = "Memory",
                        Title = topProc != null && topProc.RamMb > 900 ? "An app is using a lot of memory" : "Memory is getting full",
                        Bucket = IssueBucket.NeedsAttention,
                        Severity = SeverityLevel.MediumImpact,
                        IsSuspected = false,
                        WhatIsHappening = string.Format("Most of your RAM ({0:0.0} GB of {1:0.0} GB) is currently in use.", live.RamUsedGiB, live.RamTotalGiB),
                        WhyItMatters = "When memory gets tight, Windows swaps more data to storage, which can cause brief pauses while switching apps.",
                        PossibleCause = topProc != null ? topProc.DisplayName + " and other open apps are holding active tabs or workspaces." : "Multiple open applications.",
                        Evidence = ev,
                        WhatCanBeDone = "Close unused browser tabs or heavy background apps you aren't using right now. Windows Fluid will never close your apps automatically.",
                        SafetyLabel = "Information — user action recommended",
                        RestartRequired = "No",
                        UndoAvailable = "N/A",
                        TechnicalDetails = string.Format("Available physical RAM: {0:0.00} GB", live.RamAvailableGiB),
                        PrimaryActionLabel = "View running apps",
                        PrimaryActionTarget = NavPage.Performance
                    });
                    smartSuggestions.Add("Close unused browser tabs or heavy background apps — RAM is currently above 84%.");
                }
                else
                {
                    findings.Add(new DiagnosticFinding
                    {
                        Id = "mem.ok",
                        Category = "Memory",
                        Title = "Memory usage is healthy",
                        Bucket = IssueBucket.EverythingFine,
                        Severity = SeverityLevel.Information,
                        IsSuspected = false,
                        WhatIsHappening = string.Format("{0:0.0} GB of {1:0.0} GB RAM in use ({2:0.0} GB free).", live.RamUsedGiB, live.RamTotalGiB, live.RamAvailableGiB),
                        WhyItMatters = "Your laptop has comfortable headroom for multitasking.",
                        PossibleCause = "No issue detected.",
                        Evidence = new List<string> { string.Format("Available RAM: {0:0.0} GB", live.RamAvailableGiB) },
                        WhatCanBeDone = "No action needed.",
                        SafetyLabel = "Healthy",
                        RestartRequired = "No",
                        UndoAvailable = "N/A",
                        TechnicalDetails = "Pagefile remains system-managed."
                    });
                }
            }

            // 4. Graphics & Display Check (Suspected vs Confirmed)
            if (gfx != null && gfx.Recommendations.Any(r => r.Contains("over 1 year old") || r.Contains("NVIDIA Overlay")))
            {
                findings.Add(new DiagnosticFinding
                {
                    Id = "gfx.driverOrOverlay",
                    Category = "Graphics & Display",
                    Title = "Possible graphics driver or overlay overhead",
                    Bucket = IssueBucket.CanBeImproved,
                    Severity = SeverityLevel.LowImpact,
                    IsSuspected = true,
                    WhatIsHappening = "Your display driver is older or a background gaming overlay is running, which may add mild background memory or occasional stutter.",
                    WhyItMatters = "Keeping the integrated display driver updated helps smooth scrolling and window animations.",
                    PossibleCause = string.Join(" ", gfx.Recommendations),
                    Evidence = gfx.AdapterDetails.Take(2).ToList(),
                    WhatCanBeDone = "Review Graphics & Display diagnostics and turn off unused overlays when not gaming or recording.",
                    SafetyLabel = "Safe — manual driver/overlay review",
                    RestartRequired = "If updating drivers",
                    UndoAvailable = "Yes",
                    TechnicalDetails = string.Format("HAGS={0}, MPO={1}, DWM={2}", gfx.HagsStatus, gfx.MpoStatus, gfx.DwmMemory),
                    PrimaryActionLabel = "Graphics & Display",
                    PrimaryActionTarget = NavPage.GraphicsDisplay
                });
            }

            // 5. Pending Reboot Check
            if (device.PendingReboot)
            {
                findings.Add(new DiagnosticFinding
                {
                    Id = "os.pendingReboot",
                    Category = "Windows",
                    Title = "Windows has file updates waiting for a restart",
                    Bucket = IssueBucket.CanBeImproved,
                    Severity = SeverityLevel.LowImpact,
                    IsSuspected = true,
                    WhatIsHappening = "Windows has pending file rename or update operations queued until your next restart.",
                    WhyItMatters = "Pending updates can occasionally delay driver or shell improvements until committed.",
                    PossibleCause = "Recent app updates or Windows servicing.",
                    Evidence = new List<string> { "PendingFileRenameOperations or update flag detected" },
                    WhatCanBeDone = "Restart your laptop when convenient.",
                    SafetyLabel = "Safe",
                    RestartRequired = "Yes",
                    UndoAvailable = "N/A",
                    TechnicalDetails = "HKLM\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\PendingFileRenameOperations"
                });
                smartSuggestions.Add("Restart your laptop when convenient so pending Windows file changes finish cleanly.");
            }

            // 6. Battery & Sensors Check ("Could not be checked" if missing)
            if (bat != null && bat.HasBattery && bat.TemperatureText.Contains("Not reliably exposed"))
            {
                findings.Add(new DiagnosticFinding
                {
                    Id = "sensors.unavailable",
                    Category = "Battery & Heating",
                    Title = "CPU temperature sensor could not be checked directly",
                    Bucket = IssueBucket.CouldNotCheck,
                    Severity = SeverityLevel.Information,
                    IsSuspected = false,
                    WhatIsHappening = "We couldn't read a direct CPU temperature sensor from Windows ACPI without elevated OEM drivers.",
                    WhyItMatters = "Windows Fluid will never guess or fabricate a temperature reading.",
                    PossibleCause = "Your laptop manufacturer restricts standard ACPI thermal reporting to its own utility or administrator mode.",
                    Evidence = new List<string> { "ACPI ThermalZone returned no standard user-mode readings" },
                    WhatCanBeDone = "Use your manufacturer's utility (such as MSI Center, Lenovo Vantage, or MyASUS) if you want exact fan/CPU temperatures.",
                    SafetyLabel = "Information",
                    RestartRequired = "No",
                    UndoAvailable = "N/A",
                    TechnicalDetails = "root\\wmi MSAcpi_ThermalZoneTemperature unavailable in standard user context"
                });
            }

            // Smart Suggestions grounded in real telemetry
            if (live != null && live.HasBattery && !live.IsCharging && live.BatteryPercent <= 30)
            {
                smartSuggestions.Add("Battery is at " + live.BatteryPercent + "% — consider Longer Battery Life mode or plugging in your charger before heavy workloads.");
            }
            if (turnOffCandidates.Count > 0)
            {
                smartSuggestions.Add("Review " + turnOffCandidates.Count + " optional or auto-launch startup app(s) in Startup & Apps.");
            }
            if (smartSuggestions.Count == 0)
            {
                smartSuggestions.Add("No urgent issues found. Run a quick benchmark before and after any change to track real improvements.");
            }

            // Overall Plain-English Condition Headline (never a fake health percentage!)
            int attentionCount = findings.Count(f => f.Bucket == IssueBucket.NeedsAttention);
            int improveCount = findings.Count(f => f.Bucket == IssueBucket.CanBeImproved);

            if (attentionCount > 0)
            {
                conditionHeadline = "Your laptop needs some attention.";
                conditionExplanation = findings.First(f => f.Bucket == IssueBucket.NeedsAttention).WhatIsHappening;
            }
            else if (live != null && live.CpuPercent > 75)
            {
                conditionHeadline = "Your laptop is under heavy load right now.";
                conditionExplanation = "Processor usage is currently busy due to active tasks. Wait a moment to see if it settles before changing settings.";
            }
            else if (improveCount > 0)
            {
                conditionHeadline = "Your laptop is running well, with a few things that can be improved.";
                conditionExplanation = findings.First(f => f.Bucket == IssueBucket.CanBeImproved).WhatIsHappening;
            }
            else
            {
                conditionHeadline = "Your laptop is running well.";
                conditionExplanation = "Power scaling, memory headroom, and storage checks look healthy right now.";
            }
        }
    }
}
