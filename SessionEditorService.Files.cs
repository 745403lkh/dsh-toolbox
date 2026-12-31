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
                if (string.Equals(name, SessionStoragePaths.LogFileName, StringComparison.OrdinalIgnoreCase)) continue;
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
