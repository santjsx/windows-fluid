using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WindowsFluid.Controls
{
    /// <summary>
    /// Precision-touchpad and VSync-smoothed mouse wheel ScrollViewer.
    /// Hooks CompositionTarget.Rendering only while easing so idle CPU stays 0%.
    /// </summary>
    public sealed class SmoothScrollViewer : ScrollViewer
    {
        private double _targetOffset;
        private double _currentOffset;
        private bool _isAnimating;
        private DateTime _lastTickUtc;

        public SmoothScrollViewer()
        {
            PanningMode = PanningMode.VerticalOnly;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            Unloaded += (s, e) => StopAnimation();
        }

        protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
        {
            if (ScrollableHeight <= 0 || e.Handled)
            {
                base.OnPreviewMouseWheel(e);
                return;
            }

            e.Handled = true;

            // Precision touchpads emit frequent small deltas (< 60); mice emit +/-120 per notch.
            bool isPrecisionTouchpad = Math.Abs(e.Delta) < 60;
            if (isPrecisionTouchpad || !SystemParameters.ClientAreaAnimation)
            {
                StopAnimation();
                double step = isPrecisionTouchpad ? (-e.Delta * 0.75) : (-e.Delta * 0.50);
                double next = ClampOffset(VerticalOffset + step);
                ScrollToVerticalOffset(next);
                _targetOffset = next;
                _currentOffset = next;
                return;
            }

            if (!_isAnimating)
            {
                _currentOffset = VerticalOffset;
                _targetOffset = VerticalOffset;
            }

            // Calibrated ~64 px per standard mouse-wheel notch (instead of jumpy ~144 px default)
            double deltaPx = -(e.Delta / 120.0) * 64.0;
            _targetOffset = ClampOffset(_targetOffset + deltaPx);
            StartAnimation();
        }

        protected override void OnScrollChanged(ScrollChangedEventArgs e)
        {
            base.OnScrollChanged(e);
            if (!_isAnimating)
            {
                _currentOffset = e.VerticalOffset;
                _targetOffset = e.VerticalOffset;
            }
        }

        private double ClampOffset(double v)
        {
            if (v < 0) return 0;
            if (v > ScrollableHeight) return ScrollableHeight;
            return v;
        }

        private void StartAnimation()
        {
            if (_isAnimating) return;
            _isAnimating = true;
            _lastTickUtc = DateTime.UtcNow;
            CompositionTarget.Rendering += OnRendering;
        }

        private void StopAnimation()
        {
            if (!_isAnimating) return;
            _isAnimating = false;
            CompositionTarget.Rendering -= OnRendering;
        }

        private void OnRendering(object sender, EventArgs e)
        {
            DateTime now = DateTime.UtcNow;
            double dt = Math.Min(0.05, Math.Max(0.001, (now - _lastTickUtc).TotalSeconds));
            _lastTickUtc = now;

            double diff = _targetOffset - _currentOffset;
            if (Math.Abs(diff) < 0.4)
            {
                ScrollToVerticalOffset(_targetOffset);
                _currentOffset = _targetOffset;
                StopAnimation();
                return;
            }

            // Exponential frame-rate-independent smoothing (feels crisp on 60Hz, 120Hz, 144Hz+)
            double factor = 1.0 - Math.Exp(-18.0 * dt);
            _currentOffset += diff * factor;
            ScrollToVerticalOffset(_currentOffset);
        }
    }
}
