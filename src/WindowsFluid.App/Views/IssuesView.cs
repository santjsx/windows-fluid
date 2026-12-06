using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using WindowsFluid.Controls;
using WindowsFluid.Models;

namespace WindowsFluid.Views
{
    public sealed class IssuesView : UserControl
    {
        private readonly StackPanel _contentStack;
        public event Action<NavPage> NavigateRequested;
        public event Action RunGraphicsDiagnosticsRequested;

        public IssuesView()
        {
            var root = new StackPanel { MaxWidth = 920 };
            Content = UiKit.PageScrollViewer(root);

            root.Children.Add(UiKit.PageTitle("Issues & Findings"));
            root.Children.Add(UiKit.SecondaryText("Every finding explains what is happening, why it matters, real evidence found on your laptop, and whether a change is safe and reversible."));

            _contentStack = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
            root.Children.Add(_contentStack);
        }

        public void BindFindings(List<DiagnosticFinding> findings)
        {
            _contentStack.Children.Clear();
            if (findings == null || findings.Count == 0)
            {
                _contentStack.Children.Add(UiKit.BodyText("Run a scan from Overview to check for issues.", "TextSecondary"));
                return;
            }

            RenderBucket("Needs attention", findings.Where(f => f.Bucket == IssueBucket.NeedsAttention).ToList(), "StatusWarning");
            RenderBucket("Can be improved", findings.Where(f => f.Bucket == IssueBucket.CanBeImproved).ToList(), "AccentPrimary");
            RenderBucket("Everything looks fine", findings.Where(f => f.Bucket == IssueBucket.EverythingFine).ToList(), "StatusHealthy");
            RenderBucket("Could not be checked", findings.Where(f => f.Bucket == IssueBucket.CouldNotCheck).ToList(), "TextMuted");
        }

        private void RenderBucket(string heading, List<DiagnosticFinding> items, string dotKey)
        {
            if (items.Count == 0) return;
            _contentStack.Children.Add(UiKit.SectionTitle(heading + " (" + items.Count + ")", new Thickness(0, 12, 0, 8)));

            var stack = new StackPanel();
            for (int i = 0; i < items.Count; i++)
            {
                if (i > 0) stack.Children.Add(UiKit.Divider(new Thickness(0, 12, 0, 12)));
                stack.Children.Add(BuildFindingRow(items[i], dotKey));
            }
            _contentStack.Children.Add(UiKit.SurfaceSection(stack));
        }

        private UIElement BuildFindingRow(DiagnosticFinding f, string dotKey)
        {
            var box = new StackPanel();
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var left = new StackPanel { Orientation = Orientation.Horizontal };
            left.Children.Add(UiKit.StatusDot(dotKey));
            var title = UiKit.BodyText(f.Title, "TextPrimary", 15);
            title.FontWeight = FontWeights.SemiBold;
            left.Children.Add(title);
            DockPanel.SetDock(left, Dock.Left);
            head.Children.Add(left);

            string sevText = SeverityText(f.Severity) + (f.IsSuspected ? " · Suspected" : " · Confirmed");
            var right = UiKit.SecondaryText(sevText);
            right.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(right, Dock.Right);
            head.Children.Add(right);
            head.LastChildFill = false;
            box.Children.Add(head);

            box.Children.Add(UiKit.BodyText(f.WhatIsHappening));
            box.Children.Add(UiKit.SecondaryText("Why it matters: " + f.WhyItMatters));
            box.Children.Add(UiKit.SecondaryText("Possible cause: " + f.PossibleCause));

            if (f.Evidence != null && f.Evidence.Count > 0)
            {
                box.Children.Add(UiKit.SecondaryText("Evidence found: " + string.Join("; ", f.Evidence)));
            }

            var actionMeta = new TextBlock
            {
                Text = string.Format("Suggested action: {0}\nSafety: {1}  |  Restart: {2}  |  Undo available: {3}",
                    f.WhatCanBeDone, f.SafetyLabel, f.RestartRequired, f.UndoAvailable),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0),
                LineHeight = 18
            };
            actionMeta.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            box.Children.Add(actionMeta);

            if (!string.IsNullOrEmpty(f.PrimaryActionLabel) || f.Category == "Graphics & Display")
            {
                var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
                if (!string.IsNullOrEmpty(f.PrimaryActionLabel) && f.PrimaryActionTarget.HasValue)
                {
                    var nav = f.PrimaryActionTarget.Value;
                    btns.Children.Add(UiKit.SecondaryButton(f.PrimaryActionLabel, (s, e) => { if (NavigateRequested != null) NavigateRequested(nav); }));
                }
                if (f.Category == "Graphics & Display")
                {
                    var diagBtn = UiKit.SecondaryButton("Run graphics diagnostics", (s, e) => { if (RunGraphicsDiagnosticsRequested != null) RunGraphicsDiagnosticsRequested(); });
                    diagBtn.Margin = new Thickness(btns.Children.Count > 0 ? 8 : 0, 0, 0, 0);
                    btns.Children.Add(diagBtn);
                }
                box.Children.Add(btns);
            }

            if (!string.IsNullOrEmpty(f.TechnicalDetails))
            {
                box.Children.Add(UiKit.BuildCollapsibleTechnical("View technical details", f.TechnicalDetails));
            }
            return box;
        }

        private static string SeverityText(SeverityLevel s)
        {
            switch (s)
            {
                case SeverityLevel.HighImpact: return "High impact";
                case SeverityLevel.MediumImpact: return "Medium impact";
                case SeverityLevel.LowImpact: return "Low impact";
                default: return "Information";
            }
        }
    }
}
