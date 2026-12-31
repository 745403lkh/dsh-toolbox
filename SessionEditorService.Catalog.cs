using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using DshExternalTools;

namespace WpfShell
{
    public partial class SessionEditorService
    {
        public List<SessionEditWorkspace> ListWorkspaces() => ListWorkspaces(false);

        internal List<SessionEditWorkspace> ListWorkspaces(bool includeAvailability)
        {
            if (!File.Exists(workspaceJsonPath)) return new List<SessionEditWorkspace>();
            return ListWorkspaces(LoadIndex(false), includeAvailability);
        }

        internal List<SessionEditWorkspace> ListWorkspaceIndex(out HashSet<string> archived)
        {
            archived = null;
            if (!File.Exists(workspaceJsonPath)) return new List<SessionEditWorkspace>();
            var root = LoadIndex(false);
            archived = ArchivedIds(root);
            return ListWorkspaces(root, false);
        }

        private static HashSet<string> ArchivedIds(JsonObject root)
        {
            HashSet<string> archived = null;
            var global = root["global"] as JsonObject;
            var archiveNode = global?["archivedSessionIds"];
            // Older indexes without this optional field have no archived IDs. A malformed
            // field is unknown rather than treating those conversations as unarchived.
            if (archiveNode == null && (root["global"] == null || global != null))
                archived = new HashSet<string>(StringComparer.Ordinal);
            else if (archiveNode is JsonArray ids && ids.All(node =>
                node is JsonValue value && value.TryGetValue<string>(out var id) && !string.IsNullOrWhiteSpace(id)))
                archived = new HashSet<string>(ReadStringList(ids), StringComparer.Ordinal);
            return archived;
        }

        private List<SessionEditWorkspace> ListWorkspaces(JsonObject root, bool includeAvailability)
        {
            var result = new List<SessionEditWorkspace>();
            JsonObject workspaces = GetWorkspacesTable(root);
            foreach (KeyValuePair<string, JsonNode> pair in workspaces)
            {
                JsonObject item = pair.Value as JsonObject;
                if (item == null) continue;
                var ids = ReadStringList(item["sessionIds"]).ToArray();
                var workspace = new SessionEditWorkspace
                {
                    Id = pair.Key,
                    Path = WorkspacePath(root, item),
                    Directories = WorkspaceFormat.Directories(root, item).ToArray(),
                    Title = ReadString(item, "title"),
                    SessionCount = ids.Length, IndexedIds = ids
                };
                if (includeAvailability)
                {
                    try
                    {
                        var logs = new SessionCatalog(dshHome).ListSessions(EncodeWorkspacePath(workspace.Path));
                        workspace.AvailableCount = logs.Select(s => s.Id).Intersect(ids, StringComparer.Ordinal).Count();
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* Show the load error when opened. */ }
                }
                result.Add(workspace);
            }
            return result;
        }

        internal record SessionGap(string Id, bool Duplicate, string[] OtherLogs);

        internal List<SessionGap> InspectSessionGaps(SessionEditWorkspace workspace, List<SessionConversationInfo> loaded)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var present = loaded.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
            var missing = workspace.IndexedIds.Where(id => !present.Contains(id)).ToHashSet(StringComparer.Ordinal);
            var other = new List<(string Id, string Path)>();
            if (missing.Count > 0 && Directory.Exists(sessionsRoot))
            {
                RejectLinkedDirectory(sessionsRoot);
                foreach (var folder in new DirectoryInfo(sessionsRoot).EnumerateDirectories())
                {
                    if (folder.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
                        folder.Name.Equals(EncodeWorkspacePath(workspace.Path), StringComparison.OrdinalIgnoreCase)) continue;
                    foreach (var dir in folder.EnumerateDirectories())
                    {
                        if (!missing.Contains(dir.Name) || dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                        var log = new FileInfo(Path.Combine(dir.FullName, SessionStoragePaths.LogFileName));
                        if (log.Exists && !log.Attributes.HasFlag(FileAttributes.ReparsePoint))
                            other.Add((dir.Name, log.FullName));
                    }
                }
            }
            var result = new List<SessionGap>();
            foreach (string id in workspace.IndexedIds)
            {
                if (!seen.Add(id)) result.Add(new(id, true, Array.Empty<string>()));
                else if (missing.Contains(id)) result.Add(new(id, false, other.Where(x => x.Id == id).Select(x => x.Path).ToArray()));
            }
            return result;
        }

        public List<SessionConversationInfo> ListSessions(SessionEditWorkspace workspace) => ListSessions(workspace, default);

        internal List<SessionConversationInfo> ListSessions(SessionEditWorkspace workspace, CancellationToken stop)
        {
            stop.ThrowIfCancellationRequested();
            if (workspace == null) return new List<SessionConversationInfo>();
            var root = LoadIndex(false);
            JsonObject tables = root["tables"] as JsonObject;
            JsonObject workspaces = tables == null ? null : tables["workspaces"] as JsonObject;
            JsonObject record = workspaces == null ? null : workspaces[workspace.Id] as JsonObject;
            if (record == null) return new List<SessionConversationInfo>();
            // Only sessions in the workspace index belong to the workspace. Leftover
            // directories from an interrupted delete must not be listed (operations would
            // fail the ownership check in EditSessions with 会话不属于源工作区).
            HashSet<string> allowed = new HashSet<string>(ReadStringList(record["sessionIds"]), StringComparer.Ordinal);
            // Reject a stale UI workspace before reading its logs. If the path was moved,
            // the selected ID must not accidentally read a detached copy of the old workspace.
            if (!string.Equals(WorkspacePath(root, record), workspace.Path, StringComparison.Ordinal))
                throw new InvalidDataException("工作区已变化，请刷新后重试。");
            var list = new SessionCatalog(dshHome).ListSessions(EncodeWorkspacePath(workspace.Path), true, allowed, stop);
            var archived = ArchivedIds(root);
            foreach (SessionConversationInfo item in list)
            {
                stop.ThrowIfCancellationRequested();
                item.WorkspaceName = string.IsNullOrEmpty(workspace.Title) ? workspace.Path : workspace.Title;
                item.IsArchived = archived?.Contains(item.Id);
            }
            return list;
        }

    }
}
