using System.Text.Json;
using WpfShell;

internal static class RestorePreviewChecks
{
    internal static void Run(string root, Action<bool, string> check)
    {
        string home = Path.Combine(root, "home"), profile = Path.Combine(home, "profiles", "demo");
        string snapshots = Path.Combine(root, "snapshots"), workspace = Path.Combine(root, "project");
        string package = Path.Combine(profile, "package.json"), index = Path.Combine(home, "storages", "workspace.json");
        string session1 = Path.Combine(home, "sessions", "project-key", "session-1", "session.v4.jsonl.zstd");
        string session2 = Path.Combine(home, "sessions", "project-key", "session-2", "session.v4.jsonl.zstd");
        string projectFile = Path.Combine(workspace, "source.txt");
        string extra = Path.Combine(workspace, "extra.txt");
        void Put(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
        bool Reject(Action action)
        {
            try { action(); return false; }
            catch (Exception e) when (e is IOException or InvalidDataException or OperationCanceledException) { return true; }
        }
        string Package(params string[] bundles) => JsonSerializer.Serialize(new { dsh = new { profile = new { bundles } } });
        Put(package, Package("b", "a", "new"));
        Put(index, JsonSerializer.Serialize(new { tables = new { workspaces = new { one = new { path = workspace } } } }));
        Put(session1, "saved session one");
        Put(session2, "saved session two");
        Put(projectFile, "saved source");
        var service = new FullBackupService(profile, home, snapshots);
        var options = new BackupOptions { Mode = BackupMode.Custom, IncludeSettings = false, IncludeConfig = true,
            IncludeSessions = true, IncludeAttachments = false, IncludePluginData = false, IncludeWorkspaceIndex = false,
            IncludeWorkspaces = true, Workspaces = new List<string> { workspace } };
        var backup = service.CreateBackup(options, default, null);
        Put(package, Package("a", "b", "old"));
        Put(session1, "changed session one");
        File.Delete(session2);
        Put(projectFile, "changed source");
        Put(extra, "destination only");
        var preview = service.PreviewRestore(backup.Manifest, backup.Path, default);
        check(preview.AddedCount == 1 && preview.ChangedCount == 3 && preview.DeletedCount == 0 &&
            preview.Unchanged == 0 && preview.Added.Single() == session2, "restore preview classifies files and never deletes extras");
        check(preview.PluginChanges.Available && preview.PluginChanges.Enabled.SequenceEqual(new[] { "new" }) &&
            preview.PluginChanges.Disabled.SequenceEqual(new[] { "old" }) && preview.PluginChanges.StartupOrderChanged,
            "restore preview compares plugin activation and shared startup order");
        check(preview.AffectedSessionCount == 2 && preview.AffectedWorkspaceCount == null &&
            preview.SessionWorkspaceChanges.Any(x => x.Area == "sessions" && x.Added == 1 && x.Changed == 1),
            "restore preview counts distinct sessions and workspaces");
        var second = service.CreateBackup(options, default, null);
        check(Reject(() => service.Restore(second.Manifest, second.Path, default, null, preview)),
            "restore rejects approval for a different snapshot");
        Put(session1, "third party edit");
        check(Reject(() => service.Restore(backup.Manifest, backup.Path, default, null, preview)) &&
            File.ReadAllText(session1) == "third party edit", "restore rejects changed destination after preview");
        Put(session1, "changed session one");
        string manifestPath = Path.Combine(backup.Path, "manifest.json");
        string manifestText = File.ReadAllText(manifestPath);
        File.AppendAllText(manifestPath, " ");
        check(Reject(() => service.Restore(backup.Manifest, backup.Path, default, null, preview)),
            "restore rejects changed manifest after preview");
        File.WriteAllText(manifestPath, manifestText);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        check(Reject(() => service.PreviewRestore(backup.Manifest, backup.Path, cancel.Token)), "restore preview supports cancellation");
        service.Restore(backup.Manifest, backup.Path, default, null, preview);
        check(File.ReadAllText(extra) == "destination only" && File.ReadAllText(session1) == "saved session one",
            "restore retains destination-only files");
        var identical = service.PreviewRestore(backup.Manifest, backup.Path, default);
        Put(projectFile, "changed after identical preview");
        check(identical.Unchanged == 4 && identical.UnchangedPaths.Count() == 4 &&
            Reject(() => service.Restore(backup.Manifest, backup.Path, default, null, identical)),
            "unchanged preview targets are also checked for drift");
        options.IncludeWorkspaceIndex = true;
        var withIndex = service.CreateBackup(options, default, null);
        Put(index, JsonSerializer.Serialize(new { tables = new { workspaces = new { one = new { path = workspace, title = "changed" } } } }));
        var indexPreview = service.PreviewRestore(withIndex.Manifest, withIndex.Path, default);
        check(indexPreview.AffectedSessionCount == null && indexPreview.AffectedWorkspaceCount == null,
            "changed workspace index leaves entity impact counts unknown");
        Put(package, "invalid JSON");
        check(!service.PreviewRestore(backup.Manifest, backup.Path, default).PluginChanges.Available,
            "invalid current configuration reports unknown plugin changes");
    }
}
