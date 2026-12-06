using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using WindowsFluid.Controls;
using WindowsFluid.Models;

namespace WindowsFluid.Views
{
    public sealed class PerformanceView : UserControl
    {
        private readonly TextBlock _liveCpuText, _liveRamText, _liveDiskText, _liveGpuText;
        private readonly TextBlock _liveCpuExplain, _liveRamExplain, _liveDiskExplain, _liveGpuExplain;
        private readonly SparklineControl _cpuSpark, _ramSpark;

        private readonly TextBox _searchBox;
        private readonly ComboBox _sortBox;
        private readonly CheckBox _showAllCheck;
        private readonly ListBox _processList;
        private readonly ObservableCollection<ProcessItem> _visibleProcesses = new ObservableCollection<ProcessItem>();
        private List<ProcessItem> _allProcesses = new List<ProcessItem>();

        private readonly TextBlock _benchCondText;
        private readonly TextBlock _benchRestartNotice;
        private readonly StackPanel _benchRowsPanel;
        private readonly Button _runBenchBtn;

        public event Action RunBenchmarkRequested;
        public event Action<bool> ShowAllProcessesChanged;

        public PerformanceView()
        {
            var root = new StackPanel { MaxWidth = 920 };
            Content = UiKit.PageScrollViewer(root);

            var top = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var title = UiKit.PageTitle("Performance & Before / After");
            title.Margin = new Thickness(0);
            Grid.SetColumn(title, 0);
            _runBenchBtn = UiKit.PrimaryButton("Run benchmark now", (s, e) => { if (RunBenchmarkRequested != null) RunBenchmarkRequested(); });
            Grid.SetColumn(_runBenchBtn, 1);
            top.Children.Add(title);
            top.Children.Add(_runBenchBtn);
            root.Children.Add(top);

            // Live Monitor Summary
            root.Children.Add(UiKit.SectionTitle("Live performance monitor", new Thickness(0, 4, 0, 8)));
            var liveStack = new StackPanel();
            _cpuSpark = new SparklineControl("AccentPrimary", 100);
            _ramSpark = new SparklineControl("AccentPrimary", 100);
            liveStack.Children.Add(BuildLiveRow("CPU", out _liveCpuText, out _liveCpuExplain, _cpuSpark));
            liveStack.Children.Add(UiKit.Divider());
            liveStack.Children.Add(BuildLiveRow("Memory", out _liveRamText, out _liveRamExplain, _ramSpark));
            liveStack.Children.Add(UiKit.Divider());
            liveStack.Children.Add(BuildLiveRow("Storage", out _liveDiskText, out _liveDiskExplain, null));
            liveStack.Children.Add(UiKit.Divider());
            liveStack.Children.Add(BuildLiveRow("Graphics", out _liveGpuText, out _liveGpuExplain, null));
            root.Children.Add(UiKit.SurfaceSection(liveStack));

            // Before & After Comparison
            root.Children.Add(UiKit.SectionTitle("Before and after optimisation", new Thickness(0, 8, 0, 8)));
            var benchInner = new StackPanel();
            _benchCondText = UiKit.SecondaryText("No benchmark measurements recorded yet.");
            _benchRestartNotice = UiKit.BodyText("Restart your laptop to complete this comparison.", "StatusWarning", 13);
            _benchRestartNotice.Visibility = Visibility.Collapsed;
            _benchRestartNotice.Margin = new Thickness(0, 6, 0, 0);
            _benchRowsPanel = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            benchInner.Children.Add(_benchCondText);
            benchInner.Children.Add(_benchRestartNotice);
            benchInner.Children.Add(_benchRowsPanel);
            root.Children.Add(UiKit.SurfaceSection(benchInner));

            // Running Applications (Virtualised ListBox)
            root.Children.Add(UiKit.SectionTitle("Running apps", new Thickness(0, 8, 0, 8)));
            var procContainer = new StackPanel();

            var filterBar = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            filterBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            filterBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var leftF = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            _searchBox = new TextBox { Width = 200, FontSize = 13, ToolTip = "Filter apps by name" };
            _searchBox.TextChanged += (s, e) => RefreshProcessFilter();
            _sortBox = new ComboBox { Width = 155, Margin = new Thickness(8, 0, 0, 0), FontSize = 13 };
            _sortBox.Items.Add("Sort by Memory");
            _sortBox.Items.Add("Sort by CPU");
            _sortBox.Items.Add("Sort by Name");
            _sortBox.SelectedIndex = 0;
            _sortBox.SelectionChanged += (s, e) => RefreshProcessFilter();
            leftF.Children.Add(_searchBox);
            leftF.Children.Add(_sortBox);
            Grid.SetColumn(leftF, 0);

            _showAllCheck = new CheckBox { Content = "Show all Windows processes", VerticalAlignment = VerticalAlignment.Center, FontSize = 12, Margin = new Thickness(12, 0, 0, 0) };
            _showAllCheck.Checked += (s, e) => { if (ShowAllProcessesChanged != null) ShowAllProcessesChanged(true); };
            _showAllCheck.Unchecked += (s, e) => { if (ShowAllProcessesChanged != null) ShowAllProcessesChanged(false); };
            Grid.SetColumn(_showAllCheck, 1);

            filterBar.Children.Add(leftF);
            filterBar.Children.Add(_showAllCheck);
            procContainer.Children.Add(filterBar);

            _processList = new ListBox
            {
                ItemsSource = _visibleProcesses,
                Height = 290,
                BorderThickness = new Thickness(0),
                Background = System.Windows.Media.Brushes.Transparent,
                ItemTemplate = BuildProcessTemplate()
            };
            VirtualizingPanel.SetIsVirtualizing(_processList, true);
            VirtualizingPanel.SetVirtualizationMode(_processList, VirtualizationMode.Recycling);
            VirtualizingPanel.SetScrollUnit(_processList, ScrollUnit.Pixel);
            procContainer.Children.Add(_processList);
            root.Children.Add(UiKit.SurfaceSection(procContainer));
        }

