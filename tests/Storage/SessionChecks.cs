using System.Text.Json;
using System.Text.Json.Nodes;
using DshExternalTools;
using WpfShell;

static class SessionChecks
{
    const string Log = "session.v4.jsonl.zstd";
    static bool Refused(Action act)
    {
        try { act(); return false; }
        catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException
            or UnauthorizedAccessException or OperationCanceledException) { return true; }
    }

    public static void Run(string root, Action<bool, string> check)
    {
        string Dir(string rel) => Directory.CreateDirectory(Path.Combine(root, rel)).FullName;
        string archiveHome = Dir("archive-home"), archiveProject = Dir("archive-project");
        var archiveEditor = new SessionEditorService(archiveHome, Dir("archive-history"));
        Dir("archive-home/storages");
        var archiveIndex = JsonSerializer.Serialize(new
        {
            unit = new { name = "workspace", version = 2 },
            global = new { workspaceIds = new[] { "archive" }, archivedSessionIds = new[] { "session-archived", "stale" } },
            tables = new { workspaces = new { archive = new { path = archiveProject, title = "Archive fixture", sessionIds = new[] { "session-active", "session-archived" } } } }
        });
        File.WriteAllText(archiveEditor.WorkspaceJsonPath, archiveIndex);
        foreach (var id in new[] { "session-active", "session-archived" })
        {
            var folder = Directory.CreateDirectory(Path.Combine(archiveHome, "sessions", SessionEditorService.EncodeWorkspacePath(archiveProject), id)).FullName;
            SessionRepairService.WriteEventsForEdit(Path.Combine(folder, Log), [new JsonObject { ["type"] = "session", ["id"] = id, ["cwd"] = archiveProject }]);
        }
        var archiveWorkspace = archiveEditor.ListWorkspaces().Single();
        var archiveSessions = archiveEditor.ListSessions(archiveWorkspace);
        check(archiveSessions.Count == 2 && archiveSessions.Count(s => s.MatchesArchiveFilter(SessionArchiveFilter.All)) == 2, "all sessions include archived and active");
        check(archiveSessions.Single(s => s.MatchesArchiveFilter(SessionArchiveFilter.Archived)).Id == "session-archived", "archived filter reads DSH global archivedSessionIds");
        check(archiveSessions.Single(s => s.MatchesArchiveFilter(SessionArchiveFilter.Unarchived)).Id == "session-active", "unarchived filter excludes archived sessions");
        check(File.ReadAllText(archiveEditor.WorkspaceJsonPath) == archiveIndex, "archive filters never rewrite workspace index");
        var archiveRoot = JsonNode.Parse(archiveIndex).AsObject();
        archiveRoot["global"].AsObject().Remove("archivedSessionIds");
        File.WriteAllText(archiveEditor.WorkspaceJsonPath, archiveRoot.ToJsonString());
        check(archiveEditor.ListSessions(archiveWorkspace).All(s => s.IsArchived == false), "legacy index without archival list defaults to unarchived");
        archiveRoot["global"]["archivedSessionIds"] = "invalid";
        File.WriteAllText(archiveEditor.WorkspaceJsonPath, archiveRoot.ToJsonString());
        check(archiveEditor.ListSessions(archiveWorkspace).All(s => s.IsArchived == null && s.MatchesArchiveFilter(SessionArchiveFilter.All) && !s.MatchesArchiveFilter(SessionArchiveFilter.Archived) && !s.MatchesArchiveFilter(SessionArchiveFilter.Unarchived)), "malformed archive status is unknown, not misclassified");

        string project = Dir("project"), parent = Dir("destination"), home = Dir("home"), history = Dir("history");
        string target = Path.Combine(parent, "project");
        string Store(string path) => Path.Combine(home, "sessions", SessionEditorService.EncodeWorkspacePath(path));
        var editor = new SessionEditorService(home, history);
        var other = new SessionEditorService(home, history);
        Dir("home/storages");
        var original = JsonSerializer.Serialize(new {
            unit = new { name = "workspace", version = 2 },
            global = new { workspaceIds = new[] { "a" }, pinnedSessionIds = new[] { "s" } },
            tables = new { workspaces = new { a = new { path = project, title = "A", sessionIds = new[] { "s" } } } }
        });
        File.WriteAllText(editor.WorkspaceJsonPath, original);
        string session = Directory.CreateDirectory(Path.Combine(Store(project), "s")).FullName;
        string log = Path.Combine(session, Log);
        SessionRepairService.WriteEventsForEdit(log, [new JsonObject { ["type"] = "session", ["id"] = "s", ["cwd"] = project }]);
        var bytes = File.ReadAllBytes(log);
        bool Intact() => File.Exists(log) && File.ReadAllBytes(log).SequenceEqual(bytes) &&
            File.ReadAllText(editor.WorkspaceJsonPath) == original && Directory.Exists(project) && !Path.Exists(target);
        var ws = editor.ListWorkspaces().Single();
        ManifestStore.Running = 1;
        check(Refused(() => editor.MigrateWorkspace(ws, parent, default)) && Intact(), "migration waits for DSH");
        ManifestStore.Running = 0;
        check(Refused(() => editor.MigrateWorkspace(ws, parent, new CancellationToken(true))) && Intact(),
            "cancel before migration makes no changes");
        Directory.CreateDirectory(Store(target));
        check(Refused(() => editor.MigrateWorkspace(ws, parent, default)) && Intact() && Directory.Exists(Store(target)),
            "occupied session store rolls back the project move");
        Directory.Delete(Store(target));
        using (File.Open(log, FileMode.Open, FileAccess.Read, FileShare.None))
            check(Refused(() => editor.MigrateWorkspace(ws, parent, default)) && Directory.Exists(project) &&
                !Path.Exists(target) && !Path.Exists(Store(target)), "exclusive session lock prevents project publication");
        check(Intact(), "locked log and original index survive migration failure");
        if (!OperatingSystem.IsWindows())
        {
            string storage = Path.GetDirectoryName(editor.WorkspaceJsonPath);
            var mode = File.GetUnixFileMode(storage);
            try
            {
                File.SetUnixFileMode(storage, UnixFileMode.UserRead | UnixFileMode.UserExecute);
                if (Environment.UserName != "root")
                    check(Refused(() => editor.MigrateWorkspace(ws, parent, default)) && Intact() && !Path.Exists(Store(target)),
                        "permission failure at index commit rolls back project and published sessions");
            }
            finally { File.SetUnixFileMode(storage, mode); }
        }
        using var cancel = new CancellationTokenSource();
        int checks = 0;
        ManifestStore.BeforeCheck = () => { if (++checks == 2) cancel.Cancel(); };
        bool cancelled = false;
        try { editor.MigrateWorkspace(ws, parent, cancel.Token); }
        catch (OperationCanceledException) { cancelled = true; }
        finally { ManifestStore.BeforeCheck = null; }
        check(cancelled && Intact() && !Path.Exists(Store(target)), "late cancellation leaves neither sessions nor project published");
        if (!cancelled) return;

        checks = 0;
        string concurrent = Path.Combine(target, "keep.txt");
        ManifestStore.BeforeCheck = () =>
        {
            if (++checks != 2) return;
            Directory.CreateDirectory(target);
            File.WriteAllText(concurrent, "new owner");
        };
        try
        {
            check(Refused(() => editor.MigrateWorkspace(ws, parent, default)) && Directory.Exists(project) &&
                File.ReadAllText(concurrent) == "new owner" && !Path.Exists(Store(target)),
                "destination created during staging survives without being merged or replaced");
        }
        finally { ManifestStore.BeforeCheck = null; }
        Directory.Move(target, Path.Combine(parent, "occupied"));

        var changed = original + " ";
        check(Refused(() => editor.EditSessions("a", null, ["s"], false, (_, _) =>
            File.WriteAllText(editor.WorkspaceJsonPath, changed))) && File.Exists(log) &&
            File.ReadAllText(editor.WorkspaceJsonPath) == changed, "external index change survives session rollback");
        File.WriteAllText(editor.WorkspaceJsonPath, original);
        editor.DeleteSession("a", "s");
        string bin = editor.DeletedSessions().Single();
        Directory.CreateDirectory(session);
        check(Refused(() => editor.RestoreDeleted(bin)) && editor.DeletedSessions().Contains(bin),
            "occupied session keeps the deleted copy recoverable");
        Directory.Delete(session);
        if (!OperatingSystem.IsWindows())
        {
            Directory.Delete(Store(project));
            var outside = Dir("outside");
            Directory.CreateSymbolicLink(Store(project), outside);
            try
            {
                check(Refused(() => editor.RestoreDeleted(bin)) && !Directory.EnumerateFileSystemEntries(outside).Any()
                    && editor.DeletedSessions().Contains(bin), "trash restore never writes through a linked session parent");
            }
            finally { Directory.Delete(Store(project)); }
        }
        editor.RestoreDeleted(bin);
        check(File.Exists(log) && editor.DeletedSessions().Length == 0, "retry after conflict restores exactly one copy");
        bool blocked = false;
        try
        {
            editor.DeleteWorkspace("a", (_, _) =>
            {
                blocked = Refused(() => other.PurgeDeleted(other.DeletedSessions().Single()));
                throw new OperationCanceledException();
            });
        }
        catch (OperationCanceledException) { }
        check(blocked && File.Exists(log) && File.ReadAllBytes(log).SequenceEqual(bytes) && editor.ListWorkspaces().Single().SessionCount == 1,
            "another instance cannot purge the only rollback copy during deletion");
        string before = File.ReadAllText(editor.WorkspaceJsonPath);
        File.WriteAllText(Path.Combine(root, "interrupt-fixture"), "");
        using (var child = System.Diagnostics.Process.Start(StorageChild.StartInfo("--interrupt-delete", root)))
        {
            if (!child.WaitForExit(15000)) { child.Kill(); throw new TimeoutException(); }
            check(child.ExitCode == 42 && !File.Exists(log) && File.ReadAllText(editor.WorkspaceJsonPath) == before,
                "process exit after stashing data leaves original workspace index");
        }
        bin = editor.DeletedSessions().Single();
        var conflicting = JsonNode.Parse(before);
        conflicting["tables"]["workspaces"]["a"]["title"] = "another edit";
        File.WriteAllText(editor.WorkspaceJsonPath, conflicting.ToJsonString());
        check(Refused(() => other.RestoreDeleted(bin)) && editor.DeletedSessions().Contains(bin) && !File.Exists(log),
            "a conflicting index blocks interrupted deletion recovery");
        File.WriteAllText(editor.WorkspaceJsonPath, before);
        bool recovered = !Refused(() => other.RestoreDeleted(bin));
        check(recovered && File.ReadAllBytes(log).SequenceEqual(bytes) && editor.DeletedSessions().Length == 0 &&
            File.ReadAllText(editor.WorkspaceJsonPath) == before, "restore interrupted deletion without duplicating IDs or changing index");
        if (!recovered) return;
        editor.DeleteWorkspace("a", null);
        check(editor.ListWorkspaces().Count == 0, "deleting last workspace leaves an empty table");
        other.RestoreDeleted(other.DeletedSessions().Single());
        check(editor.ListWorkspaces().Single().Id == "a" && File.ReadAllBytes(log).SequenceEqual(bytes),
            "restore a session after deleting the last workspace");

        for (int i = 0; i < 4; i++)
        {
            editor.DeleteSession("a", "s");
            editor.RestoreDeleted(editor.DeletedSessions().Single());
        }
        check(editor.History().Count(name => name.EndsWith("-restore-session")) == 6,
            "rapid repeated restores retain distinct legacy history entries");
        string projectFile = Path.Combine(project, "notes.txt");
        File.WriteAllText(projectFile, "original");
        before = File.ReadAllText(editor.WorkspaceJsonPath);
        using (var child = System.Diagnostics.Process.Start(StorageChild.StartInfo("--interrupt-move", root)))
        {
            if (!child.WaitForExit(15000)) { child.Kill(); throw new TimeoutException(); }
            bool preserved = child.ExitCode == 43 && File.Exists(projectFile) && File.ReadAllText(projectFile) == "original" &&
                !Path.Exists(target) && !Path.Exists(Store(target)) && File.ReadAllBytes(log).SequenceEqual(bytes) &&
                File.ReadAllText(editor.WorkspaceJsonPath) == before;
            check(preserved, "process exit at the final migration check preserves the original project and index");
            if (!preserved) return;
        }
        var pending = Directory.GetDirectories(Path.Combine(home, "sessions"), Path.GetFileName(Store(target)) + ".tmp-*").Single();
        var pendingLog = Path.Combine(pending, "s", Log);
        var pendingBytes = File.ReadAllBytes(pendingLog);
        editor.MigrateWorkspace(editor.ListWorkspaces().Single(), parent, default);
        check(File.ReadAllBytes(pendingLog).SequenceEqual(pendingBytes) &&
            File.ReadAllText(Path.Combine(target, "notes.txt")) == "original",
            "retry publishes the project without deleting or reusing a previous staging directory");
        var movedLog = Path.Combine(Store(target), "s", Log);
        check(editor.ListWorkspaces().Single().Path == target && File.Exists(log) &&
            SessionRepairService.ReadEventsForEdit(movedLog)[0]["cwd"].GetValue<string>() == target,
            "retry migrates v2 path, preserves original log and updates compressed header");

        string dest = Dir("other-project");
        string v3 = JsonSerializer.Serialize(new {
            unit = new { name = "workspace", version = 3 },
            tables = new {
                workspaces = new {
                    a = new { defaultEnvironmentId = "one", sessionIds = new[] { "s" } },
                    b = new { defaultEnvironmentId = "two", sessionIds = Array.Empty<string>() }
                },
                environments = new {
                    one = new { resources = new[] { new { kind = "dir", path = target } } },
                    two = new { resources = new[] { new { kind = "dir", path = dest } } }
                }
            }
        });
        File.WriteAllText(editor.WorkspaceJsonPath, v3);
        var valid = File.ReadAllBytes(movedLog);
        File.Delete(movedLog);
        SessionRepairService.WriteEventsForEdit(movedLog, [new JsonObject { ["type"] = "session", ["id"] = "unrelated" }]);
        check(Refused(() => editor.CopySession("a", "b", "s")) && File.ReadAllText(editor.WorkspaceJsonPath) == v3,
            "copy refuses to relabel another session's log");
        bool rejected = Refused(() => editor.MoveSession("a", "b", "s"));
        check(rejected && File.ReadAllText(editor.WorkspaceJsonPath) == v3 && File.Exists(movedLog) &&
            !Directory.EnumerateFileSystemEntries(Store(dest)).Any(), "move refuses a mismatched log without publishing data");
        if (!rejected) return;
        File.WriteAllBytes(movedLog, valid);
        editor.MoveSession("a", "b", "s");
        check(editor.ListWorkspaces().Single(w => w.Id == "b").SessionCount == 1 && !File.Exists(movedLog) &&
            SessionRepairService.ReadEventsForEdit(Path.Combine(Store(dest), "s", Log))[0]["cwd"].GetValue<string>() == dest,
            "valid v3 move updates the destination log and workspace index together");
    }
}
