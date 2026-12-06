using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using WindowsFluid.Controls;
using WindowsFluid.Models;
using WindowsFluid.Services;
using WindowsFluid.Views;

namespace WindowsFluid
{
    public sealed class MainWindow : Window
    {
        private readonly AppPreferences _prefs = new AppPreferences();
        private readonly NativeTelemetryService _telemetry = new NativeTelemetryService();
        private readonly EngineBridgeService _engine = new EngineBridgeService();
        private readonly DiagnosticAnalyzer _analyzer = new DiagnosticAnalyzer();

        private readonly Border _sidebarBorder;
        private readonly StackPanel _navTopStack;
        private readonly StackPanel _navBottomStack;
        private readonly List<NavButtonTag> _navButtons = new List<NavButtonTag>();
        private readonly ContentControl _pageHost;
        private readonly Border _toastBanner;
        private readonly TextBlock _toastTitle;
        private readonly StackPanel _toastTechHost;

        private readonly OverviewView _overviewView;
        private readonly IssuesView _issuesView;
        private readonly OptimiseView _optimiseView;
        private readonly PerformanceView _performanceView;
        private readonly StartupView _startupView;
        private readonly BatteryView _batteryView;
        private readonly GraphicsView _graphicsView;
        private readonly HistoryView _historyView;
        private readonly SettingsView _settingsView;
        private readonly HelpView _helpView;

        private readonly DispatcherTimer _liveTimer;
        private bool _sidebarCollapsed;
        private NavPage _activePage = NavPage.Overview;
        private NavPage _initialPage = NavPage.Overview;
        public void SetInitialPage(NavPage page) { _initialPage = page; }
        private bool _showAllProcesses;
        private bool _isSamplingLive;
        private bool _isOptimising;
        private volatile bool _isDisposing;
        private CancellationTokenSource _opCts;
        private readonly CancellationTokenSource _windowCts = new CancellationTokenSource();

        private DeviceSummaryModel _deviceSummary = new DeviceSummaryModel();
        private GraphicsDisplaySummary _graphicsSummary = new GraphicsDisplaySummary();
        private BatteryHeatingSummary _batterySummary = new BatteryHeatingSummary();
        private List<StartupAppItem> _startupItems = new List<StartupAppItem>();
        private List<ProcessItem> _processes = new List<ProcessItem>();

        private sealed class NavButtonTag
        {
            public NavPage Page;
            public Button Btn;
            public TextBlock Label;
            public bool IsRestoreAction;
        }

        public MainWindow()
        {
            Title = "Windows Fluid";
            var wa = SystemParameters.WorkArea;
            Width = Math.Min(1040, Math.Max(760, Math.Floor(wa.Width * 0.88)));
            Height = Math.Min(680, Math.Max(500, Math.Floor(wa.Height * 0.86)));
            MinWidth = 760;
            MinHeight = 500;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = ThemeManager.ResolveSystemFont();
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            SetResourceReference(BackgroundProperty, "BgMain");
            SetResourceReference(ForegroundProperty, "TextPrimary");
            TrySetCleanAppIcon();

            // Root 2-column layout: Sidebar | Content
            var rootGrid = new Grid();
            rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(212) });
            rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _sidebarBorder = new Border
            {
                BorderThickness = new Thickness(0, 0, 1, 0),
                Padding = new Thickness(10, 14, 10, 12)
            };
            _sidebarBorder.SetResourceReference(Border.BackgroundProperty, "BgSurface");
            _sidebarBorder.SetResourceReference(Border.BorderBrushProperty, "BorderDivider");

