using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace QuarkBoxNative
{
    public static class CinemaTheme
    {
        // Obsidian Cinema + Warm Amber Gold palette
        public static readonly Color BgColor = Color.FromRgb(9, 10, 15);
        public static readonly Color BgElevColor = Color.FromRgb(14, 16, 24);
        public static readonly Color SurfaceColor = Color.FromRgb(19, 22, 34);
        public static readonly Color Surface2Color = Color.FromRgb(26, 30, 46);
        public static readonly Color LineColor = Color.FromArgb(22, 255, 255, 255);
        public static readonly Color LineStrongColor = Color.FromArgb(44, 255, 255, 255);
        public static readonly Color TextColor = Color.FromRgb(245, 246, 250);
        public static readonly Color MutedColor = Color.FromRgb(159, 166, 188);
        public static readonly Color Muted2Color = Color.FromRgb(102, 109, 133);
        public static readonly Color AccentColor = Color.FromRgb(245, 181, 71);
        public static readonly Color Accent2Color = Color.FromRgb(255, 210, 122);
        public static readonly Color GreenColor = Color.FromRgb(52, 211, 153);
        public static readonly Color DangerColor = Color.FromRgb(251, 113, 133);

        public static readonly SolidColorBrush BgBrush = Freeze(new SolidColorBrush(BgColor));
        public static readonly SolidColorBrush BgElevBrush = Freeze(new SolidColorBrush(BgElevColor));
        public static readonly SolidColorBrush SurfaceBrush = Freeze(new SolidColorBrush(SurfaceColor));
        public static readonly SolidColorBrush Surface2Brush = Freeze(new SolidColorBrush(Surface2Color));
        public static readonly SolidColorBrush GlassBrush = Freeze(new SolidColorBrush(Color.FromArgb(215, 16, 19, 30)));
        public static readonly SolidColorBrush GlassLightBrush = Freeze(new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)));
        public static readonly SolidColorBrush GlassHoverBrush = Freeze(new SolidColorBrush(Color.FromArgb(44, 255, 255, 255)));
        public static readonly SolidColorBrush LineBrush = Freeze(new SolidColorBrush(LineColor));
        public static readonly SolidColorBrush LineStrongBrush = Freeze(new SolidColorBrush(LineStrongColor));
        public static readonly SolidColorBrush TextBrush = Freeze(new SolidColorBrush(TextColor));
        public static readonly SolidColorBrush MutedBrush = Freeze(new SolidColorBrush(MutedColor));
        public static readonly SolidColorBrush Muted2Brush = Freeze(new SolidColorBrush(Muted2Color));
        public static readonly SolidColorBrush AccentBrush = Freeze(new SolidColorBrush(AccentColor));
        public static readonly SolidColorBrush Accent2Brush = Freeze(new SolidColorBrush(Accent2Color));
        public static readonly SolidColorBrush AccentSoftBrush = Freeze(new SolidColorBrush(Color.FromArgb(42, 245, 181, 71)));
        public static readonly SolidColorBrush AccentBorderBrush = Freeze(new SolidColorBrush(Color.FromArgb(115, 245, 181, 71)));
        public static readonly SolidColorBrush GreenBrush = Freeze(new SolidColorBrush(GreenColor));
        public static readonly SolidColorBrush GreenSoftBrush = Freeze(new SolidColorBrush(Color.FromArgb(36, 52, 211, 153)));
        public static readonly SolidColorBrush DangerBrush = Freeze(new SolidColorBrush(DangerColor));
        public static readonly SolidColorBrush DangerSoftBrush = Freeze(new SolidColorBrush(Color.FromArgb(36, 251, 113, 133)));
        public static readonly SolidColorBrush IvoryBrush = Freeze(new SolidColorBrush(Colors.White));
        public static readonly SolidColorBrush IvoryHoverBrush = Freeze(new SolidColorBrush(Color.FromRgb(245, 229, 196)));
        public static readonly SolidColorBrush DarkTextBrush = Freeze(new SolidColorBrush(Color.FromRgb(9, 10, 15)));

        public static readonly FontFamily UiFont = new FontFamily("Microsoft YaHei UI, Segoe UI, PingFang SC");

        private static SolidColorBrush Freeze(SolidColorBrush b)
        {
            b.Freeze();
            return b;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static void ApplyDarkTitleBar(Window win)
        {
            try
            {
                var helper = new WindowInteropHelper(win);
                IntPtr hwnd = helper.Handle;
                if (hwnd == IntPtr.Zero) return;
                int useDark = 1;
                // Win11 / Win10 20H1+ (20), fallback Win10 1903 (19)
                if (DwmSetWindowAttribute(hwnd, 20, ref useDark, sizeof(int)) != 0)
                    DwmSetWindowAttribute(hwnd, 19, ref useDark, sizeof(int));
                // Set caption color to #090A0F (COLORREF BGR: 0x000F0A09) on Windows 11
                int captionColor = 0x000F0A09;
                DwmSetWindowAttribute(hwnd, 35, ref captionColor, sizeof(int));
            }
            catch { }
        }

        public static ControlTemplate RoundedButtonTemplate(double radius)
        {
            string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
                "<Border x:Name='bd' Background='{TemplateBinding Background}' " +
                "BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' " +
                "CornerRadius='" + radius.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "' " +
                "Padding='{TemplateBinding Padding}' SnapsToDevicePixels='True'>" +
                "<ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' " +
                "VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/>" +
                "</Border>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bd' Property='Opacity' Value='0.92'/></Trigger>" +
                "<Trigger Property='IsPressed' Value='True'><Setter TargetName='bd' Property='Opacity' Value='0.8'/></Trigger>" +
                "<Trigger Property='IsEnabled' Value='False'><Setter TargetName='bd' Property='Opacity' Value='0.42'/></Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>";
            return (ControlTemplate)XamlReader.Parse(xaml);
        }

        public static ControlTemplate CinemaSliderTemplate()
        {
            const string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'>" +
                "<Grid VerticalAlignment='Center' Height='22' SnapsToDevicePixels='True'>" +
                "<Border Height='4' CornerRadius='2' Background='#38FFFFFF' VerticalAlignment='Center'/>" +
                "<Border Width='2' Height='8' CornerRadius='1' Background='#55FFFFFF' HorizontalAlignment='Center' VerticalAlignment='Center' IsHitTestVisible='False'/>" +
                "<Track x:Name='PART_Track' VerticalAlignment='Center'>" +
                "<Track.DecreaseRepeatButton>" +
                "<RepeatButton Command='Slider.DecreaseLarge' Focusable='False'>" +
                "<RepeatButton.Template><ControlTemplate TargetType='RepeatButton'>" +
                "<Border Height='4' CornerRadius='2,0,0,2' Background='#D8F5B547' VerticalAlignment='Center'/>" +
                "</ControlTemplate></RepeatButton.Template>" +
                "</RepeatButton>" +
                "</Track.DecreaseRepeatButton>" +
                "<Track.IncreaseRepeatButton>" +
                "<RepeatButton Command='Slider.IncreaseLarge' Focusable='False'>" +
                "<RepeatButton.Template><ControlTemplate TargetType='RepeatButton'>" +
                "<Border Height='14' Background='Transparent'/>" +
                "</ControlTemplate></RepeatButton.Template>" +
                "</RepeatButton>" +
                "</Track.IncreaseRepeatButton>" +
                "<Track.Thumb>" +
                "<Thumb Cursor='Hand' Focusable='False'>" +
                "<Thumb.Template><ControlTemplate TargetType='Thumb'>" +
                "<Border x:Name='th' Width='14' Height='14' CornerRadius='7' Background='#FFD27A' BorderBrush='#FF090A0F' BorderThickness='1.5'/>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='th' Property='Background' Value='#FFFFFFFF'/></Trigger>" +
                "<Trigger Property='IsDragging' Value='True'><Setter TargetName='th' Property='Background' Value='#FFF5B547'/></Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate></Thumb.Template>" +
                "</Thumb>" +
                "</Track.Thumb>" +
                "</Track>" +
                "</Grid>" +
                "</ControlTemplate>";
            return (ControlTemplate)XamlReader.Parse(xaml);
        }

        public static Button CreateIvoryButton(string text, string iconName = null, double height = 42, double fontSize = 14)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (!string.IsNullOrEmpty(iconName))
            {
                var ic = MakeIcon(iconName, fontSize + 2, DarkTextBrush);
                ic.Margin = new Thickness(0, 0, 8, 0);
                sp.Children.Add(ic);
            }
            sp.Children.Add(new TextBlock
            {
                Text = text,
                FontWeight = FontWeights.Bold,
                FontSize = fontSize,
                Foreground = DarkTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            });

            var btn = new Button
            {
                Content = sp,
                Height = height,
                Padding = new Thickness(22, 0, 22, 0),
                Background = IvoryBrush,
                Foreground = DarkTextBrush,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                Template = RoundedButtonTemplate(height / 2.0)
            };
            btn.MouseEnter += delegate { btn.Background = IvoryHoverBrush; };
            btn.MouseLeave += delegate { btn.Background = IvoryBrush; };
            return btn;
        }

        public static Button CreateGlassButton(string text, string iconName = null, double height = 42, double fontSize = 13.5, bool danger = false)
        {
            var fg = danger ? DangerBrush : TextBrush;
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (!string.IsNullOrEmpty(iconName))
            {
                var ic = MakeIcon(iconName, fontSize + 1, fg);
                if (!string.IsNullOrEmpty(text)) ic.Margin = new Thickness(0, 0, 7, 0);
                sp.Children.Add(ic);
            }
            if (!string.IsNullOrEmpty(text))
            {
                sp.Children.Add(new TextBlock
                {
                    Text = text,
                    FontWeight = FontWeights.SemiBold,
                    FontSize = fontSize,
                    Foreground = fg,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }

            var btn = new Button
            {
                Content = sp,
                Height = height,
                Padding = string.IsNullOrEmpty(text) ? new Thickness(10, 0, 10, 0) : new Thickness(16, 0, 16, 0),
                Background = GlassLightBrush,
                Foreground = fg,
                BorderBrush = LineStrongBrush,
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Hand,
                Template = RoundedButtonTemplate(height / 2.0)
            };
            btn.MouseEnter += delegate { btn.Background = danger ? DangerSoftBrush : GlassHoverBrush; };
            btn.MouseLeave += delegate { btn.Background = GlassLightBrush; };
            return btn;
        }

        public static void SetButtonLabel(Button btn, string text, Brush fg = null)
        {
            if (btn == null) return;
            var sp = btn.Content as StackPanel;
            if (sp != null)
            {
                TextBlock targetTb = null;
                foreach (var ch in sp.Children)
                {
                    var tb = ch as TextBlock;
                    if (tb != null) targetTb = tb;
                }
                if (targetTb != null)
                {
                    targetTb.Text = text ?? "";
                    if (fg != null) targetTb.Foreground = fg;
                    return;
                }
            }
            var plain = btn.Content as TextBlock;
            if (plain != null)
            {
                plain.Text = text ?? "";
                if (fg != null) plain.Foreground = fg;
                return;
            }
            btn.Content = text ?? "";
        }

        public static Button CreateIconButton(string iconName, double size = 38, double iconSize = 18, Brush fg = null)
        {
            var b = fg ?? TextBrush;
            var btn = new Button
            {
                Content = MakeIcon(iconName, iconSize, b),
                Width = size,
                Height = size,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                Template = RoundedButtonTemplate(size / 2.0)
            };
            btn.MouseEnter += delegate { btn.Background = GlassHoverBrush; };
            btn.MouseLeave += delegate { btn.Background = Brushes.Transparent; };
            return btn;
        }

        public static FrameworkElement CreateLogo(double size = 32)
        {
            var g = new Grid { Width = size, Height = size };
            g.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(size * 0.25),
                Background = SurfaceBrush,
                BorderBrush = AccentBorderBrush,
                BorderThickness = new Thickness(1.2)
            });
            double r = size * 0.6;
            g.Children.Add(new Ellipse
            {
                Width = r,
                Height = r,
                Stroke = AccentBrush,
                StrokeThickness = Math.Max(1.8, size * 0.065),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
            var play = new Path
            {
                Data = Geometry.Parse("M 0,0 L 9,5.5 L 0,11 Z"),
                Fill = AccentBrush,
                Stretch = Stretch.Uniform,
                Width = size * 0.25,
                Height = size * 0.28,
                Margin = new Thickness(size * 0.05, 0, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            g.Children.Add(play);
            return g;
        }

        private static readonly Dictionary<string, string> IconPaths = new Dictionary<string, string>
        {
            { "play", "M 7.5,5 L 19.5,12 L 7.5,19 Z" },
            { "pause", "M 6,5 H 10 V 19 H 6 Z M 14,5 H 18 V 19 H 14 Z" },
            { "skipNext", "M 5.5,6 L 14.5,12 L 5.5,18 Z M 16.5,6 H 19 V 18 H 16.5 Z" },
            { "skipPrev", "M 18.5,6 L 9.5,12 L 18.5,18 Z M 5,6 H 7.5 V 18 H 5 Z" },
            { "star", "M 12,2.5 L 14.9,8.4 L 21.4,9.3 L 16.7,13.9 L 17.8,20.4 L 12,17.3 L 6.2,20.4 L 7.3,13.9 L 2.6,9.3 L 9.1,8.4 Z" },
            { "back", "M 15.5,5 L 8.5,12 L 15.5,19" },
            { "chevronRight", "M 9,5 L 16,12 L 9,19" },
            { "close", "M 6,6 L 18,18 M 18,6 L 6,18" },
            { "search", "M 11,4 A 7,7 0 1 0 11,18 A 7,7 0 1 0 11,4 Z M 16.5,16.5 L 21,21" },
            { "refresh", "M 20,12 A 8,8 0 1 1 17.5,6.2 M 20,4 V 9 H 15" },
            { "scan", "M 4,8 V 5.5 A 1.5,1.5 0 0 1 5.5,4 H 8 M 16,4 H 18.5 A 1.5,1.5 0 0 1 20,5.5 V 8 M 20,16 V 18.5 A 1.5,1.5 0 0 1 18.5,20 H 16 M 8,20 H 5.5 A 1.5,1.5 0 0 1 4,18.5 V 16 M 5,12 H 19" },
            { "folder", "M 3.5,6.5 A 1.5,1.5 0 0 1 5,5 H 9 L 11,7.2 H 19 A 1.5,1.5 0 0 1 20.5,8.7 V 18.5 A 1.5,1.5 0 0 1 19,20 H 5 A 1.5,1.5 0 0 1 3.5,18.5 Z" },
            { "settings", "M 12,8.5 A 3.5,3.5 0 1 0 12,15.5 A 3.5,3.5 0 1 0 12,8.5 Z M 12,2 V 5 M 12,19 V 22 M 2,12 H 5 M 19,12 H 22 M 4.9,4.9 L 7.1,7.1 M 16.9,16.9 L 19.1,19.1 M 19.1,4.9 L 16.9,7.1 M 7.1,16.9 L 4.9,19.1" },
            { "info", "M 12,3.5 A 8.5,8.5 0 1 0 12,20.5 A 8.5,8.5 0 1 0 12,3.5 Z M 12,11 V 16 M 12,8 V 8.2" },
            { "check", "M 4.5,12.5 L 9.5,17.5 L 19.5,7" },
            { "volume", "M 11,5 L 6,9 H 3 V 15 H 6 L 11,19 Z M 15,9 A 4,4 0 0 1 15,15 M 18,6 A 8,8 0 0 1 18,18" },
            { "volumeOff", "M 11,5 L 6,9 H 3 V 15 H 6 L 11,19 Z M 16,9 L 21,15 M 21,9 L 16,15" },
            { "subtitles", "M 3,5 H 21 V 19 H 3 Z M 6.5,11.5 H 11.5 M 14,11.5 H 17.5 M 6.5,15 H 10 M 12.5,15 H 17.5" },
            { "maximize", "M 8,3.5 H 4 A 0.5,0.5 0 0 0 3.5,4 V 8 M 16,3.5 H 20 A 0.5,0.5 0 0 1 20.5,4 V 8 M 20.5,16 V 20 A 0.5,0.5 0 0 1 20,20.5 H 16 M 8,20.5 H 4 A 0.5,0.5 0 0 1 3.5,20 V 16" },
            { "minimize", "M 4,9 H 8.5 A 0.5,0.5 0 0 0 9,8.5 V 4 M 20,9 H 15.5 A 0.5,0.5 0 0 1 15,8.5 V 4 M 20,15 H 15.5 A 0.5,0.5 0 0 0 15,15.5 V 20 M 4,15 H 8.5 A 0.5,0.5 0 0 1 9,15.5 V 20" },
            { "list", "M 8,6 H 20 M 8,12 H 20 M 8,18 H 20 M 4,6 H 4.2 M 4,12 H 4.2 M 4,18 H 4.2" },
            { "logout", "M 9,20 H 5 A 2,2 0 0 1 3,18 V 6 A 2,2 0 0 1 5,4 H 9 M 16,17 L 21,12 L 16,7 M 21,12 H 9" },
            { "trash", "M 4,6 H 20 M 9,6 V 4 H 15 V 6 M 18.5,6 L 17.5,20 H 6.5 L 5.5,6 M 10,10.5 V 16 M 14,10.5 V 16" },
            { "film", "M 3,4 H 21 V 20 H 3 Z M 7,4 V 20 M 17,4 V 20 M 3,9 H 7 M 3,15 H 7 M 17,9 H 21 M 17,15 H 21" },
            { "sparkles", "M 12,3 L 13.7,8.3 L 19,10 L 13.7,11.7 L 12,17 L 10.3,11.7 L 5,10 L 10.3,8.3 Z" },
            { "cloud", "M 7,19 H 17.5 A 4.2,4.2 0 0 0 18.3,10.7 A 5.8,5.8 0 0 0 7,9 A 4.2,4.2 0 0 0 7,19 Z" },
            { "user", "M 12,4 A 4,4 0 1 0 12,12 A 4,4 0 1 0 12,4 Z M 4,21 C 4,16.5 7.5,14.5 12,14.5 C 16.5,14.5 20,16.5 20,21" },
            { "audio", "M 9,18 V 5 L 20,3 V 16 M 9,18 A 2.5,2.5 0 1 1 6.5,15.5 A 2.5,2.5 0 0 1 9,18 Z M 20,16 A 2.5,2.5 0 1 1 17.5,13.5 A 2.5,2.5 0 0 1 20,16 Z" }
        };

        public static FrameworkElement MakeIcon(string name, double size = 18, Brush color = null)
        {
            string data;
            if (!IconPaths.TryGetValue(name ?? "", out data)) data = IconPaths["info"];
            bool filled = (name == "play" || name == "pause" || name == "skipNext" || name == "skipPrev" || name == "star" || name == "sparkles");
            var path = new Path
            {
                Data = Geometry.Parse(data),
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (filled)
            {
                path.Fill = color ?? TextBrush;
            }
            else
            {
                path.Stroke = color ?? TextBrush;
                path.StrokeThickness = 1.85;
                path.StrokeStartLineCap = PenLineCap.Round;
                path.StrokeEndLineCap = PenLineCap.Round;
                path.StrokeLineJoin = PenLineJoin.Round;
            }
            var box = new Viewbox { Width = size, Height = size, Child = new Canvas { Width = 24, Height = 24 } };
            var canvas = (Canvas)box.Child;
            path.Width = 24;
            path.Height = 24;
            path.Stretch = Stretch.None;
            canvas.Children.Add(path);
            return box;
        }
    }
}
