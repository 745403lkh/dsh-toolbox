using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace WpfShell
{
    /// <summary>One DSH workspace as stored in storages/workspace.json.</summary>
    public class SessionEditWorkspace
    {
        public string Id;
        public string Path;
        public string Title;
        public int SessionCount;

        public string Display
        {
            get
            {
                string name = string.IsNullOrEmpty(Title) ? Path : Title;
                return name + "  (" + SessionCount.ToString(CultureInfo.InvariantCulture) + ")  ·  " + Path;
            }
        }

        public override string ToString() { return Display; }
    }

    public class SessionEditResult
    {
        public int Count;
        public string BackupDir;
        public string NewWorkspaceId;
    }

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
            this.dshHome = string.IsNullOrEmpty(dshHome)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dsh")
                : dshHome;
            sessionsRoot = Path.Combine(this.dshHome, "sessions");
            workspaceJsonPath = Path.Combine(this.dshHome, "storages", "workspace.json");
            this.backupRoot = string.IsNullOrEmpty(backupRoot)
                ? Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "dsh-toolbox", "session-edits")
                : backupRoot;
        }

        public string DshHome { get { return dshHome; } }
        public string WorkspaceJsonPath { get { return workspaceJsonPath; } }
        public string BackupRoot { get { return backupRoot; } }

        /// <summary>DSH encodes a workspace path into the sessions subfolder name.</summary>
        public static string EncodeWorkspacePath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            string p = path.TrimEnd('\\', '/');
            StringBuilder text = new StringBuilder(p.Length + 6);
            text.Append("--");
            foreach (char c in p)
            {
                if (c == '\\' || c == '/') text.Append('-');
                else if (c == ':') continue;
                else if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') ||
                         c == '.' || c == '_' || c == '-')
                    text.Append(c);
                else
                    text.Append('~').Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
            }
            text.Append("--");
            return text.ToString();
        }

        public void RenameWorkspace(SessionEditWorkspace expected, string title)
        {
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
            BackupIndex("rename-workspace");
            SaveIndex(root);
        }

        public string RelinkWorkspace(SessionEditWorkspace expected, string directory)
        {
            if (!Path.IsPathFullyQualified(directory) || !Directory.Exists(directory))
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
                ws["sessionIds"] is not JsonArray ids || ids.Count != expected.SessionCount)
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
            }
            if (ws.ContainsKey("path")) ws["path"] = target;
            if (WorkspacePath(root, ws) != target) throw new InvalidDataException("路径校验失败。");
            string destination = Path.Combine(sessionsRoot, key);
            if (Path.Exists(destination)) throw new IOException("目标已存在会话数据，禁止覆盖。");
            string backup = BackupIndex("relink");
            string stage = destination + ".tmp-" + Guid.NewGuid().ToString("N");
            bool published = false;
            try
            {
                foreach (var node in ids)
                {
                    string id = node?.GetValue<string>();
                    if (string.IsNullOrWhiteSpace(id) || id == "." || id.EndsWith('.') ||
                        id.Trim() != id || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                        throw new InvalidDataException("无效会话 ID。");
                    string source = Path.Combine(sessionsRoot, oldKey, id);
                    string output = Path.Combine(stage, id);
                    if (Directory.Exists(output)) throw new InvalidDataException("会话 ID 重复。");
                    CopyTree(source, output, 0, null);
                    string log = Path.Combine(output, "session.v4.jsonl.zstd");
                    File.Delete(log);
                    WriteEditedLog(Path.Combine(source, Path.GetFileName(log)), log, null, target);
                    VerifyCopiedSession(log, id);
                }
                if (ids.Count > 0) { Directory.Move(stage, destination); published = true; }
                if (DshExternalTools.ManifestStore.DshProcessCount() > 0)
                    throw new InvalidOperationException("请先退出 DSH。");
                SaveIndex(root);
                return backup;
            }
            catch
            {
                string pending = published ? destination : stage;
                if (Directory.Exists(pending)) Directory.Delete(pending, true);
                throw;
            }
        }

        public List<SessionEditWorkspace> ListWorkspaces()
        {
            List<SessionEditWorkspace> result = new List<SessionEditWorkspace>();
            if (!File.Exists(workspaceJsonPath)) return result;
            JsonObject root = LoadIndex();
            JsonObject workspaces = GetWorkspacesTable(root);
            foreach (KeyValuePair<string, JsonNode> pair in workspaces)
            {
                JsonObject item = pair.Value as JsonObject;
                if (item == null) continue;
                result.Add(new SessionEditWorkspace
                {
                    Id = pair.Key,
                    Path = WorkspacePath(root, item),
                    Title = ReadString(item, "title"),
                    SessionCount = ReadStringList(item["sessionIds"]).Count
                });
            }
            return result;
        }

        public List<SessionConversationInfo> ListSessions(SessionEditWorkspace workspace)
        {
            if (workspace == null) return new List<SessionConversationInfo>();
            SessionCatalog catalog = new SessionCatalog(dshHome);
            List<SessionConversationInfo> list = catalog.ListSessions(EncodeWorkspacePath(workspace.Path), true);
            foreach (SessionConversationInfo item in list)
                item.WorkspaceName = string.IsNullOrEmpty(workspace.Title) ? workspace.Path : workspace.Title;
            return list;
        }

        public SessionEditResult CopySession(string sourceWorkspaceId, string targetWorkspaceId, string sessionId)
        {
            if (sourceWorkspaceId == targetWorkspaceId)
                throw new InvalidOperationException("目标工作区不能和源工作区相同。");
            JsonObject root = LoadIndex();
            JsonObject workspaces = GetWorkspacesTable(root);
            JsonObject sourceWs = RequireWorkspace(workspaces, sourceWorkspaceId);
            JsonObject targetWs = RequireWorkspace(workspaces, targetWorkspaceId);
            string sourcePath = WorkspacePath(root, sourceWs);
            string targetPath = WorkspacePath(root, targetWs);
            string sourceDir = Path.Combine(Path.Combine(sessionsRoot, EncodeWorkspacePath(sourcePath)), sessionId);
            string sourceLog = Path.Combine(sourceDir, "session.v4.jsonl.zstd");
            if (!File.Exists(sourceLog)) throw new InvalidOperationException("找不到会话日志：" + sourceLog);

            string newId = "session-" + Guid.NewGuid().ToString();
            string targetDir = Path.Combine(Path.Combine(sessionsRoot, EncodeWorkspacePath(targetPath)), newId);
            if (Directory.Exists(targetDir)) throw new InvalidOperationException("目标会话已存在：" + newId);

            string backupDir = BackupIndex("copy-session");
            Directory.CreateDirectory(Path.GetDirectoryName(targetDir));
            Directory.CreateDirectory(targetDir);
            try
            {
                WriteEditedLog(sourceLog, Path.Combine(targetDir, "session.v4.jsonl.zstd"), newId, targetPath);
                CopyOtherFiles(sourceDir, targetDir);
                List<string> targetIds = ReadStringList(targetWs["sessionIds"]);
                targetIds.Insert(0, newId);
                targetWs["sessionIds"] = ToStringArray(targetIds);
                targetWs["updatedAt"] = Now();
                SaveIndex(root);
            }
            catch
            {
                try { DeleteTree(targetDir); } catch { }
                throw;
            }
            return new SessionEditResult { Count = 1, BackupDir = backupDir };
        }

        public SessionEditResult MoveSession(string sourceWorkspaceId, string targetWorkspaceId, string sessionId)
        {
            if (sourceWorkspaceId == targetWorkspaceId)
                throw new InvalidOperationException("目标工作区不能和源工作区相同。");
            JsonObject root = LoadIndex();
            JsonObject workspaces = GetWorkspacesTable(root);
            JsonObject sourceWs = RequireWorkspace(workspaces, sourceWorkspaceId);
            JsonObject targetWs = RequireWorkspace(workspaces, targetWorkspaceId);
            string sourcePath = WorkspacePath(root, sourceWs);
            string targetPath = WorkspacePath(root, targetWs);
            string sourceDir = Path.Combine(Path.Combine(sessionsRoot, EncodeWorkspacePath(sourcePath)), sessionId);
            string sourceLog = Path.Combine(sourceDir, "session.v4.jsonl.zstd");
            if (!File.Exists(sourceLog)) throw new InvalidOperationException("找不到会话日志：" + sourceLog);
            string targetDir = Path.Combine(Path.Combine(sessionsRoot, EncodeWorkspacePath(targetPath)), sessionId);
            if (Directory.Exists(targetDir)) throw new InvalidOperationException("目标工作区里已经有同名会话。");

            string backupDir = BackupIndex("move-session");
            Directory.CreateDirectory(Path.GetDirectoryName(targetDir));
            Directory.CreateDirectory(targetDir);
            try
            {
                WriteEditedLog(sourceLog, Path.Combine(targetDir, "session.v4.jsonl.zstd"), null, targetPath);
                CopyOtherFiles(sourceDir, targetDir);
                List<string> sourceIds = ReadStringList(sourceWs["sessionIds"]);
                sourceIds.RemoveAll(x => string.Equals(x, sessionId, StringComparison.Ordinal));
                sourceWs["sessionIds"] = ToStringArray(sourceIds);
                List<string> targetIds = ReadStringList(targetWs["sessionIds"]);
                if (!targetIds.Contains(sessionId)) targetIds.Insert(0, sessionId);
                targetWs["sessionIds"] = ToStringArray(targetIds);
                sourceWs["updatedAt"] = Now();
                targetWs["updatedAt"] = Now();
                SaveIndex(root);
            }
            catch
            {
                try { DeleteTree(targetDir); } catch { }
                throw;
            }
            try
            {
                DeleteTree(sourceDir);
            }
            catch (Exception error)
            {
                throw new IOException("会话已移动到目标工作区，但旧目录没删掉，可手动删除：" + sourceDir + " — " + error.Message);
            }
            return new SessionEditResult { Count = 1, BackupDir = backupDir };
        }

        public SessionEditResult DeleteSession(string workspaceId, string sessionId)
        {
            JsonObject root = LoadIndex();
            JsonObject workspaces = GetWorkspacesTable(root);
            JsonObject ws = RequireWorkspace(workspaces, workspaceId);
            string dir = Path.Combine(Path.Combine(sessionsRoot, EncodeWorkspacePath(WorkspacePath(root, ws))), sessionId);
            if (!Directory.Exists(dir)) throw new InvalidOperationException("找不到会话目录：" + dir);

            string backupDir = Path.Combine(backupRoot, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + "-delete-" + sessionId);
            Directory.CreateDirectory(backupDir);
            File.Copy(workspaceJsonPath, Path.Combine(backupDir, "workspace.json"), true);
            string stash = Path.Combine(backupDir, sessionId);
            MoveDirectory(dir, stash);
            try
            {
                List<string> ids = ReadStringList(ws["sessionIds"]);
                ids.RemoveAll(x => string.Equals(x, sessionId, StringComparison.Ordinal));
                ws["sessionIds"] = ToStringArray(ids);
                ws["updatedAt"] = Now();
                JsonObject global = root["global"] as JsonObject;
                if (global != null)
                {
                    RemoveFromGlobal(global, "archivedSessionIds", sessionId);
                    RemoveFromGlobal(global, "pinnedSessionIds", sessionId);
                }
                SaveIndex(root);
            }
            catch
            {
                try { MoveDirectory(stash, dir); } catch { }
                throw;
            }
            return new SessionEditResult { Count = 1, BackupDir = backupDir };
        }

        /// <summary>Copies every session of a workspace into another workspace (new session ids).</summary>
        public int CopyWorkspace(string sourceWorkspaceId, string targetWorkspaceId, Action<int, int> progress)
        {
            if (sourceWorkspaceId == targetWorkspaceId)
                throw new InvalidOperationException("目标工作区不能和源工作区相同。");
            JsonObject root = LoadIndex();
            JsonObject workspaces = GetWorkspacesTable(root);
            JsonObject sourceWs = RequireWorkspace(workspaces, sourceWorkspaceId);
            string sourceFold = Path.Combine(sessionsRoot, EncodeWorkspacePath(WorkspacePath(root, sourceWs)));
            List<string> ids = new List<string>();
            foreach (string id in ReadStringList(sourceWs["sessionIds"]))
            {
                if (File.Exists(Path.Combine(Path.Combine(sourceFold, id), "session.v4.jsonl.zstd"))) ids.Add(id);
            }
            int done = 0;
            foreach (string id in ids)
            {
                CopySession(sourceWorkspaceId, targetWorkspaceId, id);
                done++;
                if (progress != null) progress(done, ids.Count);
            }
            return done;
        }

        /// <summary>Moves every session of the source workspace into the target, then removes the source workspace record.</summary>
        public int MergeWorkspace(string sourceWorkspaceId, string targetWorkspaceId, Action<int, int> progress)
        {
            if (sourceWorkspaceId == targetWorkspaceId)
                throw new InvalidOperationException("目标工作区不能和源工作区相同。");
            JsonObject root = LoadIndex();
            JsonObject workspaces = GetWorkspacesTable(root);
            JsonObject sourceWs = RequireWorkspace(workspaces, sourceWorkspaceId);
            string sourceFold = Path.Combine(sessionsRoot, EncodeWorkspacePath(WorkspacePath(root, sourceWs)));
            List<string> ids = new List<string>();
            foreach (string id in ReadStringList(sourceWs["sessionIds"]))
            {
                if (File.Exists(Path.Combine(Path.Combine(sourceFold, id), "session.v4.jsonl.zstd"))) ids.Add(id);
            }
            int done = 0;
            foreach (string id in ids)
            {
                MoveSession(sourceWorkspaceId, targetWorkspaceId, id);
                done++;
                if (progress != null) progress(done, ids.Count);
            }
            JsonObject after = LoadIndex();
            RemoveWorkspaceRecord(after, sourceWorkspaceId);
            SaveIndex(after);
            return done;
        }

        /// <summary>Deletes every session of a workspace (moved to the backup folder), then removes its workspace record.</summary>
        public int DeleteWorkspace(string workspaceId, Action<int, int> progress)
        {
            JsonObject root = LoadIndex();
            JsonObject workspaces = GetWorkspacesTable(root);
            JsonObject ws = RequireWorkspace(workspaces, workspaceId);
            string fold = Path.Combine(sessionsRoot, EncodeWorkspacePath(WorkspacePath(root, ws)));
            List<string> ids = new List<string>();
            foreach (string id in ReadStringList(ws["sessionIds"]))
            {
                if (Directory.Exists(Path.Combine(fold, id))) ids.Add(id);
            }
            int done = 0;
            foreach (string id in ids)
            {
                DeleteSession(workspaceId, id);
                done++;
                if (progress != null) progress(done, ids.Count + 1);
            }
            JsonObject after = LoadIndex();
            RemoveWorkspaceRecord(after, workspaceId);
            SaveIndex(after);
            if (progress != null) progress(ids.Count + 1, ids.Count + 1);
            return done;
        }

        private static void RemoveWorkspaceRecord(JsonObject root, string workspaceId)
        {
            JsonObject tables = root["tables"] as JsonObject;
            JsonObject workspaces = tables == null ? null : tables["workspaces"] as JsonObject;
            if (workspaces == null) throw new InvalidDataException("workspace.json 里没有 tables.workspaces。");
            if (workspaces[workspaceId] == null) throw new InvalidOperationException("找不到工作区：" + workspaceId);
            workspaces.Remove(workspaceId);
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
        public SessionEditResult DuplicateWorkspace(string sourceWorkspaceId, string newTitle, string newDir, Action<int, int> progress)
        {
            JsonObject root = LoadIndex();
            JsonObject workspaces = GetWorkspacesTable(root);
            JsonObject sourceWs = RequireWorkspace(workspaces, sourceWorkspaceId);
            string sourcePath = WorkspacePath(root, sourceWs);
            if (string.IsNullOrEmpty(sourcePath) || !Directory.Exists(sourcePath))
                throw new InvalidOperationException("找不到工作区目录：" + sourcePath);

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

            string backup = BackupIndex("copy-workspace");
            if (!JsonNode.DeepEquals(root, JsonNode.Parse(File.ReadAllText(Path.Combine(backup, "workspace.json")))))
                throw new IOException("工作区已变化，请刷新后重试。");
            string suffix = ".tmp-" + Guid.NewGuid().ToString("N");
            string stage = fullNew + suffix;
            string sessionStage = finalSessions + suffix;
            bool published = false, sessionsPublished = false;
            string newWsId = Guid.NewGuid().ToString();
            string newEnvId = Guid.NewGuid().ToString();
            string now = Now();
            try
            {
                var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
                int totalFiles = 0;
                foreach (string file in Directory.EnumerateFiles(sourcePath, "*", options)) totalFiles++;
                CopyTree(sourcePath, stage, totalFiles, progress);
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
                int copied = 0;
                foreach (string id in sourceIds)
                {
                    if (string.IsNullOrWhiteSpace(id) || id.EndsWith('.') || id.Trim() != id || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                        throw new InvalidDataException("无效会话 ID。");
                    string newId = "session-" + Guid.NewGuid().ToString();
                    string source = Path.Combine(sourceFold, id);
                    string output = Path.Combine(sessionStage, newId);
                    CopyTree(source, output, 0, null);
                    string log = Path.Combine(output, "session.v4.jsonl.zstd");
                    File.Delete(log);
                    WriteEditedLog(Path.Combine(source, Path.GetFileName(log)), log, newId, fullNew);
                    w2[newWsId]["sessionIds"].AsArray().Add(newId);
                    copied++;
                    if (progress != null) progress(copied, sourceIds.Count);
                }
                using var guard = new FileStream(workspaceJsonPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                if (File.ReadAllText(workspaceJsonPath) != File.ReadAllText(Path.Combine(backup, "workspace.json")))
                    throw new IOException("复制期间索引已变化，请刷新后重试。");
                Directory.Move(stage, fullNew);
                published = true;
                if (copied > 0) { Directory.Move(sessionStage, finalSessions); sessionsPublished = true; }
                SaveIndex(root2);
                return new SessionEditResult { Count = copied, NewWorkspaceId = newWsId, BackupDir = backup };
            }
            catch
            {
                try { DeleteTree(sessionsPublished ? finalSessions : sessionStage); }
                finally { DeleteTree(published ? fullNew : stage); }
                throw;
            }
        }

        private static void CopyTree(string source, string target, int totalFiles, Action<int, int> progress)
        {
            Directory.CreateDirectory(target);
            Stack<string> pending = new Stack<string>();
            pending.Push(source);
            int done = 0;
            while (pending.Count > 0)
            {
                string dir = pending.Pop();
                string rel = Path.GetRelativePath(source, dir);
                string outDir = rel == "." ? target : Path.Combine(target, rel);
                Directory.CreateDirectory(outDir);
                foreach (string file in Directory.GetFiles(dir))
                {
                    File.Copy(file, Path.Combine(outDir, Path.GetFileName(file)), true);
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

        private JsonObject LoadIndex()
        {
            if (!File.Exists(workspaceJsonPath)) throw new InvalidOperationException("找不到 " + workspaceJsonPath);
            JsonObject root = JsonNode.Parse(File.ReadAllText(workspaceJsonPath, Encoding.UTF8)) as JsonObject;
            if (root == null) throw new InvalidDataException("workspace.json 不是 JSON 对象。");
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
        private static string WorkspacePath(JsonObject root, JsonObject ws)
        {
            string direct = ReadString(ws, "path");
            if (!string.IsNullOrEmpty(direct)) return direct;
            string envId = ReadString(ws, "defaultEnvironmentId");
            if (string.IsNullOrEmpty(envId)) return "";
            JsonObject tables = root["tables"] as JsonObject;
            JsonObject envs = tables == null ? null : tables["environments"] as JsonObject;
            JsonObject env = envs == null ? null : envs[envId] as JsonObject;
            if (env == null) return "";
            JsonArray resources = env["resources"] as JsonArray;
            if (resources != null)
            {
                foreach (JsonNode node in resources)
                {
                    JsonObject res = node as JsonObject;
                    if (res == null) continue;
                    string kind = ReadString(res, "kind");
                    string path = ReadString(res, "path");
                    if (!string.IsNullOrEmpty(path) && (kind == "dir" || kind == "")) return path;
                }
            }
            return "";
        }

        private string BackupIndex(string label)
        {
            string dir = Path.Combine(backupRoot, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + "-" + label);
            Directory.CreateDirectory(dir);
            if (File.Exists(workspaceJsonPath)) File.Copy(workspaceJsonPath, Path.Combine(dir, "workspace.json"), true);
            return dir;
        }

        private void SaveIndex(JsonObject root)
        {
            string json = root.ToJsonString(IndexWriteOptions);
            string temp = workspaceJsonPath + ".tmp-" + Guid.NewGuid().ToString("N");
            File.WriteAllText(temp, json, new UTF8Encoding(false));
            try
            {
                if (File.Exists(workspaceJsonPath)) File.Replace(temp, workspaceJsonPath, null, true);
                else File.Move(temp, workspaceJsonPath);
            }
            catch
            {
                try { File.Delete(temp); } catch { }
                throw;
            }
        }

        private static void WriteEditedLog(string sourceLog, string destLog, string newId, string newCwd)
        {
            List<JsonObject> events = SessionRepairService.ReadEventsForEdit(sourceLog);
            if (events.Count == 0 || ReadString(events[0], "type") != "session")
                throw new InvalidDataException("会话日志第一条不是会话头（session）。");
            JsonObject header = events[0];
            string oldId = ReadString(header, "id");
            if (!string.IsNullOrEmpty(newId)) header["id"] = newId;
            header["cwd"] = newCwd;
            if (!string.IsNullOrEmpty(newId))
            {
                // DSH validates that delivery markers belong to the session header id, and other
                // events (job owners, timeline) also name the session. Rewrite them all on copy.
                foreach (JsonObject evt in events)
                {
                    if (ReadString(evt, "type") == "session-log-deepseek/delivery-accepted")
                    {
                        JsonObject data = evt["data"] as JsonObject;
                        if (data != null) data["sessionId"] = newId;
                    }
                    if (!string.IsNullOrEmpty(oldId)) RewriteSessionId(evt, oldId, newId);
                }
            }
            SessionRepairService.WriteEventsForEdit(destLog, events);
            if (!string.IsNullOrEmpty(newId)) VerifyCopiedSession(destLog, newId);
        }

        private static void VerifyCopiedSession(string path, string expectedId)
        {
            List<JsonObject> events = SessionRepairService.ReadEventsForEdit(path);
            if (events.Count == 0 || ReadString(events[0], "id") != expectedId)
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

        private static void MoveDirectory(string source, string target)
        {
            try
            {
                Directory.Move(source, target);
                return;
            }
            catch (IOException) { }
            CopyDirectory(source, target);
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
