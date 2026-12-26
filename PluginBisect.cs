using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using DshExternalTools;

namespace WpfShell
{
    public sealed class PluginBisect
    {
        private readonly ManifestStore store;
        private readonly string snapshot;
        private readonly JsonObject state;
        private readonly string[] original;
        private readonly string[] optional;
        public string[] Candidates { get; }
        public string[] Trial => Candidates.Take(Candidates.Length / 2).ToArray();
        public bool Started => state["Bisect"] != null;

        public PluginBisect(ManifestStore store)
        {
            this.store = store;
            snapshot = File.ReadAllText(store.SafeModePath);
            state = JsonNode.Parse(snapshot).AsObject();
            original = state["Previous"]?.Deserialize<string[]>() ?? Array.Empty<string>();
            optional = original.Where(n => !store.IsProtected(n)).ToArray();
            Candidates = state["Bisect"]?.Deserialize<string[]>() ?? optional;
            if (original.Length == optional.Length || original.Distinct().Count() != original.Length ||
                Candidates.Length == 0 || Candidates.Distinct().Count() != Candidates.Length ||
                Candidates.Except(optional).Any())
                throw new InvalidDataException("安全模式记录不适用于二分排查。");
        }

        private string[] Enabled(string[] candidates) =>
            original.Where(n => store.IsProtected(n) || candidates.Take(candidates.Length / 2).Contains(n)).ToArray();

        public void Advance(bool? reproduced)
        {
            if (ManifestStore.DshProcessCount() != 0) throw new InvalidOperationException("请先退出 DSH。");
            if (Started != reproduced.HasValue || Candidates.Length < 2)
                throw new InvalidOperationException("当前轮次不适用。");
            using var guard = new FileStream(store.ManifestPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            string before = File.ReadAllText(store.ManifestPath);
            var doc = JsonNode.Parse(before, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var profile = doc?["dsh"]?["profile"];
            var current = profile?["bundles"]?.Deserialize<string[]>();
            if (File.ReadAllText(store.SafeModePath) != snapshot || current == null ||
                !current.SequenceEqual(Enabled(Started ? Candidates : Array.Empty<string>())))
                throw new InvalidOperationException("启动列表或排查记录已变化，已停止。请检查后退出安全模式。");
            string[] next = reproduced == null ? Candidates : reproduced.Value ? Trial : Candidates.Skip(Trial.Length).ToArray();
            profile["bundles"] = JsonSerializer.SerializeToNode(Enabled(next));
            var updated = state.DeepClone();
            updated["Bisect"] = JsonSerializer.SerializeToNode(next);
            string temp = store.SafeModePath + "." + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(temp, updated.ToJsonString());
                store.BackupManifest("插件二分排查");
                var after = doc.ToJsonString(new JsonSerializerOptions(JsonSerializerOptions.Default) { WriteIndented = true });
                store.WriteManifest(after, before);
                try { File.Replace(temp, store.SafeModePath, null); }
                catch { store.WriteManifest(before, after); throw; }
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