            var sideDock = new DockPanel { LastChildFill = true };
            var brandRow = new DockPanel { Margin = new Thickness(6, 2, 4, 14), LastChildFill = false };
            var appTitle = new TextBlock
            {
                Text = "Windows Fluid",
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            appTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
            DockPanel.SetDock(appTitle, Dock.Left);

            var collapseBtn = new Button
            {
                Content = Icons.Make(Icons.SidebarToggle, 14),
                Width = 28,
                Height = 28,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = "Collapse or expand navigation"
            };
            AutomationProperties.SetName(collapseBtn, "Toggle navigation sidebar");
            collapseBtn.Click += (s, e) => ToggleSidebar(rootGrid.ColumnDefinitions[0], appTitle);
            DockPanel.SetDock(collapseBtn, Dock.Right);

            brandRow.Children.Add(appTitle);
            brandRow.Children.Add(collapseBtn);
            DockPanel.SetDock(brandRow, Dock.Top);
            sideDock.Children.Add(brandRow);

            _navBottomStack = new StackPanel();
            DockPanel.SetDock(_navBottomStack, Dock.Bottom);
            sideDock.Children.Add(_navBottomStack);

            _navTopStack = new StackPanel();
            var navScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = _navTopStack
            };
            sideDock.Children.Add(navScroll);
            _sidebarBorder.Child = sideDock;

            Grid.SetColumn(_sidebarBorder, 0);
            rootGrid.Children.Add(_sidebarBorder);

            // Right main pane with optional calm notice banner + page host
            var rightDock = new DockPanel();
            _toastBanner = new Border
            {
                Visibility = Visibility.Collapsed,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(24, 10, 24, 10)
            };
            _toastBanner.SetResourceReference(Border.BackgroundProperty, "BgElevated");
            _toastBanner.SetResourceReference(Border.BorderBrushProperty, "BorderDivider");
            var toastDock = new DockPanel { LastChildFill = false };
            var toastLeft = new StackPanel();
            _toastTitle = UiKit.BodyText("", "TextPrimary", 13);
            _toastTechHost = new StackPanel();
            toastLeft.Children.Add(_toastTitle);
            toastLeft.Children.Add(_toastTechHost);
            DockPanel.SetDock(toastLeft, Dock.Left);
            var dismissBtn = UiKit.SubtleLinkButton("Dismiss", (s, e) => _toastBanner.Visibility = Visibility.Collapsed);
            dismissBtn.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(dismissBtn, Dock.Right);
            toastDock.Children.Add(toastLeft);
            toastDock.Children.Add(dismissBtn);
            _toastBanner.Child = toastDock;
            DockPanel.SetDock(_toastBanner, Dock.Top);
            rightDock.Children.Add(_toastBanner);

            _pageHost = new ContentControl { Focusable = false };
            rightDock.Children.Add(_pageHost);
            Grid.SetColumn(rightDock, 1);
            rootGrid.Children.Add(rightDock);
            Content = rootGrid;

            // Build views
            _overviewView = new OverviewView();
            _issuesView = new IssuesView();
            _optimiseView = new OptimiseView();
            _performanceView = new PerformanceView();
            _startupView = new StartupView();
            _batteryView = new BatteryView();
            _graphicsView = new GraphicsView();
            _historyView = new HistoryView();
            _historyView.SetLogsDirectory(_engine.LogsDir);
            _settingsView = new SettingsView(_prefs, _engine.ReportsDir);
            _helpView = new HelpView();

            BuildNavigation();
            WireEvents();

