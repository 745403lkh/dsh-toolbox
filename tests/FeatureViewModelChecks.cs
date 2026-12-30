using DshExternalTools;
using WpfShell;

internal static class FeatureViewModelChecks
{
    internal static void Run()
    {
        static void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException(name);
            Console.WriteLine("PASS feature model: " + name);
        }

        var review = new RestoreReviewModel(new[] {
            new ReviewItem(ReviewKind.Add, "config.json", "profile/config.json"),
            new ReviewItem(ReviewKind.Replace, "session.log", "example/session.log"),
            new ReviewItem(ReviewKind.Same, "same.txt", "example/same.txt"),
            new ReviewItem(ReviewKind.Enable, "demo-plugin", "package.json")
        });
        Check(review.FileChanges == 2 && review.Filter(ReviewFilter.Changes, "").Length == 2 &&
            review.Filter(ReviewFilter.Plugins, " Demo- ").Single().Kind == ReviewKind.Enable,
            "preview separates plugin actions from files");
        Check(review.Filter(ReviewFilter.Replace, "EXAMPLE").Length == 1 &&
            review.Filter(ReviewFilter.Same, "absent").Length == 0 && review.FileChanges == 2,
            "filtering by directory does not change the approved scope");
        Check(new RestoreReviewModel(new[] { new ReviewItem(ReviewKind.Same, "file", "") }).FileChanges == 0,
            "matching snapshots have no write action");
        var lease = new PageLease();
        Check(FeaturePageRules.CanCommit(lease, "D:/profile", "d:/PROFILE") &&
            !FeaturePageRules.CanCommit(lease, "D:/profile", "D:/another") &&
            !FeaturePageRules.CanCommit(lease, null, null), "confirmation is bound to profile");
        lease.End();
        Check(!FeaturePageRules.CanCommit(lease, "D:/profile", "D:/profile"), "stale page cannot commit after dialog");

        var paths = new[] { "D:/a", "D:/b" };
        var config = FeaturePageRules.Preset(BackupMode.Config, paths);
        var standard = FeaturePageRules.Preset(BackupMode.Standard, paths);
        var full = FeaturePageRules.Preset(BackupMode.Full, paths);
        var hamster = FeaturePageRules.Preset(BackupMode.Hamster, paths);
        Check(config.IncludeConfig && config.IncludeSettings && !config.IncludeSessions && !config.IncludeWorkspaceIndex &&
            !FeaturePageRules.RequiresLiveDataWarning(config), "config-only preset excludes session data");
        Check(standard.IncludeSessions && !standard.IncludeWorkspaces && standard.Workspaces.Count == 0 &&
            FeaturePageRules.RequiresLiveDataWarning(standard), "standard preset protects live data");
        Check(full.IncludeLinkedSources && full.IncludeWorkspaces && !full.IncludeNodeModules && full.Workspaces.SequenceEqual(paths) &&
            hamster.IncludeNodeModules && hamster.IncludeRuntime && hamster.IncludeBrowserEngine && hamster.IncludeCache && hamster.IncludeLogs,
            "full and hamster presets use explicit workspace list");
        var a = new BundleInfo { Name = "example", DependencySpec = "^1.0.0" };
        var b = new BundleInfo { Name = "other", DependencySpec = "^1.0.0" };
        var updates = new Dictionary<string, PluginUpdateState>(StringComparer.OrdinalIgnoreCase)
        {
            ["example"] = new() { Checked = true, Updatable = true, Compatible = true, LatestVersion = "1.2.0" },
            ["other"] = new() { Checked = true, Updatable = true, Compatible = false, LatestVersion = "1.2.0" }
        };
        var plan = PluginUpdatePlan.Compatible(new[] { a, a, b }, updates);
        updates["example"].LatestVersion = "9.0.0";
        Check(plan.Targets.Count == 1 && plan.Targets[0].Name == "example" && plan.Targets[0].Version == "1.2.0" &&
            plan.Skipped.SequenceEqual(new[] { "other" }), "batch confirmed version remains stable and duplicates are skipped");
    }
}
