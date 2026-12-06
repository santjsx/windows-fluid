using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using WindowsFluid.Controls;
using WindowsFluid.Models;

namespace WindowsFluid.Views
{
    public sealed class SettingsView : UserControl
    {
        private readonly ComboBox _themeBox;
        private readonly ComboBox _intervalBox;
        private readonly CheckBox _startupCheck;
        private readonly TextBlock _reportsPathText;

        public event Action<ThemeMode> ThemeChangedRequested;
        public event Action<int> MonitoringIntervalChanged;
        public event Action<bool> StartWithWindowsChanged;
        public event Action ExportDiagnosticsRequested;
        public event Action RestoreBaselineRequested;

        public SettingsView(AppPreferences prefs, string reportsDir)
        {
            var root = new StackPanel { MaxWidth = 860 };
            Content = UiKit.PageScrollViewer(root);

            root.Children.Add(UiKit.PageTitle("Settings"));

            // Appearance & Language
            var appStack = new StackPanel();
            _themeBox = new ComboBox { Width = 220, FontSize = 13, Padding = new Thickness(8, 5, 8, 5) };
            _themeBox.Items.Add(new ComboBoxItem { Tag = ThemeMode.FollowWindows, Content = "Follow Windows theme" });
            _themeBox.Items.Add(new ComboBoxItem { Tag = ThemeMode.Dark, Content = "Dark" });
            _themeBox.Items.Add(new ComboBoxItem { Tag = ThemeMode.Light, Content = "Light" });
            _themeBox.SelectedIndex = prefs.Theme == ThemeMode.Dark ? 1 : (prefs.Theme == ThemeMode.Light ? 2 : 0);
            _themeBox.SelectionChanged += (s, e) =>
            {
                var item = _themeBox.SelectedItem as ComboBoxItem;
                if (item != null && ThemeChangedRequested != null) ThemeChangedRequested((ThemeMode)item.Tag);
            };
            appStack.Children.Add(SettingRow("Appearance", "Match Windows 11 Light or Dark mode automatically.", _themeBox));
            appStack.Children.Add(UiKit.Divider());

            var langTb = UiKit.BodyText("English (India)", "TextSecondary");
            appStack.Children.Add(SettingRow("Language", "Plain everyday Indian/British English terminology.", langTb));
            root.Children.Add(UiKit.SurfaceSection(appStack));

            // Performance & Startup
            var perfStack = new StackPanel();
            _intervalBox = new ComboBox { Width = 220, FontSize = 13, Padding = new Thickness(8, 5, 8, 5) };
            _intervalBox.Items.Add(new ComboBoxItem { Tag = 2000, Content = "Normal (every 2 seconds)" });
            _intervalBox.Items.Add(new ComboBoxItem { Tag = 4000, Content = "Low overhead (every 4 seconds)" });
            _intervalBox.SelectedIndex = prefs.MonitoringIntervalMs >= 4000 ? 1 : 0;
            _intervalBox.SelectionChanged += (s, e) =>
            {
                var item = _intervalBox.SelectedItem as ComboBoxItem;
                if (item != null && MonitoringIntervalChanged != null) MonitoringIntervalChanged((int)item.Tag);
            };
            perfStack.Children.Add(SettingRow("Live monitoring frequency", "Live monitoring pauses automatically when minimised or when Overview/Performance are not visible.", _intervalBox));
            perfStack.Children.Add(UiKit.Divider());

            _startupCheck = new CheckBox { Content = "Open with Windows", IsChecked = prefs.StartWithWindows, FontSize = 13 };
            _startupCheck.SetResourceReference(Control.ForegroundProperty, "TextPrimary");
            _startupCheck.Checked += (s, e) => { if (StartWithWindowsChanged != null) StartWithWindowsChanged(true); };
            _startupCheck.Unchecked += (s, e) => { if (StartWithWindowsChanged != null) StartWithWindowsChanged(false); };
            perfStack.Children.Add(SettingRow("Startup behaviour", "Off by default. Windows Fluid does not run background agents unless you turn this on.", _startupCheck));
            root.Children.Add(UiKit.SurfaceSection(perfStack));

            // Reports, Backups & Privacy
            var dataStack = new StackPanel();
            _reportsPathText = UiKit.SecondaryText(reportsDir);
            var openRepBtn = UiKit.SecondaryButton("Open reports folder", (s, e) =>
            {
                if (System.IO.Directory.Exists(reportsDir)) Process.Start("explorer.exe", reportsDir);
            });
            dataStack.Children.Add(SettingRow("Local report storage", reportsDir, openRepBtn));
            dataStack.Children.Add(UiKit.Divider());

            var exportBtn = UiKit.SecondaryButton("Export redacted report", (s, e) => { if (ExportDiagnosticsRequested != null) ExportDiagnosticsRequested(); });
            dataStack.Children.Add(SettingRow("Export diagnostics", "Saves a local report with your username and device name redacted. Nothing is uploaded.", exportBtn));
            dataStack.Children.Add(UiKit.Divider());

            var restoreBtn = UiKit.SecondaryButton("Restore original settings", (s, e) => { if (RestoreBaselineRequested != null) RestoreBaselineRequested(); });
            dataStack.Children.Add(SettingRow("Backup & rollback", "Reverts all Windows Fluid changes to your exact original backup.", restoreBtn));
            root.Children.Add(UiKit.SurfaceSection(dataStack));

            // About
            var aboutStack = new StackPanel();
            var ver = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            string verLabel = ver != null ? string.Format("Windows Fluid v{0}.{1}.{2}", ver.Major, ver.Minor, ver.Build) : "Windows Fluid";
            var abTitle = UiKit.BodyText(verLabel); abTitle.FontWeight = FontWeights.SemiBold;
            aboutStack.Children.Add(abTitle);
            aboutStack.Children.Add(UiKit.SecondaryText("Independent open-source Windows 11 laptop diagnostics and optimisation utility. All diagnostics stay locally on your laptop."));
            root.Children.Add(UiKit.SurfaceSection(aboutStack));
        }

