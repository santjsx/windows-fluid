using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using WindowsFluid.Controls;
using WindowsFluid.Models;

namespace WindowsFluid.Views
{
    public sealed class StartupView : UserControl
    {
        private readonly StackPanel _groupsPanel;
        public event Action<StartupAppItem, bool> StartupToggleRequested;
        public event Action RefreshRequested;

        public StartupView()
        {
            var root = new StackPanel { MaxWidth = 920 };
            Content = UiKit.PageScrollViewer(root);

            var top = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var title = UiKit.PageTitle("Startup & Applications");
            title.Margin = new Thickness(0);
            Grid.SetColumn(title, 0);
            var refreshBtn = UiKit.SecondaryButton("Refresh list", (s, e) => { if (RefreshRequested != null) RefreshRequested(); });
            Grid.SetColumn(refreshBtn, 1);
            top.Children.Add(title);
            top.Children.Add(refreshBtn);
            root.Children.Add(top);

            root.Children.Add(UiKit.SecondaryText("Turning off startup only stops an app from opening automatically when you sign in. Your apps stay installed and can be opened normally anytime."));
            _groupsPanel = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            root.Children.Add(_groupsPanel);
        }

        public void BindStartupApps(List<StartupAppItem> items)
        {
            _groupsPanel.Children.Clear();
            if (items == null || items.Count == 0)
            {
                _groupsPanel.Children.Add(UiKit.BodyText("No user or system startup items detected.", "TextSecondary"));
                return;
            }

            var order = new[] { "Consider turning off", "Optional startup apps", "Unknown — review manually", "Recommended to keep" };
            foreach (var grp in order)
            {
                var sub = items.Where(x => x.Group == grp).ToList();
                if (sub.Count == 0) continue;

                _groupsPanel.Children.Add(UiKit.SectionTitle(grp + " (" + sub.Count + ")", new Thickness(0, 12, 0, 8)));
                var stack = new StackPanel();
                for (int i = 0; i < sub.Count; i++)
                {
                    if (i > 0) stack.Children.Add(UiKit.Divider(new Thickness(0, 10, 0, 10)));
                    stack.Children.Add(BuildRow(sub[i]));
                }
                _groupsPanel.Children.Add(UiKit.SurfaceSection(stack));
            }
        }

        private UIElement BuildRow(StartupAppItem item)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel();
            var title = UiKit.BodyText(item.Name);
            title.FontWeight = FontWeights.SemiBold;
            left.Children.Add(title);
            left.Children.Add(UiKit.SecondaryText(string.Format("Publisher/Source: {0}  |  Startup impact: {1}", item.Publisher, item.ImpactEstimate)));
            left.Children.Add(UiKit.BodyText(item.WhyItStarts + " " + item.DisableNote, "TextSecondary", 13));
            left.Children.Add(UiKit.BuildCollapsibleTechnical("View technical details", item.Location + "\n" + item.Command));
            Grid.SetColumn(left, 0);
            grid.Children.Add(left);

            var right = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var toggle = new CheckBox
            {
                Content = "Start with Windows",
                IsChecked = item.IsEnabled,
                IsEnabled = item.CanToggle,
                FontSize = 13,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            toggle.SetResourceReference(Control.ForegroundProperty, item.CanToggle ? "TextPrimary" : "TextMuted");
            toggle.Checked += (s, e) => { if (StartupToggleRequested != null) StartupToggleRequested(item, true); };
            toggle.Unchecked += (s, e) => { if (StartupToggleRequested != null) StartupToggleRequested(item, false); };
            right.Children.Add(toggle);

            var openLoc = UiKit.SubtleLinkButton("Open app location", (s, e) => OpenAppLocation(item.Command));
            openLoc.HorizontalAlignment = HorizontalAlignment.Right;
            openLoc.Margin = new Thickness(0, 6, 0, 0);
            right.Children.Add(openLoc);

            Grid.SetColumn(right, 1);
            grid.Children.Add(right);
            return grid;
        }

        private static void OpenAppLocation(string command)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(command)) return;
                string exe = command.Trim();
                if (exe.StartsWith("\""))
                {
                    int end = exe.IndexOf('"', 1);
                    if (end > 1) exe = exe.Substring(1, end - 1);
                }
                else
                {
                    int sp = exe.IndexOf(' ');
                    if (sp > 0 && !File.Exists(exe)) exe = exe.Substring(0, sp);
                }
                exe = Environment.ExpandEnvironmentVariables(exe);
                if (File.Exists(exe))
                    Process.Start("explorer.exe", "/select,\"" + exe + "\"");
            }
            catch { }
        }
    }
}
