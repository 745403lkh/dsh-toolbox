using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using WpfShell;

internal static class JournalChecks
{
    private const string Log = "session.v4.jsonl.zstd";
    private const int ExitCode = 73;

    private sealed class Fixture
    {
        public string Root, Home, History, Project, Recipient, Source, Target, Index, Original, MoveParent;
        public string MoveTarget => Path.Combine(MoveParent, "project");
        public string MovedStore => Path.Combine(Home, "sessions", SessionEditorService.EncodeWorkspacePath(MoveTarget), "s");
        public SessionEditorService Editor => new SessionEditorService(Home, History);
    }

    private static string SecondRoot(string root) => Path.Combine(
        Environment.GetEnvironmentVariable("DSH_TEST_SECOND_VOLUME") ?? throw new InvalidOperationException("Missing second volume"),
        "journal-" + Path.GetFileName(root) + "-" + Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(root)))[..12]);
    private static string HistoryPath(string root, string operation) => operation == "cross-delete"
        ? Path.Combine(SecondRoot(root), "history") : Path.Combine(root, "history");
    private static string ParentPath(string root, string operation) => operation == "cross-relocate"
        ? Path.Combine(SecondRoot(root), "new-parent") : Path.Combine(root, "new-parent");

    private static Fixture Create(string root, string operation)
    {
        string Make(string relative) => Directory.CreateDirectory(Path.Combine(root, relative)).FullName;
        var f = new Fixture
        {
            Root = root, Home = Make("home"), History = Directory.CreateDirectory(HistoryPath(root, operation)).FullName,
            Project = Make("project"), Recipient = Make("recipient"),
            MoveParent = Directory.CreateDirectory(ParentPath(root, operation)).FullName
        };
        Make("home/storages");
        File.WriteAllText(Path.Combine(f.Project, "notes.txt"), "project fixture");
        f.Index = f.Editor.WorkspaceJsonPath;
        f.Original = JsonSerializer.Serialize(new {
            unit = new { name = "workspace", version = 2 },
            global = new { workspaceIds = new[] { "a", "b" }, archivedSessionIds = new[] { "s" } },
            tables = new { environments = new Dictionary<string, object>(), workspaces = new {
                a = new { path = f.Project, title = "A", sessionIds = new[] { "s" } },
                b = new { path = f.Recipient, title = "B", sessionIds = Array.Empty<string>() }
            } }
        });
        File.WriteAllText(f.Index, f.Original);
        f.Source = Make(Path.Combine("home", "sessions", SessionEditorService.EncodeWorkspacePath(f.Project), "s"));
        f.Target = Path.Combine(f.Home, "sessions", SessionEditorService.EncodeWorkspacePath(f.Recipient), "s");
        Directory.CreateDirectory(Path.Combine(f.Source, "empty"));
        File.WriteAllText(Path.Combine(f.Source, "test.txt"), "fixture data");
        if (operation == "cross-delete")
            for (int i = 0; i < 30; i++) File.WriteAllText(Path.Combine(f.Source, $"file-{i:D2}.txt"), "copy fixture" + i);
        SessionRepairService.WriteEventsForEdit(Path.Combine(f.Source, Log), [new JsonObject {
            ["type"] = "session", ["id"] = "s", ["cwd"] = f.Project }]);
        return f;
    }

    internal static int CrashChild(string root, string checkpoint, string operation)
    {
        var f = Create(root, operation);
        var editor = f.Editor;
        if (operation == "restore") editor.DeleteSession("a", "s");
        editor.SessionJournalCheckpoint = stage =>
        {
            if (stage == checkpoint) Environment.Exit(ExitCode); // real process termination: no exception/finally
        };
        switch (operation)
        {
            case "move": editor.MoveSession("a", "b", "s"); break;
            case "copy": editor.CopySession("a", "b", "s"); break;
            case "delete":
            case "cross-delete": editor.DeleteSession("a", "s"); break;
            case "restore": editor.RestoreDeleted(editor.DeletedSessions().Single()); break;
            case "duplicate": editor.DuplicateWorkspace("a", "Copy", f.MoveTarget, null); break;
            case "relocate":
            case "cross-relocate": editor.MigrateWorkspace(editor.ListWorkspaces().Single(w => w.Id == "a"), Path.GetDirectoryName(f.MoveTarget)!, default); break;
            default: throw new InvalidOperationException(operation);
        }
        return 1; // checkpoint must actually have been reached
    }

    private static Fixture Crash(string root, string checkpoint, string operation = "move")
    {
        string executable = Environment.ProcessPath ?? throw new InvalidOperationException("Missing executable");
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
        if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(Assembly.GetEntryAssembly()!.Location);
        start.ArgumentList.Add("--journal-crash-fixture");
        start.ArgumentList.Add(root);
        start.ArgumentList.Add(checkpoint);
        start.ArgumentList.Add(operation);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Failed to start test process");
        var errors = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(30000))
        {
            process.Kill();
            throw new TimeoutException("Fixture crash process timed out.");
        }
        if (process.ExitCode != ExitCode) throw new InvalidOperationException(
            $"Fixture did not exit at {checkpoint}: {process.ExitCode}. {errors.GetAwaiter().GetResult()}");
        // Reconstruct paths from the fixture without touching its disk content.
        var home = Path.Combine(root, "home");
        var project = Path.Combine(root, "project");
        var recipient = Path.Combine(root, "recipient");
        var history = HistoryPath(root, operation);
        var editor = new SessionEditorService(home, history);
        return new Fixture { Root = root, Home = home, History = history, Project = project, Recipient = recipient, MoveParent = ParentPath(root, operation),
            Source = Path.Combine(home, "sessions", SessionEditorService.EncodeWorkspacePath(project), "s"),
            Target = Path.Combine(home, "sessions", SessionEditorService.EncodeWorkspacePath(recipient), "s"),
            Index = editor.WorkspaceJsonPath,
            Original = File.ReadAllText(Path.Combine(history, editor.History().First(name =>
                operation == "restore" ? name.EndsWith("-restore-session") : operation is "relocate" or "cross-relocate" ? name.EndsWith("-relink") : operation == "duplicate" ? name.EndsWith("-copy-workspace") :
                name.EndsWith("-move-session") || name.EndsWith("-copy-session") || name.EndsWith("-remove-sessions")), "workspace.json")) };
    }

    private static bool Rejected(Action act)
    {
        try { act(); return false; }
        catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException) { return true; }
    }

    private static bool SourceIntact(Fixture f) =>
        File.Exists(Path.Combine(f.Source, Log)) && File.ReadAllText(Path.Combine(f.Source, "test.txt")) == "fixture data" &&
        Directory.Exists(Path.Combine(f.Source, "empty"));

    internal static void Run(string root, Action<bool, string> check)
    {
        foreach (string phase in new[] { "begin", "publish-intent", "published", "stash-intent", "stashed", "index-intent" })
        {
            Fixture f = Crash(Path.Combine(root, phase), phase);
            var editor = f.Editor;
            check(editor.HasPendingSessionEdit && Rejected(() => editor.RenameWorkspace(
                editor.ListWorkspaces().First(x => x.Id == "a"), "changed")),
                "journal blocks workspace writes after process exit at " + phase);
            bool committed = editor.RecoverPendingSessionEdit();
            check(!committed && !editor.HasPendingSessionEdit && SourceIntact(f) &&
                !Path.Exists(f.Target) && File.ReadAllText(f.Index) == f.Original,
                "exact rollback after real process exit at " + phase);
        }

        Fixture done = Crash(Path.Combine(root, "committed"), "index-committed");
        var saved = done.Editor;
        check(saved.HasPendingSessionEdit && saved.RecoverPendingSessionEdit() && !saved.HasPendingSessionEdit &&
            !Path.Exists(done.Source) && File.Exists(Path.Combine(done.Target, Log)) &&
            saved.ListSessions(saved.ListWorkspaces().Single(x => x.Id == "b")).Single().Id == "s",
            "restart acknowledges a completed index commit without moving the session back");

        Fixture deleted = Crash(Path.Combine(root, "deleted"), "stashed", "delete");
        check(deleted.Editor.DeletedSessions().Length == 1 &&
            Rejected(() => deleted.Editor.PurgeDeleted(deleted.Editor.DeletedSessions()[0])),
            "an interrupted deletion cannot be purged before recovery");
        check(!deleted.Editor.RecoverPendingSessionEdit() && SourceIntact(deleted) &&
            deleted.Editor.DeletedSessions().Length == 0, "interrupted deletion restores the session and removes live trash entry");

        Fixture conflict = Crash(Path.Combine(root, "conflict"), "stashed");
        File.WriteAllText(Path.Combine(conflict.Target, "test.txt"), "external owner's edit");
        check(Rejected(() => conflict.Editor.RecoverPendingSessionEdit()) &&
            conflict.Editor.HasPendingSessionEdit && !Path.Exists(conflict.Source) &&
            File.ReadAllText(Path.Combine(conflict.Target, "test.txt")) == "external owner's edit",
            "conflict is detected before changing any sibling recovery directory");

        Fixture index = Crash(Path.Combine(root, "changed-index"), "stashed");
        File.WriteAllText(index.Index, index.Original + " ");
        check(Rejected(() => index.Editor.RecoverPendingSessionEdit()) &&
            index.Editor.HasPendingSessionEdit && File.ReadAllText(index.Index) == index.Original + " " &&
            !Path.Exists(index.Source) && File.Exists(Path.Combine(index.Target, Log)),
            "restart retains a changed index and all recovery evidence");

        Fixture restoring = Crash(Path.Combine(root, "restoring"), "restored", "restore");
        check(restoring.Editor.HasPendingSessionEdit && !restoring.Editor.RecoverPendingSessionEdit() &&
            !Path.Exists(restoring.Source) && restoring.Editor.DeletedSessions().Length == 1 &&
            File.ReadAllText(restoring.Index) == restoring.Original, "interrupted trash restore returns data to the original recovery entry");
        restoring.Editor.RestoreDeleted(restoring.Editor.DeletedSessions().Single());
        check(SourceIntact(restoring) && !restoring.Editor.HasPendingSessionEdit,
            "trash restore can be retried after rollback without duplicate sessions");

        Fixture restoreCommitted = Crash(Path.Combine(root, "restore-committed"), "index-committed", "restore");
        check(restoreCommitted.Editor.RecoverPendingSessionEdit() && SourceIntact(restoreCommitted) &&
            restoreCommitted.Editor.DeletedSessions().Length == 0, "a committed trash restore is verified without reverting it");

        foreach (string phase in new[] { "published", "project-move", "index-intent" })
        {
            Fixture moved = Crash(Path.Combine(root, "relocate-" + phase), phase, "relocate");
            check(moved.Editor.HasPendingSessionEdit && !moved.Editor.RecoverPendingSessionEdit() &&
                !moved.Editor.HasPendingSessionEdit && SourceIntact(moved) &&
                File.ReadAllText(Path.Combine(moved.Project, "notes.txt")) == "project fixture" &&
                !Path.Exists(moved.MoveTarget) && !Path.Exists(moved.MovedStore) &&
                File.ReadAllText(moved.Index) == moved.Original, "same-volume migration rolls back at " + phase);
        }

        Fixture migrationDone = Crash(Path.Combine(root, "relocate-committed"), "index-committed", "relocate");
        check(migrationDone.Editor.RecoverPendingSessionEdit() &&
            !Path.Exists(migrationDone.Project) && SourceIntact(migrationDone) &&
            File.ReadAllText(Path.Combine(migrationDone.MoveTarget, "notes.txt")) == "project fixture" &&
            File.Exists(Path.Combine(migrationDone.MovedStore, Log)),
            "restart confirms committed migration and preserves prior session store");

        Fixture migrationConflict = Crash(Path.Combine(root, "relocate-conflict"), "project-move", "relocate");
        File.WriteAllText(Path.Combine(migrationConflict.MoveTarget, "notes.txt"), "external change");
        check(Rejected(() => migrationConflict.Editor.RecoverPendingSessionEdit()) &&
            migrationConflict.Editor.HasPendingSessionEdit && !Path.Exists(migrationConflict.Project) &&
            File.ReadAllText(Path.Combine(migrationConflict.MoveTarget, "notes.txt")) == "external change",
            "project migration recovery refuses changed project data without rolling back sibling steps");

        foreach (string phase in new[] { "project-published", "published", "index-intent" })
        {
            Fixture duplicate = Crash(Path.Combine(root, "duplicate-" + phase), phase, "duplicate");
            check(duplicate.Editor.HasPendingSessionEdit && !duplicate.Editor.RecoverPendingSessionEdit() &&
                SourceIntact(duplicate) && File.Exists(Path.Combine(duplicate.Project, "notes.txt")) &&
                !Path.Exists(duplicate.MoveTarget) && !Directory.Exists(Path.GetDirectoryName(duplicate.MovedStore)) &&
                File.ReadAllText(duplicate.Index) == duplicate.Original,
                "full workspace copy rolls back after process exit at " + phase);
        }
        Fixture duplicateDone = Crash(Path.Combine(root, "duplicate-committed"), "index-committed", "duplicate");
        bool duplicateCommitted = duplicateDone.Editor.RecoverPendingSessionEdit();
        var copyWorkspace = duplicateDone.Editor.ListWorkspaces().Single(w => w.Title == "Copy");
        var copySession = duplicateDone.Editor.ListSessions(copyWorkspace).Single();
        check(duplicateCommitted && SourceIntact(duplicateDone) && copySession.Id != "s" &&
            File.ReadAllText(Path.Combine(duplicateDone.MoveTarget, "notes.txt")) == "project fixture",
            "committed workspace copy retains original project and verifies a fresh session ID");

        string second = Environment.GetEnvironmentVariable("DSH_TEST_SECOND_VOLUME");
        if (!string.IsNullOrEmpty(second) && Directory.Exists(second) &&
            WorkspaceFormat.VolumeRoot(second) != WorkspaceFormat.VolumeRoot(root))
        {
            var external = new List<string>();
            Fixture CrossCrash(string label, string phase, string operation)
            {
                var fixture = Path.Combine(root, label);
                external.Add(SecondRoot(fixture));
                return Crash(fixture, phase, operation);
            }
            try
            {
                foreach (string phase in new[] { "project-archive", "project-published", "published", "index-intent" })
                {
                    Fixture moved = CrossCrash("cross-relocate-" + phase, phase, "cross-relocate");
                    check(moved.Editor.HasPendingSessionEdit && !moved.Editor.RecoverPendingSessionEdit() &&
                        !moved.Editor.HasPendingSessionEdit && SourceIntact(moved) &&
                        File.ReadAllText(Path.Combine(moved.Project, "notes.txt")) == "project fixture" &&
                        !Path.Exists(moved.MoveTarget) && !Path.Exists(moved.MovedStore) &&
                        File.ReadAllText(moved.Index) == moved.Original,
                        "real second-volume migration recovers after process exit at " + phase);
                }
                Fixture crossed = CrossCrash("cross-relocate-committed", "index-committed", "cross-relocate");
                check(crossed.Editor.RecoverPendingSessionEdit() && SourceIntact(crossed) &&
                    Directory.GetDirectories(Path.GetDirectoryName(crossed.Project)!, "project.before-move-*").Length == 1 &&
                    File.ReadAllText(Path.Combine(crossed.MoveTarget, "notes.txt")) == "project fixture",
                    "committed real second-volume migration retains both archive and target");
                Fixture both = CrossCrash("cross-delete-copied", "cross-copy-complete", "cross-delete");
                check(SourceIntact(both) && both.Editor.HasPendingSessionEdit && !both.Editor.RecoverPendingSessionEdit() &&
                    SourceIntact(both) && both.Editor.DeletedSessions().Length == 0 &&
                    File.ReadAllText(both.Index) == both.Original, "verified cross-volume duplicate is preserved without leaving a live trash entry");
                Fixture partial = CrossCrash("cross-delete-partial", "cross-copy-progress", "cross-delete");
                check(SourceIntact(partial) && partial.Editor.HasPendingSessionEdit &&
                    Rejected(() => partial.Editor.RecoverPendingSessionEdit()) && partial.Editor.HasPendingSessionEdit &&
                    SourceIntact(partial) && File.ReadAllText(partial.Index) == partial.Original,
                    "half-written cross-volume copy blocks automatic recovery and preserves both original and evidence");
            }
            finally
            {
                // Every name is a child created only by this fixture beneath the explicitly designated test volume.
                foreach (string directory in external)
                    if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        Fixture copy = Crash(Path.Combine(root, "copy"), "published", "copy");
        check(!copy.Editor.RecoverPendingSessionEdit() && SourceIntact(copy) &&
            !copy.Editor.HasPendingSessionEdit &&
            copy.Editor.ListSessions(copy.Editor.ListWorkspaces().Single(x => x.Id == "b")).Count == 0,
            "crashed copy does not expose a new indexed session");
    }
}
