using System;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;

namespace WpfShell
{
    internal static class DisplayOptions
    {
        private static readonly double[] Factors = { .9, 1, 1.1, 1.25 };
        private static string Location => Path.Combine(BridgeClient.StateDirectory, "window.json");
        internal static int Index { get; private set; } = 1;
        internal static MotionPreferences Effects { get; set; } = new();
        internal static bool Animate => Effects.Level != MotionLevel.Off;
        internal static bool CompactRail { get; set; }
        internal static bool HideRecentSessions { get; set; }
        internal static bool Reading { get; set; } = true;
        internal static double LeftShare { get; set; } = .5;
        internal static double[] ColumnWidths { get; set; } = Array.Empty<double>();
        private record Bounds(int Scale, double Left, double Top, double Width, double Height, bool Maximized,
            bool CompactRail = false, bool Reading = true, double LeftShare = .5, double[] ColumnWidths = null, bool Animate = true,
            MotionPreferences Effects = null, bool HideRecentSessions = false);

        internal static void Apply(Window window, int index)
        {
            Index = index >= 0 && index < Factors.Length ? index : 1;
            var area = SystemParameters.WorkArea;
            double factor = Math.Min(Factors[Index], Math.Min(area.Width / 1000, area.Height / 620));
            window.MinWidth = 1000 * factor;
            window.MinHeight = 620 * factor;
            if (window is MainWindow shell) shell.WorkspaceSurface.LayoutTransform = new ScaleTransform(factor, factor);
        }

        internal static void LoadEffects()
        {
            var saved = Read();
            Effects = MotionPreferences.FromSaved(saved?.Effects, saved?.Animate ?? true);
        }

        private static Bounds Read()
        {
            Bounds saved = null;
            try { if (File.Exists(Location)) saved = JsonSerializer.Deserialize<Bounds>(File.ReadAllText(Location)); }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
            return saved;
        }

        internal static void Restore(Window window)
        {
            var saved = Read();
            Apply(window, saved?.Scale ?? 1);
            var area = SystemParameters.WorkArea;
            window.Width = Math.Clamp(saved?.Width ?? window.Width, window.MinWidth, Math.Max(area.Width, window.MinWidth));
            window.Height = Math.Clamp(saved?.Height ?? window.Height, window.MinHeight, Math.Max(area.Height, window.MinHeight));
            if (saved == null) return;
            Effects = MotionPreferences.FromSaved(saved.Effects, saved.Animate);
            CompactRail = saved.CompactRail;
            HideRecentSessions = saved.HideRecentSessions;
            Reading = saved.Reading;
            LeftShare = saved.LeftShare is >= .32 and <= .68 ? saved.LeftShare : .5;
            if (saved.ColumnWidths is { Length: 4 }) ColumnWidths = saved.ColumnWidths;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = Math.Clamp(saved.Left, area.Left, Math.Max(area.Left, area.Right - window.Width));
            window.Top = Math.Clamp(saved.Top, area.Top, Math.Max(area.Top, area.Bottom - window.Height));
            if (saved.Maximized) window.WindowState = WindowState.Maximized;
        }

        internal static void Save(Window window)
        {
            var r = window.RestoreBounds;
            if (r.IsEmpty || !double.IsFinite(r.Left + r.Top + r.Width + r.Height)) return;
            try
            {
                Directory.CreateDirectory(BridgeClient.StateDirectory);
                File.WriteAllText(Location, JsonSerializer.Serialize(new Bounds(Index, r.Left, r.Top, r.Width, r.Height,
                    window.WindowState == WindowState.Maximized, CompactRail, Reading, LeftShare, ColumnWidths, Animate, Effects, HideRecentSessions)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
