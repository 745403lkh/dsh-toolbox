using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ZstdSharp;

namespace WpfShell
{
    /// <summary>A workspace that owns one or more DSH sessions.</summary>
    public class SessionWorkspaceInfo
    {
        public string Id;
        public string Name;
        public string WorkspaceTitle;
        public string Path;
        public int SessionCount;
        public long Bytes;

        public string Label
        {
            get
            {
                if (!string.IsNullOrEmpty(WorkspaceTitle) &&
                    !string.Equals(WorkspaceTitle, Name, StringComparison.CurrentCultureIgnoreCase))
                    return WorkspaceTitle + "  ·  " + Name;
                return Name;
            }
        }

        public string Display
        {
            get
            {
                string name = string.IsNullOrEmpty(Label) ? Id : Label;
                return name + "  (" + SessionCount.ToString(CultureInfo.InvariantCulture) + ")";
            }
        }

        public override string ToString() { return Display; }
    }

    internal enum SessionArchiveFilter { All, Unarchived, Archived }

    /// <summary>A single stored conversation. Reusable by any session-aware feature.</summary>
    public class SessionConversationInfo
    {
        public string Id;
        public string WorkspaceId;
        public string WorkspaceName;
        public string Path;
        public string LogPath;
        public long Bytes;
        public DateTime Modified;
        public int EventCount;
        public int FrameCount;
        public string Title;
        // null means the archive state could not be established from the index.
        public bool? IsArchived { get; internal set; }

        internal bool MatchesArchiveFilter(SessionArchiveFilter filter) => filter switch
        {
            SessionArchiveFilter.Archived => IsArchived == true,
            SessionArchiveFilter.Unarchived => IsArchived == false,
            _ => true
        };

        public string ShortId
        {
            get
            {
                string id = Id ?? "";
                if (id.StartsWith("session-", StringComparison.Ordinal)) id = id.Substring(8);
                return id.Length > 8 ? id.Substring(0, 8) : id;
            }
        }

