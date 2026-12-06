using System;
using System.Windows;
using System.Windows.Controls;
using WindowsFluid.Controls;
using WindowsFluid.Models;

namespace WindowsFluid.Views
{
    public sealed class BatteryView : UserControl
    {
        private readonly TextBlock _headlineText, _detailText;
        private readonly Grid _statsGrid;
        public event Action<string> ApplyPowerProfileRequested;

        public BatteryView()
        {
            var root = new StackPanel { MaxWidth = 920 };
            Content = UiKit.PageScrollViewer(root);

            root.Children.Add(UiKit.PageTitle("Battery & Heating"));

            var statusStack = new StackPanel();
            _headlineText = UiKit.SectionTitle("Checking power and battery health...", new Thickness(0));
            _detailText = UiKit.BodyText("", "TextSecondary");
            _detailText.Margin = new Thickness(0, 4, 0, 0);
            statusStack.Children.Add(_headlineText);
            statusStack.Children.Add(_detailText);
            root.Children.Add(UiKit.SurfaceSection(statusStack));

            root.Children.Add(UiKit.SectionTitle("Battery & thermal details", new Thickness(0, 8, 0, 8)));
            _statsGrid = new Grid();
            _statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            root.Children.Add(UiKit.SurfaceSection(_statsGrid));

            root.Children.Add(UiKit.SectionTitle("Power profiles", new Thickness(0, 8, 0, 8)));
            var profilesStack = new StackPanel();
            profilesStack.Children.Add(BuildProfileRow("Everyday Use", "Best for browsing, studying, office work, and normal use. Scales CPU smoothly and lowers idle heat.", "balanced"));
            profilesStack.Children.Add(UiKit.Divider());
            profilesStack.Children.Add(BuildProfileRow("Faster Performance", "Best when charging, coding, or running heavy tools. Keeps faster ramp-up on AC power; may use more power.", "responsiveness"));
            profilesStack.Children.Add(UiKit.Divider());
            profilesStack.Children.Add(BuildProfileRow("Longer Battery Life", "Best when travelling away from a charger. Caps boost power on battery and reduces transparency overhead.", "battery"));
            profilesStack.Children.Add(UiKit.Divider());
            profilesStack.Children.Add(BuildProfileRow("Lightweight Mode", "Best for older laptops with 4–8 GB RAM or slower drives. Keeps UI responsive while cutting shader overhead.", "low-spec"));
            root.Children.Add(UiKit.SurfaceSection(profilesStack));
        }

        private UIElement BuildProfileRow(string title, string desc, string profileId)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
            var t = UiKit.BodyText(title);
            t.FontWeight = FontWeights.SemiBold;
            left.Children.Add(t);
            left.Children.Add(UiKit.SecondaryText(desc));
            Grid.SetColumn(left, 0);
            grid.Children.Add(left);

            var btn = UiKit.SecondaryButton("Review & Apply", (s, e) => { if (ApplyPowerProfileRequested != null) ApplyPowerProfileRequested(profileId); });
            btn.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(btn, 1);
            grid.Children.Add(btn);
            return grid;
        }

        public void BindBattery(BatteryHeatingSummary bat)
        {
            if (bat == null) return;
            _headlineText.Text = string.IsNullOrEmpty(bat.PowerFindingHeadline) ? "Battery & Power" : bat.PowerFindingHeadline;
            _detailText.Text = string.IsNullOrEmpty(bat.HealthExplanation) ? bat.PowerFindingDetail : (bat.HealthExplanation + " " + bat.PowerFindingDetail);

            _statsGrid.Children.Clear();
            _statsGrid.RowDefinitions.Clear();
            var pairs = bat.HasBattery
                ? new[]
                {
                    new[] { "Battery percentage", bat.ChargePercent + "% (" + bat.ChargingStatus + ")" },
                    new[] { "Battery health", string.IsNullOrEmpty(bat.HealthPercentText) ? "Not measured yet" : bat.HealthPercentText },
                    new[] { "Design capacity", string.IsNullOrEmpty(bat.DesignCapacityText) ? "Not available" : bat.DesignCapacityText },
                    new[] { "Current full charge capacity", string.IsNullOrEmpty(bat.FullChargeCapacityText) ? "Not available" : bat.FullChargeCapacityText },
                    new[] { "Battery wear", string.IsNullOrEmpty(bat.WearText) ? "Not available" : bat.WearText },
                    new[] { "Active power mode", bat.ActivePowerMode ?? "Balanced" },
                    new[] { "Temperature sensors", bat.TemperatureText ?? "Not reliably exposed" },
                    new[] { "Power draw", bat.PowerDrawText ?? "Not measured directly" }
                }
                : new[]
                {
                    new[] { "Power source", "AC Power (no internal battery detected)" },
                    new[] { "Active power mode", bat.ActivePowerMode ?? "Balanced" },
                    new[] { "Temperature sensors", bat.TemperatureText ?? "Not reliably exposed" }
                };

            for (int i = 0; i < pairs.Length; i++)
            {
                int r = i / 2, c = i % 2;
                if (c == 0) _statsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var cell = new StackPanel { Margin = new Thickness(c == 1 ? 16 : 0, 4, 0, 8) };
                cell.Children.Add(UiKit.SecondaryText(pairs[i][0]));
                cell.Children.Add(UiKit.BodyText(pairs[i][1]));
                Grid.SetRow(cell, r);
                Grid.SetColumn(cell, c);
                _statsGrid.Children.Add(cell);
            }
        }
    }
}
