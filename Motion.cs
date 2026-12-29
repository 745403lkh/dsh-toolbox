using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WpfShell
{
    internal static class Motion
    {
        private static MotionPreferences Options => DisplayOptions.Effects;
        internal static MotionLevel Level => Options.Effective(SystemParameters.ClientAreaAnimation,
            SystemParameters.HighContrast, RenderCapability.Tier >> 16, SystemParameters.IsRemoteSession);
        internal static bool Enabled => Level != MotionLevel.Off;
        internal static bool Transitions => Enabled && Options.Transitions;
        internal static bool Interactions => Enabled && Options.Interactions;
        internal static bool Decorations => Level is MotionLevel.Standard or MotionLevel.Enhanced && Options.Decorations;
        private static bool Light => Level == MotionLevel.Light;

        internal static DoubleAnimation Ease(double from, double to, int milliseconds, bool spring = false)
        {
            bool pixel = Theme.Current == ThemeKind.MC;
            bool bounce = spring && !Light && Options.Springs;
            double duration = Light ? Math.Min(95, milliseconds) : milliseconds;
            if (Theme.Current == ThemeKind.BA) duration *= .88;
            return new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(duration / Options.Speed))
            {
                EasingFunction = pixel && !Light ? new PixelEase { EasingMode = EasingMode.EaseIn }
                    : bounce ? new SpringEase { EasingMode = EasingMode.EaseIn }
                    : new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            };
        }

        internal static void Lift(FrameworkElement element)
        {
            if (!Interactions || Light) return;
            var scale = new ScaleTransform(1.06, 1.06);
            element.RenderTransformOrigin = new Point(.5, .5);
            element.RenderTransform = scale;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, Ease(1, 1.06, 150, true));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, Ease(1, 1.06, 150, true));
        }

        internal static void SlideFrom(FrameworkElement element, Vector offset)
        {
            if (!Interactions || Light || offset.LengthSquared < .25) return;
            var slide = new TranslateTransform();
            element.RenderTransform = slide;
            slide.BeginAnimation(TranslateTransform.XProperty, Ease(offset.X, 0, 210, true));
            slide.BeginAnimation(TranslateTransform.YProperty, Ease(offset.Y, 0, 210, true));
        }

        internal static void Enter(FrameworkElement element, double distance = 6)
        {
            if (!Transitions || !element.IsLoaded) return;
            double opacity = (double)element.GetAnimationBaseValue(UIElement.OpacityProperty);
            element.BeginAnimation(UIElement.OpacityProperty, Ease(opacity * (Light ? .84 : .62), opacity, 160));
            if (Light || distance == 0 || element.RenderTransform != Transform.Identity &&
                element.RenderTransform is not TranslateTransform) return;
            var move = new TranslateTransform();
            element.RenderTransform = move;
            var axis = Theme.Current == ThemeKind.BA ? TranslateTransform.XProperty : TranslateTransform.YProperty;
            move.BeginAnimation(axis, Ease(Level == MotionLevel.Enhanced ? distance * 1.4 : distance, 0, 215));
        }

        // Delay the motion, not navigation. The new view owns input immediately.
        internal static void Reveal(FrameworkElement element, int order = 0, bool returning = false)
        {
            Reset(element);
            var entry = Options.Entry(Level, order);
            if (entry.Duration == 0) return;
            var opacity = (double)element.GetAnimationBaseValue(UIElement.OpacityProperty);
            var fade = Ease(opacity * (Light ? .84 : .18), opacity, entry.Duration * 3 / 4);
            // A keyframe at the start of the delay prevents a one-frame flash.
            DoubleAnimationUsingKeyFrames Delayed(DoubleAnimation curve)
            {
                var hold = TimeSpan.FromMilliseconds(entry.Delay / Options.Speed);
                var animation = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
                animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(curve.From.Value, TimeSpan.Zero));
                animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(curve.From.Value, hold));
                animation.KeyFrames.Add(new EasingDoubleKeyFrame(curve.To.Value,
                    hold + curve.Duration.TimeSpan, curve.EasingFunction));
                return animation;
            }
            element.BeginAnimation(UIElement.OpacityProperty, Delayed(fade));
            if (entry.Distance == 0 || element.RenderTransform != Transform.Identity) return;
            var slide = new TranslateTransform();
            element.RenderTransform = slide;
            slide.BeginAnimation(returning ? TranslateTransform.YProperty : TranslateTransform.XProperty,
                Delayed(Ease(entry.Distance, 0, entry.Duration)));
        }

        internal static void Reset(FrameworkElement element)
        {
            element.BeginAnimation(UIElement.OpacityProperty, null);
            if (element.RenderTransform is TranslateTransform) element.RenderTransform = Transform.Identity;
        }

        internal static void Dialog(Window window)
        {
            window.Loaded -= OnDialogLoaded;
            window.Loaded += OnDialogLoaded;
        }

        private static void OnDialogLoaded(object sender, RoutedEventArgs args)
        {
            if (!Transitions || ((Window)sender).Content is not FrameworkElement body) return;
            Enter(body, 0);
            if (Light || body.RenderTransform != Transform.Identity) return;
            var scale = new ScaleTransform();
            body.RenderTransformOrigin = new Point(.5, .5);
            body.RenderTransform = scale;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, Ease(.975, 1, 210, true));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, Ease(.975, 1, 210, true));
        }

        internal static void Attach(Button button, bool lift = false)
        {
            if (button.RenderTransform != Transform.Identity) return;
            var scale = new ScaleTransform();
            var slide = new TranslateTransform();
            var transforms = new TransformGroup();
            transforms.Children.Add(scale);
            transforms.Children.Add(slide);
            button.RenderTransformOrigin = new Point(.5, .5);
            button.RenderTransform = transforms;
            void Reset()
            {
                slide.BeginAnimation(TranslateTransform.YProperty, null);
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                slide.Y = 0;
                scale.ScaleX = scale.ScaleY = 1;
            }
            void Move(bool pressed, bool hover)
            {
                if (!Interactions || !button.IsEnabled) { Reset(); return; }
                double y = pressed ? 1 : lift && hover && !Light ? (Level == MotionLevel.Enhanced ? -4 : -2) : 0;
                double k = pressed && !Light ? (lift ? .985 : .97) : 1;
                int duration = pressed ? 75 : 165;
                var vertical = Ease(slide.Y, y, duration, !pressed);
                var zoom = Ease(scale.ScaleX, k, duration, !pressed);
                slide.Y = y;
                scale.ScaleX = scale.ScaleY = k;
                slide.BeginAnimation(TranslateTransform.YProperty, vertical);
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, zoom);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, zoom);
            }
            if (lift) button.MouseEnter += delegate { Move(button.IsPressed, true); };
            button.MouseLeave += delegate { Move(false, false); };
            button.PreviewMouseLeftButtonDown += delegate { Move(true, true); };
            button.PreviewMouseLeftButtonUp += delegate { Move(false, button.IsMouseOver); };
            button.LostMouseCapture += delegate { Move(false, button.IsMouseOver); };
            button.IsEnabledChanged += delegate { if (!button.IsEnabled) Reset(); };
            button.Unloaded += delegate { Reset(); };
        }
    }
}
