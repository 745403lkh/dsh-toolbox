using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace WpfShell
{
    public partial class HudWindow
    {
        // Work areas are in physical pixels. Only convert the delta, never a monitor's origin.
        internal static double EdgeDelta(double start, double end, double low, double high, double scale)
        {
            double near = low - start, far = high - end;
            double delta = Math.Abs(near) <= Math.Abs(far) ? near : far;
            return Math.Abs(delta) <= 10 * scale ? delta / scale : 0;
        }

        private void SnapToWorkArea()
        {
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) || WindowState != WindowState.Normal) return;
            var top = PointToScreen(new Point());
            var bottom = PointToScreen(new Point(ActualWidth, ActualHeight));
            var dpi = VisualTreeHelper.GetDpi(this);
            var center = new System.Drawing.Point((int)((top.X + bottom.X) / 2), (int)((top.Y + bottom.Y) / 2));
            var area = System.Windows.Forms.Screen.FromPoint(center).WorkingArea;
            double dx = EdgeDelta(top.X, bottom.X, area.Left, area.Right, dpi.DpiScaleX);
            double dy = EdgeDelta(top.Y, bottom.Y, area.Top, area.Bottom, dpi.DpiScaleY);
            if (dx != 0) Left += dx;
            if (dy != 0) Top += dy;
        }
    }
}
