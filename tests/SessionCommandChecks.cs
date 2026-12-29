using System;
using System.Linq;
using System.Threading;
using WpfShell;

internal static class SessionCommandChecks
{
    internal static void Run()
    {
        static void Check(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException(label);
            Console.WriteLine("PASS session command: " + label);
        }

        var install = Path.GetFullPath("fixture-dsh");
        var exe = Path.Combine(install, "DeepSeek Harness.exe");
        Check(WorkspaceChangePlan.InsideInstallation(install, exe) &&
            WorkspaceChangePlan.InsideInstallation(Path.Combine(install, "..", "fixture-dsh", "project"), exe),
            "desktop installation root and nested destinations require a second confirmation");
        Check(!WorkspaceChangePlan.InsideInstallation(install + "-projects", exe) &&
            !WorkspaceChangePlan.InsideInstallation(Path.Combine(install, "..", "projects"), exe) &&
            !WorkspaceChangePlan.InsideInstallation(install, null), "sibling paths and missing desktop install");
        if (OperatingSystem.IsWindows())
            Check(WorkspaceChangePlan.InsideInstallation(install.ToUpperInvariant(), exe), "Windows installation path ignores case");
        Check(SessionPaneLayout.Batch(0, 2) == (true, 2) && SessionPaneLayout.Batch(3, 0) == (false, 3) &&
            SessionPaneLayout.Batch(2, 1).Count == 0 && SessionPaneLayout.Batch(0, 0).Count == 0,
            "batch direction requires selection on exactly one side");
        Check(SessionPaneLayout.For(true, 840, 680).Rail > 0 && SessionPaneLayout.For(true, 650, 680).Rail == 0,
            "reader keeps a workspace picker on narrow windows");
        Check(SessionPaneLayout.For(false, 980, 720).Rail == 0 &&
            SessionPaneLayout.For(true, 840, 680).Height > SessionPaneLayout.For(false, 840, 680).Height,
            "organizer reserves space for batch controls");
        Check(SessionPaneLayout.For(true, 680, 340).Height >= 164 &&
            SessionPaneLayout.For(true, 850, 920).Height > SessionPaneLayout.For(true, 850, 740).Height,
            "session pane scales with available height");
        Check(SessionPaneLayout.RestoreSelection(true, 0, 1) && !SessionPaneLayout.RestoreSelection(true, 0, 2) &&
            !SessionPaneLayout.RestoreSelection(true, 1, 1) && SessionPaneLayout.RestoreSelection(false, 1, 2),
            "reader never inherits a batch or a target-side selection");

        var a = new SessionEditWorkspace { Id = "a", Path = "D:/a", Title = "A", SessionCount = 2, IndexedIds = new[] { "s1", "s2" } };
        var b = new SessionEditWorkspace { Id = "b", Path = "D:/b", Title = "B", IndexedIds = Array.Empty<string>() };
        var hit = SessionLink.Resolve(new[] { a, b }, "s1");
        Check(hit != null && hit.WorkspaceId == "a" && hit.Matches(new[] { a, b }), "exact session link");
        Check(SessionLink.Resolve(new[] { a }, "S1") == null && SessionLink.Resolve(new[] { a }, "../s1") == null,
            "no fuzzy or path based navigation");
        b.IndexedIds = new[] { "s1" };
        Check(!hit.Matches(new[] { a, b }), "ambiguous session ownership blocks navigation");
        b.IndexedIds = Array.Empty<string>();
        a.Path = "D:/reassigned";
        Check(!hit.Matches(new[] { a }), "changed workspace invalidates link");
        a.Path = "D:/a";
        var results = new[] {
            new SessionHit(hit, "S1 review", "Alpha", DateTime.Today),
            new SessionHit(new SessionLink("a", a.Path, "s2"), "s1", "Alpha", DateTime.Now) };
        Check(SessionHit.Search(results, "s1").First().Link == hit &&
            SessionHit.Search(results, "alpha review").Single().Link == hit &&
            !SessionHit.Search(results, "beta").Any(), "exact ID outranks title and combined search uses workspace");
        var recentWorkspace = new SessionEditWorkspace { Id = "r", Path = "D:/r",
            IndexedIds = new[] { "one", "two", "three", "four", "archived", "unknown", "duplicate" } };
        var otherWorkspace = new SessionEditWorkspace { Id = "o", Path = "D:/o", IndexedIds = new[] { "duplicate" } };
        SessionRecentCandidate Candidate(string id, int day, bool? archived) => new(
            new SessionHit(new SessionLink("r", "D:/r", id), null, "R", new DateTime(2026, 1, day)), archived);
        var recent = SessionHit.Recent(new[] { recentWorkspace, otherWorkspace }, new[] {
            Candidate("one", 1, false), Candidate("two", 2, false), Candidate("three", 3, false),
            Candidate("four", 4, false), Candidate("archived", 8, true), Candidate("unknown", 9, null),
            Candidate("duplicate", 10, false), Candidate("orphan", 11, false) }, default);
        Check(recent.Select(x => x.Link.SessionId).SequenceEqual(new[] { "four", "three", "two" }),
            "recent uses only uniquely indexed unarchived sessions, newest three first");
        Check(SessionHit.DisplayTitle("one", null) == "one" && SessionHit.DisplayTitle("one", "  ") == "one" &&
            SessionHit.DisplayTitle("one", "Explicit") == "Explicit", "missing explicit title uses session ID");
        using (var cancelled = new CancellationTokenSource())
        {
            cancelled.Cancel();
            bool stopped = false;
            try { SessionHit.Recent(new[] { recentWorkspace }, Array.Empty<SessionRecentCandidate>(), cancelled.Token); }
            catch (OperationCanceledException) { stopped = true; }
            Check(stopped, "recent selection respects cancellation");
        }
        var selected = new[] { "s1", "s1", "s2" };
        Check(SessionCommandPlan.TryCreate(SessionCommandKind.CopySelected, a, b, selected, out var plan) == SessionPlanError.None &&
            plan.Count == 2 && plan.Copy && !plan.WholeWorkspace && plan.TargetName == "B", "normalize selected sessions once");
        a.Path = "D:/changed"; a.IndexedIds[0] = "replaced"; b.Title = "changed"; selected[0] = "other";
        int calls = 0;
        var result = plan.Execute((from, to, ids, copy, progress, confirm) =>
        {
            calls++;
            Check(from.Path == "D:/a" && from.IndexedIds[0] == "s1" && to.Title == "B" &&
                ids.SequenceEqual(new[] { "s1", "s2" }) && copy && confirm == null,
                "execution sees immutable original confirmation, not live UI data");
            return new SessionEditResult { Count = 2 };
        });
        bool refused = false;
        try { plan.Execute((_, _, _, _, _, _) => { calls++; return new SessionEditResult(); }); }
        catch (InvalidOperationException) { refused = true; }
        Check(result.Count == 2 && calls == 1 && refused, "a confirmed plan cannot execute twice");

        Check(SessionCommandPlan.TryCreate(SessionCommandKind.MoveSelected, a, a, selected, out _) == SessionPlanError.SameWorkspace &&
            SessionCommandPlan.TryCreate(SessionCommandKind.MoveSelected, a, null, selected, out _) == SessionPlanError.MissingWorkspace &&
            SessionCommandPlan.TryCreate(SessionCommandKind.DeleteSelected, a, b, Array.Empty<string>(), out _) == SessionPlanError.EmptySelection,
            "invalid source, target or selection never creates a write plan");
        SessionCommandPlan.TryCreate(SessionCommandKind.DeleteWorkspace, a, b, null, out var deletion);
        Check(deletion.WholeWorkspace && !deletion.Copy && deletion.Count == a.SessionCount, "whole-workspace delete binds membership and has no target");
        deletion.Execute((from, to, ids, copy, progress, confirm) =>
        {
            Check(to == null && ids == null && !copy && from.IndexedIds.SequenceEqual(new[] { "replaced", "s2" }),
                "whole deletion invokes confirmed service with no subset override");
            return new SessionEditResult { Count = 2 };
        });
        SessionCommandPlan.TryCreate(SessionCommandKind.CopyWorkspace, a, b, null, out var whole);
        Func<int, string[], bool> confirm = (_, _) => true;
        whole.Execute((_, _, ids, copy, progress, supplied) =>
        {
            Check(ids == null && copy && ReferenceEquals(supplied, confirm), "only whole copy receives partial-copy approval callback");
            return new SessionEditResult();
        }, confirmSkip: confirm);

        var change = new WorkspaceChangePlan(WorkspaceChangeKind.Duplicate, a, "D:/destination", " New name ");
        string capturedPath = a.Path;
        a.Path = "D:/later";
        bool mismatch = false;
        try { change.Execute(WorkspaceChangeKind.Migrate, (_, _, _) => true); }
        catch (InvalidOperationException) { mismatch = true; }
        Check(mismatch && change.Execute(WorkspaceChangeKind.Duplicate, (workspace, destination, title) =>
            workspace.Path == capturedPath && destination == "D:/destination" && title == "New name"),
            "workspace command preserves confirmed path and title and refuses another operation type");
        bool repeated = false;
        try { change.Execute(WorkspaceChangeKind.Duplicate, (_, _, _) => true); }
        catch (InvalidOperationException) { repeated = true; }
        Check(repeated && SessionCommandPlan.TryCreate((SessionCommandKind)999, a, b, selected, out _) == SessionPlanError.InvalidCommand,
            "workspace command consumes its approval and rejects unknown command types");

        var gate = new SessionWriteGate();
        var first = new PageLease();
        var second = new PageLease();
        using var active = gate.Begin(first);
        Check(active != null && gate.IsBusy && active.CanPublish && gate.Begin(first) == null, "one profile editor write at a time");
        first.End();
        Check(!active.CanPublish && gate.IsBusy && gate.Begin(second) == null,
            "refresh suppresses old callbacks without releasing an in-flight accepted write");
        active.Dispose();
        using var next = gate.Begin(second);
        Check(next != null && next.CanPublish && gate.Begin(first) == null, "new view may write only after previous operation settles");
        next.Dispose();
        Check(!gate.IsBusy && !next.CanPublish, "completion releases write slot exactly once");
    }
}
