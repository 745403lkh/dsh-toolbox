using System;
using System.Windows.Media.Animation;

namespace WpfShell
{
    // Closed form of a damped spring, normalized to finish at the exact destination.
    internal sealed class SpringEase : EasingFunctionBase
    {
        protected override System.Windows.Freezable CreateInstanceCore() => new SpringEase();
        internal static double Sample(double t)
        {
            static double Response(double x) => 1 - Math.Exp(-7 * x) *
                (Math.Cos(6 * x) + 7.0 / 6 * Math.Sin(6 * x));
            return Response(t) / Response(1);
        }
        protected override double EaseInCore(double t) => Sample(t);
    }

    internal sealed class PixelEase : EasingFunctionBase
    {
        protected override System.Windows.Freezable CreateInstanceCore() => new PixelEase();
        protected override double EaseInCore(double t) => Math.Floor(t * 6) / 6;
    }
}
