using System;

namespace WpfShell
{
    internal sealed record BridgeCenterTarget(string Profile, string Fingerprint, string Version,
        bool Installed, bool Intact, bool Migrate, bool Missing = false, bool Standalone = false);

    internal static class BridgeCenterRules
    {
        internal static bool CanReinstall(BridgeCenterTarget target, string bundled) => target != null &&
            BridgeReleaseVersion.CanReplace(target.Version, bundled);

        internal static bool CanInstall(BridgeCenterTarget target, string bundled)
        {
            if (target == null || !BridgeReleaseVersion.IsValid(bundled)) return false;
            if ((!target.Installed || target.Missing) && target.Version == null) return true;
            if (!BridgeReleaseVersion.CanReplace(target.Version, bundled)) return false;
            if (BridgeReleaseVersion.IsSame(target.Version, bundled)) return !target.Installed || !target.Intact;
            return true;
        }

        internal static bool CanRemove(BridgeCenterTarget target) => target is { Installed: true, Standalone: false };

        internal static bool SameTarget(BridgeCenterTarget a, BridgeCenterTarget b) =>
            a != null && b != null && string.Equals(a.Profile, b.Profile, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(a.Fingerprint, b.Fingerprint, StringComparison.Ordinal) && a.Version == b.Version &&
            a.Installed == b.Installed && a.Intact == b.Intact && a.Migrate == b.Migrate && a.Missing == b.Missing && a.Standalone == b.Standalone;

        internal static bool CanExecute(BridgeCenterTarget confirmed, BridgeCenterTarget current, int dshProcesses) =>
            dshProcesses == 0 && SameTarget(confirmed, current);
    }

    internal sealed class BridgeCenterLoads
    {
        private int version;
        private bool closed;
        internal int Begin() => ++version;
        internal bool IsCurrent(int ticket) => !closed && ticket == version;
        internal void Close() { closed = true; version++; }
    }
}
