using System;
using System.Windows;
using System.Windows.Controls;
using WindowsFluid.Controls;
using WindowsFluid.Models;

namespace WindowsFluid.Views
{
    public sealed class GraphicsView : UserControl
    {
        private readonly Grid _detailsGrid;
        private readonly StackPanel _diagResultPanel;
        private readonly TextBlock _diagTitle, _diagBody;

        public event Action<string> TroubleshootRequested;
        public event Action<string> FlickerToggleRequested;

        public GraphicsView()
        {
            var root = new StackPanel { MaxWidth = 920 };
            Content = UiKit.PageScrollViewer(root);

            root.Children.Add(UiKit.PageTitle("Graphics & Display"));
            root.Children.Add(UiKit.SecondaryText("Display refresh rate and graphics pipeline details, explained in plain language."));

            _detailsGrid = new Grid();
            _detailsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _detailsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            root.Children.Add(UiKit.SurfaceSection(_detailsGrid, null, new Thickness(0, 12, 0, 16)));

            // Plain-English settings notes
            var explainStack = new StackPanel();
            var h1 = UiKit.BodyText("Display refresh rate"); h1.FontWeight = FontWeights.SemiBold;
            explainStack.Children.Add(h1);
            explainStack.Children.Add(UiKit.SecondaryText("A higher refresh rate (such as 144 Hz) can make scrolling and window movement look smoother. Lowering to 60 Hz when travelling can save battery."));
            explainStack.Children.Add(UiKit.Divider());
            var h2 = UiKit.BodyText("Graphics scheduling (HAGS)"); h2.FontWeight = FontWeights.SemiBold;
            explainStack.Children.Add(h2);
            explainStack.Children.Add(UiKit.SecondaryText("This setting changes how Windows manages graphics tasks. It can help some laptops, but the result depends on your hardware and drivers."));
            root.Children.Add(UiKit.SurfaceSection(explainStack));

            // Symptom-driven Troubleshooting
            root.Children.Add(UiKit.SectionTitle("Troubleshoot a symptom", new Thickness(0, 8, 0, 8)));
            var symGrid = new Grid();
            symGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            symGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var symptoms = new[]
            {
                "Windows animations feel slow",
                "Screen flickers sometimes",
                "Scrolling is not smooth",
                "Laptop lags while switching apps",
                "Laptop heats up during normal use",
                "External monitor feels laggy"
            };
            for (int i = 0; i < symptoms.Length; i++)
            {
                int r = i / 2, c = i % 2;
                if (c == 0) symGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                string label = symptoms[i];
                var btn = UiKit.SecondaryButton(label, (s, e) => { if (TroubleshootRequested != null) TroubleshootRequested(label); });
                btn.HorizontalAlignment = HorizontalAlignment.Stretch;
                btn.Margin = new Thickness(c == 1 ? 6 : 0, 4, c == 0 ? 6 : 0, 4);
                Grid.SetRow(btn, r);
                Grid.SetColumn(btn, c);
                symGrid.Children.Add(btn);
            }
            root.Children.Add(UiKit.SurfaceSection(symGrid));

            // Diagnostic Output Box
            _diagResultPanel = new StackPanel { Visibility = Visibility.Collapsed };
            var diagInner = new StackPanel();
            _diagTitle = UiKit.BodyText("", "TextPrimary", 15);
            _diagTitle.FontWeight = FontWeights.SemiBold;
            _diagBody = UiKit.BodyText("", "TextSecondary");
            _diagBody.Margin = new Thickness(0, 6, 0, 8);
            var mpoBtns = new StackPanel { Orientation = Orientation.Horizontal };
            mpoBtns.Children.Add(UiKit.SecondaryButton("Test disabling MPO (flicker fix)", (s, e) => { if (FlickerToggleRequested != null) FlickerToggleRequested("DisableMPO"); }));
            var restoreMpoBtn = UiKit.SecondaryButton("Restore default MPO", (s, e) => { if (FlickerToggleRequested != null) FlickerToggleRequested("RestoreMPO"); });
            restoreMpoBtn.Margin = new Thickness(8, 0, 0, 0);
            mpoBtns.Children.Add(restoreMpoBtn);
            diagInner.Children.Add(_diagTitle);
            diagInner.Children.Add(_diagBody);
            diagInner.Children.Add(mpoBtns);
            _diagResultPanel.Children.Add(UiKit.SurfaceSection(diagInner));
            root.Children.Add(_diagResultPanel);
        }

        public void BindGraphics(GraphicsDisplaySummary g)
        {
            if (g == null) return;
            _detailsGrid.Children.Clear();
            _detailsGrid.RowDefinitions.Clear();
            string rates = g.SupportedRefreshRates.Count > 0 ? string.Join(" Hz, ", g.SupportedRefreshRates) + " Hz" : "Not detected";
            var pairs = new[]
            {
                new[] { "Integrated / Primary GPU", string.IsNullOrEmpty(g.PrimaryGpu) ? "Run a scan to detect" : g.PrimaryGpu },
                new[] { "Dedicated GPU", string.IsNullOrEmpty(g.DiscreteGpu) ? "None detected" : g.DiscreteGpu },
                new[] { "Graphics mode", g.HybridStatus ?? "Standard" },
                new[] { "Current display", string.Format("{0} @ {1} Hz", string.IsNullOrEmpty(g.CurrentResolution) ? "Auto" : g.CurrentResolution, g.CurrentRefreshHz) },
                new[] { "Available refresh rates", rates },
                new[] { "External displays", g.ExternalDisplayCount > 0 ? g.ExternalDisplayCount + " connected" : "None connected" },
                new[] { "Graphics scheduling (HAGS)", g.HagsStatus ?? "Default" },
                new[] { "Multi-Plane Overlay (MPO) & DWM", (g.MpoStatus ?? "Default") + " · DWM " + (g.DwmMemory ?? "—") }
            };

            for (int i = 0; i < pairs.Length; i++)
            {
                int r = i / 2, c = i % 2;
                if (c == 0) _detailsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var cell = new StackPanel { Margin = new Thickness(c == 1 ? 16 : 0, 4, 0, 8) };
                cell.Children.Add(UiKit.SecondaryText(pairs[i][0]));
                cell.Children.Add(UiKit.BodyText(pairs[i][1]));
                Grid.SetRow(cell, r);
                Grid.SetColumn(cell, c);
                _detailsGrid.Children.Add(cell);
            }
        }

        public void ShowTroubleshootingResult(string title, string body)
        {
            _diagTitle.Text = title;
            _diagBody.Text = body;
            _diagResultPanel.Visibility = Visibility.Visible;
        }
    }
}
