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
    /// <summary>
    /// Copies, moves and deletes DSH sessions between workspaces. Operates on the
    /// DSH home directly (sessions/&lt;encoded-workspace&gt;/&lt;id&gt;/session.v4.jsonl.zstd and
    /// storages/workspace.json); the caller decides when DSH is allowed to run.
    /// </summary>
    public partial class SessionEditorService
    {
        private static readonly JsonSerializerOptions IndexWriteOptions = new JsonSerializerOptions(JsonSerializerOptions.Default)
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private readonly string dshHome;
        private readonly string sessionsRoot;
        private readonly string workspaceJsonPath;
        private readonly string backupRoot;

        public SessionEditorService(string dshHome, string backupRoot = null)
        {
            var paths = new SessionStoragePaths(dshHome);
            this.dshHome = paths.Home;
            sessionsRoot = paths.Sessions;
            workspaceJsonPath = paths.Index;
            this.backupRoot = string.IsNullOrEmpty(backupRoot)
                ? SessionStoragePaths.ToolboxFolder("dsh-toolbox", "session-edits")
                : Path.GetFullPath(backupRoot);
        }

        public string DshHome { get { return dshHome; } }
        public string WorkspaceJsonPath { get { return workspaceJsonPath; } }
        public string BackupRoot { get { return backupRoot; } }

        /// <summary>DSH encodes a workspace path into the sessions subfolder name.</summary>
        public static string EncodeWorkspacePath(string path) => WorkspaceFormat.ProjectKey(path);

        private FileStream LockWorkspace(bool allowPendingRecovery = false)
        {
            RejectLinkedDirectory(Path.GetDirectoryName(workspaceJsonPath));
            if ((File.GetAttributes(workspaceJsonPath) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("工作区索引不能是链接。");
            return ToolboxWriteLock.Workspace(dshHome, allowPendingRecovery);
        }

        private FileStream LockTrash()
        {
            RejectLinkedDirectory(backupRoot, allowMissing: true);
            return ToolboxWriteLock.Acquire(backupRoot, "trash.lock");
        }

        public void RenameWorkspace(SessionEditWorkspace expected, string title)
        {
            using var lease = LockWorkspace();
            title = title?.Trim();
            if (string.IsNullOrEmpty(title) || title.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0)
                throw new InvalidOperationException("请输入有效的工作区名称。");
            using var guard = new FileStream(workspaceJsonPath, FileMode.Open, FileAccess.Read,
                FileShare.Read | FileShare.Delete);
            JsonObject root = LoadIndex();
            JsonObject ws = RequireWorkspace(GetWorkspacesTable(root), expected.Id);
            if (ReadString(ws, "title") != expected.Title || WorkspacePath(root, ws) != expected.Path)
                throw new InvalidOperationException("工作区已变化，请刷新后重试。");
            if (expected.Title == title) return;
            ws["title"] = title;
            ws["updatedAt"] = Now();
            string history = BackupIndex("rename-workspace", root);
            File.WriteAllText(Path.Combine(history, "rename.json"), new JsonObject {
                ["id"] = expected.Id, ["title"] = title, ["after"] = root.DeepClone()
            }.ToJsonString(IndexWriteOptions));
            SaveIndex(root);
        }

        public string RelinkWorkspace(SessionEditWorkspace expected, string directory)
        {
            using var lease = LockWorkspace();
            return RelinkCore(expected, directory, default);
        }

        private string RelinkCore(SessionEditWorkspace expected, string directory, CancellationToken token, string moveSource = null,
            SessionJournal supplied = null)
        {
            token.ThrowIfCancellationRequested();
            if (!Path.IsPathFullyQualified(directory) || !Directory.Exists(moveSource ?? directory))
                throw new IOException("目标目录不可访问。");
            string target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
            string key = EncodeWorkspacePath(target);
            string oldKey = EncodeWorkspacePath(expected.Path);
            if (oldKey.Length == 0 || key.Equals(oldKey, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("原路径为空，或新旧路径映射到相同会话目录。");
            using var guard = new FileStream(workspaceJsonPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            JsonObject root = LoadIndex();
            JsonObject table = GetWorkspacesTable(root);
            JsonObject ws = RequireWorkspace(table, expected.Id);
            if (WorkspacePath(root, ws) != expected.Path || ReadString(ws, "title") != expected.Title ||
                ws["sessionIds"] is not JsonArray ids || ids.Count != expected.SessionCount ||
                !ReadStringList(ids).SequenceEqual(expected.IndexedIds))
                throw new InvalidOperationException("工作区已变化或格式不支持，请刷新后重试。");
            string envId = ReadString(ws, "defaultEnvironmentId");
            foreach (var item in table)
            {
                if (item.Key == expected.Id || item.Value is not JsonObject other) continue;
                string otherKey = EncodeWorkspacePath(WorkspacePath(root, other));
                if (otherKey.Equals(key, StringComparison.OrdinalIgnoreCase) ||
                    otherKey.Equals(oldKey, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrEmpty(envId) && ReadString(other, "defaultEnvironmentId") == envId))
                    throw new InvalidOperationException("其他工作区已使用该目录或环境。");
            }
            if (!string.IsNullOrEmpty(envId))
            {
                if (root["tables"]?["environments"]?[envId]?["resources"] is not JsonArray resources ||
                    resources.Count != 1 || resources[0] is not JsonObject resource ||
                    ReadString(resource, "path") != expected.Path || ReadString(resource, "kind") != "dir")
                    throw new InvalidOperationException("仅支持单一本地目录环境。");
                resource["path"] = target;
                root["tables"]["environments"][envId]["updatedAt"] = Now();
            }
            ws["updatedAt"] = Now();
            if (ws.ContainsKey("path")) ws["path"] = target;
            if (WorkspacePath(root, ws) != target) throw new InvalidDataException("路径校验失败。");
            string destination = Path.Combine(sessionsRoot, key);
            if (Path.Exists(destination)) throw new IOException("目标已存在会话数据，禁止覆盖。");
            if (supplied != null && supplied.Before != HashBytes(RequireOriginalIndex(root)))
                throw new IOException("工作区索引在项目迁移中发生变化。");
            string backup = supplied?.BackupDir ?? BackupIndex("relink", root);
            var journal = supplied ?? BeginSessionJournal(root, backup, moveSource != null ? "move" : "relink",
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(expected.Path)), target, expected.Id);
            try
            {
                JournalStep publication = ids.Count == 0 ? null : BeginPublish(journal, destination, "session-store");
                string stage = publication?.Source;
                if (publication != null)
                {
                    RejectLinkedDirectory(Path.GetDirectoryName(stage), allowMissing: true);
                    Directory.CreateDirectory(stage);
                    RejectLinkedDirectory(stage);
                }
                foreach (var node in ids)
                {
                    token.ThrowIfCancellationRequested();
                    string id = node?.GetValue<string>();
                    if (string.IsNullOrWhiteSpace(id) || id == "." || id.EndsWith('.') ||
                        id.Trim() != id || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                        throw new InvalidDataException("无效会话 ID。");
                    string source = Path.Combine(sessionsRoot, oldKey, id);
                    string output = Path.Combine(stage, id);
                    if (Directory.Exists(output)) throw new InvalidDataException("会话 ID 重复。");
                    RejectLinkedDirectory(source);
                    InventoryProject(source, token);
                    CopyTree(source, output, 0, null, token);
                    string log = Path.Combine(output, "session.v4.jsonl.zstd");
                    File.Delete(log);
                    WriteEditedLog(Path.Combine(source, Path.GetFileName(log)), log, id, null, target);
                }
                token.ThrowIfCancellationRequested();
                if (ManifestStore.DshProcessCount() > 0)
                    throw new InvalidOperationException("请先退出 DSH。");
                // Keep the indexed project in place throughout session staging and validation.
                if (moveSource != null)
                {
                    RejectLinkedDirectory(moveSource);
                    RejectLinkedDirectory(Path.GetDirectoryName(target));
                    if (Path.Exists(target)) throw new IOException("目标已存在：" + target);
                    CheckIndexUnchanged(root);
                }
                token.ThrowIfCancellationRequested();
                if (publication != null) PublishJournaled(journal, publication);
                if (moveSource != null) StashJournaled(journal, moveSource, target, kind: "project-move");
                PrepareCommit(journal, root);
                SaveIndex(root);
                SessionJournalCheckpoint?.Invoke("index-committed");
            }
            catch (Exception failure)
            {
                if (supplied != null) throw;
                try { if (ResolveJournal(journal, ordinaryFailure: true)) return backup; }
                catch (Exception recovery) { throw new AggregateException("项目迁移未完成，请检查恢复记录：" + JournalPath, failure, recovery); }
                throw;
            }
            if (supplied == null && !ResolveJournal(journal)) throw new IOException("工作区迁移未提交，已恢复。");
            return backup;
        }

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
                        var log = new FileInfo(Path.Combine(dir.FullName, "session.v4.jsonl.zstd"));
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

        public SessionEditResult CopySession(string from, string to, string id) => EditSessions(from, to, new[] { id }, true);
        public SessionEditResult MoveSession(string from, string to, string id) => EditSessions(from, to, new[] { id }, false);
        public SessionEditResult DeleteSession(string from, string id) => EditSessions(from, null, new[] { id }, false);
        public int CopyWorkspace(string from, string to, Action<int, int> progress, Func<int, string[], bool> confirmSkip = null)
            => EditSessions(from, to, null, true, progress, confirmSkip).Count;
        public int MergeWorkspace(string from, string to, Action<int, int> progress) => EditSessions(from, to, null, false, progress).Count;
        public int DeleteWorkspace(string from, Action<int, int> progress) => EditSessions(from, null, null, false, progress).Count;

        // Only non-destructive whole-workspace copies may omit unavailable logs.
        // Decide before creating a backup, staging files or changing the index.
        private static List<string> CheckCopySources(string folder, List<string> ids, bool includeProject,
            Func<int, string[], bool> confirmSkip)
        {
            var valid = new List<string>();
            var issues = new List<string>();
            foreach (string id in ids)
            {
                string log = Path.Combine(folder, id, "session.v4.jsonl.zstd");
                try
                {
                    RejectLinkedDirectory(log);
                    var events = SessionRepairService.ReadEventsForEdit(log);
                    if (events.Count == 0 || ReadString(events[0], "type") != "session" || ReadString(events[0], "id") != id)
                        throw new InvalidDataException("会话头与索引不匹配");
                    valid.Add(id);
                }
                catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
                {
                    issues.Add(id + " · 缺少会话目录或 v4 日志");
                }
                catch (InvalidDataException ex) { issues.Add(id + " · " + ex.Message); }
            }
            if (issues.Count == 0) return valid;
            if (confirmSkip == null || (!includeProject && valid.Count == 0))
                throw new InvalidDataException("未复制。请核对源会话目录：" + folder + "\n" + string.Join("\n", issues));
            if (!confirmSkip(valid.Count, issues.ToArray())) throw new OperationCanceledException();
            if (ManifestStore.DshProcessCount() != 0) throw new InvalidOperationException("请先退出 DSH。");
            return valid;
        }

        public SessionEditResult EditSessions(string from, string to, IEnumerable<string> selection, bool copy, Action<int,int> progress = null,
            Func<int, string[], bool> confirmSkip = null) =>
            EditSessionsCore(from, to, selection, copy, progress, confirmSkip, null, null);

        // The desktop operation binds the confirmation to the workspace's displayed
        // identity. Whole-workspace operations additionally bind the source membership.
        internal SessionEditResult EditConfirmedSessions(SessionEditWorkspace from, SessionEditWorkspace to,
            IEnumerable<string> selection, bool copy, Action<int,int> progress = null,
            Func<int, string[], bool> confirmSkip = null) =>
            EditSessionsCore(from.Id, to?.Id, selection, copy, progress, confirmSkip, from, to);

        private SessionEditResult EditSessionsCore(string from, string to, IEnumerable<string> selection, bool copy,
            Action<int,int> progress, Func<int, string[], bool> confirmSkip,
            SessionEditWorkspace expectedSource, SessionEditWorkspace expectedTarget)
        {
            using var lease = LockWorkspace();
            using var trash = to == null ? LockTrash() : null;
            if (from == to || (copy && to == null)) throw new InvalidOperationException("目标工作区无效。");
            var root = LoadIndex();
            var table = GetWorkspacesTable(root);
            var source = RequireWorkspace(table, from);
            var target = to == null ? null : RequireWorkspace(table, to);
            string folder = Path.Combine(sessionsRoot, EncodeWorkspacePath(WorkspacePath(root, source)));
            string path = target == null ? null : WorkspacePath(root, target);
            var remaining = ReadStringList(source["sessionIds"]);
            if ((expectedSource != null &&
                    (WorkspacePath(root, source) != expectedSource.Path || ReadString(source, "title") != expectedSource.Title ||
                     (selection == null && !remaining.SequenceEqual(expectedSource.IndexedIds)))) ||
                (expectedTarget != null && (path != expectedTarget.Path || ReadString(target, "title") != expectedTarget.Title)))
                throw new InvalidOperationException("已确认的工作区已变化，请刷新后重新确认。");
            var ids = selection == null ? remaining.ToArray() : selection.Distinct().ToArray();
            if (copy && selection == null) ids = CheckCopySources(folder, remaining, false, confirmSkip).ToArray();
            if (ids.Except(remaining).Any()) throw new InvalidDataException("会话不属于源工作区。");
            foreach (string id in ids)
            {
                string dir = Path.Combine(folder, id);
                RejectLinkedDirectory(dir);
                if (!File.Exists(Path.Combine(dir, "session.v4.jsonl.zstd"))) throw new InvalidDataException("缺少会话日志：" + id);
            }
            string backup = BackupIndex(copy ? "copy-session" : target != null ? "move-session" : "remove-sessions", root);
            var journal = BeginSessionJournal(root, backup);
            int done = 0;
            try
            {
                foreach (string id in ids)
                {
                    string dir = Path.Combine(folder, id);
                    InventoryProject(dir, default);
                    string log = Path.Combine(dir, "session.v4.jsonl.zstd");
                    if (target != null)
                    {
                        string key = copy ? "session-" + Guid.NewGuid() : id;
                        string output = Path.Combine(sessionsRoot, EncodeWorkspacePath(path), key);
                        RejectLinkedDirectory(Path.GetDirectoryName(output), allowMissing: true);
                        Directory.CreateDirectory(Path.GetDirectoryName(output));
                        RejectLinkedDirectory(Path.GetDirectoryName(output));
                        var publish = BeginPublish(journal, output);
                        RejectLinkedDirectory(Path.GetDirectoryName(publish.Source), allowMissing: true);
                        Directory.CreateDirectory(publish.Source);
                        RejectLinkedDirectory(publish.Source);
                        WriteEditedLog(log, Path.Combine(publish.Source, "session.v4.jsonl.zstd"), id, copy ? key : null, path);
                        CopyOtherFiles(dir, publish.Source);
                        PublishJournaled(journal, publish);
                        target["sessionIds"].AsArray().Insert(done, key);
                        target["updatedAt"] = Now();
                    }
                    if (!copy)
                    {
                        string bin = target == null ? BackupIndex("delete-" + id, root) : backup;
                        string stash = Path.Combine(bin, id);
                        StashJournaled(journal, dir, stash);
                        remaining.Remove(id);
                        if (target == null && root["global"] is JsonObject global)
                        {
                            RemoveFromGlobal(global, "archivedSessionIds", id);
                            RemoveFromGlobal(global, "pinnedSessionIds", id);
                        }
                    }
                    done++;
                    progress?.Invoke(done, ids.Length);
                }
                if (!copy)
                {
                    source["sessionIds"] = ToStringArray(remaining);
                    source["updatedAt"] = Now();
                    if (selection == null) RemoveWorkspaceRecord(root, from);
                }
                PrepareCommit(journal, root);
                SaveIndex(root);
                SessionJournalCheckpoint?.Invoke("index-committed");
            }
            catch (Exception failure)
            {
                try { if (ResolveJournal(journal, ordinaryFailure: true))
                    return new SessionEditResult { Count = done, BackupDir = backup }; }
                catch (Exception recovery) { throw new AggregateException("会话事务未完成，请检查恢复记录：" + JournalPath, failure, recovery); }
                throw;
            }
            if (!ResolveJournal(journal)) throw new IOException("会话操作未提交，已恢复原状态。");
            return new SessionEditResult { Count = done, BackupDir = backup };
        }

        private static void RemoveWorkspaceRecord(JsonObject root, string workspaceId)
        {
            JsonObject tables = root["tables"] as JsonObject;
            JsonObject workspaces = tables == null ? null : tables["workspaces"] as JsonObject;
            if (workspaces == null) throw new InvalidDataException("workspace.json 里没有 tables.workspaces。");
            if (workspaces[workspaceId] == null) throw new InvalidOperationException("找不到工作区：" + workspaceId);
            string environment = ReadString(workspaces[workspaceId].AsObject(), "defaultEnvironmentId");
            workspaces.Remove(workspaceId);
            if (environment.Length > 0 && tables["environments"] is JsonObject envs &&
                !workspaces.Any(pair => ReadString(pair.Value.AsObject(), "defaultEnvironmentId") == environment))
                envs.Remove(environment);
            JsonObject global = root["global"] as JsonObject;
            if (global != null)
            {
                List<string> ids = ReadStringList(global["workspaceIds"]);
                if (ids.Remove(workspaceId)) global["workspaceIds"] = ToStringArray(ids);
            }
        }

        /// <summary>
        /// Full workspace copy: copies the workspace directory to newDir, creates a new
        /// environment + workspace record pointing there, and copies every session with a
        /// new id (cwd = newDir). The original workspace / directory is untouched.
        /// </summary>
        public SessionEditResult DuplicateWorkspace(string sourceWorkspaceId, string newTitle, string newDir, Action<int, int> progress,
            Func<int, string[], bool> confirmSkip = null) =>
            DuplicateWorkspaceCore(sourceWorkspaceId, newTitle, newDir, progress, confirmSkip, null);

        internal SessionEditResult DuplicateConfirmedWorkspace(SessionEditWorkspace source, string newTitle, string newDir,
            Action<int, int> progress, Func<int, string[], bool> confirmSkip = null) =>
            DuplicateWorkspaceCore(source.Id, newTitle, newDir, progress, confirmSkip, source);

        private SessionEditResult DuplicateWorkspaceCore(string sourceWorkspaceId, string newTitle, string newDir,
            Action<int, int> progress, Func<int, string[], bool> confirmSkip, SessionEditWorkspace confirmed)
        {
            using var lease = LockWorkspace();
            JsonObject root = LoadIndex();
            JsonObject workspaces = GetWorkspacesTable(root);
            JsonObject sourceWs = RequireWorkspace(workspaces, sourceWorkspaceId);
            string sourcePath = WorkspacePath(root, sourceWs);
            if (confirmed != null && (sourcePath != confirmed.Path || ReadString(sourceWs, "title") != confirmed.Title ||
                !ReadStringList(sourceWs["sessionIds"]).SequenceEqual(confirmed.IndexedIds)))
                throw new InvalidOperationException("已确认的工作区已变化，请刷新后重新确认。");
            if (string.IsNullOrEmpty(sourcePath) || !Directory.Exists(sourcePath))
                throw new InvalidOperationException("找不到工作区目录：" + sourcePath);

            if (WorkspaceFormat.Directories(root, sourceWs).Count() != 1)
                throw new InvalidOperationException("多目录环境暂不支持整体复制，避免遗漏关联目录。");
            RejectLinkedDirectory(sourcePath);
            string fullNew = Path.GetFullPath(newDir.Trim());
            string fullSource = Path.GetFullPath(sourcePath).TrimEnd('\\', '/');
            string cmpNew = fullNew.TrimEnd('\\', '/');
            if (string.Equals(cmpNew, fullSource, StringComparison.OrdinalIgnoreCase) ||
                cmpNew.StartsWith(fullSource + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                fullSource.StartsWith(cmpNew + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("新目录不能和原目录相同，也不能互相包含。");
            fullNew = cmpNew;
            string finalSessions = Path.Combine(sessionsRoot, EncodeWorkspacePath(fullNew));
            if (Path.Exists(fullNew) || Path.Exists(finalSessions))
                throw new InvalidOperationException("目标目录或会话存储已存在，请指定新目录：" + fullNew);

            string title = string.IsNullOrWhiteSpace(newTitle)
                ? (ReadString(sourceWs, "title") + " 副本")
                : newTitle.Trim();
            List<string> sourceIds = ReadStringList(sourceWs["sessionIds"]);
            string sourceFold = Path.Combine(sessionsRoot, EncodeWorkspacePath(sourcePath));
            sourceIds = CheckCopySources(sourceFold, sourceIds, true, confirmSkip);

            string backup = BackupIndex("copy-workspace", root);
            CheckIndexUnchanged(root);
            var journal = BeginSessionJournal(root, backup, "duplicate", fullSource, fullNew, sourceWorkspaceId);
            int copied = 0;
            string newWsId = Guid.NewGuid().ToString();
            string newEnvId = Guid.NewGuid().ToString();
            string now = Now();
            try
            {
                var projectPublication = BeginPublish(journal, fullNew, "project-publish");
                string stage = projectPublication.Source;
                RejectLinkedDirectory(Path.GetDirectoryName(stage), allowMissing: true);
                var sessionPublication = sourceIds.Count == 0 ? null : BeginPublish(journal, finalSessions, "session-store");
                string sessionStage = sessionPublication?.Source;
                if (sessionPublication != null)
                {
                    RejectLinkedDirectory(Path.GetDirectoryName(sessionStage), allowMissing: true);
                    Directory.CreateDirectory(sessionStage);
                    RejectLinkedDirectory(sessionStage);
                }
                var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
                int totalFiles = 0;
                foreach (string file in Directory.EnumerateFiles(sourcePath, "*", options)) totalFiles++;
                CopyTree(sourcePath, stage, totalFiles, progress);
                SealPublication(journal, projectPublication);
                JsonObject root2 = root;
                JsonObject w2 = GetWorkspacesTable(root2);
                JsonObject tables2 = root2["tables"] as JsonObject;
                JsonObject envs = tables2 == null ? null : tables2["environments"] as JsonObject;
                if (envs == null) throw new InvalidDataException("workspace.json 里没有 tables.environments。");
                envs[newEnvId] = new JsonObject
                {
                    ["resources"] = new JsonArray(new JsonObject { ["kind"] = "dir", ["path"] = fullNew }),
                    ["createdAt"] = now,
                    ["updatedAt"] = now
                };
                w2[newWsId] = new JsonObject
                {
                    ["title"] = title,
                    ["defaultEnvironmentId"] = newEnvId,
                    ["sessionIds"] = new JsonArray(),
                    ["createdAt"] = now,
                    ["updatedAt"] = now
                };
                JsonObject global = root2["global"] as JsonObject;
                if (global != null)
                {
                    List<string> wids = ReadStringList(global["workspaceIds"]);
                    wids.Add(newWsId);
                    global["workspaceIds"] = ToStringArray(wids);
                }
                foreach (string id in sourceIds)
                {
                    if (string.IsNullOrWhiteSpace(id) || id.EndsWith('.') || id.Trim() != id || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                        throw new InvalidDataException("无效会话 ID。");
                    string newId = "session-" + Guid.NewGuid().ToString();
                    string source = Path.Combine(sourceFold, id);
                    string output = Path.Combine(sessionStage, newId);
                    RejectLinkedDirectory(source);
                    InventoryProject(source, default);
                    CopyTree(source, output, 0, null);
                    string log = Path.Combine(output, "session.v4.jsonl.zstd");
                    File.Delete(log);
                    WriteEditedLog(Path.Combine(source, Path.GetFileName(log)), log, id, newId, fullNew);
                    w2[newWsId]["sessionIds"].AsArray().Add(newId);
                    copied++;
                    if (progress != null) progress(copied, sourceIds.Count);
                }
                using var guard = new FileStream(workspaceJsonPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                CheckIndexUnchanged(root);
                if (ManifestStore.DshProcessCount() != 0) throw new InvalidOperationException("请先退出 DSH。");
                if (sessionPublication != null) SealPublication(journal, sessionPublication);
                PublishJournaled(journal, projectPublication);
                if (sessionPublication != null) PublishJournaled(journal, sessionPublication);
                PrepareCommit(journal, root2);
                SaveIndex(root2);
                SessionJournalCheckpoint?.Invoke("index-committed");
            }
            catch (Exception failure)
            {
                try { if (ResolveJournal(journal, ordinaryFailure: true))
                    return new SessionEditResult { Count = copied, NewWorkspaceId = newWsId, BackupDir = backup }; }
                catch (Exception recovery) { throw new AggregateException("项目复制未完成，请检查恢复记录：" + JournalPath, failure, recovery); }
                throw;
            }
            if (!ResolveJournal(journal)) throw new IOException("项目复制未提交，已恢复。");
            return new SessionEditResult { Count = copied, NewWorkspaceId = newWsId, BackupDir = backup };
        }

        private static void CopyTree(string source, string target, int totalFiles, Action<int, int> progress, CancellationToken token = default)
        {
            Directory.CreateDirectory(target);
            Stack<string> pending = new Stack<string>();
            pending.Push(source);
            int done = 0;
            while (pending.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                string dir = pending.Pop();
                string rel = Path.GetRelativePath(source, dir);
                string outDir = rel == "." ? target : Path.Combine(target, rel);
                Directory.CreateDirectory(outDir);
                foreach (string file in Directory.GetFiles(dir))
                {
                    token.ThrowIfCancellationRequested();
                    if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) continue;
                    File.Copy(file, Path.Combine(outDir, Path.GetFileName(file)), false);
                    done++;
                    if (progress != null && (done % 20 == 0 || done == totalFiles))
                        progress(done, Math.Max(totalFiles, 1));
                }
                foreach (string sub in Directory.GetDirectories(dir))
                {
                    // Do not follow junctions / symlinks (node_modules often has them).
                    if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0) continue;
                    pending.Push(sub);
                }
            }
            if (progress != null) progress(Math.Max(totalFiles, 1), Math.Max(totalFiles, 1));
        }

        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<JsonObject, byte[]> originals = new();

        private JsonObject LoadIndex(bool forWrite = true)
        {
            if (!File.Exists(workspaceJsonPath)) throw new InvalidOperationException("找不到 " + workspaceJsonPath);
            byte[] original = File.ReadAllBytes(workspaceJsonPath);
            using var stream = new MemoryStream(original, false);
            using var reader = new StreamReader(stream, Encoding.UTF8, true);
            JsonObject root = JsonNode.Parse(reader.ReadToEnd()) as JsonObject;
            if (root == null) throw new InvalidDataException("workspace.json 不是 JSON 对象。");
            if (forWrite) { WorkspaceFormat.Validate(root); originals.Add(root, original); }
            return root;
        }

        private static JsonObject GetWorkspacesTable(JsonObject root)
        {
            JsonObject tables = root["tables"] as JsonObject;
            JsonObject workspaces = tables == null ? null : tables["workspaces"] as JsonObject;
            if (workspaces == null) throw new InvalidDataException("workspace.json 里没有 tables.workspaces。");
            return workspaces;
        }

        private static JsonObject RequireWorkspace(JsonObject workspaces, string id)
        {
            JsonObject ws = workspaces[id] as JsonObject;
            if (ws == null) throw new InvalidOperationException("找不到工作区：" + id);
            return ws;
        }

        /// <summary>
        /// DSH 0.4 workspace v3 keeps the path in tables.environments via defaultEnvironmentId;
        /// older stores had a path field right on the workspace record.
        /// </summary>
        private static string WorkspacePath(JsonObject root, JsonObject ws) =>
            WorkspaceFormat.Directories(root, ws).FirstOrDefault() ?? "";

        private string BackupIndex(string label, JsonObject root)
        {
            byte[] original = RequireOriginalIndex(root);
            CheckIndexUnchanged(root);
            RejectLinkedDirectory(backupRoot, allowMissing: true);
            // Legacy trash readers require the exact 19-character timestamp before "-delete-".
            string dir;
            for (int attempt = 0; ; attempt++)
            {
                dir = Path.Combine(backupRoot, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + "-" + label);
                if (!Path.Exists(dir)) break;
                if (attempt >= 20) throw new IOException("备份目录已存在，请重试。");
                Thread.Sleep(1);
            }
            Directory.CreateDirectory(dir);
            RejectLinkedDirectory(dir);
            using var backup = new FileStream(Path.Combine(dir, "workspace.json"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
            backup.Write(original, 0, original.Length);
            backup.Flush(true);
            return dir;
        }

        private byte[] RequireOriginalIndex(JsonObject root)
        {
            if (!originals.TryGetValue(root, out byte[] original))
                throw new InvalidOperationException("缺少工作区索引快照，请刷新后重试。");
            return original;
        }

        private void CheckIndexUnchanged(JsonObject root)
        {
            if (!File.ReadAllBytes(workspaceJsonPath).SequenceEqual(RequireOriginalIndex(root)))
                throw new IOException("工作区已变化，请刷新后重试。");
        }

        private void SaveIndex(JsonObject root)
        {
            WorkspaceFormat.Validate(root);
            string json = root.ToJsonString(IndexWriteOptions);
            string temp = workspaceJsonPath + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var staged = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(json);
                    staged.Write(bytes, 0, bytes.Length);
                    staged.Flush(true);
                }
                using var guard = new FileStream(workspaceJsonPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                CheckIndexUnchanged(root);
                File.Replace(temp, workspaceJsonPath, null, true);
            }
            catch
            {
                try { File.Delete(temp); } catch { }
                throw;
            }
        }

        private static void WriteEditedLog(string sourceLog, string destLog, string expectedId, string newId, string newCwd)
        {
            List<JsonObject> events = SessionRepairService.ReadEventsForEdit(sourceLog);
            if (events.Count == 0 || ReadString(events[0], "type") != "session")
                throw new InvalidDataException("会话日志第一条不是会话头（session）。");
            JsonObject header = events[0];
            string oldId = ReadString(header, "id");
            if (oldId != expectedId) throw new InvalidDataException("会话头与工作区索引不匹配：" + expectedId);
            if (!string.IsNullOrEmpty(newId)) header["id"] = newId;
            header["cwd"] = newCwd;
            // Moves and relinks keep the header ID, but imported logs may have
            // missing or stale delivery ownership. Normalize only these markers.
            foreach (JsonObject evt in events)
            {
                if (ReadString(evt, "type") == "session-log-deepseek/delivery-accepted" && evt["data"] is JsonObject data)
                    data["sessionId"] = newId ?? expectedId;
                if (!string.IsNullOrEmpty(newId)) RewriteSessionId(evt, oldId, newId);
            }
            SessionRepairService.WriteEventsForEdit(destLog, events);
            VerifyCopiedSession(destLog, newId ?? expectedId);
        }

        private static void VerifyCopiedSession(string path, string expectedId)
        {
            List<JsonObject> events = SessionRepairService.ReadEventsForEdit(path);
            if (events.Count == 0 || ReadString(events[0], "type") != "session" || ReadString(events[0], "id") != expectedId)
                throw new InvalidDataException("复制后的会话头校验失败。");
            foreach (JsonObject evt in events)
            {
                if (ReadString(evt, "type") != "session-log-deepseek/delivery-accepted") continue;
                JsonObject data = evt["data"] as JsonObject;
                if (data != null && ReadString(data, "sessionId") != expectedId)
                    throw new InvalidDataException("复制后的 delivery 标记仍指向别的会话。");
            }
        }

        private static void RewriteSessionId(JsonNode node, string oldId, string newId)
        {
            JsonObject obj = node as JsonObject;
            if (obj != null)
            {
                List<string> keys = new List<string>();
                foreach (KeyValuePair<string, JsonNode> pair in obj) keys.Add(pair.Key);
                foreach (string key in keys)
                {
                    JsonValue value = obj[key] as JsonValue;
                    string text;
                    if (value != null && value.TryGetValue(out text) && string.Equals(text, oldId, StringComparison.Ordinal))
                        obj[key] = newId;
                    else
                        RewriteSessionId(obj[key], oldId, newId);
                }
                return;
            }
            JsonArray array = node as JsonArray;
            if (array != null)
            {
                for (int i = 0; i < array.Count; i++)
                {
                    JsonValue value = array[i] as JsonValue;
                    string text;
                    if (value != null && value.TryGetValue(out text) && string.Equals(text, oldId, StringComparison.Ordinal))
                        array[i] = newId;
                    else
                        RewriteSessionId(array[i], oldId, newId);
                }
            }
        }

        private static void CopyOtherFiles(string sourceDir, string targetDir)
        {
            foreach (string directory in Directory.GetDirectories(sourceDir))
            {
                if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) throw new IOException("会话目录包含链接。");
                CopyTree(directory, Path.Combine(targetDir, Path.GetFileName(directory)), 0, null);
            }
            foreach (string file in Directory.GetFiles(sourceDir))
            {
                string name = Path.GetFileName(file);
                if (string.Equals(name, "session.v4.jsonl.zstd", StringComparison.OrdinalIgnoreCase)) continue;
                File.Copy(file, Path.Combine(targetDir, name), false);
            }
        }

        private static void RemoveFromGlobal(JsonObject global, string name, string sessionId)
        {
            List<string> ids = ReadStringList(global[name]);
            if (ids.RemoveAll(x => string.Equals(x, sessionId, StringComparison.Ordinal)) > 0)
                global[name] = ToStringArray(ids);
        }

        private static string Now()
        {
            return DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        }

        private static string ReadString(JsonObject item, string name)
        {
            if (item == null) return "";
            JsonValue value = item[name] as JsonValue;
            string text;
            if (value != null && value.TryGetValue(out text)) return text ?? "";
            return "";
        }

        private static List<string> ReadStringList(JsonNode node)
        {
            List<string> list = new List<string>();
            JsonArray array = node as JsonArray;
            if (array == null) return list;
            foreach (JsonNode child in array)
            {
                JsonValue value = child as JsonValue;
                string text;
                if (value != null && value.TryGetValue(out text) && text != null) list.Add(text);
            }
            return list;
        }

        private static JsonArray ToStringArray(IEnumerable<string> values)
        {
            JsonArray array = new JsonArray();
            foreach (string value in values) array.Add(JsonValue.Create(value));
            return array;
        }

        private static void MoveDirectory(string source, string target, Action<string> checkpoint = null)
        {
            if (Path.Exists(target)) throw new IOException("目标已存在：" + target);
            RejectLinkedDirectory(source);
            RejectLinkedDirectory(Path.GetDirectoryName(target), allowMissing: true);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            if (string.Equals(WorkspaceFormat.VolumeRoot(source), WorkspaceFormat.VolumeRoot(target), StringComparison.OrdinalIgnoreCase))
            {
                Directory.Move(source, target);
                return;
            }
            var before = InventoryProject(source, default);
            CopyTree(source, target, before.Count, checkpoint == null ? null :
                (done, total) => { if (done < total) checkpoint("cross-copy-progress"); });
            var after = InventoryProject(target, default);
            if (before.Count != after.Count || before.Except(after).Any()) throw new IOException("跨盘校验失败。");
            checkpoint?.Invoke("cross-copy-complete");
            DeleteTree(source);
        }

        private static void CopyDirectory(string source, string target)
        {
            Directory.CreateDirectory(target);
            foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(source, file);
                string dir = Path.Combine(target, Path.GetDirectoryName(relative));
                Directory.CreateDirectory(dir);
                File.Copy(file, Path.Combine(target, relative), true);
            }
        }

        private static void DeleteTree(string dir)
        {
            if (!Directory.Exists(dir)) return;
            foreach (string file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
            {
                try { File.SetAttributes(file, FileAttributes.Normal); } catch { }
            }
            foreach (string sub in Directory.GetDirectories(dir, "*", SearchOption.AllDirectories))
            {
                try { File.SetAttributes(sub, FileAttributes.Normal); } catch { }
            }
            Directory.Delete(dir, true);
        }
    }
}
