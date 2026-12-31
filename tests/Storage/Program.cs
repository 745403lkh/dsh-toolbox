using WpfShell;

if (args is ["--schedule-child", var state])
{
    BridgeClient.StateDirectory = state;
    DshExternalTools.ManifestStore.BeforeCheck = () => { Console.WriteLine("loaded"); Console.ReadLine(); };
    BackupSchedule.Tick();
    return BackupSchedule.LastError == null ? 0 : 1;
}

if (args is ["--interrupt-delete" or "--interrupt-move", var fixture])
{
    // Only the private synthetic home created by SessionChecks is used here.
    var editor = new SessionEditorService(Path.Combine(fixture, "home"), Path.Combine(fixture, "history"));
    if (!File.Exists(Path.Combine(fixture, "interrupt-fixture"))) return 1;
    if (args[0] == "--interrupt-move")
    {
        // Exit at the final DSH check after rewriting session logs. No exception cleanup runs.
        int checks = 0;
        DshExternalTools.ManifestStore.BeforeCheck = () => { if (++checks == 2) Environment.Exit(43); };
        editor.MigrateWorkspace(editor.ListWorkspaces().Single(), Path.Combine(fixture, "destination"), default);
        return 1;
    }
    editor.DeleteWorkspace("a", (_, _) => Environment.Exit(42));
    return 1;
}

if (args.Length == 3 && args[0] == "--profile-pair-crash")
    return ProfilePairJournalChecks.Child(args[1], args[2]);

if (args.Length == 3 && args[0] == "--restore-journal-crash")
    return RestoreJournalChecks.Child(args[1], args[2]);

if (args.Length == 4 && args[0] == "--journal-crash-fixture")
    return JournalChecks.CrashChild(args[1], args[2], args[3]);

var root = Directory.CreateTempSubdirectory("dsh-storage-").FullName;
string Dir(string relative) => Directory.CreateDirectory(Path.Combine(root, relative)).FullName;
string Put(string relative, string text)
{
    var path = Path.GetFullPath(Path.Combine(root, relative));
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, text);
    return path;
}
int failures = 0;
void Check(bool ok, string name)
{
    Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
    if (!ok) failures++;
}
bool Rejected(Action action)
{
    try { action(); return false; }
    catch (Exception ex) when (ex is IOException or InvalidDataException or OperationCanceledException) { return true; }
}

