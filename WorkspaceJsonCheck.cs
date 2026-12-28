using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace WpfShell
{
    internal record JsonBomFile(string Path, string Hash);

    public partial class SessionEditorService
    {
        private const int MaxJsonBytes = 16 * 1024 * 1024;

        // File.ReadAllText strips a BOM automatically. Node's JSON.parse sees it.
        internal static List<JsonBomFile> FindJsonBoms(string project)
        {
            RejectLinkedDirectory(project);
            var found = new List<JsonBomFile>();
            var pending = new Stack<string>();
            pending.Push(project);
            while (pending.Count > 0)
            {
                var folder = new DirectoryInfo(pending.Pop());
                foreach (var dir in folder.EnumerateDirectories())
                {
                    if (dir.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
                        dir.Name.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
                        dir.Name.Equals("node_modules", StringComparison.OrdinalIgnoreCase)) continue;
                    pending.Push(dir.FullName);
                }
                foreach (var file in folder.EnumerateFiles("*.json"))
                {
                    if (file.Attributes.HasFlag(FileAttributes.ReparsePoint) || file.Length < 3 || file.Length > MaxJsonBytes) continue;
                    using var stream = File.OpenRead(file.FullName);
                    if (stream.ReadByte() != 0xef || stream.ReadByte() != 0xbb || stream.ReadByte() != 0xbf) continue;
                    stream.Position = 0;
                    var bytes = ReadJsonBytes(stream);
                    string hash = null;
                    try
                    {
                        ValidateWithoutBom(bytes);
                        hash = Convert.ToHexString(SHA256.HashData(bytes));
                    }
                    catch (Exception e) when (e is JsonException or DecoderFallbackException) { }
                    found.Add(new(file.FullName, hash));
                }
            }
            return found;
        }

        private static byte[] ReadJsonBytes(FileStream stream)
        {
            if (stream.Length > MaxJsonBytes) throw new IOException("JSON 文件过大。");
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            return bytes;
        }

        private static void ValidateWithoutBom(byte[] bytes)
        {
            if (!bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble)) throw new InvalidDataException("文件没有 UTF-8 BOM。");
            new UTF8Encoding(false, true).GetCharCount(bytes.AsSpan(3));
            using var doc = JsonDocument.Parse(bytes.AsMemory(3));
        }

        internal string RepairJsonBom(string project, JsonBomFile file)
        {
            if (file.Hash == null || !ContainsDirectory(project, file.Path) ||
                !file.Path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("请重新检查工作区 JSON 文件。");
            RejectLinkedDirectory(file.Path);
            using var guard = new FileStream(file.Path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var original = ReadJsonBytes(guard);
            if (Convert.ToHexString(SHA256.HashData(original)) != file.Hash)
                throw new IOException("文件已变化，请重新检查。");
            ValidateWithoutBom(original);
            var backupDir = Path.Combine(backupRoot, "json-bom-" + Guid.NewGuid().ToString("N"));
            RejectLinkedDirectory(backupDir, allowMissing: true);
            Directory.CreateDirectory(backupDir);
            RejectLinkedDirectory(backupDir);
            string backup = Path.Combine(backupDir, Path.GetFileName(file.Path) + ".bak");
            using (var save = new FileStream(backup, FileMode.CreateNew, FileAccess.Write)) save.Write(original);
            string temp = file.Path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write)) output.Write(original.AsSpan(3));
                RejectLinkedDirectory(file.Path);
                using var current = new FileStream(file.Path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                if (!ReadJsonBytes(current).AsSpan().SequenceEqual(original)) throw new IOException("文件已变化，请重新检查。");
                File.Replace(temp, file.Path, null);
                return backup;
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
