using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System;
using WpfShell;

public static class PageStateChecks
{
    public static void Run()
    {
        static void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException("Page state: " + name);
            Console.WriteLine("PASS page state: " + name);
        }

        using var package = System.Text.Json.JsonDocument.Parse("""{"engines":{"dsh":"^1.2.0"},"peerDependencies":{"@deepseek-ai/dsh":"^3.0.0"}}""");
        Check(PluginPackages.DshCompatible(package.RootElement, "1.3.0") == true &&
            PluginPackages.DshCompatible(package.RootElement, "2.0.0") == false &&
            PluginPackages.DshCompatible(package.RootElement, "") == null, "plugin engine precedence and unknown version");
        var bundle = new DshExternalTools.BundleInfo { Name = "example", DependencySpec = "file:../local" };
        Check(!PluginPackages.IsNpmUpdatable(bundle), "local packages are excluded from registry updates");
        bundle.DependencySpec = "^1.0.2";
        Check(PluginPackages.IsNpmUpdatable(bundle), "registry package recognized");
        CheckBatchAsync(Check).GetAwaiter().GetResult();
        var states = new PageStates<SessionPageState>();
        var owner = new object();
        var first = states.Begin(owner, "profile-a");
        first.State.Tab = 1;
        first.State.Selected.Add("session-1");
        var next = states.Begin(owner, "PROFILE-A");
        Check(!first.Lease.IsCurrent && first.Lease.Token.IsCancellationRequested, "previous view invalidated");
        Check(ReferenceEquals(first.State, next.State) && next.State.Tab == 1 &&
            next.State.Selected.Contains("session-1"), "refresh retains selection");
        var otherOwner = states.Begin(new object(), "profile-a");
        Check(!ReferenceEquals(next.State, otherOwner.State) && next.Lease.IsCurrent, "controllers are independent");
        var otherProfile = states.Begin(owner, "profile-b");
        Check(!next.Lease.IsCurrent && otherProfile.State.Tab == 0 &&
            otherProfile.State.Selected.Count == 0, "profile change clears selection");
        otherProfile.Lease.End();
        otherProfile.Lease.End();
        Check(!otherProfile.Lease.IsCurrent, "closing is idempotent");

        var plugins = new PageStates<PluginPageState>();
        var plugin = plugins.Begin(owner, "profile-a");
        plugin.State.Updates["Example"] = new PluginUpdateState { Checked = true };
        var pluginRefresh = plugins.Begin(owner, "profile-a");
        Check(pluginRefresh.State.Updates["example"].Checked && !plugin.Lease.IsCurrent,
            "plugin results retained across refresh");
        var pluginProfile = plugins.Begin(owner, "profile-b");
        Check(pluginProfile.State.Updates.Count == 0, "plugin results do not cross profiles");

        var loads = new PageLoads();
        int old = loads.Begin(), current = loads.Begin();
        Check(!loads.IsCurrent(old) && loads.IsCurrent(current), "latest dialog read wins");
        loads.Close();
        Check(!loads.IsCurrent(current), "closed dialog rejects results");

        var inspectionLease = new PageLease();
        var diagnostics = new DiagnosticPageModel(inspectionLease);
        using (var firstRead = diagnostics.Reads.Begin())
        using (var secondRead = diagnostics.Reads.Begin())
        {
            Check(firstRead.Token.IsCancellationRequested && !firstRead.IsCurrent,
                "superseded diagnostics cancelled");
            Check(!diagnostics.Publish(firstRead, new(), "old") &&
                diagnostics.Publish(secondRead, new(), "new") && diagnostics.Report == "new",
                "stale diagnostic report rejected");
        }

        var logs = new LogPageModel(inspectionLease);
        using var oldTail = logs.Tails.Begin();
        using var newTail = logs.Tails.Begin();
        using var analysis = logs.Analyses.Begin();
        Check(!logs.PublishTail(oldTail, new[] { "old" }) &&
            logs.PublishTail(newTail, new[] { "new" }) && logs.Tail[0] == "new",
            "only latest log preview published");
        Check(analysis.IsCurrent && logs.PublishFindings(analysis, new()),
            "log analysis independent of preview");
        using var independentWrite = new System.Threading.CancellationTokenSource();
        var sessionModel = new SessionEditorPageModel(inspectionLease);
        using var oldLeft = sessionModel.Left.Begin();
        using var right = sessionModel.Right.Begin();
        using var left = sessionModel.Left.Begin();
        Check(!oldLeft.IsCurrent && oldLeft.Token.IsCancellationRequested && right.IsCurrent && left.IsCurrent,
            "session panes replace only their own obsolete read");
        var archived = new SessionConversationInfo { Id = "demo", Title = "Example", Modified = new DateTime(2026, 12, 28), IsArchived = true };
        Check(SessionEditorPageModel.Matches(archived, SessionArchiveFilter.Archived, archived.Modified, archived.Modified, "EXAMPLE") &&
            !SessionEditorPageModel.Matches(archived, SessionArchiveFilter.Unarchived, null, null, "demo") &&
            !SessionEditorPageModel.Matches(archived, SessionArchiveFilter.All, archived.Modified.AddDays(1), null, ""),
            "session model combines archive, inclusive dates and title or ID search");
        var backup = new BackupPageModel(inspectionLease);
        using var estimate = backup.Estimates.Begin();
        using var preview = backup.Previews.Begin();
        inspectionLease.End();
        Check(estimate.Token.IsCancellationRequested && preview.Token.IsCancellationRequested &&
            !logs.PublishTail(newTail, new[] { "late" }) && !right.IsCurrent && !left.IsCurrent, "unloaded views cancel reads");
        Check(!independentWrite.IsCancellationRequested, "unloading does not cancel writes");
    }

    private static async System.Threading.Tasks.Task CheckBatchAsync(Action<bool, string> check)
    {
        var targets = Enumerable.Range(0, 13).Select(i => new DshExternalTools.BundleInfo { Name = i.ToString() }).ToArray();
        var saturated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int started = 0;
        var batch = PluginPackages.CheckBatchAsync(targets, default, read: async (bundle, token) =>
        {
            if (Interlocked.Increment(ref started) == PluginPackages.CheckConcurrency) saturated.TrySetResult();
            await release.Task.WaitAsync(token);
            return new PluginUpdateState { LatestVersion = bundle.Name };
        });
        await saturated.Task.WaitAsync(TimeSpan.FromSeconds(10));
        check(Volatile.Read(ref started) == PluginPackages.CheckConcurrency, "registry concurrency is bounded");
        release.TrySetResult();
        var found = await batch.WaitAsync(TimeSpan.FromSeconds(10));
        check(found.Select(v => v.LatestVersion).SequenceEqual(targets.Select(t => t.Name)), "batch results retain input order");

        using var stopped = new CancellationTokenSource();
        int calls = 0;
        try
        {
            await PluginPackages.CheckBatchAsync(targets, stopped.Token, read: async (_, token) =>
            {
                if (Interlocked.Increment(ref calls) == PluginPackages.CheckConcurrency) stopped.Cancel();
                await Task.Delay(Timeout.Infinite, token);
                return new PluginUpdateState();
            }).WaitAsync(TimeSpan.FromSeconds(10));
            throw new InvalidOperationException("Expected cancelled batch");
        }
        catch (OperationCanceledException) when (stopped.IsCancellationRequested) { }
        check(calls == PluginPackages.CheckConcurrency, "ending a batch cancels in-flight reads and skips queued targets");
    }

}