try
{
    ScheduleChecks.Run(Dir("schedule"), Check);
    SessionChecks.Run(Dir("session-tests"), Check);
    WorkspaceMergeFoldersChecks.Run(Dir("merge-folders"), Check);
    AutoReviewRepairChecks.Run(Dir("auto-review"), Check);
    JournalChecks.Run(Dir("journal-tests"), Check);
    RestoreJournalChecks.Run(Dir("restore-journal-tests"), Check);
    RestorePreviewChecks.Run(Dir("restore-preview-tests"), Check);
    ProfilePairJournalChecks.Run(Dir("profile-pair-journal-tests"), Check);
    CrossVolumeChecks.Run(Dir("cross-volume"), Environment.GetEnvironmentVariable("DSH_TEST_SECOND_VOLUME"), Check);
    string home = Dir("dsh"), profile = Dir("dsh/profiles/demo"), output = Dir("snapshots");
    string missingProfile = Path.Combine(root, "not-created-profile");
    Check(Rejected(() => new FullBackupService(missingProfile, home, output).CreateBackup(
        new BackupOptions { Mode = BackupMode.Config }, default, null)) && !Directory.Exists(missingProfile),
        "a missing backup profile does not create directories before refusing");
    var service = new FullBackupService(profile, home, output);
    var index = Put("dsh/storages/workspace.json", "{}");
    var plugin = Put("dsh/storages/demo/data.json", "data");
    var engine = Put("dsh/storages/dsh-ai-browser/engine/browser", "large");
    var sibling = Put("dsh/storages/dsh-ai-browser/engine-settings.json", "{}");
    var otherIndex = Put("dsh/storages/demo/workspace.json", "plugin-owned");
    var secret = Put("dsh/storages/demo/.credentials.yaml", "excluded");
    var custom = new BackupOptions { Mode = BackupMode.Custom, IncludeSettings = false, IncludeConfig = false,
        IncludeWorkspaceIndex = false, IncludePluginData = true };
    var plan = service.BuildPlan(custom, default);
    var files = plan.Items.SelectMany(i => i.PlannedFiles).ToList();
    Check(!files.Contains(index) && files.Contains(otherIndex), "workspace index opt-out is scoped to the root index");
    Check(files.Contains(plugin) && files.Contains(sibling) && !files.Contains(engine) && !files.Contains(secret),
        "skip browser engine directory only, preserve adjacent settings");
    custom.IncludeBrowserEngine = true;
    custom.IncludeWorkspaceIndex = true;
    var saved = service.CreateBackup(custom, default, null);
    Check(saved.Manifest.FileCount == 5 && saved.Manifest.Items.Sum(i => i.PlannedFiles.Count(f => f == engine)) == 1,
        "engine and workspace index backed up once");
    Check(service.PreviewRestore(saved.Manifest, saved.Path, default).Unchanged == 5, "full custom selection roundtrip");
    File.WriteAllText(plugin, "newer");
    var preview = service.PreviewRestore(saved.Manifest, saved.Path, default);
    using (DshExternalTools.ToolboxWriteLock.Profile(profile))
        Check(Rejected(() => service.Restore(saved.Manifest, saved.Path, default, null, preview)) &&
            File.ReadAllText(plugin) == "newer", "restore respects another profile writer");
    using var cancel = new CancellationTokenSource();
    Check(Rejected(() => service.Restore(saved.Manifest, saved.Path, cancel.Token, new CancelAtEnd(cancel), preview))
        && File.ReadAllText(plugin) == "newer", "cancel on final file rolls back replacement");
    File.Delete(plugin);
    preview = service.PreviewRestore(saved.Manifest, saved.Path, default);
    using var cancelAdd = new CancellationTokenSource();
    Check(Rejected(() => service.Restore(saved.Manifest, saved.Path, cancelAdd.Token, new CancelAtEnd(cancelAdd), preview))
        && !File.Exists(plugin), "cancel on final file rolls back addition");
    service.Restore(saved.Manifest, saved.Path, default, null);
    Check(File.ReadAllText(plugin) == "data", "retry succeeds after rollback");

    if (!OperatingSystem.IsWindows())
    {
        var alias = Path.Combine(output, "link");
        Directory.CreateSymbolicLink(alias, saved.Path);
        Check(FullBackupService.ListBackups(profile, output).Count == 1, "history ignores linked snapshot folders");
        Directory.Delete(alias);
        var realLockParent = Dir("unrelated-lock-test");
        string lockAlias = Path.Combine(root, "lock-alias");
        Directory.CreateSymbolicLink(lockAlias, realLockParent);
        Check(Rejected(() => { using var lease = DshExternalTools.ToolboxWriteLock.Profile(Path.Combine(lockAlias, "missing")); }) &&
            !Directory.Exists(Path.Combine(realLockParent, "missing")), "lock creation refuses linked ancestors before writing");
        Directory.Delete(lockAlias);
        var storage = Path.GetDirectoryName(plugin)!;
        Directory.Move(storage, storage + "-old");
        Directory.CreateSymbolicLink(storage, storage + "-old");
        Check(Rejected(() => service.PreviewRestore(saved.Manifest, saved.Path, default)),
            "reject restore through a linked target directory");
        Directory.Delete(storage);
        Directory.Move(storage + "-old", storage);
    }
    var snapshot = FullBackupService.ListBackups(profile, output).Single();
    string manifestPath = Path.Combine(saved.Path, "manifest.json");
    string original = File.ReadAllText(manifestPath);
    File.WriteAllText(manifestPath, "changed after opening history");
    Check(Rejected(() => service.RemoveSnapshot(snapshot)) && File.Exists(manifestPath), "keep snapshot if manifest changed");
    if (Directory.Exists(saved.Path))
    {
        File.WriteAllText(manifestPath, original);
        service.RemoveSnapshot(snapshot);
        Check(!Directory.Exists(saved.Path), "delete matching snapshot only");
    }
    var broken = service.CreateBackup(custom, default, null);
    snapshot = FullBackupService.ListBackups(profile, output).Single();
    File.Delete(Directory.EnumerateFiles(Path.Combine(broken.Path, "items"), "data.json", SearchOption.AllDirectories).Single());
    Check(Rejected(() => service.RemoveSnapshot(snapshot)) && Directory.Exists(broken.Path), "preserve incomplete snapshot");
}
finally { Directory.Delete(root, true); }
return failures == 0 ? 0 : 1;

sealed class CancelAtEnd(CancellationTokenSource source) : IProgress<BackupProgress>
{
    public void Report(BackupProgress value)
    {
        if (value.FilesDone == value.FilesTotal) source.Cancel();
    }
}

// Keep all schedule state in the fixture, with a controllable DSH process count.
namespace WpfShell
{
    static class BridgeClient { public static string StateDirectory; }
}
namespace DshExternalTools
{
    static class ManifestStore
    {
        public static int Running;
        public static Action BeforeCheck;
        public static int DshProcessCount() { BeforeCheck?.Invoke(); return Running; }
    }
    static class Program { public const string DisplayVersion = "test"; }
    static class DshEnvironment { public const string InstalledVersion = "test"; }
}
