using System;


namespace WpfShell
{
    internal enum MotionLevel { Off, Light, Standard, Enhanced }

    internal sealed record MotionPreferences(MotionLevel Level = MotionLevel.Standard, double Speed = 1,
        bool Transitions = true, bool Interactions = true, bool Springs = true, bool Decorations = true,
        bool PauseInBackground = true, bool Automatic = true)
    {
        internal static MotionPreferences FromSaved(MotionPreferences value, bool legacy)
        {
            value ??= new MotionPreferences(legacy ? MotionLevel.Standard : MotionLevel.Off);
            return value with
            {
                Level = Enum.IsDefined(value.Level) ? value.Level : MotionLevel.Standard,
                Speed = double.IsFinite(value.Speed) ? Math.Clamp(value.Speed, .5, 1.5) : 1
            };
        }

        internal (int Duration, int Delay, double Distance) Entry(MotionLevel effective, int order)
        {
            if (!Transitions || effective == MotionLevel.Off) return default;
            return effective switch
            {
                MotionLevel.Enhanced => (360, Math.Clamp(order, 0, 6) * 22, 24),
                MotionLevel.Standard => (225, 0, 10),
                _ => (95, 0, 0)
            };
        }

        internal MotionLevel Effective(bool windowsAnimation, bool highContrast, int tier, bool remote)
        {
            if (!windowsAnimation || highContrast || Level == MotionLevel.Off) return MotionLevel.Off;
            return Automatic && (tier == 0 || remote) ? MotionLevel.Light : Level;
        }
    }
}