            _liveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(_prefs.MonitoringIntervalMs) };
            _liveTimer.Tick += async (s, e) => await SampleLiveAsync();

            SourceInitialized += (s, e) => ThemeManager.SyncTitleBar(this, ThemeManager.IsDarkActive);
            Loaded += async (s, e) =>
            {
                await LoadInitialDataAsync();
                Navigate(_initialPage);
                _liveTimer.Start();
            };
            StateChanged += (s, e) => UpdateTimerPauseState();
            SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;
            Closing += OnWindowClosing;
            Closed += (s, e) =>
            {
                _isDisposing = true;
                SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChanged;
                _liveTimer.Stop();
                _windowCts.Cancel();
                _windowCts.Dispose();
                if (_opCts != null) _opCts.Dispose();
                _telemetry.Dispose();
            };
        }

        private void BuildNavigation()
        {
            AddNavItem(_navTopStack, NavPage.Overview, "Overview", Icons.Overview, false);
            AddNavItem(_navTopStack, NavPage.Issues, "Issues", Icons.Issues, false);
            AddNavItem(_navTopStack, NavPage.Optimise, "Optimise", Icons.Optimise, false);
            AddNavItem(_navTopStack, NavPage.Performance, "Performance", Icons.Performance, false);
            AddNavItem(_navTopStack, NavPage.StartupApps, "Startup & Apps", Icons.Startup, false);
            AddNavItem(_navTopStack, NavPage.BatteryHeating, "Battery & Heating", Icons.Battery, false);
            AddNavItem(_navTopStack, NavPage.GraphicsDisplay, "Graphics & Display", Icons.Graphics, false);
            AddNavItem(_navTopStack, NavPage.ChangesHistory, "Changes & History", Icons.History, false);
            AddNavItem(_navTopStack, NavPage.Settings, "Settings", Icons.Settings, false);

            _navBottomStack.Children.Add(UiKit.Divider(new Thickness(4, 6, 4, 8)));
            AddNavItem(_navBottomStack, NavPage.ChangesHistory, "Restore", Icons.Restore, true);
            AddNavItem(_navBottomStack, NavPage.Help, "Help", Icons.Help, false);
        }

        private void AddNavItem(StackPanel host, NavPage page, string title, string iconData, bool isRestoreAction)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var icon = Icons.Make(iconData, 16);
            icon.Margin = new Thickness(4, 0, 10, 0);
            var lbl = new TextBlock
            {
                Text = title,
                FontSize = 13.5,
                VerticalAlignment = VerticalAlignment.Center
            };
            lbl.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
            row.Children.Add(icon);
            row.Children.Add(lbl);

            var btn = new Button
            {
                Content = row,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(8, 8, 8, 8),
                Margin = new Thickness(0, 1, 0, 1),
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = title
            };
            AutomationProperties.SetName(btn, title);

            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border), "nbd");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            var hv = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hv.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("BgHover"), "nbd"));
            tpl.Triggers.Add(hv);
            btn.Template = tpl;

            var tag = new NavButtonTag { Page = page, Btn = btn, Label = lbl, IsRestoreAction = isRestoreAction };
            _navButtons.Add(tag);
            btn.Click += (s, e) =>
            {
                if (isRestoreAction)
                {
                    Navigate(NavPage.ChangesHistory);
                    PromptAndRunRestoreBaseline();
                }
                else
                {
                    Navigate(page);
                }
            };
            host.Children.Add(btn);
        }

        private void ToggleSidebar(ColumnDefinition col, TextBlock appTitle)
        {
            _sidebarCollapsed = !_sidebarCollapsed;
            col.Width = new GridLength(_sidebarCollapsed ? 56 : 212);
            appTitle.Visibility = _sidebarCollapsed ? Visibility.Collapsed : Visibility.Visible;
            foreach (var nb in _navButtons)
            {
                nb.Label.Visibility = _sidebarCollapsed ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        private void TrySetCleanAppIcon()
        {
            try
            {
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    var bg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1D2433"));
                    var fg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#7198F5"));
                    dc.DrawRoundedRectangle(bg, null, new Rect(2, 2, 28, 28), 6, 6);
                    dc.DrawRoundedRectangle(null, new Pen(fg, 2.2), new Rect(8, 8, 16, 16), 3, 3);
                    dc.DrawLine(new Pen(fg, 2.2), new Point(12, 16), new Point(20, 16));
                }
                var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(dv);
                rtb.Freeze();
                Icon = rtb;
            }
            catch { }
        }

        public void Navigate(NavPage page)
        {
            _activePage = page;
            foreach (var nb in _navButtons)
            {
                bool active = (!nb.IsRestoreAction && nb.Page == page);
                nb.Btn.SetResourceReference(Control.BackgroundProperty, active ? "BgElevated" : "BgSurface");
                nb.Label.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
            }

            UIElement target = _overviewView;
            switch (page)
            {
                case NavPage.Overview: target = _overviewView; break;
                case NavPage.Issues: target = _issuesView; break;
                case NavPage.Optimise: target = _optimiseView; break;
                case NavPage.Performance: target = _performanceView; break;
                case NavPage.StartupApps: target = _startupView; break;
                case NavPage.BatteryHeating: target = _batteryView; break;
                case NavPage.GraphicsDisplay: target = _graphicsView; break;
                case NavPage.ChangesHistory: target = _historyView; break;
                case NavPage.Settings: target = _settingsView; break;
                case NavPage.Help: target = _helpView; break;
            }

            var fe = target as FrameworkElement;
            if (SystemParameters.ClientAreaAnimation && fe != null)
            {
                fe.Opacity = 0.90;
                _pageHost.Content = target;
                var anim = new DoubleAnimation(0.90, 1.0, TimeSpan.FromMilliseconds(110))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                fe.BeginAnimation(OpacityProperty, anim);
            }
            else
            {
                _pageHost.Content = target;
            }

            UpdateTimerPauseState();
        }

        private void UpdateTimerPauseState()
        {
            bool shouldRun = WindowState != WindowState.Minimized &&
                             (_activePage == NavPage.Overview || _activePage == NavPage.Performance);
            if (shouldRun && !_liveTimer.IsEnabled) _liveTimer.Start();
            else if (!shouldRun && _liveTimer.IsEnabled) _liveTimer.Stop();
        }

        private void WireEvents()
        {
            _overviewView.ScanRequested += async () => await RunScanAsync();
            _overviewView.NavigateRequested += Navigate;

            _issuesView.NavigateRequested += Navigate;
            _issuesView.RunGraphicsDiagnosticsRequested += async () =>
            {
                Navigate(NavPage.GraphicsDisplay);
                await RunGraphicsSymptomDiagnosticsAsync("Graphics pipeline check");
            };

            _optimiseView.ProfileOrScopeChanged += (prof, cond) =>
            {
                _optimiseView.BindPreview(_engine.LoadProposedChanges(prof, cond));
            };
            _optimiseView.ApplyRequested += async (prof, ids, cond) => await RunApplyOptimisationsAsync(prof, ids, cond, "None");
            _optimiseView.CancelRequested += () => { if (_opCts != null) _opCts.Cancel(); };

            _performanceView.ShowAllProcessesChanged += async showAll =>
            {
                _showAllProcesses = showAll;
                await SampleLiveAsync();
            };
            _performanceView.RunBenchmarkRequested += async () => await RunBenchmarkAsync();

            _startupView.RefreshRequested += () => RefreshStartupList();
            _startupView.StartupToggleRequested += (item, enable) =>
            {
                try
                {
                    if (!_engine.ToggleStartupRunEntry(item, enable))
                    {
                        ShowNotice("Could not change this startup entry without administrator access or it is protected.", null);
                    }
                }
                catch (Exception ex)
                {
                    Program.LogFatalOrUiError("StartupToggle", ex);
                    ShowNotice("Could not update this startup entry.", ex.Message);
                }
                RefreshStartupList();
            };

            _batteryView.ApplyPowerProfileRequested += prof =>
            {
                _optimiseView.SelectProfile(prof);
                _optimiseView.BindPreview(_engine.LoadProposedChanges(prof, false));
                Navigate(NavPage.Optimise);
            };

            _graphicsView.TroubleshootRequested += async symptom => await RunGraphicsSymptomDiagnosticsAsync(symptom);
            _graphicsView.FlickerToggleRequested += async mode => await RunApplyOptimisationsAsync("auto", null, false, mode);

            _historyView.RestoreBaselineRequested += () => PromptAndRunRestoreBaseline();
            _historyView.UndoSessionRequested += async sid => await RunRestoreScopeAsync("Session", sid, null, null);
            _historyView.UndoEntryRequested += async (sid, eid, ch) =>
            {
                if (ch.HasConflict)
                {
                    var res = MessageBox.Show(
                        "This setting was modified outside Windows Fluid (" + ch.ConflictDetail + ").\n\nStill restore the original backed-up value (" + ch.BeforeValue + ")?",
                        "Setting Modified Externally",
                        MessageBoxButton.YesNo, MessageBoxImage.Warning);
                    if (res != MessageBoxResult.Yes) return;
                }
                await RunRestoreScopeAsync("Entry", sid, null, eid);
            };
            _historyView.ExportReportRequested += () => ExportRedactedReport();

            _settingsView.ThemeChangedRequested += mode =>
            {
                _prefs.Theme = mode;
                ThemeManager.ApplyTheme(mode, this);
            };
            _settingsView.MonitoringIntervalChanged += ms =>
            {
                _prefs.MonitoringIntervalMs = ms;
                _liveTimer.Interval = TimeSpan.FromMilliseconds(ms);
            };
            _settingsView.StartWithWindowsChanged += enable => SetAppStartup(enable);
            _settingsView.ExportDiagnosticsRequested += () => ExportRedactedReport();
            _settingsView.RestoreBaselineRequested += () => PromptAndRunRestoreBaseline();
        }

        public void LoadInitialDataSync()
        {
            _deviceSummary = _engine.LoadLatestAuditSummary(out _graphicsSummary, out _batterySummary);
            _startupItems = _telemetry.ReadStartupApps();
            _processes = _telemetry.SampleProcesses(_showAllProcesses);
            var live = _telemetry.Sample(true);
            RefreshAllViews(live);
        }

        public async Task LoadInitialDataAsync()
        {
            try
            {
                await Task.Run(() =>
                {
                    _deviceSummary = _engine.LoadLatestAuditSummary(out _graphicsSummary, out _batterySummary);
                    _startupItems = _telemetry.ReadStartupApps();
                    _processes = _telemetry.SampleProcesses(_showAllProcesses);
                });
                if (_isDisposing) return;

                var live = await Task.Run(() => _telemetry.Sample(true));
                if (_isDisposing) return;
                RefreshAllViews(live);
            }
            catch (Exception ex)
            {
                Program.LogFatalOrUiError("LoadInitialData", ex);
                if (!_isDisposing)
                {
                    ShowNotice("Some diagnostics could not be loaded cleanly. Run 'Scan my laptop' to refresh.", ex.Message);
                }
            }
        }

        private void RefreshAllViews(LiveTelemetrySnapshot live)
        {
            string headline, explain;
            List<DiagnosticFinding> findings;
            List<string> suggestions;
            _analyzer.Analyze(_deviceSummary, live, _graphicsSummary, _batterySummary, _processes, _startupItems,
                out headline, out explain, out findings, out suggestions);

            bool hasAttention = findings.Any(f => f.Bucket == IssueBucket.NeedsAttention);
            _overviewView.BindAudit(_deviceSummary, headline, explain, hasAttention, suggestions);
            _overviewView.UpdateLiveTelemetry(live, _graphicsSummary);
            _issuesView.BindFindings(findings);

            string recProf = string.IsNullOrEmpty(_deviceSummary.RecommendedProfile) ? "balanced" : _deviceSummary.RecommendedProfile;
            _optimiseView.SelectProfile(recProf);
            _optimiseView.BindPreview(_engine.LoadProposedChanges(_optimiseView.SelectedProfileId(), false));

            _performanceView.UpdateLive(live, _graphicsSummary);
            _performanceView.UpdateProcesses(_processes);
            _performanceView.BindBenchmark(_engine.LoadBenchmarkComparison(_deviceSummary.PendingReboot));

            _startupView.BindStartupApps(_startupItems);
            _batteryView.BindBattery(_batterySummary);
            _graphicsView.BindGraphics(_graphicsSummary);
            _historyView.BindSessions(_engine.LoadHistorySessions());
        }

        private async Task SampleLiveAsync()
        {
            if (_isSamplingLive || _isDisposing) return;
            _isSamplingLive = true;
            try
            {
                var snap = await Task.Run(() => _telemetry.Sample(true));
                if (_isDisposing) return;
                List<ProcessItem> procs = null;
                if (_activePage == NavPage.Performance)
                {
                    procs = await Task.Run(() => _telemetry.SampleProcesses(_showAllProcesses));
                }
                if (_isDisposing) return;

                _overviewView.UpdateLiveTelemetry(snap, _graphicsSummary);
                if (_activePage == NavPage.Performance)
                {
                    _performanceView.UpdateLive(snap, _graphicsSummary);
                    if (procs != null)
                    {
                        _processes = procs;
                        _performanceView.UpdateProcesses(procs);
                    }
                }
            }
            catch (Exception ex)
            {
                Program.LogFatalOrUiError("SampleLive", ex);
            }
            finally { _isSamplingLive = false; }
        }

        public void ReportRecoverableError(string simpleMessage, string technicalDetails)
        {
            ShowNotice(simpleMessage, technicalDetails);
        }

        private async Task RunScanAsync()
        {
            if (!_engine.IsEngineAvailable())
            {
                ShowNotice("Could not find Audit.ps1 in " + _engine.EngineRoot, null);
                return;
            }
            _overviewView.SetScanning(true);
            try
            {
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(90)))
                {
                    await _engine.RunReadOnlyScriptAsync("Audit.ps1", new[] { "-Quiet" }, cts.Token);
                }
                await LoadInitialDataAsync();
                ShowNotice("Laptop scan completed cleanly.", null);
            }
            catch (Exception ex)
            {
                ShowNotice("We couldn't complete the full laptop scan.", ex.Message);
            }
            finally { _overviewView.SetScanning(false); }
        }

        private async Task RunBenchmarkAsync()
        {
            _performanceView.SetBenchmarking(true);
            try
            {
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(120)))
                {
                    await _engine.RunReadOnlyScriptAsync("Benchmark.ps1", new[] { "-CounterSamples", "3", "-LaunchIterations", "3", "-Label", "ui_run" }, cts.Token);
                }
                _performanceView.BindBenchmark(_engine.LoadBenchmarkComparison(_deviceSummary.PendingReboot));
                ShowNotice("Benchmark measurements updated.", null);
            }
            catch (Exception ex)
            {
                ShowNotice("Benchmark could not complete.", ex.Message);
            }
            finally { _performanceView.SetBenchmarking(false); }
        }

        private async Task RunGraphicsSymptomDiagnosticsAsync(string symptom)
        {
            try
            {
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(90)))
                {
                    await _engine.RunReadOnlyScriptAsync("Diagnostics.ps1", new[] { "-Quiet" }, cts.Token);
                }
                await LoadInitialDataAsync();
                string msg = string.Format(
                    "Checked for: {0}\n\nDetected: {1}\nRefresh rate: {2} Hz (available: {3})\nHAGS: {4} | MPO: {5}\n\n{6}",
                    symptom,
                    _graphicsSummary.HybridStatus,
                    _graphicsSummary.CurrentRefreshHz,
                    _graphicsSummary.SupportedRefreshRates.Count > 0 ? string.Join(", ", _graphicsSummary.SupportedRefreshRates) + " Hz" : "Standard",
                    _graphicsSummary.HagsStatus,
                    _graphicsSummary.MpoStatus,
                    _graphicsSummary.Recommendations.Count > 0 ? string.Join("\n", _graphicsSummary.Recommendations) : "No rendering errors detected in the last 24 hours. Only test disabling MPO below if you can reproduce flickering.");
                _graphicsView.ShowTroubleshootingResult("Diagnostics complete — " + symptom, msg);
            }
            catch (Exception ex)
            {
                ShowNotice("Graphics diagnostics could not complete.", ex.Message);
            }
        }

        private async Task RunApplyOptimisationsAsync(string profileId, string[] selectedIds, bool includeConditional, string flickerMode)
        {
            if (_isOptimising)
            {
                ShowNotice("An optimisation session is already running.", null);
                return;
            }
            _isOptimising = true;
            _opCts = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            _optimiseView.BeginExecution();
            try
            {
                await _engine.RunOptimizeAsync(profileId, selectedIds, includeConditional, flickerMode,
                    (step, status, detail) => Dispatcher.BeginInvoke(new Action(() => _optimiseView.UpdateStep(step, status, detail))),
                    _opCts.Token);

                _optimiseView.FinishExecution(true, "Optimisation completed and verified. You can review or undo any change in Changes & History.");
                await LoadInitialDataAsync();
            }
            catch (OperationCanceledException cex)
            {
                string msg = string.IsNullOrEmpty(cex.Message) ? "Optimisation was cancelled. Any completed backups remain intact in Changes & History." : cex.Message;
                _optimiseView.FinishExecution(false, msg);
                ShowNotice(msg, null);
            }
            catch (Exception ex)
            {
                _optimiseView.FinishExecution(false, "Optimisation did not complete. Your laptop was left in a safe state.");
                ShowNotice("Optimisation could not complete. System Restore Point and backups remain protected.", ex.Message);
            }
            finally
            {
                _isOptimising = false;
                if (_opCts != null) { _opCts.Dispose(); _opCts = null; }
            }
        }

        private async void PromptAndRunRestoreBaseline()
        {
            var sessions = _engine.LoadHistorySessions();
            if (sessions.Count == 0)
            {
                ShowNotice("No optimisation backups exist yet, so your laptop is already on its original settings.", null);
                return;
            }
            var ans = MessageBox.Show(
                "Restore all settings changed by Windows Fluid back to your exact original configuration?",
                "Restore Original Settings", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (ans == MessageBoxResult.Yes)
            {
                await RunRestoreScopeAsync("Baseline", null, null, null);
            }
        }

        private async Task RunRestoreScopeAsync(string scope, string sessionId, string category, string entryId)
        {
            try
            {
                using (var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2)))
                {
                    await _engine.RunRestoreAsync(scope, sessionId, category, entryId, cts.Token);
                }
                await LoadInitialDataAsync();
                ShowNotice("Original settings restored and verified.", null);
            }
            catch (Exception ex)
            {
                ShowNotice("Could not complete rollback.", ex.Message);
            }
        }

        private void RefreshStartupList()
        {
            _startupItems = _telemetry.ReadStartupApps();
            _startupView.BindStartupApps(_startupItems);
        }

        private void ExportRedactedReport()
        {
            try
            {
                string path = _engine.ExportRedactedDiagnosticsReport();
                ShowNotice("Redacted local report saved to: " + path, null);
            }
            catch (Exception ex)
            {
                ShowNotice("Could not export diagnostic report.", ex.Message);
            }
        }

        private void SetAppStartup(bool enable)
        {
            try
            {
                string exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (key == null) return;
                    if (enable) key.SetValue("WindowsFluid", "\"" + exe + "\"", RegistryValueKind.String);
                    else key.DeleteValue("WindowsFluid", false);
                }
                _prefs.StartWithWindows = enable;
            }
            catch (Exception ex)
            {
                ShowNotice("Could not update startup preference.", ex.Message);
            }
        }

        private void ShowNotice(string simpleMessage, string technicalError)
        {
            _toastTitle.Text = simpleMessage;
            _toastTechHost.Children.Clear();
            if (!string.IsNullOrWhiteSpace(technicalError))
            {
                _toastTechHost.Children.Add(UiKit.BuildCollapsibleTechnical("View technical error details", technicalError));
            }
            _toastBanner.Visibility = Visibility.Visible;
        }

        private void OnSystemPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (_prefs.Theme == ThemeMode.FollowWindows)
            {
                Dispatcher.BeginInvoke(new Action(() => ThemeManager.ApplyTheme(ThemeMode.FollowWindows, this)));
            }
        }

        private void OnWindowClosing(object sender, CancelEventArgs e)
        {
            if (_isOptimising)
            {
                var res = MessageBox.Show(
                    "An optimisation transaction is currently running. Closing now could interrupt verification.\n\nWait for it to finish (No) or cancel and close (Yes)?",
                    "Optimisation Running", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (res != MessageBoxResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
                if (_opCts != null) _opCts.Cancel();
            }
        }
    }
}
