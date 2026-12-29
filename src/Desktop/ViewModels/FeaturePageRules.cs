using System;
using System.Collections.Generic;
using System.Linq;
using DshExternalTools;

namespace WpfShell
{
    internal static class FeaturePageRules
    {
        internal static bool CanCommit(PageLease lease, string approvedProfile, string currentProfile) =>
            lease.IsCurrent && !string.IsNullOrEmpty(approvedProfile) &&
            string.Equals(approvedProfile, currentProfile, StringComparison.OrdinalIgnoreCase);

        internal static bool RequiresLiveDataWarning(BackupOptions options) =>
            options.Mode == BackupMode.Standard || options.Mode == BackupMode.Full ||
            options.Mode == BackupMode.Hamster ||
            (options.Mode == BackupMode.Custom && (options.IncludeSessions || options.IncludeWorkspaces));

        internal static BackupOptions Preset(BackupMode mode, IEnumerable<string> workspaces)
        {
            var result = new BackupOptions { Mode = mode };
            if (mode == BackupMode.Custom) return result;
            bool config = mode == BackupMode.Config;
            bool full = mode == BackupMode.Full || mode == BackupMode.Hamster;
            bool hamster = mode == BackupMode.Hamster;
            result.IncludeSessions = result.IncludeAttachments = result.IncludePluginData = result.IncludeWorkspaceIndex = !config;
            result.IncludeLinkedSources = result.IncludeWorkspaces = full;
            result.IncludeNodeModules = result.IncludeBrowserEngine = result.IncludeRuntime = result.IncludeCache = result.IncludeLogs = hamster;
            if (full) result.Workspaces = workspaces.ToList();
            return result;
        }
    }

    internal sealed record PluginUpdateTarget(string Name, string Version);
    internal sealed class PluginUpdatePlan
    {
        internal IReadOnlyList<PluginUpdateTarget> Targets { get; }
        internal IReadOnlyList<string> Skipped { get; }
        private PluginUpdatePlan(List<PluginUpdateTarget> targets, List<string> skipped)
        {
            Targets = targets.AsReadOnly();
            Skipped = skipped.AsReadOnly();
        }

        internal static PluginUpdatePlan Compatible(IEnumerable<BundleInfo> bundles,
            IReadOnlyDictionary<string, PluginUpdateState> updates)
        {
            var targets = new List<PluginUpdateTarget>();
            var skipped = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (BundleInfo bundle in bundles)
            {
                if (!PluginPackages.IsNpmUpdatable(bundle) || !seen.Add(bundle.Name) ||
                    !updates.TryGetValue(bundle.Name, out var state) || !state.Checked ||
                    !state.Updatable || !string.IsNullOrEmpty(state.Error)) continue;
                if (state.Compatible != true || string.IsNullOrWhiteSpace(state.LatestVersion))
                    skipped.Add(bundle.Name);
                else
                    targets.Add(new PluginUpdateTarget(bundle.Name, state.LatestVersion));
            }
            return new PluginUpdatePlan(targets, skipped);
        }
    }
}
