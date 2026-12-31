using System.Text.Json.Nodes;
using WpfShell;

internal static class WorkspaceMergeFoldersChecks
{
    internal static void Run(string root, Action<bool, string> check)
    {
        var first = Directory.CreateDirectory(Path.Combine(root, "target")).FullName;
        var second = Directory.CreateDirectory(Path.Combine(root, "source")).FullName;
        var extra = Directory.CreateDirectory(Path.Combine(root, "extra")).FullName;
        var shared = Directory.CreateDirectory(Path.Combine(root, "shared")).FullName;
        var index = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "storages")).FullName, "workspace.json");
        var marker = Path.Combine(second, "project.txt");
        File.WriteAllText(marker, "original");
        var json = JsonNode.Parse("""
            {"unit":{"name":"workspace","version":3},"global":{"workspaceIds":["a","b"]},
             "tables":{"workspaces":{"a":{"title":"Target","defaultEnvironmentId":"ta","sessionIds":[]},
             "b":{"title":"Source","defaultEnvironmentId":"sb","sessionIds":["sample"]}},
             "environments":{"ta":{"resources":[]},"sb":{"resources":[]}}}}
            """).AsObject();
        static JsonObject Dir(string path) => new() { ["kind"] = "dir", ["path"] = path };
        var target = json["tables"]["environments"]["ta"]["resources"].AsArray();
        target.Add(Dir(first));
        target.Add(Dir(extra));
        var source = json["tables"]["environments"]["sb"]["resources"].AsArray();
        source.Add(Dir(second));
        source.Add(Dir(extra + Path.DirectorySeparatorChar));
        source.Add(Dir(shared));
        var initial = json.ToJsonString();
        File.WriteAllText(index, initial);
        var editor = new SessionEditorService(root, Path.Combine(root, "backup"));
        var log = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "sessions",
            SessionEditorService.EncodeWorkspacePath(second), "sample")).FullName, "session.v4.jsonl.zstd");
        SessionRepairService.WriteEventsForEdit(log, new List<JsonObject>
        {
            new() { ["type"] = "session", ["id"] = "sample", ["cwd"] = second }
        });

        var confirmed = editor.ListWorkspaces().ToDictionary(workspace => workspace.Id);
        source.RemoveAt(2);
        var changed = json.ToJsonString();
        File.WriteAllText(index, changed);
        bool rejected = false;
        try { editor.EditConfirmedSessions(confirmed["b"], confirmed["a"], null, false); }
        catch (InvalidOperationException) { rejected = true; }
        check(rejected && File.ReadAllText(index) == changed && File.Exists(log),
            "merge rejects a secondary directory change after confirmation without changing the index or session");
        File.WriteAllText(index, initial);

        bool cancelled = false;
        try { editor.MergeWorkspace("b", "a", (_, _) => throw new OperationCanceledException()); }
        catch (OperationCanceledException) { cancelled = true; }
        check(cancelled && File.ReadAllText(index) == initial && File.Exists(log),
            "merge rollback restores source session and original directory list");

        int count = editor.EditConfirmedSessions(confirmed["b"], confirmed["a"], null, false).Count;
        var saved = JsonNode.Parse(File.ReadAllText(index)).AsObject();
        var workspaces = saved["tables"]["workspaces"].AsObject();
        check(count == 1 && workspaces.Count == 1 && workspaces["a"]["sessionIds"][0].GetValue<string>() == "sample" &&
            WorkspaceFormat.Directories(saved, workspaces["a"].AsObject()).SequenceEqual(new[] { first, extra, second, shared }) &&
            saved["tables"]["environments"].AsObject().Count == 1 && File.ReadAllText(marker) == "original",
            "merge preserves the target primary directory, keeps unique source directories and leaves project files intact");
    }
}
