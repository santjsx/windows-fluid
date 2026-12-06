using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace WindowsFluid.Controls
{
    public static class UiKit
    {
        public static ScrollViewer PageScrollViewer(UIElement content)
        {
            return new SmoothScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(24, 20, 18, 24),
                Content = content
            };
        }

        public static TextBlock PageTitle(string text)
        {
            var tb = new TextBlock
            {
                Text = text,
                FontSize = 24,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 12),
                TextWrapping = TextWrapping.Wrap
            };
            tb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
            return tb;
        }

        public static TextBlock SectionTitle(string text, Thickness? margin = null)
        {
            var tb = new TextBlock
            {
                Text = text,
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Margin = margin ?? new Thickness(0, 20, 0, 8),
                TextWrapping = TextWrapping.Wrap
            };
            tb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
            return tb;
        }

        public static TextBlock BodyText(string text, string brushKey = "TextPrimary", double fontSize = 14)
        {
            var tb = new TextBlock
            {
                Text = text ?? "",
                FontSize = fontSize,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = fontSize * 1.45
            };
            tb.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
            return tb;
        }

        public static TextBlock SecondaryText(string text, double fontSize = 12)
        {
            var tb = new TextBlock
            {
                Text = text ?? "",
                FontSize = fontSize,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = fontSize * 1.4
            };
            tb.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            return tb;
        }

        public static TextBlock TabularText(string text, double fontSize = 14, string brushKey = "TextPrimary", FontWeight? weight = null)
        {
            var tb = new TextBlock
            {
                Text = text ?? "",
                FontSize = fontSize,
                FontWeight = weight ?? FontWeights.Normal
            };
            Typography.SetNumeralAlignment(tb, FontNumeralAlignment.Tabular);
            tb.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
            return tb;
        }

        public static Border Divider(Thickness? margin = null)
        {
            var b = new Border
            {
                Height = 1,
                Margin = margin ?? new Thickness(0, 8, 0, 8),
                SnapsToDevicePixels = true
            };
            b.SetResourceReference(Border.BackgroundProperty, "BorderDivider");
            return b;
        }

        public static Border SurfaceSection(UIElement child, Thickness? padding = null, Thickness? margin = null)
        {
            var b = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Padding = padding ?? new Thickness(16),
                Margin = margin ?? new Thickness(0, 0, 0, 14),
                Child = child
            };
            b.SetResourceReference(Border.BackgroundProperty, "BgSurface");
            b.SetResourceReference(Border.BorderBrushProperty, "BorderDivider");
            return b;
        }

        public static Ellipse StatusDot(string brushKey)
        {
            var el = new Ellipse
            {
                Width = 8,
                Height = 8,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            el.SetResourceReference(Shape.FillProperty, brushKey);
            return el;
        }

        public static Button PrimaryButton(string label, RoutedEventHandler onClick)
        {
            var btn = new Button
            {
                Content = label,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(14, 7, 14, 7),
                Cursor = System.Windows.Input.Cursors.Hand,
                BorderThickness = new Thickness(0)
            };
            btn.SetResourceReference(Control.BackgroundProperty, "AccentPrimary");
            btn.SetResourceReference(Control.ForegroundProperty, "ButtonPrimaryFg");
            ApplyFlatButtonTemplate(btn, "AccentPrimary", true);
            if (onClick != null) btn.Click += onClick;
            return btn;
        }

        public static Button SecondaryButton(string label, RoutedEventHandler onClick)
        {
            var btn = new Button
            {
                Content = label,
                FontSize = 13.5,
                FontWeight = FontWeights.Normal,
                Padding = new Thickness(12, 6, 12, 6),
                Cursor = System.Windows.Input.Cursors.Hand,
                BorderThickness = new Thickness(1)
            };
            btn.SetResourceReference(Control.BackgroundProperty, "BgSurface");
            btn.SetResourceReference(Control.BorderBrushProperty, "BorderDivider");
            btn.SetResourceReference(Control.ForegroundProperty, "TextPrimary");
            ApplyFlatButtonTemplate(btn, "BgHover", false);
            if (onClick != null) btn.Click += onClick;
            return btn;
        }

        public static Button SubtleLinkButton(string label, RoutedEventHandler onClick)
        {
            var btn = new Button
            {
                Content = label,
                FontSize = 12,
                Padding = new Thickness(4, 2, 4, 2),
                Cursor = System.Windows.Input.Cursors.Hand,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent
            };
            btn.SetResourceReference(Control.ForegroundProperty, "AccentPrimary");
            if (onClick != null) btn.Click += onClick;
            return btn;
        }

        public static UIElement BuildCollapsibleTechnical(string label, string details)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            var detailBox = new Border
            {
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 6, 0, 0),
                Visibility = Visibility.Collapsed
            };
            detailBox.SetResourceReference(Border.BackgroundProperty, "BgElevated");
            detailBox.SetResourceReference(Border.BorderBrushProperty, "BorderDivider");
            var txt = new TextBlock
            {
                Text = details ?? "",
                FontFamily = new FontFamily("Consolas, Cascadia Mono, Segoe UI"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            };
            txt.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            detailBox.Child = txt;

            var toggle = SubtleLinkButton(label, null);
            toggle.HorizontalAlignment = HorizontalAlignment.Left;
            toggle.Click += (s, e) =>
            {
                detailBox.Visibility = detailBox.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            };
            panel.Children.Add(toggle);
            panel.Children.Add(detailBox);
            return panel;
        }

        public static Border HorizontalBar(double ratio, string fillKey = "AccentPrimary", double height = 6)
        {
            double clamped = Math.Max(0, Math.Min(1.0, ratio));
            var track = new Border
            {
                Height = height,
                CornerRadius = new CornerRadius(height / 2.0),
                ClipToBounds = true
            };
            track.SetResourceReference(Border.BackgroundProperty, "BarTrack");

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(clamped, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0 - clamped, GridUnitType.Star) });

            var fill = new Border
            {
                CornerRadius = new CornerRadius(height / 2.0)
            };
            fill.SetResourceReference(Border.BackgroundProperty, fillKey);
            Grid.SetColumn(fill, 0);
            grid.Children.Add(fill);
            track.Child = grid;
            return track;
        }

        private static void ApplyFlatButtonTemplate(Button btn, string hoverBrushKey, bool isPrimary)
        {
            var template = new ControlTemplate(typeof(Button));
            var borderFactory = new FrameworkElementFactory(typeof(Border), "bd");
            borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            borderFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            borderFactory.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            borderFactory.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            borderFactory.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));

            var cpFactory = new FrameworkElementFactory(typeof(ContentPresenter));
            cpFactory.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cpFactory.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            borderFactory.AppendChild(cpFactory);
            template.VisualTree = borderFactory;

            var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            if (isPrimary)
                hoverTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.88, "bd"));
            else
                hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension(hoverBrushKey), "bd"));
            template.Triggers.Add(hoverTrigger);

            var disabledTrigger = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabledTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45, "bd"));
            template.Triggers.Add(disabledTrigger);

            btn.Template = template;
        }
    }
}
