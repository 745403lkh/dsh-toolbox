using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;

namespace WpfShell
{
    public partial class SessionEditorService
    {
        public string[] History()
        {
            if (!Directory.Exists(backupRoot)) return Array.Empty<string>();
            return Directory.EnumerateDirectories(backupRoot)
                .Where(d => !File.GetAttributes(d).HasFlag(FileAttributes.ReparsePoint) && File.Exists(Path.Combine(d, "workspace.json")))
                .Select(d => Path.GetFileName(d)).OrderByDescending(name => name).ToArray();
        }

        public void UndoRename(string entry)
        {
            using var lease = LockWorkspace();
            if (!History().Contains(entry) || !entry.EndsWith("-rename-workspace")) throw new InvalidOperationException("没有此重命名记录。");
            string folder = Path.Combine(backupRoot, entry);
            var record = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "rename.json")));
            var root = LoadIndex();
            if (!JsonNode.DeepEquals(root, record["after"])) throw new InvalidOperationException("后续已有修改，无法撤销。");
            string id = record["id"].GetValue<string>();
            var previous = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "workspace.json"))).AsObject();
            var ws = RequireWorkspace(GetWorkspacesTable(root), id);
            ws["title"] = RequireWorkspace(GetWorkspacesTable(previous), id)["title"]?.DeepClone();
            ws["updatedAt"] = Now();
            BackupIndex("undo-rename", root);
            SaveIndex(root);
        }

        public void PurgeDeleted(string entry)
        {
            using var lease = DshExternalTools.ToolboxWriteLock.Workspace(dshHome);
            using var trash = LockTrash();
            if (!DeletedSessions().Contains(entry)) throw new InvalidOperationException("回收站记录不存在。");
            string folder = Path.Combine(backupRoot, entry);
            RejectLinkedDirectory(folder);
            InventoryProject(folder, default);
            DeleteTree(folder);
        }

        public string[] DeletedSessions()
        {
            if (!Directory.Exists(backupRoot)) return Array.Empty<string>();
            return Directory.GetDirectories(backupRoot, "*-delete-*")
                .Where(d => File.Exists(Path.Combine(d, "workspace.json")) &&
                    (File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0)
                .Select(d => Path.GetFileName(d)).Where(name => name.IndexOf("-delete-", StringComparison.Ordinal) == 19 &&
                    name.Length > 27 && !name.EndsWith('.') && name.TrimEnd() == name &&
                    Directory.Exists(Path.Combine(backupRoot, name, name.Substring(27))))
                .OrderByDescending(x => x).ToArray();
        }

        public void RestoreDeleted(string entry)
        {
            if (string.IsNullOrWhiteSpace(entry)) throw new InvalidOperationException("回收站记录不存在。");
            if (HasPendingSessionEdit && !RecoverPendingSessionEditCore(entry)) return;
            using var lease = LockWorkspace();
            using var trash = LockTrash();
            if (!DeletedSessions().Contains(entry)) throw new InvalidOperationException("回收站记录不存在。");
            string id = entry.Substring(27);
            if (id.Length == 0 || id.EndsWith('.') || id.Trim() != id) throw new InvalidDataException("无效会话 ID。");
            string dir = Path.Combine(backupRoot, entry);
            string stash = Path.Combine(dir, id);
            RejectLinkedDirectory(stash);
            InventoryProject(stash, default);
            JsonObject previous = JsonNode.Parse(File.ReadAllText(Path.Combine(dir, "workspace.json"))).AsObject();
            WorkspaceFormat.Validate(previous);
            var matches = GetWorkspacesTable(previous).Where(x => x.Value is JsonObject w &&
                ReadStringList(w["sessionIds"]).Contains(id)).ToList();
            if (matches.Count != 1) throw new InvalidDataException("无法确定原工作区。");
            using var guard = new FileStream(workspaceJsonPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var root = LoadIndex();
            var table = GetWorkspacesTable(root);
            if (!table.ContainsKey(matches[0].Key))
            {
                var restored = matches[0].Value.DeepClone().AsObject();
                restored["sessionIds"] = new JsonArray();
                string envId = ReadString(restored, "defaultEnvironmentId");
                if (envId.Length > 0)
                {
                    var env = previous["tables"]["environments"][envId];
                    var envs = root["tables"]["environments"].AsObject();
                    if (envs.ContainsKey(envId) && !JsonNode.DeepEquals(envs[envId], env)) throw new IOException("环境已改变。");
                    envs[envId] = env.DeepClone();
                }
                string key = EncodeWorkspacePath(WorkspacePath(root, restored));
                if (table.Any(x => EncodeWorkspacePath(WorkspacePath(root, x.Value.AsObject())) == key)) throw new IOException("路径已被占用。");
                table[matches[0].Key] = restored;
                root["global"]?["workspaceIds"]?.AsArray().Add(matches[0].Key);
            }
            var ws = RequireWorkspace(table, matches[0].Key);
            string path = WorkspacePath(root, ws);
            if (string.IsNullOrEmpty(path) || path != WorkspacePath(previous, matches[0].Value.AsObject()))
                throw new InvalidOperationException("原工作区路径已改变，停止恢复。");
            // A process can exit after moving the directory but before committing the index.
            // Only repair the missing directory if the entire original index is still in place.
            bool indexed = table.Any(pair => pair.Value is JsonObject w && ReadStringList(w["sessionIds"]).Contains(id));
            if (indexed && !JsonNode.DeepEquals(root, previous))
                throw new InvalidOperationException("该会话已存在，且工作区索引已变化。");
            var ids = ws["sessionIds"]?.AsArray() ?? throw new InvalidDataException("会话索引无效。");
            string target = Path.Combine(sessionsRoot, EncodeWorkspacePath(path), id);
            RejectLinkedDirectory(Path.GetDirectoryName(target), allowMissing: true);
            if (Path.Exists(target)) throw new IOException("目标会话目录已存在。");
            VerifyCopiedSession(Path.Combine(stash, SessionStoragePaths.LogFileName), id);
            string backup = BackupIndex(indexed ? "recover-session" : "restore-session", root);
            if (!indexed)
            {
                ids.Insert(0, id);
                foreach (string flag in new[] { "pinnedSessionIds", "archivedSessionIds" })
                    if (root["global"]?[flag] is JsonArray flags && ReadStringList(previous["global"]?[flag]).Contains(id)
                        && !ReadStringList(flags).Contains(id)) flags.Add(id);
                ws["updatedAt"] = Now();
            }
            var journal = BeginSessionJournal(root, backup);
            try
            {
                CheckIndexUnchanged(root);
                StashJournaled(journal, stash, target, restore: true);
                PrepareCommit(journal, root, keepIndex: indexed);
                if (indexed) CheckIndexUnchanged(root);
                else SaveIndex(root);
                SessionJournalCheckpoint?.Invoke("index-committed");
            }
            catch (Exception failure)
            {
                try { if (ResolveJournal(journal, ordinaryFailure: true)) return; }
                catch (Exception recovery) { throw new AggregateException("会话恢复未完成，请检查恢复记录：" + JournalPath, failure, recovery); }
                throw;
            }
            if (!ResolveJournal(journal)) throw new IOException("会话恢复未提交，已恢复原状态。");
        }
    }
}
