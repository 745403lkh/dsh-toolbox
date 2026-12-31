using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;

namespace WpfShell
{
    // Shared path boundary for session readers, editors and workspace metadata.
    internal sealed class SessionStoragePaths
    {
        internal const string LogFileName = "session.v4.jsonl.zstd";

        internal string Home { get; }
        internal string Sessions => Path.Combine(Home, "sessions");
        internal string Index => Path.Combine(Home, "storages", "workspace.json");

        internal SessionStoragePaths(string home)
        {
            if (string.IsNullOrWhiteSpace(home)) home = Environment.GetEnvironmentVariable("DSH_HOME");
            if (string.IsNullOrWhiteSpace(home))
                home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dsh");
            Home = Path.GetFullPath(home);
        }

        internal string WorkspaceDirectory(string key)
        {
            if (string.IsNullOrWhiteSpace(key) || key == "." || key == ".." || key.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                key.Contains('/') || key.Contains('\\'))
                throw new InvalidDataException("Invalid session workspace directory");
            return Path.Combine(Sessions, key);
        }

        internal static string ToolboxFolder(string originalFolder, string subfolder)
        {
            string state = Environment.GetEnvironmentVariable("DSH_TOOLBOX_STATE_DIR");
            return string.IsNullOrWhiteSpace(state)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), originalFolder, subfolder)
                : Path.Combine(Path.GetFullPath(state), subfolder);
        }
    }

    // DSH 0.4 workspace domain v3 also accepts directory records from v2.
    public static class WorkspaceFormat
    {
        public static IEnumerable<string> Directories(JsonObject root, JsonObject workspace)
        {
            if (workspace["defaultEnvironmentId"] is JsonValue value && value.TryGetValue(out string env) &&
                root["tables"]?["environments"]?[env]?["resources"] is JsonArray resources)
            {
                foreach (var resource in resources.OfType<JsonObject>())
                    if (resource["kind"]?.GetValue<string>() == "dir" && resource["path"]?.GetValue<string>() is string directory &&
                        !string.IsNullOrWhiteSpace(directory)) yield return directory;
                yield break;
            }
            if (workspace["path"]?.GetValue<string>() is string direct && !string.IsNullOrWhiteSpace(direct))
                yield return direct;
        }

        internal static string VolumeRoot(string path)
        {
            string full = Path.GetFullPath(path);
            if (OperatingSystem.IsWindows()) return Path.GetPathRoot(full);
            // Unix mounts can be independent filesystems under the same '/'.
            // Choose the nearest mount root, not merely the filesystem syntax root.
            return DriveInfo.GetDrives().Select(d => d.RootDirectory.FullName)
                .Where(root => full == root || full.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                    StringComparison.Ordinal))
                .OrderByDescending(root => root.Length).FirstOrDefault() ?? Path.GetPathRoot(full);
        }

        public static string ProjectKey(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            var text = new StringBuilder();
            bool separator = false;
            foreach (char c in path)
            {
                if (c == '/' || c == '\\' || c == ':')
                {
                    if (!separator) text.Append('-');
                    separator = true;
                    continue;
                }
                separator = false;
                if (char.IsAsciiLetterOrDigit(c) || c == '.' || c == '_' || c == '-') text.Append(c);
                else text.Append('~').Append(((int)c).ToString("X4"));
            }
            string slug = text.ToString().TrimStart('-');
            if (slug.Length == 0) slug = "root";
            return "--" + slug.Substring(0, Math.Min(slug.Length, 251)) + "--";
        }

        public static void Validate(JsonObject root)
        {
            if (root["unit"] is JsonObject unit && (unit["name"]?.GetValue<string>() != "workspace" ||
                unit["version"]?.GetValue<int>() is not (2 or 3)))
                throw new InvalidDataException("不支持此工作区索引版本。");
            if (root["global"]?["pendingMutation"] != null)
                throw new InvalidDataException("DSH 存在未完成的工作区操作，请先启动 DSH 完成恢复。");
            if (root["tables"]?["workspaces"] is not JsonObject table) throw new InvalidDataException("缺少工作区表。");
            if (root["global"]?["workspaceIds"] is JsonArray order &&
                (order.Count != table.Count || !new HashSet<string>(order.Select(x => x.GetValue<string>())).SetEquals(table.Select(pair => pair.Key))))
                throw new InvalidDataException("工作区顺序与索引不一致。");
            var owners = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in table)
            {
                if (pair.Value is not JsonObject ws || ws["sessionIds"] is not JsonArray ids ||
                    !Directories(root, ws).Any()) throw new InvalidDataException("无效工作区或环境：" + pair.Key);
                foreach (var node in ids)
                {
                    string id = node?.GetValue<string>();
                    if (string.IsNullOrEmpty(id) || id.EndsWith('.') ||
                        id.Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '.' || c == '_' || c == '-')) || !owners.Add(id))
                        throw new InvalidDataException("不支持的会话 ID 或重复归属：" + id);
                }
            }
        }
    }
}
