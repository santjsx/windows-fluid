using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using WindowsFluid.Controls;
using WindowsFluid.Models;

namespace WindowsFluid.Views
{
    public sealed class OverviewView : UserControl
    {
        private readonly TextBlock _conditionHeadline;
        private readonly TextBlock _conditionExplain;
        private readonly Panel _conditionDotHost;
        private readonly Grid _deviceGrid;

        private readonly TextBlock _cpuVal, _cpuDesc;
        private readonly TextBlock _ramVal, _ramDesc;
        private readonly TextBlock _diskVal, _diskDesc;
        private readonly TextBlock _gpuVal, _gpuDesc;
        private readonly TextBlock _batVal, _batDesc;

        private readonly SparklineControl _cpuSpark;
        private readonly SparklineControl _ramSpark;
        private readonly SparklineControl _diskSpark;
        private readonly StackPanel _suggestionsPanel;
        private readonly Button _scanBtn;

        public event Action ScanRequested;
        public event Action<NavPage> NavigateRequested;

        public OverviewView()
        {
            var root = new StackPanel { MaxWidth = 920, HorizontalAlignment = HorizontalAlignment.Stretch };
            Content = UiKit.PageScrollViewer(root);

            // Header + main actions row (wraps cleanly on narrow screens)
            var topGrid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var title = UiKit.PageTitle("Overview");
            title.Margin = new Thickness(0);
            title.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(title, 0);
            topGrid.Children.Add(title);

            var actions = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            _scanBtn = UiKit.PrimaryButton("Scan my laptop", (s, e) => { if (ScanRequested != null) ScanRequested(); });
            _scanBtn.Margin = new Thickness(0, 2, 0, 2);
            var issuesBtn = UiKit.SecondaryButton("View issues", (s, e) => { if (NavigateRequested != null) NavigateRequested(NavPage.Issues); });
            issuesBtn.Margin = new Thickness(8, 2, 0, 2);
            var optBtn = UiKit.SecondaryButton("Optimise safely", (s, e) => { if (NavigateRequested != null) NavigateRequested(NavPage.Optimise); });
            optBtn.Margin = new Thickness(8, 2, 0, 2);
            actions.Children.Add(_scanBtn);
            actions.Children.Add(issuesBtn);
            actions.Children.Add(optBtn);
            Grid.SetColumn(actions, 1);
            topGrid.Children.Add(actions);
            root.Children.Add(topGrid);

            // Current Laptop Condition
            var condStack = new StackPanel();
            var condHeader = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            _conditionDotHost = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _conditionDotHost.Children.Add(UiKit.StatusDot("StatusHealthy"));
            _conditionHeadline = UiKit.SectionTitle("Checking your laptop...", new Thickness(0));
            condHeader.Children.Add(_conditionDotHost);
            condHeader.Children.Add(_conditionHeadline);
            _conditionExplain = UiKit.BodyText("Reading system telemetry and recent diagnostics.", "TextSecondary");
            condStack.Children.Add(condHeader);
            condStack.Children.Add(_conditionExplain);
            root.Children.Add(UiKit.SurfaceSection(condStack));

            // Compact Device Summary
            root.Children.Add(UiKit.SectionTitle("Device summary", new Thickness(0, 8, 0, 8)));
            _deviceGrid = new Grid();
            _deviceGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _deviceGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            root.Children.Add(UiKit.SurfaceSection(_deviceGrid, new Thickness(16, 12, 16, 12)));

            // Live System Usage
            root.Children.Add(UiKit.SectionTitle("Live system usage", new Thickness(0, 8, 0, 8)));
            var livePanel = new StackPanel();

            _cpuSpark = new SparklineControl("AccentPrimary", 100);
            _ramSpark = new SparklineControl("AccentPrimary", 100);
            _diskSpark = new SparklineControl("StatusHealthy", 100);

            livePanel.Children.Add(BuildMetricRow("Processor (CPU)", out _cpuVal, out _cpuDesc, _cpuSpark));
            livePanel.Children.Add(UiKit.Divider());
            livePanel.Children.Add(BuildMetricRow("Memory (RAM)", out _ramVal, out _ramDesc, _ramSpark));
            livePanel.Children.Add(UiKit.Divider());
            livePanel.Children.Add(BuildMetricRow("Storage activity", out _diskVal, out _diskDesc, _diskSpark));
            livePanel.Children.Add(UiKit.Divider());
            livePanel.Children.Add(BuildMetricRow("Graphics (GPU)", out _gpuVal, out _gpuDesc, null));
            livePanel.Children.Add(UiKit.Divider());
            livePanel.Children.Add(BuildMetricRow("Battery & power", out _batVal, out _batDesc, null));
            root.Children.Add(UiKit.SurfaceSection(livePanel));

            // Smart Suggestions
            root.Children.Add(UiKit.SectionTitle("Practical suggestions", new Thickness(0, 8, 0, 8)));
            _suggestionsPanel = new StackPanel();
            root.Children.Add(UiKit.SurfaceSection(_suggestionsPanel));
        }

