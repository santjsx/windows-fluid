using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WindowsFluid.Controls
{
    /// <summary>
    /// Native Windows 11 Segoe Fluent Icons with automatic Segoe MDL2 Assets fallback.
    /// Avoids stretched SVG path clipping and renders pixel-aligned at every DPI scale.
    /// </summary>
    public static class Icons
    {
        private static readonly FontFamily FluentFont = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");

        public static TextBlock Make(string glyph, double size = 15, string brushKey = "TextSecondary")
        {
            var tb = new TextBlock
            {
                Text = glyph,
                FontFamily = FluentFont,
                FontSize = size,
                Width = size + 4,
                Height = size + 4,
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                SnapsToDevicePixels = true
            };
            tb.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
            return tb;
        }

        public const string Overview      = "\uE80F"; // Home
        public const string Issues        = "\uE7BA"; // Warning / Findings
        public const string Optimise      = "\uE9F5"; // Diagnostic / Tune
        public const string Performance   = "\uE9D9"; // Activity / Pulse
        public const string Startup       = "\uE71D"; // AllApps / Startup
        public const string Battery       = "\uEBB8"; // Battery
        public const string Graphics      = "\uE7F4"; // Display / Monitor
        public const string History       = "\uE81C"; // History
        public const string Settings      = "\uE713"; // Settings
        public const string Restore       = "\uE7A7"; // Undo / Restore
        public const string Help          = "\uE897"; // Help
        public const string SidebarToggle = "\uE700"; // GlobalNavButton
        public const string Check         = "\uE73E"; // CheckMark
        public const string ChevronRight  = "\uE76C"; // ChevronRight
        public const string ChevronDown   = "\uE70D"; // ChevronDown
    }
}
