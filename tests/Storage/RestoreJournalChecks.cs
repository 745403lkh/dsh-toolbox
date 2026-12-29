using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using DshExternalTools;
using WpfShell;

internal static class RestoreJournalChecks
{
    private const int CrashCode = 74;
    private const string OldPackage = """{"name":"before","dsh":{"profile":{"bundles":[]}},"dependencies":{}}""";
    private const string SavedPackage = """{"name":"saved","dsh":{"profile":{"bundles":[]}},"dependencies":{}}""";

    private sealed class Fixture(string root)
    {
        internal string Home => Path.Combine(root, "home");
        internal string Profile => Path.Combine(Home, "profiles", "demo");
        internal string Snapshots => Path.Combine(root, "snapshots");
        internal string Package => Path.Combine(Profile, "package.json");
        internal string Index => Path.Combine(Home, "storages", "workspace.json");
        internal string Data => Path.Combine(Home, "storages", "fixture", "data.json");
        internal string NewFile => Path.Combine(Home, "storages", "fixture", "new.txt");
        internal FullBackupService Service => new(Profile, Home, Snapshots);
        internal string Marker => ToolboxWriteLock.WorkspaceRestoreJournal(Home);

        internal void Put(string path, string content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }

        internal BackupResult SetUp()
        {
            Put(Package, SavedPackage);
            Put(Index, """{"saved":true}""");
            Put(Data, "saved data");
            Put(NewFile, "added by restore");
            var saved = Service.CreateBackup(new BackupOptions {
                Mode = BackupMode.Custom, IncludeConfig = true, IncludeSettings = false,
                IncludePluginData = true, IncludeWorkspaceIndex = true,
                IncludeAttachments = false, IncludeSessions = false }, default, null);
            Put(Package, OldPackage);
            Put(Index, """{"before":true}""");
            Put(Data, "before data");
            File.Delete(NewFile);
            return saved;
        }

        internal bool Before() => File.ReadAllText(Package) == OldPackage &&
            File.ReadAllText(Index) == """{"before":true}""" && File.ReadAllText(Data) == "before data" && !File.Exists(NewFile);
        internal bool After() => File.ReadAllText(Package) == SavedPackage &&
            File.ReadAllText(Index) == """{"saved":true}""" && File.ReadAllText(Data) == "saved data" &&
            File.ReadAllText(NewFile) == "added by restore";
    }

    internal static int Child(string root, string phase)
    {
        var fixture = new Fixture(root);
        var saved = fixture.SetUp();
        var service = fixture.Service;
        int written = 0;
        service.RestoreJournalCheckpoint = point =>
        {
            if (point == "file-written" && ++written == 2 && phase == "two-files")
                Environment.Exit(CrashCode);
            if (point == phase && phase != "two-files") Environment.Exit(CrashCode);
        };
        var preview = service.PreviewRestore(saved.Manifest, saved.Path, default);
        service.Restore(saved.Manifest, saved.Path, default, null, preview);
        return 1;
    }

    private static Fixture Crash(string root, string phase)
    {
        var start = StorageChild.StartInfo("--restore-journal-crash", root);
        start.ArgumentList.Add(phase);
        using var child = Process.Start(start) ?? throw new IOException("Could not start fixture");
        if (!child.WaitForExit(30000)) { child.Kill(); throw new TimeoutException("Restore fixture"); }
        if (child.ExitCode != CrashCode) throw new IOException($"Restore checkpoint {phase} was not reached: {child.ExitCode}");
        return new Fixture(root);
    }

    private static bool Rejected(Action action)
    {
        try { action(); return false; }
        catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException) { return true; }
    }

    internal static void Run(string root, Action<bool, string> check)
    {
        foreach (string phase in new[] { "restore-begin", "two-files" })
        {
            var f = Crash(Path.Combine(root, phase), phase);
            var original = FullBackupService.ListBackups(f.Profile, f.Snapshots).Single();
            check(f.Service.HasPendingRestore && File.Exists(f.Marker) && File.Exists(ToolboxWriteLock.ProfileRestoreJournal(f.Profile)) &&
                Rejected(() => { using var profile = ToolboxWriteLock.Profile(f.Profile); }) &&
                Rejected(() => { using var workspace = ToolboxWriteLock.Workspace(f.Home); }) &&
                Rejected(() => f.Service.RemoveSnapshot(original)),
                "interrupted full restore blocks other writers and retention at " + phase);
            check(!f.Service.RecoverPendingRestore() && f.Before() && !f.Service.HasPendingRestore,
                "full restore rolls back all replaced and added files after process exit at " + phase);
            var preview = f.Service.PreviewRestore(original, original.BackupFolder, default);
            f.Service.Restore(original, original.BackupFolder, default, null, preview);
            check(f.After() && !f.Service.HasPendingRestore, "full restore succeeds after recovery at " + phase);
        }
        var committed = Crash(Path.Combine(root, "commit"), "restore-committed");
        check(committed.After() && committed.Service.RecoverPendingRestore() &&
            committed.After() && !committed.Service.HasPendingRestore,
            "restart recognizes a committed full backup restore without rolling back");

        var conflict = Crash(Path.Combine(root, "conflict"), "two-files");
        var targets = JsonNode.Parse(File.ReadAllText(conflict.Marker))!["Entries"]!.AsArray()
            .Select(e => e!["Target"]!.GetValue<string>()).ToArray();
        File.WriteAllText(conflict.Data, "external change");
        var before = targets.ToDictionary(path => path, path => File.Exists(path) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))) : null);
        check(Rejected(() => conflict.Service.RecoverPendingRestore()) && conflict.Service.HasPendingRestore &&
            before.All(pair => pair.Value == (File.Exists(pair.Key) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(pair.Key))) : null)),
            "full backup recovery verifies all files before mutating any when target conflicts");

        var snapshotChanged = Crash(Path.Combine(root, "snapshot-changed"), "two-files");
        var snapshot = FullBackupService.ListBackups(snapshotChanged.Profile, snapshotChanged.Snapshots).Single();
        File.AppendAllText(Path.Combine(snapshot.BackupFolder, "manifest.json"), " ");
        check(Rejected(() => snapshotChanged.Service.RecoverPendingRestore()) && snapshotChanged.Service.HasPendingRestore,
            "modified source backup cannot authorize restart recovery");
    }
}
