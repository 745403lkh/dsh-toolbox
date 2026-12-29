using System;
using System.Collections.Generic;
using System.Linq;

namespace WpfShell
{
    // One gate belongs to one view. A modal confirmation may pump dispatcher events,
    // so check the original profile and the page lease again immediately before action.
    internal sealed class MaintenanceCommandGate
    {
        private readonly PageLease lease;
        private readonly string profile;
        private readonly Func<string> currentProfile;
        private bool busy;
        internal MaintenanceCommandGate(PageLease lease, string profile, Func<string> currentProfile)
        { this.lease = lease; this.profile = profile; this.currentProfile = currentProfile; }
        internal bool IsCurrent => lease.IsCurrent && string.Equals(profile, currentProfile(), StringComparison.OrdinalIgnoreCase);
        internal bool TryRun(Action command)
        {
            if (busy || !IsCurrent) return false;
            busy = true;
            try { command(); return true; }
            finally { busy = false; }
        }
    }

    internal sealed record RepairItem(string Id, string Title, string Description);
    internal static class RepairPageModel
    {
        internal static IEnumerable<RepairItem> Filter(IEnumerable<RepairItem> items, string query)
        {
            string term = (query ?? "").Trim();
            return items.Where(item => term.Length == 0 || item.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                item.Description.Contains(term, StringComparison.OrdinalIgnoreCase));
        }
    }

    internal sealed record ManagedWebState(bool Running, bool Available, string Address)
    {
        internal bool CanStart => Available && !Running;
        internal bool CanStop => Running;
        internal bool CanOpen => Running && !string.IsNullOrEmpty(Address);
        internal static bool SameService(object confirmed, object current) => confirmed != null && ReferenceEquals(confirmed, current);
    }

    internal sealed record DshProcessIdentity(int Id, DateTime StartedUtc);

    internal sealed record InstallerIdentity(string Version, string Executable, bool Allowed)
    {
        internal bool Matches(InstallerIdentity current) => Allowed && current.Allowed &&
            string.Equals(Version, current.Version, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(Executable, current.Executable, StringComparison.OrdinalIgnoreCase);
    }
    internal sealed record InstallerFile(string Path, long Length, DateTime LastWriteUtc)
    {
        internal bool Matches(InstallerFile current) => current != null &&
            string.Equals(Path, current.Path, StringComparison.OrdinalIgnoreCase) &&
            Length == current.Length && LastWriteUtc == current.LastWriteUtc;
    }
}
