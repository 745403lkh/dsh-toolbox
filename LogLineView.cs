using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace WpfShell
{
    public sealed class LogLineView : TextBlock
    {
        internal record Entry(string Line, string Query);

        public LogLineView()
        {
            DataContextChanged += (_, e) =>
            {
                Inlines.Clear();
                if (e.NewValue is not Entry item) return;
                var line = item.Line;
                Foreground = line.Contains("ERROR", StringComparison.OrdinalIgnoreCase)
                    ? Theme.Current == ThemeKind.Dark ? Brushes.LightSalmon : Brushes.Firebrick
                    : line.Contains("WARN", StringComparison.OrdinalIgnoreCase)
                    ? Theme.Current == ThemeKind.Dark ? Brushes.Gold : Brushes.DarkGoldenrod
                    : (Brush)Application.Current.FindResource("InkBrush");
                int match = item.Query.Length == 0 ? -1 : line.IndexOf(item.Query, StringComparison.OrdinalIgnoreCase);
                if (match < 0) { Text = line; return; }
                Inlines.Add(new Run(line[..match]));
                Inlines.Add(new Run(line.Substring(match, item.Query.Length)) { Background = Brushes.Khaki, Foreground = Brushes.Black });
                Inlines.Add(new Run(line[(match + item.Query.Length)..]));
            };
        }
    }
}
