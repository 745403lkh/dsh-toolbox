using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WpfShell
{
    internal enum ThemeKind { BA, Classic, MC, Whale }

    internal static class Theme
    {
        private static string FilePath => Path.Combine(BridgeClient.StateDirectory, "theme.txt");
        private static readonly ResourceDictionary theme = new ResourceDictionary();
        internal static ThemeKind Current { get; private set; }

        internal static void Load()
        {
            var selected = ThemeKind.BA;
            try
            {
                if (File.Exists(FilePath))
                    selected = File.ReadAllText(FilePath).Trim() switch
                    {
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
            var palette = new ResourceDictionary
            {
                Source = new Uri("Theme" + selected + ".xaml", UriKind.Relative)
            };
            NavigationArt.AddTo(palette, selected);
            foreach (ThemeKind kind in Enum.GetValues<ThemeKind>())
                palette[kind + "Visibility"] = selected == kind ? Visibility.Visible : Visibility.Collapsed;
            bool mc = selected == ThemeKind.MC;
            bool whale = selected == ThemeKind.Whale;
            palette["WideVisibility"] = mc || whale ? Visibility.Visible : Visibility.Collapsed;
            palette["BridgeMargin"] = new Thickness(0, 14, whale ? 155 : 24, 0);
            palette["HeaderMargin"] = new Thickness(104, 0, whale ? 350 : 0, 0);
            palette["CardSymbolSize"] = whale ? 28d : 36d;
            palette["CardSymbolBox"] = whale ? new Thickness(8) : new Thickness(0,0,9,0);
            palette["CardSymbolFill"] = whale ? new SolidColorBrush(Color.FromRgb(231,241,255)) : Brushes.Transparent;
            palette["CardSymbolEdge"] = new Thickness(0,0,mc ? 1 : 0,0);
            palette["StandardVisibility"] = mc || whale ? Visibility.Collapsed : Visibility.Visible;
            palette["IconVisibility"] = selected == ThemeKind.Classic ? Visibility.Collapsed : Visibility.Visible;
            palette["ModuleRadius"] = new CornerRadius(mc ? 0 : 10);
            palette["PillRadius"] = new CornerRadius(mc ? 0 : 12);
            palette["ModuleIconInset"] = new Thickness(mc ? 2 : 14, 0, 0, 0);
            palette["ActiveNavInk"] = whale ? Brushes.White : palette[mc ? "NavInk" : "AccentInkBrush"];
            palette["CardTitleSize"] = 15d;
            palette["CardDescriptionSize"] = 12d;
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

        internal static void StyleDialog(Window window)
        {
            if (Current != ThemeKind.Whale) return;
            window.SetResourceReference(Window.BackgroundProperty, "PageBrush");
            window.SetResourceReference(Window.ForegroundProperty, "InkBrush");
            window.Resources[typeof(Button)] = window.FindResource("ActionStyle");
        }

        internal static void Save()
        {
            Directory.CreateDirectory(BridgeClient.StateDirectory);
            File.WriteAllText(FilePath, Current.ToString());
        }
    }
}
