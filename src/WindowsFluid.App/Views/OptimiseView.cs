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
    public sealed class OptimiseView : UserControl
    {
        private readonly ComboBox _profileBox;
        private readonly CheckBox _conditionalCheck;
        private readonly StackPanel _previewPanel;
        private readonly StackPanel _executionPanel;
        private readonly StackPanel _stepsList;
        private readonly TextBlock _execResultText;
        private readonly Button _applyBtn;
        private readonly Button _cancelBtn;

        private List<ProposedChangeItem> _items = new List<ProposedChangeItem>();
        private readonly List<ExecutionStepItem> _steps = new List<ExecutionStepItem>();
        private readonly Dictionary<string, TextBlock> _stepStatusLabels = new Dictionary<string, TextBlock>();

        public event Action<string, bool> ProfileOrScopeChanged;
        public event Action<string, string[], bool> ApplyRequested;
        public event Action CancelRequested;

        public OptimiseView()
        {
            var root = new StackPanel { MaxWidth = 920 };
            Content = UiKit.PageScrollViewer(root);

            root.Children.Add(UiKit.PageTitle("Here's what we'll improve"));
            root.Children.Add(UiKit.SecondaryText("Review every setting before applying. Optional or conditional items are never pre-selected, and every change is backed up with a System Restore Point."));

            // Profile Bar (responsive Grid + WrapPanel)
            var topGrid = new Grid { Margin = new Thickness(0, 14, 0, 8) };
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var leftControls = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            var lbl = UiKit.BodyText("Optimisation mode:");
            lbl.Margin = new Thickness(0, 0, 10, 4);
            lbl.VerticalAlignment = VerticalAlignment.Center;
            _profileBox = new ComboBox { Width = 240, FontSize = 13.5, Margin = new Thickness(0, 0, 14, 4) };
            _profileBox.Items.Add(new ComboBoxItem { Tag = "balanced", Content = "Everyday Use (Smart Balanced)" });
            _profileBox.Items.Add(new ComboBoxItem { Tag = "responsiveness", Content = "Faster Performance (AC-Tuned)" });
            _profileBox.Items.Add(new ComboBoxItem { Tag = "battery", Content = "Longer Battery Life" });
            _profileBox.Items.Add(new ComboBoxItem { Tag = "low-spec", Content = "Lightweight Mode (Low-Spec)" });
            _profileBox.Items.Add(new ComboBoxItem { Tag = "gaming", Content = "Gaming & Heavy Workloads" });
            _profileBox.SelectedIndex = 0;

            _conditionalCheck = new CheckBox
            {
                Content = "Include optional background & startup review",
                Margin = new Thickness(0, 4, 12, 4),
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 13
            };

            _profileBox.SelectionChanged += (s, e) => RaiseSelectionChanged();
            _conditionalCheck.Checked += (s, e) => RaiseSelectionChanged();
            _conditionalCheck.Unchecked += (s, e) => RaiseSelectionChanged();

            leftControls.Children.Add(lbl);
            leftControls.Children.Add(_profileBox);
            leftControls.Children.Add(_conditionalCheck);
            Grid.SetColumn(leftControls, 0);
            topGrid.Children.Add(leftControls);

            _applyBtn = UiKit.PrimaryButton("Apply selected changes", (s, e) =>
            {
                var ids = _items.Where(x => x.IsSelected).Select(x => x.Id).ToArray();
                if (ApplyRequested != null) ApplyRequested(SelectedProfileId(), ids, _conditionalCheck.IsChecked == true);
            });
            _applyBtn.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(_applyBtn, 1);
            topGrid.Children.Add(_applyBtn);
            root.Children.Add(topGrid);

            // Execution progress panel (shown during/after execution)
            _executionPanel = new StackPanel { Visibility = Visibility.Collapsed };
            var execInner = new StackPanel();
            var execHeader = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 0, 0, 8) };
            var ehTitle = UiKit.SectionTitle("Applying approved improvements", new Thickness(0));
            DockPanel.SetDock(ehTitle, Dock.Left);
            _cancelBtn = UiKit.SecondaryButton("Cancel", (s, e) => { if (CancelRequested != null) CancelRequested(); });
            DockPanel.SetDock(_cancelBtn, Dock.Right);
            execHeader.Children.Add(ehTitle);
            execHeader.Children.Add(_cancelBtn);
            execInner.Children.Add(execHeader);
            _stepsList = new StackPanel();
            execInner.Children.Add(_stepsList);
            _execResultText = UiKit.BodyText("", "TextSecondary");
            _execResultText.Margin = new Thickness(0, 10, 0, 0);
            execInner.Children.Add(_execResultText);
            _executionPanel.Children.Add(UiKit.SurfaceSection(execInner));
            root.Children.Add(_executionPanel);

            // Preview groups
            _previewPanel = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            root.Children.Add(_previewPanel);
        }

        public string SelectedProfileId()
        {
            var item = _profileBox.SelectedItem as ComboBoxItem;
            return item != null ? Convert.ToString(item.Tag) : "balanced";
        }

        public void SelectProfile(string profileId)
        {
            foreach (ComboBoxItem item in _profileBox.Items)
            {
                if (string.Equals(Convert.ToString(item.Tag), profileId, StringComparison.OrdinalIgnoreCase))
                {
                    _profileBox.SelectedItem = item;
                    break;
                }
            }
        }

        private void RaiseSelectionChanged()
        {
            if (ProfileOrScopeChanged != null)
                ProfileOrScopeChanged(SelectedProfileId(), _conditionalCheck.IsChecked == true);
        }

        public void BindPreview(List<ProposedChangeItem> items)
        {
            _items = items ?? new List<ProposedChangeItem>();
            _previewPanel.Children.Clear();

            var groups = _items.GroupBy(i => i.GroupTitle);
            foreach (var g in groups)
            {
                _previewPanel.Children.Add(UiKit.SectionTitle(g.Key, new Thickness(0, 12, 0, 8)));
                var stack = new StackPanel();
                var list = g.ToList();
                for (int idx = 0; idx < list.Count; idx++)
                {
                    if (idx > 0) stack.Children.Add(UiKit.Divider(new Thickness(0, 10, 0, 10)));
                    stack.Children.Add(BuildChangeRow(list[idx]));
                }
                _previewPanel.Children.Add(UiKit.SurfaceSection(stack));
            }
        }

        private UIElement BuildChangeRow(ProposedChangeItem item)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var cb = new CheckBox
            {
                IsChecked = item.IsSelected,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 3, 0, 0)
            };
            cb.Checked += (s, e) => item.IsSelected = true;
            cb.Unchecked += (s, e) => item.IsSelected = false;
            Grid.SetColumn(cb, 0);
            row.Children.Add(cb);

            var content = new StackPanel();
            var title = UiKit.BodyText(item.Title);
            title.FontWeight = FontWeights.SemiBold;
            content.Children.Add(title);

            var values = new TextBlock
            {
                Text = string.Format("Current: {0}   →   Proposed: {1}", item.CurrentValue, item.ProposedValue),
                FontSize = 13,
                Margin = new Thickness(0, 4, 0, 4),
                TextWrapping = TextWrapping.Wrap
            };
            values.SetResourceReference(TextBlock.ForegroundProperty, "AccentPrimary");
            content.Children.Add(values);

            content.Children.Add(UiKit.SecondaryText("Why: " + item.Reason));
            content.Children.Add(UiKit.SecondaryText("Effect: " + item.ExpectedBenefit + " | Disadvantage: " + item.PossibleDisadvantage));
            content.Children.Add(UiKit.SecondaryText(string.Format("Safety: {0}  |  Restart: {1}  |  Undo available: {2}",
                item.SafetyClassification, item.RestartRequirement, item.UndoAvailable)));
            content.Children.Add(UiKit.BuildCollapsibleTechnical("View technical details", item.TechnicalCommand));

            Grid.SetColumn(content, 1);
            row.Children.Add(content);
            return row;
        }

        public void BeginExecution()
        {
            _applyBtn.IsEnabled = false;
            _cancelBtn.IsEnabled = true;
            _executionPanel.Visibility = Visibility.Visible;
            _stepsList.Children.Clear();
            _stepStatusLabels.Clear();
            _steps.Clear();
            _execResultText.Text = "Starting safe optimisation workflow...";

            var names = new[]
            {
                "Checking system compatibility",
                "Creating a restore point",
                "Backing up original settings",
                "Applying approved changes",
                "Verifying changes",
                "Preparing results"
            };
            foreach (var n in names)
            {
                var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4), LastChildFill = false };
                var left = UiKit.BodyText(n);
                DockPanel.SetDock(left, Dock.Left);
                var right = UiKit.SecondaryText("Pending");
                DockPanel.SetDock(right, Dock.Right);
                row.Children.Add(left);
                row.Children.Add(right);
                _stepsList.Children.Add(row);
                _stepStatusLabels[n] = right;
            }
        }

        public void UpdateStep(string stepName, string status, string detail)
        {
            TextBlock tb;
            if (_stepStatusLabels.TryGetValue(stepName, out tb))
            {
                tb.Text = string.IsNullOrEmpty(detail) ? status : (status + " — " + detail);
                tb.SetResourceReference(TextBlock.ForegroundProperty,
                    status == "Done" ? "StatusHealthy" : (status == "Failed" ? "StatusCritical" : "AccentPrimary"));
            }
        }

        public void FinishExecution(bool success, string summaryMessage)
        {
            _applyBtn.IsEnabled = true;
            _cancelBtn.IsEnabled = false;
            if (success)
            {
                foreach (var kv in _stepStatusLabels)
                {
                    if (kv.Value.Text == "Pending" || kv.Value.Text.StartsWith("Running"))
                    {
                        kv.Value.Text = "Done";
                        kv.Value.SetResourceReference(TextBlock.ForegroundProperty, "StatusHealthy");
                    }
                }
            }
            _execResultText.Text = summaryMessage;
            _execResultText.SetResourceReference(TextBlock.ForegroundProperty, success ? "StatusHealthy" : "StatusCritical");
        }
    }
}
