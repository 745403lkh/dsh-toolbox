using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;

namespace WpfShell
{
    public partial class SessionEditorService
    {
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
            if (!DeletedSessions().Contains(entry)) throw new InvalidOperationException("回收站记录不存在。");
            string id = entry.Substring(27);
            if (id.Length == 0 || id.EndsWith('.') || id.Trim() != id) throw new InvalidDataException("无效会话 ID。");
            string dir = Path.Combine(backupRoot, entry);
            string stash = Path.Combine(dir, id);
            if ((File.GetAttributes(stash) & FileAttributes.ReparsePoint) != 0) throw new IOException("不支持链接目录。");
            JsonObject previous = JsonNode.Parse(File.ReadAllText(Path.Combine(dir, "workspace.json"))).AsObject();
            var matches = GetWorkspacesTable(previous).Where(x => x.Value is JsonObject w &&
                ReadStringList(w["sessionIds"]).Contains(id)).ToList();
            if (matches.Count != 1) throw new InvalidDataException("无法确定原工作区。");
            using var guard = new FileStream(workspaceJsonPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var root = LoadIndex();
            var table = GetWorkspacesTable(root);
            var ws = RequireWorkspace(table, matches[0].Key);
            string path = WorkspacePath(root, ws);
            if (string.IsNullOrEmpty(path) || path != WorkspacePath(previous, matches[0].Value.AsObject()))
                throw new InvalidOperationException("原工作区路径已改变，停止恢复。");
            if (table.Any(pair => pair.Value is JsonObject w && ReadStringList(w["sessionIds"]).Contains(id)))
                throw new InvalidOperationException("该会话已存在。");
            var ids = ws["sessionIds"]?.AsArray() ?? throw new InvalidDataException("会话索引无效。");
            string target = Path.Combine(sessionsRoot, EncodeWorkspacePath(path), id);
            if (Path.Exists(target)) throw new IOException("目标会话目录已存在。");
            VerifyCopiedSession(Path.Combine(stash, "session.v4.jsonl.zstd"), id);
            BackupIndex("restore-session");
            ids.Insert(0, id);
            ws["updatedAt"] = Now();
            MoveDirectory(stash, target);
            try { SaveIndex(root); }
            catch { MoveDirectory(target, stash); throw; }
        }
    }
}
