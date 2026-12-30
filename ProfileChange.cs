using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using DshExternalTools;

namespace WpfShell
{
    public sealed class ProfileChange
    {
        private readonly ManifestStore store;
        private readonly string before;
        private readonly string after;
        public string Summary { get; }
        internal bool CanCompare { get; }
        internal string[] Fields { get; } = Array.Empty<string>();
        internal string[] Enabled { get; } = Array.Empty<string>();
        internal string[] Disabled { get; } = Array.Empty<string>();
        internal bool Reordered { get; }

        public ProfileChange(ManifestStore store, string before, string after, bool restoring = false)
        {
            this.store = store;
            this.before = before;
            this.after = after;
            var target = JsonNode.Parse(after) as JsonObject;
            var bundles = target?["dsh"]?["profile"]?["bundles"]?.Deserialize<string[]>();
            if (bundles == null || bundles.Length == 0 || bundles.Any(string.IsNullOrWhiteSpace) ||
                bundles.Distinct().Count() != bundles.Length)
                throw new InvalidDataException(L.IsEnglish ? "Expected a nonempty list of unique bundles." : "启动列表必须包含至少一个组件，且不能重复或为空。");
            JsonObject current;
            string[] enabled;
            try
            {
                current = JsonNode.Parse(before).AsObject();
                enabled = current["dsh"]["profile"]["bundles"].Deserialize<string[]>() ?? Array.Empty<string>();
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or NullReferenceException)
            {
                Summary = L.IsEnglish ? "Cannot compare malformed current profile. The entire file will be replaced." : "当前配置无法解析，将替换整个文件。";
                return;
            }
            if (!restoring && enabled.Except(bundles).Any(store.IsProtected))
                throw new InvalidOperationException(L.IsEnglish ? "Cannot remove a protected bundle." : "不能移除受保护的启动组件。");
            var changed = current.Select(k => k.Key).Union(target.Select(k => k.Key))
                .Where(k => current.ContainsKey(k) != target.ContainsKey(k) || !JsonNode.DeepEquals(current[k], target[k])).ToList();
            CanCompare = true;
            Fields = changed.ToArray();
            Enabled = bundles.Except(enabled).ToArray();
            Disabled = enabled.Except(bundles).ToArray();
            Reordered = !enabled.Intersect(bundles).SequenceEqual(bundles.Intersect(enabled));
            string Describe(string[] ids) => ids.Length == 0 ? "—" : string.Join(", ", ids.Take(12)) + (ids.Length > 12 ? " …" : "");
            Summary = (L.IsEnglish ? "Changed fields: " : "变更字段：") + Describe(changed.ToArray()) +
                (L.IsEnglish ? "\nEnable: " : "\n启用：") + Describe(Enabled) +
                (L.IsEnglish ? "\nDisable: " : "\n停用：") + Describe(Disabled);
            if (Reordered)
                Summary += L.IsEnglish ? "\nStartup order changed." : "\n启动顺序变化。";
        }

        public static ProfileChange Deduplicate(ManifestStore store, out string[] duplicates)
        {
            var before = File.ReadAllText(store.ManifestPath);
            var root = JsonNode.Parse(before);
            var list = root?["dsh"]?["profile"]?["bundles"]?.Deserialize<string[]>() ?? Array.Empty<string>();
            duplicates = list.GroupBy(name => name).Where(g => g.Count() > 1).Select(g => g.Key).ToArray();
            if (duplicates.Length == 0) return null;
            root["dsh"]["profile"]["bundles"] = JsonSerializer.SerializeToNode(list.Distinct().ToArray());
            return new ProfileChange(store, before, root.ToJsonString(new JsonSerializerOptions(JsonSerializerOptions.Default) { WriteIndented = true }));
        }

        public static ProfileChange TogglePlugins(ManifestStore store, string[] names, bool enabled)
        {
            var before = File.ReadAllText(store.ManifestPath);
            var root = JsonNode.Parse(before);
            var list = root["dsh"]["profile"]["bundles"].AsArray();
            var doc = (System.Collections.Generic.Dictionary<string, object>)ManifestStore.Parse(before);
            foreach (string name in names.Distinct())
            {
                if (string.IsNullOrWhiteSpace(name) || store.IsProtected(name) || name == "dsh-external-tools")
                    throw new InvalidOperationException("受保护组件：" + name);
                if (enabled && !store.IsInstalled(doc, name)) throw new InvalidOperationException("插件未安装：" + name);
                var item = list.FirstOrDefault(n => n?.GetValue<string>() == name);
                if (enabled && item == null) list.Add(name);
                else if (!enabled && item != null) list.Remove(item);
            }
            return new ProfileChange(store, before, root.ToJsonString(new JsonSerializerOptions(JsonSerializerOptions.Default) { WriteIndented = true }));
        }

        public void Apply(bool force = false)
        {
            store.CommitManifest(before, after, "编辑配置前", force);
        }
    }
}
