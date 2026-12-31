using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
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
        private readonly SessionStoragePaths paths;

        public SessionCatalog(string dshHome) { paths = new(dshHome); }

        public string DshHome => paths.Home;
        public string SessionsRoot => paths.Sessions;

        public List<SessionWorkspaceInfo> ListWorkspaces()
        {
            List<SessionWorkspaceInfo> result = new List<SessionWorkspaceInfo>();
            if (!Directory.Exists(SessionsRoot)) return result;

            var (titles, indexedPaths) = ReadWorkspaceIndex();
            // A hyphen can represent either a path separator or a literal hyphen.
            // Match encoded keys before attempting the lossy display-name decoder.
            var byKey = indexedPaths?.GroupBy(WorkspaceFormat.ProjectKey, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
            foreach (string dir in Directory.GetDirectories(SessionsRoot))
            {
                string key = Path.GetFileName(dir);
                string decoded = DecodeWorkspaceName(key);
                // A workspace removed from workspace.json must not linger just because an
                // unindexed session directory is still on disk (left over after a delete).
                if (byKey != null)
                {
                    if (!byKey.TryGetValue(key, out var matches)) continue;
                    if (matches.Length == 1) decoded = matches[0];
                }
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

        // Titles and indexed paths must come from the same file version. If parsing
        // fails, return an unknown index, retaining the offline catalog fallback.
        private (Dictionary<string, string> Titles, HashSet<string> IndexedPaths) ReadWorkspaceIndex()
        {
            var titles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(paths.Index)) return (titles, null);
                if (JsonNode.Parse(File.ReadAllText(paths.Index, Encoding.UTF8)) is not JsonObject root ||
                    root["tables"]?["workspaces"] is not JsonObject workspaces) return (titles, null);
                var indexed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var pair in workspaces)
                {
                    if (pair.Value is not JsonObject item) continue;
                    var directories = WorkspaceFormat.Directories(root, item).ToArray();
                    foreach (string directory in directories)
                        indexed.Add(directory.TrimEnd('\\', '/'));
                    string title = ReadJsonString(item, "title");
                    if (directories.Length > 0 && !string.IsNullOrWhiteSpace(title))
                        titles[directories[0].TrimEnd('\\', '/')] = title.Trim();
                }
                return (titles, indexed);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                InvalidOperationException or JsonException or FormatException)
            {
                return (new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), null);
            }
        }

        private static string ReadJsonString(JsonObject item, string name)
        {
            if (item == null) return null;
            JsonValue value = item[name] as JsonValue;
            string text;
            if (value != null && value.TryGetValue(out text)) return text;
            return null;
        }

        public List<SessionConversationInfo> ListSessions(string workspaceId, bool withTitles = false) =>
            ListSessions(workspaceId, withTitles, null, default);

        internal List<SessionConversationInfo> ListSessions(string workspaceId, bool withTitles,
            HashSet<string> allowed, CancellationToken stop)
        {
            List<SessionConversationInfo> result = new List<SessionConversationInfo>();
            stop.ThrowIfCancellationRequested();
            string workspacePath = paths.WorkspaceDirectory(workspaceId);
            if (!Directory.Exists(workspacePath)) return result;

            foreach (string dir in Directory.EnumerateDirectories(workspacePath))
            {
                stop.ThrowIfCancellationRequested();
                if (allowed != null && !allowed.Contains(Path.GetFileName(dir))) continue;
                string log = Path.Combine(dir, SessionStoragePaths.LogFileName);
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
                {
                    stop.ThrowIfCancellationRequested();
                    session.Title = SessionRepairService.ReadTitle(session.LogPath);
                }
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

}
