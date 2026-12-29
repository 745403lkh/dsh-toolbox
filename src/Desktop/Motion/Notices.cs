using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace WpfShell
{
    public partial class MainWindow
    {
        internal static void Notify(string text)
        {
            if (Application.Current.MainWindow is not MainWindow window || string.IsNullOrWhiteSpace(text)) return;
            window.ShowNotice(text);
        }

        internal void ShowNotice(string text)
        {
            while (Notices.Children.Count >= 3) Notices.Children.RemoveAt(0);
            var message = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 13,
                FontWeight = FontWeights.SemiBold, Margin = new Thickness(18, 10, 18, 8) };
            message.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryTextBrush");
            var progress = new Border { Height = 2, Opacity = .74, Margin = new Thickness(10, 0, 10, 1) };
            progress.SetResourceReference(Border.BackgroundProperty, "PrimaryTextBrush");
            var scale = new ScaleTransform();
            progress.RenderTransform = scale;
            var content = new StackPanel();
            content.Children.Add(message);
            content.Children.Add(progress);
            var card = new Border { Child = content, HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 6, 0, 0) };
            card.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            card.SetResourceReference(Border.CornerRadiusProperty, "ModuleRadius");
            System.Windows.Automation.AutomationProperties.SetLiveSetting(card, System.Windows.Automation.AutomationLiveSetting.Polite);
            System.Windows.Automation.AutomationProperties.SetName(card, text);
            var timer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(60)
            };
            var watch = new System.Diagnostics.Stopwatch();
            double duration = Math.Clamp(2500 + text.Length * 45, 3000, 8000);
            void Dismiss()
            {
                timer.Stop();
                watch.Stop();
                if (!Motion.Transitions || !card.IsVisible) { Notices.Children.Remove(card); return; }
                var fade = Motion.Ease(card.Opacity, 0, 135);
                fade.Completed += delegate { Notices.Children.Remove(card); };
                card.BeginAnimation(OpacityProperty, fade);
            }
            timer.Tick += delegate
            {
                double left = Math.Max(0, 1 - watch.Elapsed.TotalMilliseconds / duration);
                if (Motion.Transitions) scale.ScaleX = left;
                else progress.Visibility = Visibility.Hidden;
                if (left <= 0) Dismiss();
            };
            card.MouseEnter += delegate { watch.Stop(); timer.Stop(); };
            card.MouseLeave += delegate { if (card.IsLoaded && watch.Elapsed.TotalMilliseconds < duration) { watch.Start(); timer.Start(); } };
            card.MouseLeftButtonUp += (_, e) => { e.Handled = true; Dismiss(); };
            card.Loaded += delegate { Motion.Enter(card, 10); watch.Start(); timer.Start(); };
            card.Unloaded += delegate { timer.Stop(); watch.Stop(); };
            Notices.Children.Add(card);
        }
    }
}
