using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace WindowsFluid.Models
{
    public enum ThemeMode { FollowWindows, Dark, Light }

    public enum IssueBucket { NeedsAttention, CanBeImproved, EverythingFine, CouldNotCheck }

    public enum SeverityLevel { HighImpact, MediumImpact, LowImpact, Information }

    public enum NavPage
    {
        Overview,
        Issues,
        Optimise,
        Performance,
        StartupApps,
        BatteryHeating,
        GraphicsDisplay,
        ChangesHistory,
        Settings,
        Help
    }

    public sealed class DeviceSummaryModel
    {
        public string ManufacturerModel { get; set; }
        public string Processor { get; set; }
        public string Graphics { get; set; }
        public string Ram { get; set; }
        public string StorageType { get; set; }
        public string WindowsVersion { get; set; }
        public string BatteryCondition { get; set; }
        public string LastScanTime { get; set; }
        public string DeviceTier { get; set; }
        public string RecommendedProfile { get; set; }
        public string ActivePowerPlan { get; set; }
        public string ActivePowerGuid { get; set; }
        public bool IsOrgManaged { get; set; }
        public bool PendingReboot { get; set; }
        public bool IsAdmin { get; set; }
    }

    public sealed class LiveTelemetrySnapshot
    {
        public double CpuPercent { get; set; }
        public double RamUsedGiB { get; set; }
        public double RamTotalGiB { get; set; }
        public double RamAvailableGiB { get; set; }
        public double RamCachedGiB { get; set; }
        public double DiskQueue { get; set; }
        public double DiskActivePercent { get; set; }
        public double GpuPercent { get; set; }
        public bool GpuAvailable { get; set; }
        public bool HasBattery { get; set; }
        public int BatteryPercent { get; set; }
        public bool IsCharging { get; set; }
        public string BatterySummary { get; set; }
        public double NetworkKbps { get; set; }
        public string CpuDescription { get; set; }
        public string RamDescription { get; set; }
        public string DiskDescription { get; set; }
        public string GpuDescription { get; set; }
        public string NvidiaPState { get; set; }
        public string NvidiaPower { get; set; }
        public string NvidiaTemp { get; set; }
        public DateTime Timestamp { get; set; }
    }

    public sealed class DiagnosticFinding
    {
        public string Id { get; set; }
        public string Category { get; set; }
        public string Title { get; set; }
        public IssueBucket Bucket { get; set; }
        public SeverityLevel Severity { get; set; }
        public bool IsSuspected { get; set; }
        public string WhatIsHappening { get; set; }
        public string WhyItMatters { get; set; }
        public string PossibleCause { get; set; }
        public List<string> Evidence { get; set; }
        public string WhatCanBeDone { get; set; }
        public string SafetyLabel { get; set; }
        public string RestartRequired { get; set; }
        public string UndoAvailable { get; set; }
        public string TechnicalDetails { get; set; }
        public string PrimaryActionLabel { get; set; }
        public NavPage? PrimaryActionTarget { get; set; }
        public string SecondaryActionLabel { get; set; }

        public DiagnosticFinding()
        {
            Evidence = new List<string>();
        }
    }

    public sealed class ProposedChangeItem : INotifyPropertyChanged
    {
        private bool _isSelected;
        public string Id { get; set; }
        public string GroupTitle { get; set; }
        public string Title { get; set; }
        public string CurrentValue { get; set; }
        public string ProposedValue { get; set; }
        public string Reason { get; set; }
        public string ExpectedBenefit { get; set; }
        public string PossibleDisadvantage { get; set; }
        public string SafetyClassification { get; set; }
        public string RestartRequirement { get; set; }
        public string UndoAvailable { get; set; }
        public string TechnicalCommand { get; set; }
        public bool IsConditional { get; set; }

        public bool IsSelected
        {
            get { return _isSelected; }
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    var h = PropertyChanged;
                    if (h != null) h(this, new PropertyChangedEventArgs("IsSelected"));
                }
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }

    public sealed class ExecutionStepItem : INotifyPropertyChanged
    {
        private string _status;
        private string _detail;
        public string StepName { get; set; }

        public string Status
        {
            get { return _status; }
            set
            {
                if (_status != value)
                {
                    _status = value;
                    var h = PropertyChanged;
                    if (h != null) h(this, new PropertyChangedEventArgs("Status"));
                }
            }
        }

        public string Detail
        {
            get { return _detail; }
            set
            {
                if (_detail != value)
                {
                    _detail = value;
                    var h = PropertyChanged;
                    if (h != null) h(this, new PropertyChangedEventArgs("Detail"));
                }
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }

    public sealed class ProcessItem
    {
        public int Pid { get; set; }
        public string Name { get; set; }
        public string DisplayName { get; set; }
        public string Publisher { get; set; }
        public double CpuPercent { get; set; }
        public double RamMb { get; set; }
        public double GpuPercent { get; set; }
        public bool IsBackground { get; set; }
        public bool IsSystemProcess { get; set; }
        public string ExecutablePath { get; set; }
    }

    public sealed class StartupAppItem : INotifyPropertyChanged
    {
        private bool _isEnabled;
        public string Id { get; set; }
        public string Name { get; set; }
        public string Publisher { get; set; }
        public string Command { get; set; }
        public string Location { get; set; }
        public string RegistryPath { get; set; }
        public string RegistryValueName { get; set; }
        public string Group { get; set; }
        public string WhyItStarts { get; set; }
        public string DisableNote { get; set; }
        public string ImpactEstimate { get; set; }
        public bool CanToggle { get; set; }

        public bool IsEnabled
        {
            get { return _isEnabled; }
            set
            {
                if (_isEnabled != value)
                {
                    _isEnabled = value;
                    var h = PropertyChanged;
                    if (h != null) h(this, new PropertyChangedEventArgs("IsEnabled"));
                }
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }

    public sealed class BenchmarkComparisonRow
    {
        public string Metric { get; set; }
        public string BeforeDisplay { get; set; }
        public string AfterDisplay { get; set; }
        public string ResultLabel { get; set; }
        public string StatusTone { get; set; } // Improved, Unchanged, Regressed, Neutral
        public double BeforeRatio { get; set; }
        public double AfterRatio { get; set; }
    }

    public sealed class BenchmarkReportBundle
    {
        public string BaselineTimestamp { get; set; }
        public string LatestTimestamp { get; set; }
        public string ConditionsSummary { get; set; }
        public bool NeedsRestartNotice { get; set; }
        public List<BenchmarkComparisonRow> Rows { get; set; }
        public BenchmarkReportBundle() { Rows = new List<BenchmarkComparisonRow>(); }
    }

    public sealed class HistoryChangeItem
    {
        public string Id { get; set; }
        public string Kind { get; set; }
        public string Category { get; set; }
        public string Title { get; set; }
        public string BeforeValue { get; set; }
        public string AfterValue { get; set; }
        public string Reason { get; set; }
        public string Status { get; set; }
        public bool HasConflict { get; set; }
        public string ConflictDetail { get; set; }
    }

    public sealed class HistorySessionItem
    {
        public string SessionId { get; set; }
        public string ManifestPath { get; set; }
        public string DisplayTime { get; set; }
        public string Profile { get; set; }
        public string Status { get; set; }
        public int EntryCount { get; set; }
        public bool IsBaseline { get; set; }
        public List<HistoryChangeItem> Changes { get; set; }
        public HistorySessionItem() { Changes = new List<HistoryChangeItem>(); }
    }

    public sealed class GraphicsDisplaySummary
    {
        public string PrimaryGpu { get; set; }
        public string DiscreteGpu { get; set; }
        public string HybridStatus { get; set; }
        public string CurrentResolution { get; set; }
        public int CurrentRefreshHz { get; set; }
        public List<int> SupportedRefreshRates { get; set; }
        public string HagsStatus { get; set; }
        public string MpoStatus { get; set; }
        public string DwmMemory { get; set; }
        public int ExternalDisplayCount { get; set; }
        public List<string> AdapterDetails { get; set; }
        public List<string> Recommendations { get; set; }
        public GraphicsDisplaySummary()
        {
            SupportedRefreshRates = new List<int>();
            AdapterDetails = new List<string>();
            Recommendations = new List<string>();
        }
    }

    public sealed class BatteryHeatingSummary
    {
        public bool HasBattery { get; set; }
        public int ChargePercent { get; set; }
        public string ChargingStatus { get; set; }
        public string HealthPercentText { get; set; }
        public string HealthExplanation { get; set; }
        public string DesignCapacityText { get; set; }
        public string FullChargeCapacityText { get; set; }
        public string WearText { get; set; }
        public string ActivePowerMode { get; set; }
        public string TemperatureText { get; set; }
        public string PowerDrawText { get; set; }
        public string PowerFindingHeadline { get; set; }
        public string PowerFindingDetail { get; set; }
    }

    public sealed class AppPreferences
    {
        public ThemeMode Theme { get; set; }
        public int MonitoringIntervalMs { get; set; }
        public bool StartWithWindows { get; set; }
        public bool IncludeTechnicalLogs { get; set; }
        public string Language { get; set; }
        public AppPreferences()
        {
            Theme = ThemeMode.FollowWindows;
            MonitoringIntervalMs = 2000;
            StartWithWindows = false;
            IncludeTechnicalLogs = false;
            Language = "English (India)";
        }
    }
}
