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
                string log = Path.Combine(folder, id, SessionStoragePaths.LogFileName);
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
            if (!copy && selection == null && target != null)
                MergeWorkspaceDirectories(root, table, source, target, expectedSource, expectedTarget);
            var ids = selection == null ? remaining.ToArray() : selection.Distinct().ToArray();
            if (copy && selection == null) ids = CheckCopySources(folder, remaining, false, confirmSkip).ToArray();
            if (ids.Except(remaining).Any()) throw new InvalidDataException("会话不属于源工作区。");
            foreach (string id in ids)
            {
                string dir = Path.Combine(folder, id);
                RejectLinkedDirectory(dir);
                if (!File.Exists(Path.Combine(dir, SessionStoragePaths.LogFileName))) throw new InvalidDataException("缺少会话日志：" + id);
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
                    string log = Path.Combine(dir, SessionStoragePaths.LogFileName);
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
                        WriteEditedLog(log, Path.Combine(publish.Source, SessionStoragePaths.LogFileName), id, copy ? key : null, path);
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

        private static void MergeWorkspaceDirectories(JsonObject root, JsonObject workspaces,
            JsonObject source, JsonObject target, SessionEditWorkspace expectedSource, SessionEditWorkspace expectedTarget)
        {
            var sourceDirectories = WorkspaceFormat.Directories(root, source).ToArray();
            var targetDirectories = WorkspaceFormat.Directories(root, target).ToArray();
            if ((expectedSource?.Directories is string[] confirmedSource && !sourceDirectories.SequenceEqual(confirmedSource)) ||
                (expectedTarget?.Directories is string[] confirmedTarget && !targetDirectories.SequenceEqual(confirmedTarget)))
                throw new InvalidOperationException("已确认的工作区文件夹已变化，请刷新后重新确认。");

            // A legacy path-only workspace has no environment resources to update.
            string targetEnvironment = ReadString(target, "defaultEnvironmentId");
            if (targetEnvironment.Length == 0) return;
            if (root["tables"]?["environments"]?[targetEnvironment] is not JsonObject environment ||
                environment["resources"] is not JsonArray resources)
                throw new InvalidDataException("目标工作区的环境资源无效。");

            string DirectoryKey(string directory)
            {
                if (!Path.IsPathFullyQualified(directory))
                    throw new InvalidDataException("工作区文件夹必须是绝对路径：" + directory);
                return Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
            }

            var existing = new HashSet<string>(targetDirectories.Select(DirectoryKey),
                OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            var additions = sourceDirectories.Where(directory => existing.Add(DirectoryKey(directory))).ToArray();
            if (additions.Length == 0) return;
            if (workspaces.Any(pair => pair.Value is JsonObject workspace &&
                !ReferenceEquals(workspace, target) && !ReferenceEquals(workspace, source) &&
                ReadString(workspace, "defaultEnvironmentId") == targetEnvironment))
                throw new InvalidOperationException("目标环境与其他工作区共用，无法安全添加文件夹。");

            foreach (string directory in additions)
                resources.Add(new JsonObject { ["kind"] = "dir", ["path"] = directory });
            string updated = Now();
            environment["updatedAt"] = updated;
            target["updatedAt"] = updated;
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

    }
}
