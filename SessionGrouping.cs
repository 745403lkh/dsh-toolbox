using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using DshExternalTools;

namespace WpfShell
{
    internal sealed record GroupCandidate(string Id, string WorkspaceId, string Directory, string Title, bool Archived)
    {
        public string Display => $"{Title}   ·   {Id}\n→ {Directory}";
    }

    public partial class SessionEditorService
    {
        // Browsing does not require the original working directory to still exist.
        // Restoration below independently revalidates ownership and path safety.
        internal List<SessionConversationInfo> ListUngroupedSessions(bool withTitles)
        {
            var result = new List<SessionConversationInfo>();
            if (!Directory.Exists(sessionsRoot)) return result;
            RejectLinkedDirectory(sessionsRoot);
            var owners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var archived = new HashSet<string>(StringComparer.Ordinal);
            if (File.Exists(workspaceJsonPath))
            {
                var root = LoadIndex(false);
                archived.UnionWith(ReadStringList(root["global"]?["archivedSessionIds"]));
                foreach (var pair in GetWorkspacesTable(root))
                {
                    var path = WorkspacePath(root, pair.Value.AsObject());
                    foreach (var id in ReadStringList(pair.Value["sessionIds"])) owners[id] = path;
                }
            }
            var catalog = new SessionCatalog(dshHome);
            foreach (var folder in new DirectoryInfo(sessionsRoot).EnumerateDirectories())
            {
                if (folder.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                foreach (var item in catalog.ListSessions(folder.Name))
                {
                    try
                    {
                        if (File.GetAttributes(item.Path).HasFlag(FileAttributes.ReparsePoint) ||
                            File.GetAttributes(item.LogPath).HasFlag(FileAttributes.ReparsePoint)) continue;
                        var header = SessionRepairService.ReadSessionHeader(item.LogPath);
                        if (ReadString(header, "id") != item.Id || ReadString(header, "origin") == "subagent") continue;
                        string rawCwd = ReadString(header, "cwd");
                        string cwd = rawCwd.Replace('/', '\\');
                        if (owners.TryGetValue(item.Id, out string owner) && !string.IsNullOrEmpty(owner) &&
                            string.Equals(owner.Replace('/', '\\').TrimEnd('\\'), cwd.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(EncodeWorkspacePath(owner), folder.Name, StringComparison.OrdinalIgnoreCase) &&
                            (cwd.StartsWith(@"\\") || Directory.Exists(rawCwd))) continue;
                        if (rawCwd.Length > 0) item.WorkspaceName = OperatingSystem.IsWindows() ? cwd : rawCwd;
                        item.IsArchived = archived.Contains(item.Id);
                        if (withTitles) item.Title = SessionRepairService.ReadTitle(item.LogPath);
                        result.Add(item);
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
                        System.Text.Json.JsonException or ZstdSharp.ZstdException) { }
                }
            }
            return result.OrderByDescending(x => x.Modified).ToList();
        }

        internal List<GroupCandidate> FindUngrouped() => FindUngrouped(LoadIndex(false), true);

        private List<GroupCandidate> FindUngrouped(JsonObject root, bool readTitles)
        {
            WorkspaceFormat.Validate(root);
            var table = GetWorkspacesTable(root);
            var owned = table.SelectMany(pair => ReadStringList(pair.Value["sessionIds"]))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var archived = ReadStringList(root["global"]?["archivedSessionIds"]).ToHashSet(StringComparer.Ordinal);
            var byKey = table.SelectMany(pair => WorkspaceFormat.Directories(root, pair.Value.AsObject())
                    .Select(path => (Id: pair.Key, Path: path)))
                .ToLookup(w => EncodeWorkspacePath(w.Path), StringComparer.OrdinalIgnoreCase);
            var result = new List<GroupCandidate>();
            if (!Directory.Exists(sessionsRoot)) return result;
            RejectLinkedDirectory(sessionsRoot);
            var logs = new List<(string Folder, string Id, string Log)>();
            foreach (var folder in new DirectoryInfo(sessionsRoot).EnumerateDirectories())
            {
                if (folder.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                foreach (var dir in folder.EnumerateDirectories())
                {
                    if (owned.Contains(dir.Name) || dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                    var log = new FileInfo(Path.Combine(dir.FullName, SessionStoragePaths.LogFileName));
                    if (log.Exists && !log.Attributes.HasFlag(FileAttributes.ReparsePoint))
                        logs.Add((folder.Name, dir.Name, log.FullName));
                }
            }
            foreach (var group in logs.GroupBy(l => l.Id, StringComparer.OrdinalIgnoreCase))
            {
                if (group.Count() != 1) continue;
                var row = group.Single();
                if (byKey[row.Folder].Count() > 1) continue;
                var match = byKey[row.Folder].SingleOrDefault();
                try
                {
                    var header = SessionRepairService.ReadSessionHeader(row.Log);
                    string cwd = ReadString(header, "cwd");
                    if (ReadString(header, "id") != row.Id || ReadString(header, "origin") == "subagent" ||
                        !Path.IsPathFullyQualified(cwd) || !string.Equals(EncodeWorkspacePath(cwd), row.Folder, StringComparison.OrdinalIgnoreCase)) continue;
                    if (cwd.Replace('/', '\\').StartsWith(@"\\") || !Directory.Exists(cwd)) continue;
                    RejectLinkedDirectory(cwd);
                    if (match.Id == null)
                    {
                        // Recreate metadata only for an existing local directory and a known v3 schema.
                        if (root["unit"]?["version"]?.GetValue<int>() != 3 || root["tables"]?["environments"] is not JsonObject ||
                            root["global"]?["workspaceIds"] is not JsonArray) continue;
                    }
                    else if (!string.Equals(cwd.Replace('/', '\\').TrimEnd('\\'),
                        WorkspacePath(root, table[match.Id].AsObject()).Replace('/', '\\').TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) continue;
                    string title = readTitles ? SessionRepairService.ReadTitle(row.Log) : "";
                    result.Add(new(row.Id, match.Id, match.Path ?? cwd, title, archived.Contains(row.Id)));
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
                    System.Text.Json.JsonException or ZstdSharp.ZstdException) { /* Unverifiable logs stay untouched. */ }
            }
            return result.GroupBy(c => EncodeWorkspacePath(c.Directory), StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Select(c => c.Directory).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1)
                .SelectMany(group => group).ToList();
        }

        internal string RestoreGroups(IReadOnlyList<GroupCandidate> selected)
        {
            if (selected.Count == 0) throw new InvalidOperationException("请先选择会话。");
            if (ManifestStore.DshProcessCount() != 0) throw new InvalidOperationException("请先退出 DSH。");
            using var lease = LockWorkspace();
            var root = LoadIndex();
            var verified = FindUngrouped(root, false).ToDictionary(c => c.Id);
            var table = GetWorkspacesTable(root);
            var created = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in selected)
            {
                if (!verified.Remove(item.Id, out var current) || current.WorkspaceId != item.WorkspaceId ||
                    current.Directory != item.Directory || current.Archived != item.Archived)
                    throw new InvalidOperationException("会话归属已变化，请重新检查。");
                string owner = item.WorkspaceId;
                if (owner == null && !created.TryGetValue(item.Directory, out owner))
                {
                    owner = created[item.Directory] = Guid.NewGuid().ToString();
                    string env = Guid.NewGuid().ToString();
                    string now = Now();
                    root["tables"]["environments"][env] = new JsonObject {
                        ["resources"] = new JsonArray(new JsonObject { ["kind"] = "dir", ["path"] = item.Directory }),
                        ["createdAt"] = now, ["updatedAt"] = now
                    };
                    string title = Path.GetFileName(Path.TrimEndingDirectorySeparator(item.Directory));
                    table[owner] = new JsonObject {
                        ["title"] = string.IsNullOrEmpty(title) ? item.Directory : title, ["defaultEnvironmentId"] = env,
                        ["sessionIds"] = new JsonArray(), ["createdAt"] = now, ["updatedAt"] = now
                    };
                    root["global"]["workspaceIds"].AsArray().Add(owner);
                }
                var ws = RequireWorkspace(table, owner);
                ws["sessionIds"].AsArray().Add(item.Id);
                ws["updatedAt"] = Now();
            }
            string backup = BackupIndex("restore-groups", root);
            if (ManifestStore.DshProcessCount() != 0) throw new InvalidOperationException("请先退出 DSH。");
            SaveIndex(root);
            return backup;
        }
    }
}
