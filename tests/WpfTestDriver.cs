using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

internal static class WpfTestDriver
{
    internal static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T item) yield return item;
            foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }

    internal static void WaitUntil(Func<bool> ready, [CallerArgumentExpression(nameof(ready))] string condition = "")
    {
        var watch = Stopwatch.StartNew();
        while (!ready())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(5))
                throw new TimeoutException("WPF did not reach " + condition);
            var frame = new DispatcherFrame();
            var poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(25) };
            poll.Tick += (_, _) => frame.Continue = false;
            poll.Start();
            try { Dispatcher.PushFrame(frame); }
            finally { poll.Stop(); }
        }
    }
}
