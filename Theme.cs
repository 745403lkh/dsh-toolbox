using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shell;

namespace WpfShell
{
    internal enum ThemeKind { BA, Classic, MC, Whale, Dark, SystemDefault }

    internal static class Theme
    {
        private static string FilePath => Path.Combine(BridgeClient.StateDirectory, "theme.txt");
        private static readonly ResourceDictionary theme = new ResourceDictionary();
        internal static ThemeKind Current { get; private set; }

        internal static ThemeKind Preference { get; private set; }

        private static ThemeKind SystemTheme()
        {
            try
            {
                if (Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "AppsUseLightTheme", 1) is int light && light == 0) return ThemeKind.Dark;
            }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException) { }
            return ThemeKind.Classic;
        }

        internal static bool RefreshSystem()
        {
            if (Preference != ThemeKind.SystemDefault || Current == SystemTheme()) return false;
            Apply(Preference);
            return true;
        }

        internal static Uri ResourceUri(string path) => new Uri("pack://application:,,,/" +
            typeof(Theme).Assembly.GetName().Name + ";component/" + path);

        internal static void Load()
        {
            var selected = ThemeKind.Whale;
            try
            {
                if (File.Exists(FilePath))
                    selected = File.ReadAllText(FilePath).Trim() switch
                    {
                        "Dark" => ThemeKind.Dark,
                        "SystemDefault" => ThemeKind.SystemDefault,
                        "Classic" => ThemeKind.Classic,
                        "MC" => ThemeKind.MC,
                        "Whale" => ThemeKind.Whale,
                        _ => ThemeKind.BA
                    };
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            Application.Current.Resources.MergedDictionaries.Add(theme);
            Apply(selected);
        }

        internal static void Apply(ThemeKind selected)
        {
            Preference = selected;
            if (selected == ThemeKind.SystemDefault) selected = SystemTheme();
            bool dark = selected == ThemeKind.Dark;
            var palette = new ResourceDictionary
            {
                Source = ResourceUri("Theme" + selected + ".xaml")
            };
            NavigationArt.AddTo(palette, selected);
            foreach (ThemeKind kind in Enum.GetValues<ThemeKind>())
                palette[kind + "Visibility"] = selected == kind ? Visibility.Visible : Visibility.Collapsed;
            palette["SurfaceBrush"] = dark ? palette["ModuleSurface"] : Brushes.White;
            palette["ErrorTint"] = new SolidColorBrush(dark ? Color.FromRgb(74,40,50) : Color.FromRgb(255,235,236));
            palette["ErrorInk"] = new SolidColorBrush(dark ? Color.FromRgb(255,169,174) : Color.FromRgb(176,40,54));
            palette["WarningTint"] = new SolidColorBrush(dark ? Color.FromRgb(73,57,29) : Color.FromRgb(255,244,217));
            palette["WarningInk"] = new SolidColorBrush(dark ? Color.FromRgb(255,211,119) : Color.FromRgb(139,83,5));
            palette["InfoInk"] = palette["AccentInkBrush"];
            if (dark)
            {
                palette["ClassicVisibility"] = Visibility.Visible;
                palette[SystemColors.WindowBrushKey] = palette["ModuleSurface"];
                palette[SystemColors.WindowTextBrushKey] = palette["InkBrush"];
                palette[SystemColors.ControlBrushKey] = palette["PageBrush"];
                palette[SystemColors.ControlTextBrushKey] = palette["InkBrush"];
            }
            bool mc = selected == ThemeKind.MC;
            bool whale = selected == ThemeKind.Whale;
            palette["WideVisibility"] = mc || whale ? Visibility.Visible : Visibility.Collapsed;
            palette["HeaderMargin"] = new Thickness(104, 0, whale ? 150 : 0, 0);
            palette["CardSymbolSize"] = whale ? 28d : mc ? 36d : 30d;
            palette["CardSymbolBox"] = whale ? new Thickness(8) : new Thickness(0,0,mc ? 9 : 0,0);
            palette["CardSymbolFill"] = whale ? new SolidColorBrush(Color.FromRgb(231,241,255)) : Brushes.Transparent;
            palette["CardSymbolEdge"] = new Thickness(0,0,mc ? 1 : 0,0);
            palette["StandardVisibility"] = mc || whale ? Visibility.Collapsed : Visibility.Visible;
            palette["IconVisibility"] = dark || selected == ThemeKind.Classic ? Visibility.Collapsed : Visibility.Visible;
            palette["CheckRadius"] = new CornerRadius(mc ? 0 : 4);
            palette["FieldRadius"] = new CornerRadius(mc ? 0 : 6);
            palette["RowSelection"] = dark ? palette["SelectionBrush"] : new SolidColorBrush(
                mc ? Color.FromRgb(221, 238, 206) : Color.FromRgb(226, 241, 255));
            palette["InfoTint"] = palette["RowSelection"];
            palette["ModuleRadius"] = new CornerRadius(mc ? 0 : 10);
            palette["PillRadius"] = new CornerRadius(mc ? 0 : 12);
            palette["ModuleIconInset"] = new Thickness(mc ? 2 : 14, 0, 0, 0);
            palette["ActiveNavInk"] = whale ? Brushes.White : palette[mc ? "NavInk" : "AccentInkBrush"];
            palette["CardTitleSize"] = 15d;
            palette["BridgeSurface"] = mc ? palette["TileBrush"] : new SolidColorBrush(Color.FromRgb(234, 244, 255));
            if (!mc && !whale)
            {
                palette["NavInk"] = palette["InkBrush"];
                palette["FooterInk"] = palette["MutedBrush"];
            }
            if (theme.MergedDictionaries.Count == 0) theme.MergedDictionaries.Add(palette);
            else theme.MergedDictionaries[0] = palette;
            Current = selected;
        }

        internal static FrameworkElement DialogTitle(string text, string icon)
        {
            var panel = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var image = new Image { Width = 29, Height = 29, Margin = new Thickness(0, 0, 9, 0) };
            image.SetResourceReference(Image.SourceProperty, "Icon." + icon);
            image.SetResourceReference(UIElement.VisibilityProperty, "IconVisibility");
            panel.Children.Add(image);
            var title = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = text, FontSize = 20, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            title.SetResourceReference(TextBlock.ForegroundProperty, "InkBrush");
            panel.Children.Add(title);
            var rule = new Border { Height = 4, Width = 36, Background = new SolidColorBrush(Color.FromRgb(255, 211, 64)),
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 3, 0, 0) };
            rule.SetResourceReference(UIElement.VisibilityProperty, "BAVisibility");
            var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 7) };
            stack.Children.Add(panel);
            stack.Children.Add(rule);
            return stack;
        }

        internal static Border DialogFrame(UIElement content)
        {
            var edge = new Border { Child = content, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), SnapsToDevicePixels = true };
            edge.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            edge.SetResourceReference(Border.BackgroundProperty, "PageBrush");
            return edge;
        }

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        internal static void WindowFrame(Window window)
        {
            window.UseLayoutRounding = true;
            window.SnapsToDevicePixels = true;
            System.Windows.Media.TextOptions.SetTextFormattingMode(window, System.Windows.Media.TextFormattingMode.Display);
            window.SourceInitialized -= RoundWindow;
            window.SourceInitialized += RoundWindow;
        }

        private static void RoundWindow(object sender, EventArgs e)
        {
            var handle = new System.Windows.Interop.WindowInteropHelper((Window)sender).Handle;
            int roundSmall = 3;
            DwmSetWindowAttribute(handle, 33, ref roundSmall, sizeof(int));
        }

        internal static DockPanel DialogHeader(Window window, UIElement title)
        {
            var head = new DockPanel { Background = Brushes.Transparent };
            var close = FramelessClose(window);
            DockPanel.SetDock(close, Dock.Right);
            head.Children.Add(close);
            head.Children.Add(title);
            head.MouseLeftButtonDown += (_, e) => {
                if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed) window.DragMove();
            };
            return head;
        }

        internal static Button FramelessClose(Window window)
        {
            WindowFrame(window);
            window.WindowStyle = WindowStyle.None;
            WindowChrome.SetWindowChrome(window, new WindowChrome
            {
                CaptionHeight = 11, ResizeBorderThickness = new Thickness(5),
                // Keep a narrow DWM frame for the system shadow without a native caption.
                GlassFrameThickness = new Thickness(1), CornerRadius = new CornerRadius(5),
                UseAeroCaptionButtons = false
            });
            var label = DshExternalTools.L.IsEnglish ? "Close" : "关闭";
            var close = new Button { Content = "×", ToolTip = label + " (Esc)",
                Width = 34, Height = 32, MinWidth = 0, Padding = new Thickness(0),
                FontSize = 19, HorizontalAlignment = HorizontalAlignment.Right };
            System.Windows.Automation.AutomationProperties.SetName(close, label);
            close.Click += delegate { window.Close(); };
            window.KeyDown += (_, e) =>
            {
                if (e.Key != System.Windows.Input.Key.Escape) return;
                e.Handled = true;
                window.Close();
            };
            return close;
        }

        internal static void StyleDialog(Window window)
        {
            WindowFrame(window);
            window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = ResourceUri("WorkspaceControls.xaml") });
            Motion.Dialog(window);
            window.SetResourceReference(Window.BackgroundProperty, "PageBrush");
            window.SetResourceReference(Window.ForegroundProperty, "InkBrush");
            window.Resources[typeof(Button)] = window.FindResource("ActionStyle");
        }

        internal static void Save()
        {
            Directory.CreateDirectory(BridgeClient.StateDirectory);
            File.WriteAllText(FilePath, Preference.ToString());
        }
    }
}
