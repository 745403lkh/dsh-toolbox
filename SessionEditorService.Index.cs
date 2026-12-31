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
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<JsonObject, byte[]> originals = new();

        private JsonObject LoadIndex(bool forWrite = true)
        {
            if (!File.Exists(workspaceJsonPath)) throw new InvalidOperationException("找不到 " + workspaceJsonPath);
            byte[] original = File.ReadAllBytes(workspaceJsonPath);
            using var stream = new MemoryStream(original, false);
            using var reader = new StreamReader(stream, Encoding.UTF8, true);
            JsonObject root = JsonNode.Parse(reader.ReadToEnd()) as JsonObject;
            if (root == null) throw new InvalidDataException("workspace.json 不是 JSON 对象。");
            if (forWrite) { WorkspaceFormat.Validate(root); originals.Add(root, original); }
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
        private static string WorkspacePath(JsonObject root, JsonObject ws) =>
            WorkspaceFormat.Directories(root, ws).FirstOrDefault() ?? "";

        private string BackupIndex(string label, JsonObject root)
        {
            byte[] original = RequireOriginalIndex(root);
            CheckIndexUnchanged(root);
            RejectLinkedDirectory(backupRoot, allowMissing: true);
            // Legacy trash readers require the exact 19-character timestamp before "-delete-".
            string dir;
            for (int attempt = 0; ; attempt++)
            {
                dir = Path.Combine(backupRoot, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + "-" + label);
                if (!Path.Exists(dir)) break;
                if (attempt >= 20) throw new IOException("备份目录已存在，请重试。");
                Thread.Sleep(1);
            }
            Directory.CreateDirectory(dir);
            RejectLinkedDirectory(dir);
            using var backup = new FileStream(Path.Combine(dir, "workspace.json"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
            backup.Write(original, 0, original.Length);
            backup.Flush(true);
            return dir;
        }

        private byte[] RequireOriginalIndex(JsonObject root)
        {
            if (!originals.TryGetValue(root, out byte[] original))
                throw new InvalidOperationException("缺少工作区索引快照，请刷新后重试。");
            return original;
        }

        private void CheckIndexUnchanged(JsonObject root)
        {
            if (!File.ReadAllBytes(workspaceJsonPath).SequenceEqual(RequireOriginalIndex(root)))
                throw new IOException("工作区已变化，请刷新后重试。");
        }

        private void SaveIndex(JsonObject root)
        {
            WorkspaceFormat.Validate(root);
            string json = root.ToJsonString(IndexWriteOptions);
            string temp = workspaceJsonPath + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var staged = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(json);
                    staged.Write(bytes, 0, bytes.Length);
                    staged.Flush(true);
                }
                using var guard = new FileStream(workspaceJsonPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                CheckIndexUnchanged(root);
                File.Replace(temp, workspaceJsonPath, null, true);
            }
            catch
            {
                try { File.Delete(temp); } catch { }
                throw;
            }
        }

    }
}
