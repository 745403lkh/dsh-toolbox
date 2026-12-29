using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace WpfShell
{
    public partial class MainWindow
    {
        private int markerRevision;

        private void PositionMarker(bool animate)
        {
            int revision = ++markerRevision;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (revision != markerRevision || !IsLoaded) return;
                bool narrow = NarrowRail.IsVisible;
                var panel = narrow ? RailButtons : Navigation;
                var marker = narrow ? CompactMarker : FullMarker;
                var target = panel.Children.OfType<Button>().FirstOrDefault(b => b.Tag as string == activeId);
                if (target == null || !target.IsVisible || target.ActualHeight <= 0)
                {
                    marker.Visibility = Visibility.Hidden;
                    return;
                }
                var point = target.TranslatePoint(new Point(0, target.ActualHeight / 2), (UIElement)marker.Parent);
                double top = Math.Round(point.Y - marker.Height / 2);
                var transform = marker.RenderTransform as TranslateTransform;
                bool travel = animate && marker.IsVisible && transform != null && Motion.Transitions &&
                    Motion.Level != MotionLevel.Light;
                double from = transform?.Y ?? top;
                // In BA the moving indicator sits inside the selected row, including in icon-only mode.
                double left = Theme.Current == ThemeKind.BA ? point.X + 3 - marker.Margin.Left : 0;
                transform = new TranslateTransform(left, top);
                marker.RenderTransform = transform;
                marker.CornerRadius = new CornerRadius(Theme.Current == ThemeKind.MC ? 0 : 2);
                marker.Visibility = Visibility.Visible;
                if (travel) transform.BeginAnimation(TranslateTransform.YProperty, Motion.Ease(from, top, 215, true));
            }));
        }

        private void OnSystemDisplayChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName is not (nameof(SystemParameters.ClientAreaAnimation) or nameof(SystemParameters.HighContrast))) return;
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(() => OnSystemDisplayChanged(sender, args)); return; }
            UpdateDecorations();
            PositionMarker(false);
        }

        private void UpdateDecorations()
        {
            LightA.BeginAnimation(OpacityProperty, null);
            LightB.BeginAnimation(OpacityProperty, null);
            WaveCrest.RenderTransform = Transform.Identity;
            BannerMascot.RenderTransform = Transform.Identity;
            if (!Motion.Decorations || !IsVisible || WindowState == WindowState.Minimized ||
                (!IsActive && DisplayOptions.Effects.PauseInBackground)) return;
            DoubleAnimation Loop(double from, double to, double seconds) =>
                new DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds / DisplayOptions.Effects.Speed))
                {
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
                    AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever
                };
            if (Theme.Current == ThemeKind.BA)
            {
                LightA.BeginAnimation(OpacityProperty, Loop(.2, .5, 2.4));
                LightB.BeginAnimation(OpacityProperty, Loop(.5, .2, 2.4));
            }
            else if (Theme.Current == ThemeKind.Whale && HomeView.IsVisible && Motion.Level == MotionLevel.Enhanced)
            {
                var drift = new TranslateTransform();
                WaveCrest.RenderTransform = drift;
                drift.BeginAnimation(TranslateTransform.YProperty, Loop(0, 8, 2.8));
                var bob = new TranslateTransform();
                BannerMascot.RenderTransform = bob;
                bob.BeginAnimation(TranslateTransform.YProperty, Loop(0, -6, 2.2));
            }
        }
    }
}
