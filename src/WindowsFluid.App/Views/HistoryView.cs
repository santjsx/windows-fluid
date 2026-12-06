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
    public sealed class HistoryView : UserControl
    {
        private readonly StackPanel _sessionsPanel;
        public event Action RestoreBaselineRequested;
        public event Action<string> UndoSessionRequested;
        public event Action<string, string, HistoryChangeItem> UndoEntryRequested;
        public event Action ExportReportRequested;

        private string _logsDir;

        public HistoryView()
        {
            var root = new StackPanel { MaxWidth = 920 };
            Content = UiKit.PageScrollViewer(root);

            var top = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var title = UiKit.PageTitle("Changes & History");
            title.Margin = new Thickness(0);
            Grid.SetColumn(title, 0);

            var btns = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            btns.Children.Add(UiKit.SecondaryButton("Export change report", (s, e) => { if (ExportReportRequested != null) ExportReportRequested(); }));
            var logsBtn = UiKit.SecondaryButton("Open logs folder", (s, e) => { if (!string.IsNullOrEmpty(_logsDir) && Directory.Exists(_logsDir)) Process.Start("explorer.exe", _logsDir); });
            logsBtn.Margin = new Thickness(8, 0, 0, 0);
            btns.Children.Add(logsBtn);
            var restoreAllBtn = UiKit.PrimaryButton("Restore original settings", (s, e) => { if (RestoreBaselineRequested != null) RestoreBaselineRequested(); });
            restoreAllBtn.Margin = new Thickness(8, 0, 0, 0);
            btns.Children.Add(restoreAllBtn);
            Grid.SetColumn(btns, 1);

            top.Children.Add(title);
            top.Children.Add(btns);
            root.Children.Add(top);

            root.Children.Add(UiKit.SecondaryText("Every change is backed up from your laptop's exact previous settings—never guessed Windows defaults. Conflicts are highlighted if a setting was modified outside Windows Fluid."));

            _sessionsPanel = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
            root.Children.Add(_sessionsPanel);
        }

        public void SetLogsDirectory(string dir) { _logsDir = dir; }

        public void BindSessions(List<HistorySessionItem> sessions)
        {
            _sessionsPanel.Children.Clear();
            if (sessions == null || sessions.Count == 0)
            {
                _sessionsPanel.Children.Add(UiKit.SurfaceSection(UiKit.BodyText("No optimisation sessions recorded yet. Once you apply changes from Optimise, each session and individual undo action will appear here.", "TextSecondary")));
                return;
            }

            foreach (var sess in sessions)
            {
                var box = new StackPanel();
                var header = new DockPanel { LastChildFill = false };
                var left = new StackPanel();
                var titleText = string.Format("{0}  ·  Profile: {1}{2}", sess.DisplayTime, sess.Profile, sess.IsBaseline ? " (Baseline snapshot)" : "");
                var t = UiKit.BodyText(titleText, "TextPrimary", 15);
                t.FontWeight = FontWeights.SemiBold;
                left.Children.Add(t);
                left.Children.Add(UiKit.SecondaryText(string.Format("Status: {0}  |  {1} change(s) tracked", sess.Status, sess.EntryCount)));
                DockPanel.SetDock(left, Dock.Left);
                header.Children.Add(left);

                var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(right, Dock.Right);
                var detailsHost = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 10, 0, 0) };
                var toggleBtn = UiKit.SecondaryButton("View changes", (s, e) =>
                {
                    detailsHost.Visibility = detailsHost.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
                });
                var undoSessBtn = UiKit.SecondaryButton("Undo complete session", (s, e) =>
                {
                    if (UndoSessionRequested != null) UndoSessionRequested(sess.SessionId);
                });
                undoSessBtn.Margin = new Thickness(8, 0, 0, 0);
                right.Children.Add(toggleBtn);
                right.Children.Add(undoSessBtn);
                header.Children.Add(right);
                box.Children.Add(header);

                for (int i = 0; i < sess.Changes.Count; i++)
                {
                    detailsHost.Children.Add(UiKit.Divider(new Thickness(0, 8, 0, 8)));
                    detailsHost.Children.Add(BuildChangeRow(sess, sess.Changes[i]));
                }
                box.Children.Add(detailsHost);
                _sessionsPanel.Children.Add(UiKit.SurfaceSection(box));
            }
        }

        private UIElement BuildChangeRow(HistorySessionItem sess, HistoryChangeItem ch)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
            var title = UiKit.BodyText(ch.Title);
            title.FontWeight = FontWeights.Medium;
            left.Children.Add(title);
            left.Children.Add(UiKit.SecondaryText(string.Format("Before: {0}   →   After: {1}   ({2})", ch.BeforeValue, ch.AfterValue, ch.Status)));
            left.Children.Add(UiKit.SecondaryText("Reason: " + ch.Reason));
            if (ch.HasConflict)
            {
                var warn = UiKit.BodyText("Conflict detected: " + ch.ConflictDetail, "StatusWarning", 12);
                warn.Margin = new Thickness(0, 4, 0, 0);
                left.Children.Add(warn);
            }
            Grid.SetColumn(left, 0);
            grid.Children.Add(left);

            var undoBtn = UiKit.SubtleLinkButton("Undo this change", (s, e) =>
            {
                if (UndoEntryRequested != null) UndoEntryRequested(sess.SessionId, ch.Id, ch);
            });
            undoBtn.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(undoBtn, 1);
            grid.Children.Add(undoBtn);
            return grid;
        }
    }
}
