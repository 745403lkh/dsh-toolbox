using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace DshExternalTools
{
    // .NET Framework-compatible, with no dependency on Windows Forms or JSON.
    // The journal contains only the two known profile files and exact byte
    // snapshots. It never accepts a caller-supplied restoration path.
    internal sealed class ProfilePairJournal
    {
        private const string Magic = "DSH_PROFILE_PAIR_V1";
        private const int MaxBytes = 32 * 1024 * 1024;
        private readonly string profile;
        private readonly string manifest;
        private readonly string record;
        private readonly string marker;
        private byte[] beforeManifest, afterManifest, beforeRecord, afterRecord;
        private bool committed;

        private ProfilePairJournal(string profileDir)
        {
            profile = Path.GetFullPath(profileDir);
            manifest = Path.Combine(profile, "package.json");
            record = Path.Combine(profile, ".dsh-external-tools", "safe-mode.json");
            marker = ToolboxWriteLock.ProfileManifestJournal(profile);
        }

        internal static bool HasPending(string profileDir)
        {
            try { File.GetAttributes(ToolboxWriteLock.ProfileManifestJournal(profileDir)); return true; }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }

        private static bool Same(byte[] a, byte[] b)
        {
            return a == null ? b == null : b != null && a.SequenceEqual(b);
        }

        private static void RejectLinks(string path)
        {
            for (string current = Path.GetFullPath(path); current != null; current = Path.GetDirectoryName(current))
            {
                try
                {
                    if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("恢复路径不能是链接：" + current);
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
            }
        }

        private static byte[] Current(string path)
        {
            RejectLinks(path);
            try
            {
                if ((File.GetAttributes(path) & FileAttributes.Directory) != 0)
                    throw new IOException("恢复目标不是文件：" + path);
                return File.ReadAllBytes(path);
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        private static void Verify(byte[] current, byte[] expected, string path)
        {
            if (!Same(current, expected)) throw new IOException("配置恢复文件已变化：" + path);
        }

        private static void PutValue(BinaryWriter writer, byte[] value)
        {
            if (value != null && value.Length > MaxBytes) throw new IOException("配置超过恢复记录大小限制。");
            writer.Write(value == null ? -1 : value.Length);
            if (value != null) writer.Write(value);
        }

        private static byte[] GetValue(BinaryReader reader)
        {
            int length = reader.ReadInt32();
            if (length == -1) return null;
            if (length < 0 || length > MaxBytes) throw new InvalidDataException("配置恢复记录长度无效。");
            byte[] bytes = reader.ReadBytes(length);
            if (bytes.Length != length) throw new InvalidDataException("配置恢复记录不完整。");
            return bytes;
        }

        private static byte[] Digest(byte[] data)
        {
            using (var hash = SHA256.Create()) return hash.ComputeHash(data);
        }

        private void Write(bool first)
        {
            RejectLinks(marker);
            Directory.CreateDirectory(Path.GetDirectoryName(marker));
            byte[] payload;
            using (var memory = new MemoryStream())
            using (var writer = new BinaryWriter(memory, Encoding.UTF8))
            {
                writer.Write(Magic);
                writer.Write(profile);
                writer.Write(committed);
                PutValue(writer, beforeManifest);
                PutValue(writer, afterManifest);
                PutValue(writer, beforeRecord);
                PutValue(writer, afterRecord);
                writer.Flush();
                payload = memory.ToArray();
            }
            string temp = marker + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    file.Write(payload, 0, payload.Length);
                    byte[] hash = Digest(payload);
                    file.Write(hash, 0, hash.Length);
                    file.Flush(true);
                }
                if (first) File.Move(temp, marker);
                else File.Replace(temp, marker, null);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        internal static ProfilePairJournal Begin(string profileDir, byte[] before, byte[] after,
            byte[] priorRecovery, byte[] nextRecovery)
        {
            var journal = new ProfilePairJournal(profileDir);
            if (before == null || after == null) throw new InvalidDataException("配置恢复记录缺少 package.json。");
            Verify(Current(journal.manifest), before, journal.manifest);
            Verify(Current(journal.record), priorRecovery, journal.record);
            journal.beforeManifest = before;
            journal.afterManifest = after;
            journal.beforeRecord = priorRecovery;
            journal.afterRecord = nextRecovery;
            journal.Write(true);
            return journal;
        }

        internal void MarkCommitted()
        {
            Verify(Current(manifest), afterManifest, manifest);
            Verify(Current(record), afterRecord, record);
            committed = true;
            Write(false);
        }

        private static ProfilePairJournal Read(string profileDir)
        {
            var journal = new ProfilePairJournal(profileDir);
            RejectLinks(journal.marker);
            var info = new FileInfo(journal.marker);
            if (!info.Exists || info.Length < 32 || info.Length > 4L * MaxBytes + 65536)
                throw new InvalidDataException("配置恢复记录大小无效。");
            byte[] all = File.ReadAllBytes(journal.marker);
            byte[] payload = all.Take(all.Length - 32).ToArray();
            if (!Digest(payload).SequenceEqual(all.Skip(all.Length - 32)))
                throw new InvalidDataException("配置恢复记录完整性校验失败。");
            using (var memory = new MemoryStream(payload, false))
            using (var reader = new BinaryReader(memory, Encoding.UTF8))
            {
                if (reader.ReadString() != Magic || !string.Equals(reader.ReadString(), journal.profile, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("配置恢复记录与当前配置不匹配。");
                journal.committed = reader.ReadBoolean();
                journal.beforeManifest = GetValue(reader);
                journal.afterManifest = GetValue(reader);
                journal.beforeRecord = GetValue(reader);
                journal.afterRecord = GetValue(reader);
                if (journal.beforeManifest == null || journal.afterManifest == null || memory.Position != memory.Length)
                    throw new InvalidDataException("配置恢复记录不完整。");
            }
            return journal;
        }

        private static void RollbackValue(string path, byte[] before, byte[] after)
        {
            byte[] current = Current(path);
            if (Same(current, before)) return;
            Verify(current, after, path);
            if (before == null)
            {
                Verify(Current(path), after, path);
                File.Delete(path);
                return;
            }
            string temp = path + ".recover-" + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    file.Write(before, 0, before.Length);
                    file.Flush(true);
                }
                Verify(Current(path), after, path);
                if (after == null) File.Move(temp, path);
                else File.Replace(temp, path, null);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        // Caller must hold the profile lease. First verify both files before
        // changing either of them. Always restore the old safety record before
        // a manifest that depends on it; delete a newly-created record last.
        internal static bool Resolve(string profileDir)
        {
            var journal = Read(profileDir);
            byte[] manifestValue = Current(journal.manifest);
            byte[] recordValue = Current(journal.record);
            if (journal.committed)
            {
                Verify(manifestValue, journal.afterManifest, journal.manifest);
                Verify(recordValue, journal.afterRecord, journal.record);
            }
            else
            {
                if (!Same(manifestValue, journal.beforeManifest) && !Same(manifestValue, journal.afterManifest) ||
                    !Same(recordValue, journal.beforeRecord) && !Same(recordValue, journal.afterRecord))
                    throw new IOException("配置或安全模式记录存在其他修改，保留恢复记录。");
                if (journal.beforeRecord != null)
                    RollbackValue(journal.record, journal.beforeRecord, journal.afterRecord);
                RollbackValue(journal.manifest, journal.beforeManifest, journal.afterManifest);
                if (journal.beforeRecord == null)
                    RollbackValue(journal.record, journal.beforeRecord, journal.afterRecord);
                Verify(Current(journal.manifest), journal.beforeManifest, journal.manifest);
                Verify(Current(journal.record), journal.beforeRecord, journal.record);
            }
            File.Delete(journal.marker);
            return journal.committed;
        }
    }
}
