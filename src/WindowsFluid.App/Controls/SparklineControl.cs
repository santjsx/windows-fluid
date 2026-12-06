using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace WindowsFluid.Controls
{
    /// <summary>
    /// Lightweight native polyline sparkline rendered directly in OnRender with zero child allocations.
    /// </summary>
    public sealed class SparklineControl : FrameworkElement
    {
        private readonly List<double> _values = new List<double>();
        private string _strokeKey = "AccentPrimary";
        private double _maxValue = 100.0;

        public SparklineControl(string strokeKey = "AccentPrimary", double maxValue = 100.0)
        {
            _strokeKey = strokeKey;
            _maxValue = maxValue;
            Height = 32;
            MinWidth = 100;
            SnapsToDevicePixels = true;
        }

        public void Push(double val)
        {
            if (double.IsNaN(val) || double.IsInfinity(val)) val = 0;
            _values.Add(Math.Max(0, Math.Min(_maxValue, val)));
            if (_values.Count > 36) _values.RemoveAt(0);
            InvalidateVisual();
        }

        public void SetMax(double maxValue)
        {
            _maxValue = Math.Max(1.0, maxValue);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double w = ActualWidth;
            double h = ActualHeight;
            if (w <= 4 || h <= 4) return;

            var trackBrush = TryFindResource("BarTrack") as Brush ?? Brushes.DimGray;
            var baselinePen = new Pen(trackBrush, 1.0);
            dc.DrawLine(baselinePen, new Point(0, h - 1), new Point(w, h - 1));

            if (_values.Count < 2) return;

            var strokeBrush = TryFindResource(_strokeKey) as Brush ?? Brushes.CornflowerBlue;
            var pen = new Pen(strokeBrush, 1.6) { LineJoin = PenLineJoin.Round };

            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                int n = _values.Count;
                for (int i = 0; i < n; i++)
                {
                    double x = (n == 1) ? 0 : (i * (w - 2) / (n - 1)) + 1;
                    double ratio = _values[i] / _maxValue;
                    double y = (h - 3) - (ratio * (h - 6));
                    var pt = new Point(x, y);
                    if (i == 0) ctx.BeginFigure(pt, false, false);
                    else ctx.LineTo(pt, true, false);
                }
            }
            geo.Freeze();
            dc.DrawGeometry(null, pen, geo);
        }
    }
}
