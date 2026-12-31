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
                    string log = Path.Combine(output, SessionStoragePaths.LogFileName);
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

    }
}
