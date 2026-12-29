using System;
using System.IO;
using System.Text;
#if NET8_0_OR_GREATER
using System.Text.Json;
#endif

namespace DshExternalTools
{
    internal sealed class ProfileBom
    {
        private readonly string path;
        private readonly byte[] original;

        private ProfileBom(string path, byte[] original)
        {
            this.path = path;
            this.original = original;
        }

        internal static ProfileBom Inspect(string profile)
        {
            string path = Path.Combine(Path.GetFullPath(profile), "package.json");
            byte[] bytes = File.ReadAllBytes(path);
            return bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF
                ? new ProfileBom(path, bytes) : null;
        }

        // The legacy WinForms diagnostic view only reports the finding.
#if NET8_0_OR_GREATER
        private static void RequireStopped()
        {
            if (ManifestStore.DshProcessCount() != 0)
                throw new InvalidOperationException("请完全退出 DSH 后重新诊断。");
        }

        private void CheckCurrent()
        {
            for (FileSystemInfo entry = new FileInfo(path); entry != null;
                 entry = entry is FileInfo f ? f.Directory : ((DirectoryInfo)entry).Parent)
                if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("配置路径包含链接，已停止修复：" + entry.FullName);
            if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(original))
                throw new IOException("配置已变化，请重新诊断。");
        }

        private void Verify(byte[] bytes)
        {
            // Exact equality after the prefix also covers dependencies, bundle order,
            // duplicate keys, whitespace, numeric spellings and local link paths.
            if (bytes.Length == 0 || bytes[0] != (byte)'{' || !bytes.AsSpan().SequenceEqual(original.AsSpan(3)))
                throw new InvalidDataException("移除 BOM 后的内容不符合预期，无法安全修复。");
            try
            {
                new UTF8Encoding(false, true).GetCharCount(bytes);
                using var json = JsonDocument.Parse(bytes);
            }
            catch (Exception ex) when (ex is DecoderFallbackException or JsonException)
            {
                throw new InvalidDataException("移除 BOM 后仍不是有效的 UTF-8 JSON，未执行修复。", ex);
            }
        }

        internal string Repair()
        {
            RequireStopped();
            CheckCurrent();
            using var lease = ToolboxWriteLock.Profile(Path.GetDirectoryName(path));
            using var guard = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            CheckCurrent();
            byte[] clean = original[3..];
            Verify(clean);
            RequireStopped();
            string backup = path + ".bak-bomfix-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" +
                Guid.NewGuid().ToString("N")[..8];
            File.Copy(path, backup, false);
            if (!File.ReadAllBytes(backup).AsSpan().SequenceEqual(original))
                throw new IOException("备份校验失败，未修改配置。");
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write)) output.Write(clean);
                RequireStopped();
                CheckCurrent();
                Verify(File.ReadAllBytes(temp));
                File.Replace(temp, path, null);
                try { Verify(File.ReadAllBytes(path)); }
                catch
                {
                    // Never restore an older relink/toolbox backup or overwrite a concurrent edit.
                    if (File.ReadAllBytes(path).AsSpan().SequenceEqual(clean))
                    {
                        using (var rollback = new FileStream(temp, FileMode.CreateNew, FileAccess.Write)) rollback.Write(original);
                        File.Replace(temp, path, null);
                    }
                    throw;
                }
                return backup;
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
#endif
    }
}
