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
    }

    /// <summary>
    /// Copies, moves and deletes DSH sessions between workspaces. Operates on the
    /// DSH home directly (sessions/&lt;encoded-workspace&gt;/&lt;id&gt;/session.v4.jsonl.zstd and
    /// storages/workspace.json); the caller decides when DSH is allowed to run.
    /// </summary>
    public class SessionEditorService
    {
        private static readonly JsonSerializerOptions IndexWriteOptions = new JsonSerializerOptions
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
                    Path = ReadString(item, "path"),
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
            string sourcePath = ReadString(sourceWs, "path");
            string targetPath = ReadString(targetWs, "path");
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
            string sourcePath = ReadString(sourceWs, "path");
            string targetPath = ReadString(targetWs, "path");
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
            string dir = Path.Combine(Path.Combine(sessionsRoot, EncodeWorkspacePath(ReadString(ws, "path"))), sessionId);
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
            string sourceFold = Path.Combine(sessionsRoot, EncodeWorkspacePath(ReadString(sourceWs, "path")));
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
            if (!string.IsNullOrEmpty(newId)) header["id"] = newId;
            header["cwd"] = newCwd;
            SessionRepairService.WriteEventsForEdit(destLog, events);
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
