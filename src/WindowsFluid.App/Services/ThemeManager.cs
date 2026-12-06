using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;
using WindowsFluid.Models;

namespace WindowsFluid.Services
{
    public static class ThemeManager
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private static bool _stylesInstalled;

        public static bool IsDarkActive { get; private set; }
        public static ThemeMode CurrentMode { get; private set; }

        public static event Action ThemeChanged;

        public static bool SystemPrefersDark()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        var val = key.GetValue("AppsUseLightTheme");
                        if (val != null) return Convert.ToInt32(val) == 0;
                    }
                }
            }
            catch { }
            return true;
        }

        public static void ApplyTheme(ThemeMode mode, Window window = null)
        {
            CurrentMode = mode;
            bool dark = mode == ThemeMode.Dark || (mode == ThemeMode.FollowWindows && SystemPrefersDark());
            IsDarkActive = dark;

            var res = Application.Current != null ? Application.Current.Resources : null;
            if (res != null)
            {
                if (dark)
                {
                    SetBrush(res, "BgMain", "#101113");
                    SetBrush(res, "BgSurface", "#161719");
                    SetBrush(res, "BgElevated", "#1D1F22");
                    SetBrush(res, "BgHover", "#23262B");
                    SetBrush(res, "TextPrimary", "#F3F4F6");
                    SetBrush(res, "TextSecondary", "#A0A4AC");
                    SetBrush(res, "TextMuted", "#727780");
                    SetBrush(res, "BorderDivider", "#282B30");
                    SetBrush(res, "AccentPrimary", "#7198F5");
                    SetBrush(res, "ButtonPrimaryFg", "#0D1017");
                    SetBrush(res, "AccentSubtle", "#1B253A");
                    SetBrush(res, "StatusHealthy", "#65B88C");
                    SetBrush(res, "StatusWarning", "#D7AD65");
                    SetBrush(res, "StatusCritical", "#D97C7C");
                    SetBrush(res, "BarTrack", "#24272C");
                    SetBrush(res, "ScrollThumb", "#3A3F47");
                    SetBrush(res, "ScrollThumbHover", "#525864");
                }
                else
                {
                    SetBrush(res, "BgMain", "#F7F8FA");
                    SetBrush(res, "BgSurface", "#FFFFFF");
                    SetBrush(res, "BgElevated", "#EEF0F3");
                    SetBrush(res, "BgHover", "#E6E9EE");
                    SetBrush(res, "TextPrimary", "#17191C");
                    SetBrush(res, "TextSecondary", "#626872");
                    SetBrush(res, "TextMuted", "#848B96");
                    SetBrush(res, "BorderDivider", "#E0E3E8");
                    SetBrush(res, "AccentPrimary", "#3567D6");
                    SetBrush(res, "ButtonPrimaryFg", "#FFFFFF");
                    SetBrush(res, "AccentSubtle", "#E8EEF9");
                    SetBrush(res, "StatusHealthy", "#1F8A55");
                    SetBrush(res, "StatusWarning", "#A87012");
                    SetBrush(res, "StatusCritical", "#C24141");
                    SetBrush(res, "BarTrack", "#DFE3E8");
                    SetBrush(res, "ScrollThumb", "#C2C7D0");
                    SetBrush(res, "ScrollThumbHover", "#9AA1AE");
                }

                if (!_stylesInstalled)
                {
                    InstallNativeControlStyles(res);
                    _stylesInstalled = true;
                }
            }

            if (window != null) SyncTitleBar(window, dark);
            var h = ThemeChanged;
            if (h != null) h();
        }

        private static void InstallNativeControlStyles(ResourceDictionary res)
        {
            const string stylesXaml = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>

    <!-- Modern Windows 11 Slim ScrollBar -->
    <Style x:Key='FluidScrollThumb' TargetType='{x:Type Thumb}'>
        <Setter Property='OverridesDefaultStyle' Value='True'/>
        <Setter Property='IsTabStop' Value='False'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='{x:Type Thumb}'>
                    <Border Background='Transparent'>
                        <Border x:Name='thumbBd' Background='{DynamicResource ScrollThumb}' CornerRadius='3' Margin='3,2'/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsMouseOver' Value='True'>
                            <Setter TargetName='thumbBd' Property='Background' Value='{DynamicResource ScrollThumbHover}'/>
                            <Setter TargetName='thumbBd' Property='Margin' Value='2,2'/>
                            <Setter TargetName='thumbBd' Property='CornerRadius' Value='4'/>
                        </Trigger>
                        <Trigger Property='IsDragging' Value='True'>
                            <Setter TargetName='thumbBd' Property='Background' Value='{DynamicResource AccentPrimary}'/>
                            <Setter TargetName='thumbBd' Property='Margin' Value='2,2'/>
                            <Setter TargetName='thumbBd' Property='CornerRadius' Value='4'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType='{x:Type ScrollBar}'>
        <Setter Property='Stylus.IsFlicksEnabled' Value='False'/>
        <Setter Property='Background' Value='Transparent'/>
        <Setter Property='Width' Value='12'/>
        <Setter Property='MinWidth' Value='12'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='{x:Type ScrollBar}'>
                    <Grid x:Name='Bg' Background='Transparent' SnapsToDevicePixels='True'>
                        <Track x:Name='PART_Track' IsDirectionReversed='True'>
                            <Track.DecreaseRepeatButton>
                                <RepeatButton Command='{x:Static ScrollBar.PageUpCommand}' Focusable='False'>
                                    <RepeatButton.Template>
                                        <ControlTemplate TargetType='{x:Type RepeatButton}'>
                                            <Border Background='Transparent'/>
                                        </ControlTemplate>
                                    </RepeatButton.Template>
                                </RepeatButton>
                            </Track.DecreaseRepeatButton>
                            <Track.IncreaseRepeatButton>
                                <RepeatButton Command='{x:Static ScrollBar.PageDownCommand}' Focusable='False'>
                                    <RepeatButton.Template>
                                        <ControlTemplate TargetType='{x:Type RepeatButton}'>
                                            <Border Background='Transparent'/>
                                        </ControlTemplate>
                                    </RepeatButton.Template>
                                </RepeatButton>
                            </Track.IncreaseRepeatButton>
                            <Track.Thumb>
                                <Thumb Style='{StaticResource FluidScrollThumb}' MinHeight='28'/>
                            </Track.Thumb>
                        </Track>
                    </Grid>
                    <ControlTemplate.Triggers>
                        <Trigger Property='Orientation' Value='Horizontal'>
                            <Setter Property='Width' Value='Auto'/>
                            <Setter Property='MinWidth' Value='0'/>
                            <Setter Property='Height' Value='12'/>
                            <Setter Property='MinHeight' Value='12'/>
                            <Setter TargetName='PART_Track' Property='IsDirectionReversed' Value='False'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <!-- Clean Flat CheckBox -->
    <Style TargetType='{x:Type CheckBox}'>
        <Setter Property='Foreground' Value='{DynamicResource TextPrimary}'/>
        <Setter Property='Cursor' Value='Hand'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='{x:Type CheckBox}'>
                    <StackPanel Orientation='Horizontal' VerticalAlignment='Center' Background='Transparent'>
                        <Border x:Name='box' Width='16' Height='16' CornerRadius='4' BorderThickness='1.2'
                                Background='{DynamicResource BgSurface}' BorderBrush='{DynamicResource TextMuted}'
                                VerticalAlignment='Center'>
                            <TextBlock x:Name='chk' Text='&#xE73E;' FontFamily='Segoe Fluent Icons, Segoe MDL2 Assets'
                                       FontSize='11' Foreground='{DynamicResource ButtonPrimaryFg}'
                                       HorizontalAlignment='Center' VerticalAlignment='Center' Visibility='Collapsed'/>
                        </Border>
                        <ContentPresenter Margin='8,0,0,0' VerticalAlignment='Center' RecognizesAccessKey='True'/>
                    </StackPanel>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsChecked' Value='True'>
                            <Setter TargetName='box' Property='Background' Value='{DynamicResource AccentPrimary}'/>
                            <Setter TargetName='box' Property='BorderBrush' Value='{DynamicResource AccentPrimary}'/>
                            <Setter TargetName='chk' Property='Visibility' Value='Visible'/>
                        </Trigger>
                        <Trigger Property='IsMouseOver' Value='True'>
                            <Setter TargetName='box' Property='BorderBrush' Value='{DynamicResource AccentPrimary}'/>
                        </Trigger>
                        <Trigger Property='IsEnabled' Value='False'>
                            <Setter Property='Opacity' Value='0.45'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <!-- Clean Flat TextBox -->
    <Style TargetType='{x:Type TextBox}'>
        <Setter Property='Background' Value='{DynamicResource BgElevated}'/>
        <Setter Property='Foreground' Value='{DynamicResource TextPrimary}'/>
        <Setter Property='CaretBrush' Value='{DynamicResource TextPrimary}'/>
        <Setter Property='BorderBrush' Value='{DynamicResource BorderDivider}'/>
        <Setter Property='BorderThickness' Value='1'/>
        <Setter Property='Padding' Value='8,5'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='{x:Type TextBox}'>
                    <Border x:Name='bd' CornerRadius='6' Background='{TemplateBinding Background}'
                            BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}'>
                        <ScrollViewer x:Name='PART_ContentHost' Margin='2,0' VerticalAlignment='Center'/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsKeyboardFocused' Value='True'>
                            <Setter TargetName='bd' Property='BorderBrush' Value='{DynamicResource AccentPrimary}'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <!-- Clean Flat ComboBox & ComboBoxItem -->
    <Style TargetType='{x:Type ComboBoxItem}'>
        <Setter Property='Padding' Value='10,7'/>
        <Setter Property='Foreground' Value='{DynamicResource TextPrimary}'/>
        <Setter Property='Background' Value='Transparent'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='{x:Type ComboBoxItem}'>
                    <Border x:Name='bd' Background='{TemplateBinding Background}' CornerRadius='4' Margin='3,1' Padding='{TemplateBinding Padding}'>
                        <ContentPresenter/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsHighlighted' Value='True'>
                            <Setter TargetName='bd' Property='Background' Value='{DynamicResource BgHover}'/>
                        </Trigger>
                        <Trigger Property='IsSelected' Value='True'>
                            <Setter TargetName='bd' Property='Background' Value='{DynamicResource AccentSubtle}'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType='{x:Type ComboBox}'>
        <Setter Property='Foreground' Value='{DynamicResource TextPrimary}'/>
        <Setter Property='Background' Value='{DynamicResource BgElevated}'/>
        <Setter Property='BorderBrush' Value='{DynamicResource BorderDivider}'/>
        <Setter Property='BorderThickness' Value='1'/>
        <Setter Property='Padding' Value='10,6'/>
        <Setter Property='Cursor' Value='Hand'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='{x:Type ComboBox}'>
                    <Grid>
                        <ToggleButton x:Name='ToggleButton' Focusable='False' ClickMode='Press'
                                      IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'>
                            <ToggleButton.Template>
                                <ControlTemplate TargetType='{x:Type ToggleButton}'>
                                    <Border x:Name='bd' CornerRadius='6' Background='{DynamicResource BgElevated}'
                                            BorderBrush='{DynamicResource BorderDivider}' BorderThickness='1'>
                                        <Grid>
                                            <Grid.ColumnDefinitions>
                                                <ColumnDefinition/>
                                                <ColumnDefinition Width='28'/>
                                            </Grid.ColumnDefinitions>
                                            <TextBlock Grid.Column='1' Text='&#xE70D;' FontFamily='Segoe Fluent Icons, Segoe MDL2 Assets'
                                                       FontSize='11' Foreground='{DynamicResource TextSecondary}'
                                                       HorizontalAlignment='Center' VerticalAlignment='Center'/>
                                        </Grid>
                                    </Border>
                                    <ControlTemplate.Triggers>
                                        <Trigger Property='IsMouseOver' Value='True'>
                                            <Setter TargetName='bd' Property='Background' Value='{DynamicResource BgHover}'/>
                                        </Trigger>
                                    </ControlTemplate.Triggers>
                                </ControlTemplate>
                            </ToggleButton.Template>
                        </ToggleButton>
                        <ContentPresenter x:Name='ContentSite' IsHitTestVisible='False'
                                          Content='{TemplateBinding SelectionBoxItem}'
                                          ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}'
                                          Margin='10,5,30,5' VerticalAlignment='Center' HorizontalAlignment='Left'/>
                        <Popup x:Name='Popup' Placement='Bottom' IsOpen='{TemplateBinding IsDropDownOpen}' AllowsTransparency='True' Focusable='False' PopupAnimation='Fade'>
                            <Border x:Name='DropDownBorder' MinWidth='{TemplateBinding ActualWidth}' MaxHeight='260' Margin='0,4,0,0'
                                    CornerRadius='6' BorderThickness='1' Padding='2'
                                    Background='{DynamicResource BgSurface}' BorderBrush='{DynamicResource BorderDivider}'>
                                <ScrollViewer SnapsToDevicePixels='True' VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled'>
                                    <StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Contained'/>
                                </ScrollViewer>
                            </Border>
                        </Popup>
                    </Grid>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>
</ResourceDictionary>";

            var dict = (ResourceDictionary)XamlReader.Parse(stylesXaml);
            res.MergedDictionaries.Add(dict);
        }

        public static void SyncTitleBar(Window window, bool dark)
        {
            try
            {
                var hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    int useDark = dark ? 1 : 0;
                    DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int));
                }
            }
            catch { }
        }

        public static FontFamily ResolveSystemFont()
        {
            return new FontFamily("Segoe UI Variable Text, Segoe UI");
        }

        private static void SetBrush(ResourceDictionary res, string key, string hex)
        {
            var c = (Color)ColorConverter.ConvertFromString(hex);
            var b = new SolidColorBrush(c);
            b.Freeze();
            res[key] = b;
        }
    }
}
