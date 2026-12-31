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

    public static partial class SessionRepairService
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

        /// <summary>Reads the DSH title (memoised by file length + mtime), using the latest title event, then the first real prompt.</summary>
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

        // Recent-session labels must never expose a user message as a title.
        internal static string ReadExplicitTitle(string logPath, CancellationToken stop)
        {
            stop.ThrowIfCancellationRequested();
            try { return ReadTitleUncached(logPath, true, stop); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                InvalidOperationException or JsonException or ZstdException) { return null; }
        }

        private static string ReadTitleUncached(string logPath, bool explicitOnly = false, CancellationToken stop = default)
        {
            // DSH projects the last session/title, even when a refresh supersedes a rename.
            // Stream concatenated frames so titles survive long gaps and split JSON lines.
            string latest = null, firstPrompt = null;
            try
            {
                using var file = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var decoded = new DecompressionStream(file);
                using var reader = new StreamReader(decoded, Encoding.UTF8);
                while (reader.ReadLine() is string line)
                {
                    stop.ThrowIfCancellationRequested();
                    if (!line.Contains("session/title", StringComparison.Ordinal) &&
                        (explicitOnly || latest != null || firstPrompt != null || !line.Contains("user/message", StringComparison.Ordinal))) continue;
                    JsonObject evt;
                    try { evt = JsonNode.Parse(line) as JsonObject; }
                    catch (JsonException) { continue; }
                    if (evt?["data"] is not JsonObject data) continue;
                    if (GetType(evt) == "session/title")
                    {
                        string title = ReadString(data, "title");
                        if (!string.IsNullOrWhiteSpace(title)) latest = title;
                    }
                    else if (!explicitOnly && GetType(evt) == "user/message" && firstPrompt == null &&
                        ReadString(data["source"] as JsonObject, "kind") == "user")
                    {
                        string text = ExtractText(data);
                        if (!string.IsNullOrWhiteSpace(text) && !text.StartsWith("<", StringComparison.Ordinal))
                            firstPrompt = text;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ZstdException)
            {
                // A final frame may still be in flight. Keep earlier complete records.
            }
            stop.ThrowIfCancellationRequested();
            return latest == null ? (explicitOnly ? null : CleanTitle(firstPrompt)) : Regex.Replace(latest, "\\s+", " ").Trim();
        }

        private static string CleanTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return null;
            title = Regex.Replace(title, "\\s+", " ").Trim();
            if (title.Length == 0) return null;
            if (title.Length > 80) title = title.Substring(0, 80) + "…";
            return title;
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
    }
}