        private static UIElement BuildMetricRow(string label, out TextBlock valueText, out TextBlock descText, SparklineControl spark)
        {
            var grid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(175) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(135) });

            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(UiKit.BodyText(label));
            descText = UiKit.SecondaryText("Measuring...");
            left.Children.Add(descText);
            Grid.SetColumn(left, 0);
            grid.Children.Add(left);

            if (spark != null)
            {
                spark.Margin = new Thickness(16, 0, 16, 0);
                spark.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(spark, 1);
                grid.Children.Add(spark);
            }

            valueText = UiKit.TabularText("—", 14, "TextPrimary", FontWeights.Medium);
            valueText.HorizontalAlignment = HorizontalAlignment.Right;
            valueText.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(valueText, 2);
            grid.Children.Add(valueText);
            return grid;
        }

        public void SetScanning(bool scanning)
        {
            _scanBtn.IsEnabled = !scanning;
            _scanBtn.Content = scanning ? "Scanning laptop..." : "Scan my laptop";
        }

        public void BindAudit(DeviceSummaryModel dev, string headline, string explanation, bool hasAttention, List<string> suggestions)
        {
            _conditionDotHost.Children.Clear();
            _conditionDotHost.Children.Add(UiKit.StatusDot(hasAttention ? "StatusWarning" : "StatusHealthy"));
            _conditionHeadline.Text = headline;
            _conditionExplain.Text = explanation;

            _deviceGrid.Children.Clear();
            _deviceGrid.RowDefinitions.Clear();
            var pairs = new[]
            {
                new[] { "Laptop", string.IsNullOrEmpty(dev.ManufacturerModel) ? "Windows 11 Laptop" : dev.ManufacturerModel },
                new[] { "Processor", string.IsNullOrEmpty(dev.Processor) ? "Run a scan to detect" : dev.Processor },
                new[] { "Graphics", string.IsNullOrEmpty(dev.Graphics) ? "Run a scan to detect" : dev.Graphics },
                new[] { "Memory (RAM)", string.IsNullOrEmpty(dev.Ram) ? "Run a scan to detect" : dev.Ram },
                new[] { "Storage", string.IsNullOrEmpty(dev.StorageType) ? "Run a scan to detect" : dev.StorageType },
                new[] { "Windows", string.IsNullOrEmpty(dev.WindowsVersion) ? "Windows 11" : dev.WindowsVersion },
                new[] { "Battery health", string.IsNullOrEmpty(dev.BatteryCondition) ? "Not checked yet" : dev.BatteryCondition },
                new[] { "Last scan", dev.LastScanTime }
            };

            for (int i = 0; i < pairs.Length; i++)
            {
                int r = i / 2;
                int c = i % 2;
                if (c == 0) _deviceGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var cell = new StackPanel { Margin = new Thickness(c == 1 ? 16 : 0, 4, 0, 6) };
                cell.Children.Add(UiKit.SecondaryText(pairs[i][0]));
                cell.Children.Add(UiKit.BodyText(pairs[i][1]));
                Grid.SetRow(cell, r);
                Grid.SetColumn(cell, c);
                _deviceGrid.Children.Add(cell);
            }

            _suggestionsPanel.Children.Clear();
            if (suggestions != null)
            {
                for (int i = 0; i < suggestions.Count; i++)
                {
                    if (i > 0) _suggestionsPanel.Children.Add(UiKit.Divider(new Thickness(0, 6, 0, 6)));
                    _suggestionsPanel.Children.Add(UiKit.BodyText(suggestions[i]));
                }
            }
        }

        public void UpdateLiveTelemetry(LiveTelemetrySnapshot snap, GraphicsDisplaySummary gfx)
        {
            if (snap == null) return;
            _cpuVal.Text = string.Format("{0:0.0}%", snap.CpuPercent);
            _cpuDesc.Text = snap.CpuDescription;
            _cpuSpark.Push(snap.CpuPercent);

            double ramPct = snap.RamTotalGiB > 0 ? (snap.RamUsedGiB / snap.RamTotalGiB) * 100.0 : 0;
            _ramVal.Text = string.Format("{0:0.0} / {1:0.0} GB", snap.RamUsedGiB, snap.RamTotalGiB);
            _ramDesc.Text = snap.RamDescription;
            _ramSpark.Push(ramPct);

            _diskVal.Text = string.Format("{0:0.0} MB/s I/O", snap.DiskQueue);
            _diskDesc.Text = snap.DiskDescription;
            _diskSpark.Push(snap.DiskActivePercent);

            _gpuVal.Text = gfx != null && !string.IsNullOrEmpty(gfx.DwmMemory) ? "DWM " + gfx.DwmMemory : "Active";
            _gpuDesc.Text = snap.GpuDescription;

            _batVal.Text = snap.BatterySummary ?? "AC";
            _batDesc.Text = snap.HasBattery ? (snap.IsCharging ? "Plugged in and charging" : "Running on battery") : "No battery detected";
        }
    }
}