        private static UIElement SettingRow(string title, string subtitle, UIElement control)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
            var t = UiKit.BodyText(title); t.FontWeight = FontWeights.Medium;
            left.Children.Add(t);
            left.Children.Add(UiKit.SecondaryText(subtitle));
            Grid.SetColumn(left, 0);
            grid.Children.Add(left);

            var right = new ContentPresenter { Content = control, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(right, 1);
            grid.Children.Add(right);
            return grid;
        }
    }

    public sealed class HelpView : UserControl
    {
        public HelpView()
        {
            var root = new StackPanel { MaxWidth = 860 };
            Content = UiKit.PageScrollViewer(root);

            root.Children.Add(UiKit.PageTitle("Help & Plain-Language Guide"));
            var stack = new StackPanel();
            AddFaq(stack, "Is Windows Fluid safe to use?", "Yes. Before making any persistent change, Windows Fluid creates a System Restore Point and saves an exact backup of every original registry value, service setting, and power plan. You can undo any single change or restore everything in Changes & History.");
            stack.Children.Add(UiKit.Divider());
            AddFaq(stack, "Will turning off a startup app uninstall it?", "No. Turning off startup only stops an app from opening automatically when you switch on your laptop. You can still open it anytime from the Start menu.");
            stack.Children.Add(UiKit.Divider());
            AddFaq(stack, "Why does Windows still show cached memory in use?", "Windows uses spare RAM to cache apps you open often so they launch faster. Cached memory is immediately freed whenever another app needs it, so Windows Fluid never runs RAM cleaners.");
            stack.Children.Add(UiKit.Divider());
            AddFaq(stack, "What should I do if a change makes something feel worse?", "Go to Performance -> Before and after optimisation to check measurements, then open Changes & History to undo that specific change or restore your original configuration.");
            root.Children.Add(UiKit.SurfaceSection(stack));
        }

        private static void AddFaq(StackPanel parent, string q, string a)
        {
            var qt = UiKit.BodyText(q); qt.FontWeight = FontWeights.SemiBold;
            parent.Children.Add(qt);
            var at = UiKit.BodyText(a, "TextSecondary", 13.5);
            at.Margin = new Thickness(0, 4, 0, 2);
            parent.Children.Add(at);
        }
    }
}
