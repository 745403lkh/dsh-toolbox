using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using DshExternalTools;

namespace WpfShell
{
    internal static class PageControls
    {
        internal static Brush Ink => (Brush)Application.Current.FindResource("InkBrush");
        internal static Brush Muted => (Brush)Application.Current.FindResource("MutedBrush");
        internal static Brush Line => (Brush)Application.Current.FindResource("LineBrush");
        internal static Brush Accent => (Brush)Application.Current.FindResource("AccentInkBrush");
        internal static Brush Danger => Theme.Current == ThemeKind.Dark ? Brushes.LightSalmon : new SolidColorBrush(Color.FromRgb(180, 35, 24));
        internal static Brush Success => Theme.Current == ThemeKind.Dark ? Brushes.LightGreen : new SolidColorBrush(Color.FromRgb(22, 128, 60));

        internal static string T(string zh, string en) { return L.IsEnglish ? en : zh; }

        internal static TextBlock Heading(string text, double size = 16)
        {
            var title = new TextBlock { Text = text, FontSize = size };
            title.SetResourceReference(FrameworkElement.StyleProperty, "SectionHeading");
            return title;
        }

        internal static TextBlock Hint(string text)
        {
            var hint = new TextBlock { Text = text, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            return hint;
        }

        internal static Border Card(UIElement child, double top = 0)
        {
            var card = new Border { Margin = new Thickness(0, top, 0, 10), Child = child };
            card.SetResourceReference(FrameworkElement.StyleProperty, "PanelCard");
            return card;
        }

        internal static Button Btn(string text, Action click, bool primary = false)
        {
            Button button = new Button
            {
                Content = text,
                Height = 32,
                MinWidth = 86,
                Padding = new Thickness(12, 0, 12, 0),
                Margin = new Thickness(0, 0, 8, 8),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            button.SetResourceReference(FrameworkElement.StyleProperty, "ActionStyle");
            if (primary) button.FontWeight = FontWeights.SemiBold;
            if (primary)
            {
                button.SetResourceReference(Control.BackgroundProperty, "AccentBrush");
                button.SetResourceReference(Control.ForegroundProperty, "PrimaryTextBrush");
                button.SetResourceReference(Control.BorderBrushProperty, "AccentInkBrush");
            }
            Motion.Attach(button);
            button.Click += delegate { click(); };
            return button;
        }

        internal static StackPanel Page()
        {
            return new StackPanel { Margin = new Thickness(0) };
        }

        internal static void SearchShortcut(FrameworkElement page, TextBox box)
        {
            page.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != System.Windows.Input.Key.F || System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.Control) return;
                box.Focus();
                box.SelectAll();
                e.Handled = true;
            };
        }

        internal static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0") + " KB";
            return (bytes / (1024.0 * 1024.0)).ToString("0.0") + " MB";
        }
    }
}
