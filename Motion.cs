using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WpfShell
{
    internal static class Motion
    {
        internal static bool Enabled => DisplayOptions.Animate && SystemParameters.ClientAreaAnimation &&
            !SystemParameters.HighContrast;

        private static DoubleAnimation Ease(double from, double to, int milliseconds, int delay = 0) =>
            new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(milliseconds))
            {
                BeginTime = TimeSpan.FromMilliseconds(delay),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            };

        internal static void Lift(FrameworkElement element)
        {
            element.RenderTransform = Transform.Identity;
            if (!Enabled) return;
            var scale = new ScaleTransform(1.06, 1.06);
            element.RenderTransformOrigin = new Point(.5, .5);
            element.RenderTransform = scale;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, Ease(1, 1.06, 110));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, Ease(1, 1.06, 110));
        }

        internal static void SlideFrom(FrameworkElement element, Vector offset)
        {
            if (!Enabled || offset.LengthSquared < .25) return;
            var slide = new TranslateTransform();
            element.RenderTransform = slide;
            slide.BeginAnimation(TranslateTransform.XProperty, Ease(offset.X, 0, 165));
            slide.BeginAnimation(TranslateTransform.YProperty, Ease(offset.Y, 0, 165));
        }

        internal static void Enter(FrameworkElement element, double distance = 6)
        {
            if (!Enabled || !element.IsLoaded) return;
            element.BeginAnimation(UIElement.OpacityProperty, Ease(.55, 1, 155));
            if (element.RenderTransform != Transform.Identity && element.RenderTransform is not TranslateTransform) return;
            var slide = new TranslateTransform();
            element.RenderTransform = slide;
            slide.BeginAnimation(TranslateTransform.YProperty, Ease(distance, 0, 185));
        }

        internal static void Reset(FrameworkElement element)
        {
            element.BeginAnimation(UIElement.OpacityProperty, null);
            element.RenderTransform = Transform.Identity;
        }

        internal static void Dialog(Window window)
        {
            window.Loaded += delegate
            {
                if (window.Content is FrameworkElement body) Enter(body, 4);
            };
        }

        internal static void Attach(Button button, bool lift = false)
        {
            if (button.RenderTransform != Transform.Identity) return;
            var transform = new TranslateTransform();
            button.RenderTransform = transform;
            void Move(double to)
            {
                if (!Enabled || !button.IsEnabled) return;
                double from = transform.Y;
                transform.Y = to;
                transform.BeginAnimation(TranslateTransform.YProperty, Ease(from, to, to > 0 ? 65 : 130));
            }
            void Reset()
            {
                transform.BeginAnimation(TranslateTransform.YProperty, null);
                transform.Y = 0;
            }
            if (lift) button.MouseEnter += delegate { Move(-2); };
            button.MouseLeave += delegate { if (Enabled && button.IsEnabled) Move(0); else Reset(); };
            button.PreviewMouseLeftButtonDown += delegate { Move(1); };
            button.PreviewMouseLeftButtonUp += delegate { Move(lift && button.IsMouseOver ? -2 : 0); };
            button.LostMouseCapture += delegate { if (!button.IsMouseOver) Reset(); };
            button.IsEnabledChanged += delegate { if (!button.IsEnabled) Reset(); };
            button.Unloaded += delegate { Reset(); };
        }
    }
}
