using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DshExternalTools;
using WpfShell;

static class CrossVolumeChecks
{
    const string Log = "session.v4.jsonl.zstd";
    static bool Refused(Action act)
    {
        try { act(); return false; }
        catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException
            or UnauthorizedAccessException or OperationCanceledException) { return true; }
    }

    // Directory entries are recorded as "" so file hash and empty folder preservation are both checked.
    static SortedDictionary<string, string> Inventory(string dir)
    {
        var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var pending = new Stack<string>();
        pending.Push(dir);
        while (pending.Count > 0)
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(pending.Pop()))
            {
                string rel = Path.GetRelativePath(dir, entry);
                if ((File.GetAttributes(entry) & FileAttributes.Directory) != 0)
                {
                    result.Add(rel, "");
                    pending.Push(entry);
                }
                else
                {
                    using var stream = File.OpenRead(entry);
                    result.Add(rel, Convert.ToHexString(SHA256.HashData(stream)));
                }
            }
        }
        return result;
    }

    static bool Same(SortedDictionary<string, string> a, SortedDictionary<string, string> b) =>
        a.Count == b.Count && a.All(pair => b.TryGetValue(pair.Key, out string value) && value == pair.Value);

    sealed class Fixture
    {
        public string Project, Home, History, Log, Index;
        public SortedDictionary<string, string> ProjectContent;
        public byte[] LogBytes;
        public SessionEditorService Editor;
        public string Store(string path) => Path.Combine(Home, "sessions", SessionEditorService.EncodeWorkspacePath(path));
        public bool Intact() => Directory.Exists(Project) && Same(Inventory(Project), ProjectContent) &&
            File.Exists(Log) && File.ReadAllBytes(Log).SequenceEqual(LogBytes) &&
            File.ReadAllText(Path.Combine(Home, "storages", "workspace.json")) == Index;
    }

    static Fixture Create(string dir)
    {
        string Dir(string rel) => Directory.CreateDirectory(Path.Combine(dir, rel)).FullName;
        var f = new Fixture { Home = Dir("home"), History = Dir("history") };
        f.Project = Dir("project");
        Directory.CreateDirectory(Path.Combine(f.Project, "empty-subdir"));
        Directory.CreateDirectory(Path.Combine(f.Project, "src", "nested"));
        File.WriteAllText(Path.Combine(f.Project, "notes.txt"), "original 中文\r\n");
        File.WriteAllBytes(Path.Combine(f.Project, "src", "nested", "blob.bin"),
            Enumerable.Range(0, 4096).Select(i => (byte)(i * 31)).ToArray());
        f.ProjectContent = Inventory(f.Project);
        Dir("home/storages");
        f.Editor = new SessionEditorService(f.Home, f.History);
        f.Index = JsonSerializer.Serialize(new {
            unit = new { name = "workspace", version = 2 },
            global = new { workspaceIds = new[] { "a" }, pinnedSessionIds = new[] { "s" } },
            tables = new { workspaces = new { a = new { path = f.Project, title = "A", sessionIds = new[] { "s" } } } }
        });
        File.WriteAllText(f.Editor.WorkspaceJsonPath, f.Index);
        string session = Directory.CreateDirectory(Path.Combine(f.Store(f.Project), "s")).FullName;
        f.Log = Path.Combine(session, Log);
        SessionRepairService.WriteEventsForEdit(f.Log, [new JsonObject { ["type"] = "session", ["id"] = "s", ["cwd"] = f.Project }]);
        f.LogBytes = File.ReadAllBytes(f.Log);
        return f;
    }

    public static void Run(string root, string secondVolume, Action<bool, string> check)
    {
        if (string.IsNullOrWhiteSpace(secondVolume))
        {
            Console.WriteLine("SKIP cross-volume checks: DSH_TEST_SECOND_VOLUME is not set");
            return;
        }
        bool usable = Path.IsPathFullyQualified(secondVolume) && Directory.Exists(secondVolume) &&
            !string.Equals(WorkspaceFormat.VolumeRoot(secondVolume), WorkspaceFormat.VolumeRoot(Path.GetFullPath(root)), StringComparison.OrdinalIgnoreCase);
        check(usable, "DSH_TEST_SECOND_VOLUME is an existing absolute directory on another drive than " + WorkspaceFormat.VolumeRoot(Path.GetFullPath(root)));
        if (!usable) return;
        string second = Path.TrimEndingDirectorySeparator(Path.GetFullPath(secondVolume));
        string Dest(string name) => Directory.CreateDirectory(Path.Combine(second, name)).FullName;
        string RunId = Guid.NewGuid().ToString("N")[..8];
        var created = new List<string>();
        string NewDestParent(string label)
        {
            string p = Dest("dsh-cross-" + label + "-" + RunId);
            created.Add(p);
            return p;
        }
        try
        {
            // 1. Successful cross-volume move: target, archive, index, session log and folder shape agree.
            {
                var f = Create(Directory.CreateDirectory(Path.Combine(root, "success")).FullName);
                string parent = NewDestParent("ok"), target = Path.Combine(parent, "project");
                string oldStore = f.Store(f.Project), newStore = f.Store(target);
                var ws = f.Editor.ListWorkspaces().Single();
                var cross = f.Editor.MigrateWorkspace(ws, parent, default);
                check(cross.Archive != null && WorkspaceFormat.VolumeRoot(target) == WorkspaceFormat.VolumeRoot(parent) &&
                    WorkspaceFormat.VolumeRoot(ws.Path) != WorkspaceFormat.VolumeRoot(target), "cross-volume target and archive reported on second drive");
                check(!Directory.Exists(f.Project) && Directory.Exists(target) && Directory.Exists(cross.Archive) &&
                    Path.GetFileName(cross.Archive).StartsWith("project.before-move-") &&
                    Path.GetDirectoryName(cross.Archive) == Path.GetDirectoryName(f.Project),
                    "cross-volume move archives the source beside its old path and publishes the target");
                check(Same(Inventory(target), f.ProjectContent) && Same(Inventory(cross.Archive), f.ProjectContent),
                    "cross-volume target and archive match every original file and empty folder");
                check(f.Editor.ListWorkspaces().Single().Path == target && f.Editor.ListWorkspaces().Single().SessionCount == 1,
                    "cross-volume index records the new project path");
                string movedLog = Path.Combine(newStore, "s", Log);
                check(newStore != oldStore && File.Exists(movedLog) &&
                    SessionRepairService.ReadEventsForEdit(movedLog)[0]["cwd"].GetValue<string>() == target,
                    "cross-volume session store moved and compressed log cwd rewritten");
                Console.WriteLine("  INFO cross-volume old session store still present after move: " + Path.Exists(oldStore));
                check(SessionRepairService.ReadEventsForEdit(movedLog)[0]["id"].GetValue<string>() == "s" &&
                    Directory.GetFileSystemEntries(parent).Length == 1,
                    "cross-volume session id kept and no staging leftovers on the second drive");
            }

            // 2. Cancellation after archive and target publication but before session commit restores everything.
            {
                var f = Create(Directory.CreateDirectory(Path.Combine(root, "cancel")).FullName);
                string parent = NewDestParent("cancel"), target = Path.Combine(parent, "project");
                var ws = f.Editor.ListWorkspaces().Single();
                int checks = 0;
                ManifestStore.BeforeCheck = () => { if (++checks == 2) throw new OperationCanceledException(); };
                bool refused;
                try { refused = Refused(() => f.Editor.MigrateWorkspace(ws, parent, default)); }
                finally { ManifestStore.BeforeCheck = null; }
                check(refused && f.Intact() && !Directory.EnumerateFileSystemEntries(parent).Any() &&
                    !Directory.Exists(f.Store(target)) &&
                    !Directory.EnumerateDirectories(Path.Combine(f.Home, "sessions")).Any(d => Path.GetFileName(d).StartsWith(SessionEditorService.EncodeWorkspacePath(target))),
                    "cross-volume cancel after archive restores source and index with no published debris");
                var retried = f.Editor.MigrateWorkspace(f.Editor.ListWorkspaces().Single(), parent, default);
                check(Directory.Exists(target) && Same(Inventory(target), f.ProjectContent) && Directory.Exists(retried.Archive),
                    "cross-volume retry after cancel publishes the same content");
            }

            // 3. A locked session log discovered after archiving rolls the project back across drives.
            {
                var f = Create(Directory.CreateDirectory(Path.Combine(root, "locked")).FullName);
                string parent = NewDestParent("locked"), target = Path.Combine(parent, "project");
                var ws = f.Editor.ListWorkspaces().Single();
                using (File.Open(f.Log, FileMode.Open, FileAccess.Read, FileShare.None))
                    check(Refused(() => f.Editor.MigrateWorkspace(ws, parent, default)) &&
                        Same(Inventory(f.Project), f.ProjectContent) && File.ReadAllText(f.Editor.WorkspaceJsonPath) == f.Index &&
                        !Directory.EnumerateFileSystemEntries(parent).Any() && !Path.Exists(f.Store(target)),
                        "locked session log rolls back an archived cross-volume project and leaves no target");
                f.Editor.MigrateWorkspace(f.Editor.ListWorkspaces().Single(), parent, default);
                check(File.ReadAllText(Path.Combine(target, "notes.txt")).StartsWith("original") &&
                    SessionRepairService.ReadEventsForEdit(Path.Combine(f.Store(target), "s", Log))[0]["cwd"].GetValue<string>() == target,
                    "retry after releasing the locked log completes the cross-volume move");
            }

            // 4. Pre-existing target on the second drive is never merged or overwritten.
            {
                var f = Create(Directory.CreateDirectory(Path.Combine(root, "occupied")).FullName);
                string parent = NewDestParent("occupied"), target = Path.Combine(parent, "project");
                Directory.CreateDirectory(target);
                File.WriteAllText(Path.Combine(target, "mine.txt"), "other owner");
                check(Refused(() => f.Editor.MigrateWorkspace(f.Editor.ListWorkspaces().Single(), parent, default)) &&
                    f.Intact() && File.ReadAllText(Path.Combine(target, "mine.txt")) == "other owner" &&
                    Directory.GetFileSystemEntries(target).Length == 1,
                    "existing cross-volume destination survives without being merged");
            }

            // 5. An occupied session directory for the target path blocks publication and restores the archive.
            {
                var f = Create(Directory.CreateDirectory(Path.Combine(root, "store")).FullName);
                string parent = NewDestParent("store"), target = Path.Combine(parent, "project");
                Directory.CreateDirectory(f.Store(target));
                check(Refused(() => f.Editor.MigrateWorkspace(f.Editor.ListWorkspaces().Single(), parent, default)) &&
                    f.Intact() && !Directory.EnumerateFileSystemEntries(parent).Any(),
                    "occupied target session store rolls back the cross-volume archive and index");
            }
        }
        finally
        {
            foreach (string path in created)
                if (Directory.Exists(path)) Directory.Delete(path, true);
        }
    }
}