        public string TitleDisplay
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(Title)) return Title;
                return "未命名会话 · " + ShortId;
            }
        }

        public string MetaDisplay
        {
            get
            {
                return Modified.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) +
                       "  ·  " + FormatBytes(Bytes) + "  ·  " + ShortId;
            }
        }

        public string Display
        {
            get { return TitleDisplay + "  ·  " + MetaDisplay; }
        }

        public override string ToString() { return Display; }

        private static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " KB";
            return (bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
        }
    }

    /// <summary>Read-only list of workspaces and sessions under a DSH home.</summary>
    public class SessionCatalog
    {
        private readonly string dshHome;

        public SessionCatalog(string dshHome)
        {
            this.dshHome = string.IsNullOrEmpty(dshHome)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dsh")
                : dshHome;
        }

        public string DshHome { get { return dshHome; } }
        public string SessionsRoot { get { return Path.Combine(dshHome, "sessions"); } }

        public List<SessionWorkspaceInfo> ListWorkspaces()
        {
            List<SessionWorkspaceInfo> result = new List<SessionWorkspaceInfo>();
            if (!Directory.Exists(SessionsRoot)) return result;

            Dictionary<string, string> titles = LoadWorkspaceTitles();
            HashSet<string> indexedPaths = LoadIndexedWorkspacePaths();
            foreach (string dir in Directory.GetDirectories(SessionsRoot))
            {
                string decoded = DecodeWorkspaceName(Path.GetFileName(dir));
                // A workspace removed from workspace.json must not linger just because an
                // unindexed session directory is still on disk (left over after a delete).
                if (indexedPaths != null && !indexedPaths.Contains(decoded.TrimEnd('\\', '/'))) continue;
                List<SessionConversationInfo> sessions = ListSessions(Path.GetFileName(dir), false);
                if (sessions.Count == 0) continue;
                string title;
                titles.TryGetValue(decoded.TrimEnd('\\', '/'), out title);
                SessionWorkspaceInfo workspace = new SessionWorkspaceInfo
                {
                    Id = Path.GetFileName(dir),
                    Name = decoded,
                    WorkspaceTitle = title,
                    Path = dir,
                    SessionCount = sessions.Count,
                    Bytes = sessions.Sum(s => s.Bytes)
                };
                result.Add(workspace);
            }
            result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            return result;
        }

        /// <summary>Workspace titles from DSH's storages/workspace.json, keyed by workspace path.</summary>
        private Dictionary<string, string> LoadWorkspaceTitles()
        {
            Dictionary<string, string> titles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string file = Path.Combine(dshHome, "storages", "workspace.json");
                if (!File.Exists(file)) return titles;
                JsonObject root = JsonNode.Parse(File.ReadAllText(file, Encoding.UTF8)) as JsonObject;
                JsonObject tables = root == null ? null : root["tables"] as JsonObject;
                JsonObject workspaces = tables == null ? null : tables["workspaces"] as JsonObject;
                if (workspaces == null) return titles;
                foreach (KeyValuePair<string, JsonNode> pair in workspaces)
                {
                    JsonObject item = pair.Value as JsonObject;
                    if (item == null) continue;
                    string path = WorkspaceFormat.Directories(root, item).FirstOrDefault();
                    string title = ReadJsonString(item, "title");
                    if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(title)) continue;
                    titles[path.TrimEnd('\\', '/')] = title.Trim();
                }
            }
            catch { }
            return titles;
        }

        /// <summary>The workspace directories listed in workspace.json; null if the index cannot be read.</summary>
        private HashSet<string> LoadIndexedWorkspacePaths()
        {
            try
            {
                string file = Path.Combine(dshHome, "storages", "workspace.json");
                if (!File.Exists(file)) return null;
                JsonObject root = JsonNode.Parse(File.ReadAllText(file, Encoding.UTF8)) as JsonObject;
                JsonObject tables = root == null ? null : root["tables"] as JsonObject;
                JsonObject workspaces = tables == null ? null : tables["workspaces"] as JsonObject;
                if (workspaces == null) return null;
                HashSet<string> paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<string, JsonNode> pair in workspaces)
                {
                    JsonObject item = pair.Value as JsonObject;
                    if (item == null) continue;
                    foreach (string dir in WorkspaceFormat.Directories(root, item))
                        if (!string.IsNullOrWhiteSpace(dir)) paths.Add(dir.TrimEnd('\\', '/'));
                }
                return paths;
            }
            catch { return null; }
        }

        private static string ReadJsonString(JsonObject item, string name)
        {
            if (item == null) return null;
            JsonValue value = item[name] as JsonValue;
            string text;
            if (value != null && value.TryGetValue(out text)) return text;
            return null;
        }

        public List<SessionConversationInfo> ListSessions(string workspaceId, bool withTitles = false)
        {
            List<SessionConversationInfo> result = new List<SessionConversationInfo>();
            string workspacePath = Path.Combine(SessionsRoot, workspaceId);
            if (!Directory.Exists(workspacePath)) return result;

            foreach (string dir in Directory.GetDirectories(workspacePath))
            {
                string log = Path.Combine(dir, "session.v4.jsonl.zstd");
                if (!File.Exists(log)) continue;
                FileInfo info = new FileInfo(log);
                result.Add(new SessionConversationInfo
                {
                    Id = Path.GetFileName(dir),
                    WorkspaceId = workspaceId,
                    WorkspaceName = DecodeWorkspaceName(workspaceId),
                    Path = dir,
                    LogPath = log,
                    Bytes = info.Length,
                    Modified = info.LastWriteTime
                });
            }
            if (withTitles)
            {
                foreach (SessionConversationInfo session in result)
                    session.Title = SessionRepairService.ReadTitle(session.LogPath);
            }
            result.Sort((a, b) => b.Modified.CompareTo(a.Modified));
            return result;
        }

        public string DecodeWorkspaceName(string folderName)
        {
            if (string.IsNullOrEmpty(folderName)) return "";
            string raw = folderName;
            if (raw.StartsWith("--", StringComparison.Ordinal)) raw = raw.Substring(2);
            if (raw.EndsWith("--", StringComparison.Ordinal)) raw = raw.Substring(0, raw.Length - 2);

            StringBuilder text = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                if (raw[i] == '~' && i + 4 < raw.Length &&
                    Uri.IsHexDigit(raw[i + 1]) && Uri.IsHexDigit(raw[i + 2]) &&
                    Uri.IsHexDigit(raw[i + 3]) && Uri.IsHexDigit(raw[i + 4]))
                {
                    int code = int.Parse(raw.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    text.Append((char)code);
                    i += 4;
                }
                else if (raw[i] == '-')
                {
                    text.Append('\\');
                }
                else
                {
                    text.Append(raw[i]);
                }
            }

            string decoded = text.ToString();
            if (decoded.Length > 1 && char.IsLetter(decoded[0]) && decoded[1] == '\\')
            {
                decoded = decoded.Substring(0, 1) + ":" + decoded.Substring(1);
            }
            return decoded;
        }
    }

    /// <summary>One malformed event found by a scan.</summary>
    public class SessionIssue
    {
        public int Index;
        public int Seq;
        public string Type;
        public int Turn;
        public int Step;
        public string Reason;
        public bool Repairable = true;
    }

    /// <summary>Read-only result of scanning one conversation log.</summary>
    public class SessionScanResult
    {
        public string Path;
        public int Frames;
        public int Events;
        public int DeveloperMessages;
        public bool CanRepair;
        public bool Checksummed;
        public string Error;
        public List<SessionIssue> Issues = new List<SessionIssue>();
        public bool HasIssues { get { return Issues.Count > 0; } }
    }

    /// <summary>One `.bak-时间` copy of a session log found next to it.</summary>
    public class SessionBackupInfo
    {
        public string Path;
        public string FileName;
        public DateTime Modified;
        public long Bytes;
        public bool Valid;
        public int Events;
        public string Error;

        private static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " KB";
            return (bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
        }

        public string Display
        {
            get
            {
                string state = Valid
                    ? Events.ToString(CultureInfo.InvariantCulture) + " 个事件"
                    : (string.IsNullOrEmpty(Error) ? "无法检查" : "无法解析");
                return Modified.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) +
                       "  ·  " + FormatBytes(Bytes) + "  ·  " + state;
            }
        }

        public override string ToString() { return Display; }
    }

    /// <summary>Result of a repair attempt. The original is left untouched on failure.</summary>
    public class SessionRepairResult
    {
        public bool Success;
        public string BackupPath;
        public string RestoredFrom;
        public int Repaired;
        public int Events;
        public string Error;
    }

    /// <summary>
    /// Repairs only the turn/step ordering of developer messages. It does not
    /// rewrite user, assistant or tool content, and it never deletes events.
    /// </summary>
    /// <summary>One user/assistant text message read back from a session log.</summary>
    public class SessionMessage
    {
        public string Role;
        public string Text;
    }

    public static class SessionRepairService
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            WriteIndented = false,
            TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver()
        };

        public static SessionScanResult Scan(string logPath)
        {
            SessionScanResult result = new SessionScanResult { Path = logPath };
            try
            {
                SessionLogData log = Load(logPath);
                result.Frames = log.Frames;
                result.Events = log.Events.Count;
                result.Checksummed = log.Checksummed;
                result.DeveloperMessages = log.Events.Count(e => IsDeveloperMessage(e));
                result.Issues = FindIssues(log.Events);
                result.CanRepair = result.Issues.Count > 0 && result.Issues.All(i => i.Repairable);
            }
            catch (Exception error)
            {
                result.Error = error.Message;
                result.CanRepair = false;
            }
            return result;
        }

        private sealed class TitleCacheEntry
        {
            public long Length;
            public DateTime Modified;
            public string Title;
        }

        private static readonly object TitleCacheLock = new object();
        private static readonly Dictionary<string, TitleCacheEntry> TitleCache = new Dictionary<string, TitleCacheEntry>();

        /// <summary>Reads the DSH title (memoised by file length + mtime), preferring a user rename, then the first real prompt.</summary>
        public static string ReadTitle(string logPath)
        {
            try
            {
                FileInfo info = new FileInfo(logPath);
                if (!info.Exists) return null;
                lock (TitleCacheLock)
                {
                    TitleCacheEntry cached;
                    if (TitleCache.TryGetValue(logPath, out cached) && cached.Length == info.Length && cached.Modified == info.LastWriteTimeUtc)
                        return cached.Title;
                }
                string title = ReadTitleUncached(logPath);
                lock (TitleCacheLock) TitleCache[logPath] = new TitleCacheEntry { Length = info.Length, Modified = info.LastWriteTimeUtc, Title = title };
                return title;
            }
            catch { return null; }
        }

        private static string ReadTitleUncached(string logPath)
        {
            try
            {
                // Renames are appended near the end of the log. Read the tail first so a
                // custom title is found without decompressing a long session end-to-end.
                const int TailBytes = 4 * 1024 * 1024;
                string userTitle = null;
                string lastTitle = null;
                foreach (string text in DecodeFrameTexts(ReadTail(logPath, TailBytes)))
                {
                    foreach (string line in text.Replace("\r\n", "\n").Split('\n'))
                    {
                        if (line.Length == 0) continue;
                        JsonObject evt;
                        try { evt = JsonNode.Parse(line) as JsonObject; }
                        catch { continue; }
                        if (evt == null || GetType(evt) != "session/title") continue;

                        JsonObject data = evt["data"] as JsonObject;
                        string title = data == null ? null : ReadString(data, "title");
                        if (string.IsNullOrWhiteSpace(title)) continue;
                        title = CleanTitle(title);
                        if (title == null) continue;
                        lastTitle = title;
                        JsonObject source = data["source"] as JsonObject;
                        if (source != null && ReadString(source, "kind") == "user")
                            userTitle = title;
                    }
                }

                if (userTitle != null) return userTitle;
                if (lastTitle != null) return lastTitle;

                const int PrefixBytes = 1024 * 1024;
                foreach (string text in DecodeFrameTexts(ReadHead(logPath, PrefixBytes)))
                {
                    foreach (string line in text.Replace("\r\n", "\n").Split('\n'))
                    {
                        if (line.Length == 0) continue;
                        JsonObject evt;
                        try { evt = JsonNode.Parse(line) as JsonObject; }
                        catch { continue; }
                        if (evt == null || GetType(evt) != "user/message") continue;

                        JsonObject data = evt["data"] as JsonObject;
                        JsonObject source = data == null ? null : data["source"] as JsonObject;
                        string kind = source == null ? "" : ReadString(source, "kind");
                        if (kind != "user") continue;

                        string title = ExtractText(data);
                        if (string.IsNullOrWhiteSpace(title)) continue;
                        if (title.StartsWith("<", StringComparison.Ordinal)) continue;
                        return CleanTitle(title);
                    }
                }
            }
            catch { }
            return null;
        }

        private static string CleanTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return null;
            title = Regex.Replace(title, "\\s+", " ").Trim();
            if (title.Length == 0) return null;
            if (title.Length > 80) title = title.Substring(0, 80) + "…";
            return title;
        }

        private static byte[] ReadTail(string path, int count)
        {
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                int length = (int)Math.Min(count, stream.Length);
                stream.Seek(-length, SeekOrigin.End);
                return ReadBytes(stream, length);
            }
        }

        private static byte[] ReadHead(string path, int count)
        {
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                int length = (int)Math.Min(count, stream.Length);
                return ReadBytes(stream, length);
            }
        }

        private static byte[] ReadBytes(FileStream stream, int length)
        {
            byte[] raw = new byte[length];
            int read = 0;
            while (read < length)
            {
                int count = stream.Read(raw, read, length - read);
                if (count <= 0) break;
                read += count;
            }
            if (read < length) Array.Resize(ref raw, read);
            return raw;
        }

        private static string ExtractText(JsonObject data)
        {
            if (data == null) return null;
            JsonArray content = data["content"] as JsonArray;
            if (content != null)
            {
                foreach (JsonNode block in content)
                {
                    JsonObject item = block as JsonObject;
                    if (item == null) continue;
                    string type = ReadString(item, "type");
                    if (type == "text")
                    {
                        string value = ReadString(item, "text");
                        if (!string.IsNullOrWhiteSpace(value)) return value;
                    }
                }
            }
            return ReadString(data, "text");
        }

        private static string ReadString(JsonObject obj, string name)
        {
            JsonValue value = obj == null ? null : obj[name] as JsonValue;
            if (value == null) return "";
            try { return value.GetValue<string>(); }
            catch { return ""; }
        }

        /// <summary>Last user/assistant text messages of a session log (used by the HUD after switching).</summary>
        public static List<SessionMessage> ReadRecentMessages(string logPath, int max = 8)
        {
            List<SessionMessage> list = new List<SessionMessage>();
            try
            {
                SessionLogData log = Load(logPath);
                foreach (JsonObject evt in log.Events)
                {
                    string type = GetType(evt);
                    JsonObject data = evt["data"] as JsonObject;
                    if (data == null) continue;
                    if (type == "user/message")
                    {
                        string text = BlockText(data["content"] as JsonArray);
                        // DSH logs system reminders and clock lines as user messages; the HUD skips them.
                        if (text.StartsWith("<system-reminder>", StringComparison.Ordinal) ||
                            text.StartsWith("Time sampled while preparing", StringComparison.Ordinal)) continue;
                        if (text.Length > 0) list.Add(new SessionMessage { Role = "你", Text = text });
                    }
                    else if (type == "assistant/message")
                    {
                        JsonObject message = data["message"] as JsonObject;
                        if (message == null) continue;
                        string text = BlockText(message["content"] as JsonArray);
                        if (text.Length > 0) list.Add(new SessionMessage { Role = "AI", Text = text });
                    }
                }
            }
            catch
            {
                return new List<SessionMessage>();
            }
            if (max > 0 && list.Count > max) list = list.GetRange(list.Count - max, max);
            return list;
        }

        private static string BlockText(JsonArray blocks)
        {
            if (blocks == null) return "";
            StringBuilder builder = new StringBuilder();
            foreach (JsonNode node in blocks)
            {
                JsonObject block = node as JsonObject;
                if (block == null) continue;
                if (ReadString(block, "type") != "text") continue;
                string text = ReadString(block, "text");
                if (string.IsNullOrEmpty(text)) continue;
                if (builder.Length > 0) builder.Append('\n');
                builder.Append(text);
            }
            return builder.ToString().Trim();
        }

        public static SessionRepairResult Repair(string logPath, bool createBackup = true)
        {
            SessionRepairResult result = new SessionRepairResult { Success = false };
            string temporary = null;
            try
            {
                using var guard = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                byte[] original = System.Security.Cryptography.SHA256.HashData(guard);
                SessionLogData log = Load(logPath);
                List<SessionIssue> issues = FindIssues(log.Events);
                if (issues.Count == 0)
                {
                    result.Success = true;
                    result.Events = log.Events.Count;
                    result.Repaired = 0;
                    return result;
                }

                if (issues.Any(i => !i.Repairable))
                    throw new InvalidDataException(issues.First(i => !i.Repairable).Reason + "，无法安全自动修复。");

                List<JsonObject> repaired = log.Events;
                FixDeveloperSteps(repaired);
                RenumberAndRemap(repaired);

                temporary = Path.Combine(Path.GetDirectoryName(logPath) ?? ".", ".session-repair-" + Guid.NewGuid().ToString("N") + ".tmp");
                WriteFrames(temporary, repaired);

                Verify(temporary);

                if (createBackup)
                {
                    string backup = logPath + ".bak-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                    backup += "-" + Guid.NewGuid().ToString("N");
                    File.Copy(logPath, backup, false);
                    result.BackupPath = backup;
                }

                if (original != null)
                {
                    using var current = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                    if (!original.SequenceEqual(System.Security.Cryptography.SHA256.HashData(current)))
                        throw new IOException("会话已变化，请重新扫描。");
                    File.Replace(temporary, logPath, null);
                }
                else File.Move(temporary, logPath);
                temporary = null;
                result.Success = true;
                result.Repaired = issues.Count;
                result.Events = repaired.Count;
            }
            catch (Exception error)
            {
                result.Error = error.Message;
            }
            finally
            {
                if (temporary != null && File.Exists(temporary))
                {
                    try { File.Delete(temporary); } catch { }
                }
            }
            return result;
        }

        /// <summary>Lists the `.bak-时间` copies that sit next to a session log, newest first.</summary>
        public static List<SessionBackupInfo> ListBackups(string logPath)
        {
            List<SessionBackupInfo> result = new List<SessionBackupInfo>();
            string directory = Path.GetDirectoryName(logPath);
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) return result;

            string prefix = Path.GetFileName(logPath) + ".bak-";
            string[] files;
            try { files = Directory.GetFiles(directory, prefix + "*"); }
            catch { return result; }

            foreach (string file in files)
            {
                FileInfo info;
                try { info = new FileInfo(file); }
                catch { continue; }
                SessionBackupInfo backup = new SessionBackupInfo
                {
                    Path = file,
                    FileName = info.Name,
                    Modified = ParseBackupTime(info.Name, prefix) ?? info.LastWriteTime,
                    Bytes = info.Length
                };
                try
                {
                    SessionLogData data = Load(file);
                    backup.Valid = true;
                    backup.Events = data.Events.Count;
                }
                catch (Exception error)
                {
                    backup.Valid = false;
                    backup.Error = error.Message;
                }
                result.Add(backup);
            }
            result.Sort((a, b) => b.Modified.CompareTo(a.Modified));
            return result;
        }

        private static DateTime? ParseBackupTime(string name, string prefix)
        {
            if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
            string suffix = name.Substring(prefix.Length);
            DateTime parsed;
            if (DateTime.TryParseExact(suffix, "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out parsed))
                return parsed;
            return null;
        }

        /// <summary>
        /// Restores one backup over the session log. The current log is kept as another
        /// `.bak-时间` copy first, so a restore can itself be undone.
        /// </summary>
        public static SessionRepairResult RestoreBackup(string logPath, string backupPath)
        {
            SessionRepairResult result = new SessionRepairResult { Success = false };
            string temporary = null;
            try
            {
                string directory = Path.GetDirectoryName(Path.GetFullPath(logPath));
                string backupDirectory = Path.GetDirectoryName(Path.GetFullPath(backupPath));
                if (directory == null || !string.Equals(directory, backupDirectory, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("备份必须和当前日志在同一个会话目录里。");
                if (!File.Exists(backupPath))
                    throw new FileNotFoundException("备份文件不存在：" + backupPath);

                using var guard = File.Exists(logPath) ? new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete) : null;
                byte[] original = guard == null ? null : System.Security.Cryptography.SHA256.HashData(guard);
                using var backupGuard = File.OpenRead(backupPath);
                SessionScanResult check = Scan(backupPath);
                if (check.Error != null)
                    throw new InvalidDataException("这个备份本身无法解析：" + check.Error);

                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                string safety = logPath + ".bak-" + stamp;
                int index = 1;
                while (File.Exists(safety))
                {
                    safety = logPath + ".bak-" + stamp + "-" + index.ToString(CultureInfo.InvariantCulture);
                    index++;
                }
                if (File.Exists(logPath))
                {
                    File.Copy(logPath, safety, false);
                    result.BackupPath = safety;
                }

                temporary = Path.Combine(directory, ".session-restore-" + Guid.NewGuid().ToString("N") + ".tmp");
                File.Copy(backupPath, temporary, true);

                if (original != null)
                {
                    using var current = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                    if (!original.SequenceEqual(System.Security.Cryptography.SHA256.HashData(current)))
                        throw new IOException("会话已变化，请重新扫描。");
                    File.Replace(temporary, logPath, null);
                }
                else File.Move(temporary, logPath);
                temporary = null;
                result.Success = true;
                result.RestoredFrom = backupPath;
                result.Events = check.Events;
                result.Repaired = check.Issues.Count;
            }
            catch (Exception error)
            {
                result.Error = error.Message;
            }
            finally
            {
                if (temporary != null && File.Exists(temporary))
                {
                    try { File.Delete(temporary); } catch { }
                }
            }
            return result;
        }

        private sealed class SessionLogData
        {
            public int Frames;
            public bool Checksummed;
            public List<JsonObject> Events;
        }

        private sealed class FrameInfo
        {
            public int Start;
            public int End;
            public bool Checksummed;
        }

        /// <summary>
        /// Walks the concatenated zstd frame container structurally, exactly like
        /// DSH's scanZstdFrames: magic, frame header, block headers, optional
        /// checksum. Never searches for magic bytes inside compressed payloads.
        /// </summary>
        private static List<FrameInfo> ScanFrames(byte[] raw, out int tornStart)
        {
            List<FrameInfo> frames = new List<FrameInfo>();
            tornStart = -1;
            int pos = 0;
            while (pos < raw.Length)
            {
                if (raw.Length - pos < 5)
                {
                    tornStart = pos;
                    break;
                }
                if (raw[pos] != 0x28 || raw[pos + 1] != 0xB5 || raw[pos + 2] != 0x2F || raw[pos + 3] != 0xFD)
                    throw new InvalidDataException("不是有效的 zstd 帧序列（位置 " + pos + " 不是帧起始）。");

                byte descriptor = raw[pos + 4];
                bool singleSegment = (descriptor & 0x20) != 0;
                bool hasChecksum = (descriptor & 0x04) != 0;
                int dictFlag = descriptor & 0x03;
                int contentSizeFlag = (descriptor >> 6) & 0x03;

                int cursor = pos + 5;
                if (!singleSegment) cursor += 1;
                if (dictFlag == 1) cursor += 1;
                else if (dictFlag == 2) cursor += 2;
                else if (dictFlag == 3) cursor += 4;
                if (contentSizeFlag == 0) { if (singleSegment) cursor += 1; }
                else if (contentSizeFlag == 1) cursor += 2;
                else if (contentSizeFlag == 2) cursor += 4;
                else cursor += 8;

                if (cursor > raw.Length)
                {
                    tornStart = pos;
                    break;
                }

                bool complete = true;
                int end = cursor;
                while (true)
                {
                    if (end + 3 > raw.Length) { complete = false; break; }
                    int blockHeader = raw[end] | (raw[end + 1] << 8) | (raw[end + 2] << 16);
                    bool lastBlock = (blockHeader & 1) != 0;
                    int blockType = (blockHeader >> 1) & 0x03;
                    int blockSize = blockHeader >> 3;
                    end += 3;
                    int payload = blockType == 1 ? 1 : blockSize;
                    if (end + payload > raw.Length) { complete = false; break; }
                    end += payload;
                    if (lastBlock) break;
                }

                if (!complete)
                {
                    tornStart = pos;
                    break;
                }

                if (hasChecksum)
                {
                    if (end + 4 > raw.Length)
                    {
                        tornStart = pos;
                        break;
                    }
                    end += 4;
                }

                frames.Add(new FrameInfo { Start = pos, End = end, Checksummed = hasChecksum });
                pos = end;
            }
            return frames;
        }

        private static string DecodeFrame(byte[] raw, FrameInfo frame)
        {
            using (Decompressor decompressor = new Decompressor())
            {
                byte[] slice = new byte[frame.End - frame.Start];
                Buffer.BlockCopy(raw, frame.Start, slice, 0, slice.Length);
                return Encoding.UTF8.GetString(decompressor.Unwrap(slice).ToArray());
            }
        }

        /// <summary>Decodes every complete frame, starting at the first frame magic.</summary>
        private static List<string> DecodeFrameTexts(byte[] raw)
        {
            List<string> texts = new List<string>();
            int first = -1;
            for (int i = 0; i + 4 <= raw.Length; i++)
            {
                if (raw[i] == 0x28 && raw[i + 1] == 0xB5 && raw[i + 2] == 0x2F && raw[i + 3] == 0xFD)
                {
                    first = i;
                    break;
                }
            }
            if (first < 0) return texts;

            byte[] slice = new byte[raw.Length - first];
            Buffer.BlockCopy(raw, first, slice, 0, slice.Length);
            int torn;
            foreach (FrameInfo frame in ScanFrames(slice, out torn))
            {
                try { texts.Add(DecodeFrame(slice, frame)); }
                catch { break; }
            }
            return texts;
        }

        private static SessionLogData Load(string path)
        {
            byte[] raw = File.ReadAllBytes(path);
            int tornStart;
            List<FrameInfo> frames = ScanFrames(raw, out tornStart);
            if (frames.Count == 0)
                throw new InvalidDataException("日志里没有完整的 zstd 帧。");

            StringBuilder text = new StringBuilder();
            bool checksummed = true;
            for (int i = 0; i < frames.Count; i++)
            {
                try
                {
                    text.Append(DecodeFrame(raw, frames[i]));
                }
                catch (Exception error)
                {
                    throw new InvalidDataException("第 " + (i + 1) + " 个 zstd 帧无法解压：" + error.Message);
                }
                checksummed = checksummed && frames[i].Checksummed;
            }

            if (tornStart >= 0)
                throw new InvalidDataException("日志末尾有一段不完整的 zstd 帧（可能在写入时中断）。请先让 DSH 打开一次该会话完成尾部恢复，再修复。");

            string[] lines = text.ToString().Replace("\r\n", "\n").Split('\n');
            List<JsonObject> events = new List<JsonObject>();
            foreach (string line in lines)
            {
                if (line.Length == 0) continue;
                JsonNode node;
                try { node = JsonNode.Parse(line); }
                catch (Exception error) { throw new InvalidDataException("JSONL 行无法解析：" + error.Message); }
                JsonObject obj = node as JsonObject;
                if (obj == null) throw new InvalidDataException("JSONL 行不是 JSON 对象。");
                events.Add(obj);
            }

            return new SessionLogData { Frames = frames.Count, Checksummed = checksummed, Events = events };
        }

        /// <summary>Events of a session log, for the session editor to rewrite the header.</summary>
        internal static List<JsonObject> ReadEventsForEdit(string path)
        {
            return Load(path).Events;
        }

        /// <summary>Writes events as one checksummed zstd frame per line (same shape the repair does).</summary>
        internal static void WriteEventsForEdit(string path, List<JsonObject> events)
        {
            WriteFrames(path, events);
        }

        private static List<SessionIssue> FindIssues(List<JsonObject> events)
        {
            if (events.Count == 0) throw new InvalidDataException("日志里没有任何记录。");
            if (GetType(events[0]) != "session")
                throw new InvalidDataException("第一条记录不是会话头（session）。");

            List<SessionIssue> issues = new List<SessionIssue>();
            JsonObject header = events[0];
            if (header.ContainsKey("seq"))
                issues.Add(new SessionIssue
                {
                    Index = 0,
                    Seq = ReadInt(header, "seq"),
                    Type = "header",
                    Reason = "会话头带了 seq 字段（DSH 不写这个字段）"
                });

            int mismatched = 0;
            int firstIndex = -1, firstExpected = -1, firstActual = -1;
            for (int i = 1; i < events.Count; i++)
            {
                int expected = i - 1;
                int seq = ReadInt(events[i], "seq");
                if (seq != expected)
                {
                    mismatched++;
                    if (firstIndex < 0)
                    {
                        firstIndex = i;
                        firstExpected = expected;
                        firstActual = seq;
                    }
                }
            }
            if (mismatched > 0)
                issues.Add(new SessionIssue
                {
                    Index = firstIndex,
                    Seq = firstActual,
                    Type = "seq",
                    Reason = "seq 必须等于事件位置：共 " + mismatched + " 条不符（第 " + firstExpected +
                             " 个事件的 seq 是 " + (firstActual < 0 ? "缺失" : firstActual.ToString()) + "）"
                });

            var positions = new Dictionary<int, int>();
            for (int n = 1; n < events.Count; ++n)
            {
                int id = ReadInt(events[n], "seq");
                if (!positions.TryAdd(id, n)) positions[id] = -1;
            }
            int openTurn = 0;
            int openStep = 0;
            for (int i = 1; i < events.Count; i++)
            {
                JsonObject evt = events[i];
                string type = GetType(evt);
                int seq = ReadInt(evt, "seq");
                JsonObject data = evt["data"] as JsonObject;

                if (IsDeveloperMessage(evt))
                {
                    int turn = data == null ? -1 : ReadInt(data, "turn");
                    int step = data == null ? -1 : ReadInt(data, "step");
                    if (data == null || turn <= 0 || step <= 0)
                    {
                        int nextStep = FindNextStepStart(events, i + 1);
                        issues.Add(new SessionIssue
                        {
                            Index = i,
                            Seq = seq,
                            Type = "developer/message",
                            Turn = turn,
                            Step = step,
                            Repairable = data != null && (openStep > 0 || nextStep >= 0),
                            Reason = data == null
                                ? "developer/message 没有 data 对象"
                                : "developer/message 的 turn/step 无效（" + turn + "/" + step + "）"
                        });
                    }
                }

                CollectReferenceIssues(evt, i, seq, issues, positions);
                UpdateState(evt, ref openTurn, ref openStep);
            }
            return issues;
        }

        /// <summary>
        /// Seq references stored inside event payloads must point at an earlier event.
        /// DSH validates them (compaction ranges, titles, command sources, headerSeq).
        /// </summary>
        private static void CollectReferenceIssues(JsonObject evt, int index, int seq, List<SessionIssue> issues, Dictionary<int, int> positions)
        {
            JsonObject data = evt["data"] as JsonObject;
            if (data == null) return;

            List<int> refs = ReadSeqReferences(evt, data);
            foreach (int reference in refs)
            {
                if (reference < 0 || !positions.TryGetValue(reference, out int pos) || pos < 1 || pos >= index)
                {
                    issues.Add(new SessionIssue
                    {
                        Index = index,
                        Seq = seq,
                        Type = "reference",
                        Repairable = false,
                        Reason = "事件引用了 " + (reference < 0 ? "无效" : reference.ToString()) + " 号事件，不能唯一定位到此前的事件（" + seq + "）"
                    });
                    return;
                }
            }
        }

        private static List<int> ReadSeqReferences(JsonObject evt, JsonObject data)
        {
            List<int> refs = new List<int>();
            string type = GetType(evt);

            if (type == "session/title" || type == "session/title-llm-request")
                AddSeqArray(refs, data["messageSeqs"]);

            if (type == "developer/message" && data.ContainsKey("headerSeq"))
                refs.Add(ReadInt(data, "headerSeq"));
            if (type == "session-log-deepseek/delivery-accepted" && (ReadInt(data, "sessionFormatVersion") == 4 || data.ContainsKey("throughSeq")))
                refs.Add(ReadInt(data, "throughSeq"));
            if (type == "command/done" && data.ContainsKey("sourceEventSeq"))
                refs.Add(ReadInt(data, "sourceEventSeq"));

            if (type == "compaction/summary" || type == "compaction/prune")
            {
                AddSeqArray(refs, data["shadowedSeqs"]);
                JsonObject range = data["shadowedRange"] as JsonObject;
                if (range != null)
                {
                    if (ReadInt(range, "end") < ReadInt(range, "start")) refs.Add(-1);
                    refs.Add(ReadInt(range, "start"));
                    refs.Add(ReadInt(range, "end"));
                }
            }
            return refs;
        }

        private static void AddSeqArray(List<int> refs, JsonNode node)
        {
            if (node == null) return;
            JsonArray array = node as JsonArray;
            if (array == null) { refs.Add(-1); return; }
            foreach (JsonNode item in array)
            {
                JsonValue value = item as JsonValue;
                int number;
                refs.Add(value != null && value.TryGetValue(out number) ? number : -1);
            }
        }

        private static int FindNextStepStart(List<JsonObject> events, int start)
        {
            for (int i = start; i < events.Count; i++)
            {
                if (GetType(events[i]) == "step/start") return i;
            }
            return -1;
        }

        /// <summary>
        /// DSH requires event.seq to equal the event's position (dense, 0-based after the
        /// header) and the header to carry no seq at all. Renumbering therefore also has to
        /// remap every seq reference stored inside payloads.
        /// </summary>
        private static int RenumberAndRemap(List<JsonObject> events)
        {
            Dictionary<int, int> oldToNew = new Dictionary<int, int>();
            for (int i = 1; i < events.Count; i++)
            {
                int old = ReadInt(events[i], "seq");
                if (old >= 0 && !oldToNew.ContainsKey(old)) oldToNew[old] = i - 1;
            }

            int changed = 0;
            for (int i = 1; i < events.Count; i++)
            {
                JsonObject evt = events[i];
                int own = i - 1;
                JsonObject data = evt["data"] as JsonObject;
                if (data != null) RemapReferences(evt, data, own, oldToNew);
                if (ReadInt(evt, "seq") != own)
                {
                    evt["seq"] = own;
                    changed++;
                }
            }

            if (events[0].ContainsKey("seq"))
            {
                events[0].Remove("seq");
                changed++;
            }
            return changed;
        }

        private static int MapReference(int reference, int own, Dictionary<int, int> oldToNew)
        {
            int mapped;
            if (!oldToNew.TryGetValue(reference, out mapped) || mapped < 0 || mapped >= own)
                throw new InvalidDataException("无法安全映射引用: " + reference);
            return mapped;
        }

        private static void RemapReferences(JsonObject evt, JsonObject data, int own, Dictionary<int, int> oldToNew)
        {
            string type = GetType(evt);

            if (type == "session-log-deepseek/delivery-accepted")
            {
                int old = ReadInt(data, "throughSeq");
                if (old >= 0)
                {
                    int mapped = MapReference(old, own, oldToNew);
                    if (mapped != old) data["throughSeq"] = mapped;
                }
            }

            if (type == "session/title" || type == "session/title-llm-request")
            {
                JsonArray array = data["messageSeqs"] as JsonArray;
                if (array != null)
                {
                    JsonArray mappedArray = new JsonArray();
                    foreach (JsonNode item in array)
                    {
                        JsonValue value = item as JsonValue;
                        int number;
                        if (value == null || !value.TryGetValue(out number)) continue;
                        mappedArray.Add(MapReference(number, own, oldToNew));
                    }
                    data["messageSeqs"] = mappedArray;
                }
            }

            if (type == "developer/message" && data.ContainsKey("headerSeq"))
            {
                int old = ReadInt(data, "headerSeq");
                data["headerSeq"] = MapReference(old, own, oldToNew);
            }

            if (type == "command/done" && data.ContainsKey("sourceEventSeq"))
                data["sourceEventSeq"] = MapReference(ReadInt(data, "sourceEventSeq"), own, oldToNew);

            if (type == "compaction/summary" || type == "compaction/prune")
            {
                JsonArray shadowed = data["shadowedSeqs"] as JsonArray;
                if (shadowed != null)
                {
                    JsonArray mappedArray = new JsonArray();
                    foreach (JsonNode item in shadowed)
                    {
                        JsonValue value = item as JsonValue;
                        int number;
                        if (value == null || !value.TryGetValue(out number)) continue;
                        mappedArray.Add(MapReference(number, own, oldToNew));
                    }
                    data["shadowedSeqs"] = mappedArray;
                }

                JsonObject range = data["shadowedRange"] as JsonObject;
                if (range != null)
                {
                    int start = MapReference(ReadInt(range, "start"), own, oldToNew);
                    int end = MapReference(ReadInt(range, "end"), own, oldToNew);
                    if (end < start) throw new InvalidDataException("压缩范围顺序无效。");
                    range["start"] = start;
                    range["end"] = end;
                }
            }
        }

        /// <summary>Only fills developer/message turn/step when they are missing or non-positive.</summary>
        private static void FixDeveloperSteps(List<JsonObject> events)
        {
            int openTurn = 0;
            int openStep = 0;
            for (int i = 1; i < events.Count; i++)
            {
                JsonObject evt = events[i];
                if (IsDeveloperMessage(evt))
                {
                    JsonObject data = evt["data"] as JsonObject;
                    if (data == null) throw new InvalidDataException("developer/message 没有 data 对象，无法安全修复。");
                    int turn = ReadInt(data, "turn");
                    int step = ReadInt(data, "step");
                    if (turn <= 0 || step <= 0)
                    {
                        if (openStep > 0)
                        {
                            data["turn"] = openTurn;
                            data["step"] = openStep;
                        }
                        else
                        {
                            int next = FindNextStepStart(events, i + 1);
                            if (next < 0)
                                throw new InvalidDataException("developer/message 前面没有打开的 step，后面也没有 step/start，无法安全修复。");
                            JsonObject nextData = events[next]["data"] as JsonObject;
                            if (nextData == null)
                                throw new InvalidDataException("后续 step/start 没有 data 对象，无法安全修复。");
                            data["turn"] = ReadInt(nextData, "turn");
                            data["step"] = ReadInt(nextData, "step");
                        }
                    }
                }
                UpdateState(evt, ref openTurn, ref openStep);
            }
        }

        /// <summary>Re-reads the rewritten log and applies the same rules DSH applies on open.</summary>
        private static void Verify(string path)
        {
            SessionLogData log = Load(path);
            if (!log.Checksummed)
                throw new InvalidDataException("修复后的日志帧缺少 zstd 校验和。");
            List<SessionIssue> issues = FindIssues(log.Events);
            if (issues.Count > 0)
                throw new InvalidDataException("修复后的日志没有通过复验：" + issues[0].Reason);
        }

        private static void WriteFrames(string path, List<JsonObject> events)
        {
            using (FileStream stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (Compressor compressor = new Compressor(3))
            {
                // DSH writes one checksummed frame per batch; keep the same physical encoding.
                compressor.SetParameter(ZstdSharp.Unsafe.ZSTD_cParameter.ZSTD_c_checksumFlag, 1);
                foreach (JsonObject evt in events)
                {
                    string line = evt.ToJsonString(JsonOptions) + "\n";
                    byte[] frame = compressor.Wrap(Encoding.UTF8.GetBytes(line)).ToArray();
                    stream.Write(frame, 0, frame.Length);
                }
            }
        }

        private static void UpdateState(JsonObject evt, ref int openTurn, ref int openStep)
        {
            string type = GetType(evt);
            JsonObject data = evt["data"] as JsonObject;
            if (type == "turn/start")
            {
                openTurn = data == null ? 0 : ReadInt(data, "turn");
                openStep = 0;
            }
            else if (type == "step/start")
            {
                if (data != null)
                {
                    int turn = ReadInt(data, "turn");
                    if (turn > 0) openTurn = turn;
                    openStep = ReadInt(data, "step");
                }
            }
            else if (type == "step/end")
            {
                if (data != null && ReadInt(data, "turn") == openTurn && ReadInt(data, "step") == openStep)
                    openStep = 0;
            }
            else if (type == "turn/end")
            {
                openTurn = 0;
                openStep = 0;
            }
        }

        private static bool IsDeveloperMessage(JsonObject evt)
        {
            return GetType(evt) == "developer/message";
        }

        private static string GetType(JsonObject evt)
        {
            JsonValue value = evt["type"] as JsonValue;
            return value == null ? "" : value.ToString();
        }

        private static int ReadInt(JsonObject obj, string name)
        {
            if (obj == null) return -1;
            JsonValue value = obj[name] as JsonValue;
            int number;
            if (value != null && value.TryGetValue(out number)) return number;
            return -1;
        }
    }
}