        private static UIElement BuildLiveRow(string title, out TextBlock valTb, out TextBlock expTb, SparklineControl spark)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });

            var left = new StackPanel();
            left.Children.Add(UiKit.BodyText(title));
            expTb = UiKit.SecondaryText("Measuring...");
            left.Children.Add(expTb);
            Grid.SetColumn(left, 0);
            grid.Children.Add(left);

            if (spark != null)
            {
                spark.Margin = new Thickness(12, 0, 12, 0);
                spark.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(spark, 1);
                grid.Children.Add(spark);
            }

            valTb = UiKit.TabularText("—", 14, "TextPrimary", FontWeights.Medium);
            valTb.HorizontalAlignment = HorizontalAlignment.Right;
            valTb.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(valTb, 2);
            grid.Children.Add(valTb);
            return grid;
        }

        private static DataTemplate BuildProcessTemplate()
        {
            var dt = new DataTemplate(typeof(ProcessItem));
            var gridFactory = new FrameworkElementFactory(typeof(Grid));
            gridFactory.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 4, 8, 4));
            var c1 = new FrameworkElementFactory(typeof(ColumnDefinition)); c1.SetValue(ColumnDefinition.WidthProperty, new GridLength(1, GridUnitType.Star));
            var c2 = new FrameworkElementFactory(typeof(ColumnDefinition)); c2.SetValue(ColumnDefinition.WidthProperty, new GridLength(90));
            var c3 = new FrameworkElementFactory(typeof(ColumnDefinition)); c3.SetValue(ColumnDefinition.WidthProperty, new GridLength(100));
            gridFactory.AppendChild(c1); gridFactory.AppendChild(c2); gridFactory.AppendChild(c3);

            var leftStack = new FrameworkElementFactory(typeof(StackPanel));
            var nameTb = new FrameworkElementFactory(typeof(TextBlock));
            nameTb.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("DisplayName"));
            nameTb.SetValue(TextBlock.FontSizeProperty, 13.5);
            nameTb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");

            var pubTb = new FrameworkElementFactory(typeof(TextBlock));
            pubTb.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Publisher"));
            pubTb.SetValue(TextBlock.FontSizeProperty, 11.5);
            pubTb.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");

            leftStack.AppendChild(nameTb);
            leftStack.AppendChild(pubTb);
            gridFactory.AppendChild(leftStack);

            var cpuTb = new FrameworkElementFactory(typeof(TextBlock));
            cpuTb.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("CpuPercent") { StringFormat = "{0:0.0}% CPU" });
            cpuTb.SetValue(TextBlock.FontSizeProperty, 12.5);
            cpuTb.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right);
            cpuTb.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            cpuTb.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            cpuTb.SetValue(Grid.ColumnProperty, 1);
            gridFactory.AppendChild(cpuTb);

            var ramTb = new FrameworkElementFactory(typeof(TextBlock));
            ramTb.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("RamMb") { StringFormat = "{0:0.0} MB" });
            ramTb.SetValue(TextBlock.FontSizeProperty, 13.0);
            ramTb.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right);
            ramTb.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            ramTb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
            ramTb.SetValue(Grid.ColumnProperty, 2);
            gridFactory.AppendChild(ramTb);

            dt.VisualTree = gridFactory;
            return dt;
        }

        public void SetBenchmarking(bool running)
        {
            _runBenchBtn.IsEnabled = !running;
            _runBenchBtn.Content = running ? "Running benchmark..." : "Run benchmark now";
        }

        public void UpdateLive(LiveTelemetrySnapshot snap, GraphicsDisplaySummary gfx)
        {
            if (snap == null) return;
            _liveCpuText.Text = string.Format("{0:0.0}%", snap.CpuPercent);
            _liveCpuExplain.Text = snap.CpuPercent > 75 ? "Processor is working hard right now." : "Processor activity is normal.";
            _cpuSpark.Push(snap.CpuPercent);

            _liveRamText.Text = string.Format("{0:0.0} / {1:0.0} GB", snap.RamUsedGiB, snap.RamTotalGiB);
            double pct = snap.RamTotalGiB > 0 ? (snap.RamUsedGiB / snap.RamTotalGiB) * 100.0 : 0;
            _liveRamExplain.Text = string.Format("{0:0.0} GB free ({1}). Cached memory stays available automatically.", snap.RamAvailableGiB, snap.RamDescription);
            _ramSpark.Push(pct);

            _liveDiskText.Text = string.Format("{0:0.0} MB/s I/O", snap.DiskQueue);
            _liveDiskExplain.Text = snap.DiskQueue > 25 ? "Storage is busy reading or writing files." : "Storage is mostly idle.";

            _liveGpuText.Text = gfx != null && !string.IsNullOrEmpty(gfx.DwmMemory) ? "DWM " + gfx.DwmMemory : "Active";
            _liveGpuExplain.Text = gfx != null ? gfx.HybridStatus : "Graphics pipeline ready.";
        }

        public void UpdateProcesses(List<ProcessItem> items)
        {
            _allProcesses = items ?? new List<ProcessItem>();
            RefreshProcessFilter();
        }

        private void RefreshProcessFilter()
        {
            string q = (_searchBox.Text ?? "").Trim();
            IEnumerable<ProcessItem> seq = _allProcesses;
            if (!string.IsNullOrEmpty(q))
            {
                seq = seq.Where(p => p.DisplayName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     p.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
            }
            if (_sortBox.SelectedIndex == 1) seq = seq.OrderByDescending(p => p.CpuPercent);
            else if (_sortBox.SelectedIndex == 2) seq = seq.OrderBy(p => p.DisplayName);
            else seq = seq.OrderByDescending(p => p.RamMb);

            _visibleProcesses.Clear();
            foreach (var item in seq.Take(200)) _visibleProcesses.Add(item);
        }

        public void BindBenchmark(BenchmarkReportBundle bundle)
        {
            _benchRowsPanel.Children.Clear();
            if (bundle == null || bundle.Rows.Count == 0)
            {
                _benchCondText.Text = "Not measured yet. Click 'Run benchmark now' to record your baseline.";
                return;
            }
            _benchCondText.Text = string.Format("Baseline: {0}  |  Latest: {1}  |  {2}",
                bundle.BaselineTimestamp, bundle.LatestTimestamp, bundle.ConditionsSummary);
            _benchRestartNotice.Visibility = bundle.NeedsRestartNotice ? Visibility.Visible : Visibility.Collapsed;

            for (int i = 0; i < bundle.Rows.Count; i++)
            {
                if (i > 0) _benchRowsPanel.Children.Add(UiKit.Divider(new Thickness(0, 8, 0, 8)));
                var r = bundle.Rows[i];
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(145) });

                var left = new StackPanel();
                left.Children.Add(UiKit.BodyText(r.Metric));
                left.Children.Add(UiKit.SecondaryText(string.Format("Before: {0}  ·  After: {1}", r.BeforeDisplay, r.AfterDisplay)));
                Grid.SetColumn(left, 0);
                grid.Children.Add(left);

                var bars = new StackPanel { Margin = new Thickness(12, 2, 12, 2), VerticalAlignment = VerticalAlignment.Center };
                if (r.BeforeRatio > 0 || r.AfterRatio > 0)
                {
                    bars.Children.Add(UiKit.HorizontalBar(r.BeforeRatio, "TextMuted", 5));
                    var afterBar = UiKit.HorizontalBar(r.AfterRatio,
                        r.StatusTone == "Improved" ? "StatusHealthy" : (r.StatusTone == "Regressed" ? "StatusWarning" : "AccentPrimary"), 5);
                    afterBar.Margin = new Thickness(0, 4, 0, 0);
                    bars.Children.Add(afterBar);
                }
                Grid.SetColumn(bars, 1);
                grid.Children.Add(bars);

                string toneKey = r.StatusTone == "Improved" ? "StatusHealthy" : (r.StatusTone == "Regressed" ? "StatusWarning" : "TextSecondary");
                var resTb = UiKit.TabularText(r.ResultLabel, 13, toneKey, FontWeights.Medium);
                resTb.HorizontalAlignment = HorizontalAlignment.Right;
                resTb.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(resTb, 2);
                grid.Children.Add(resTb);

                _benchRowsPanel.Children.Add(grid);
            }
        }
    }
}
