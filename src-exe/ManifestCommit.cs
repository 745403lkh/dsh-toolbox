using System;
using System.IO;
using System.Linq;
using System.Text;

namespace DshExternalTools
{
    public partial class ManifestStore
    {
        public void WriteManifest(string json, string original)
        {
            CommitManifest(original, json, "编辑配置前", false);
        }

        internal void DeleteBackup(string path, byte[] reviewed)
        {
            using (ToolboxWriteLock.Profile(ProfileDir))
            {
                string full = CheckedBackupPath(path);
                RequireBytes(full, reviewed);
                var attributes = File.GetAttributes(full);
                if ((attributes & FileAttributes.ReadOnly) != 0)
                    File.SetAttributes(full, attributes & ~FileAttributes.ReadOnly);
                try { File.Delete(full); }
                catch
                {
                    if ((attributes & FileAttributes.ReadOnly) != 0)
                    {
                        RequireBytes(full, reviewed);
                        File.SetAttributes(full, attributes);
                    }
                    throw;
                }
            }
        }

        // Callers prepare the preview without holding a lock. Only this layer owns the lease.
        internal string CommitManifest(string original, string proposed, string reason, bool force,
            string expectedRecord = null, string nextRecord = null, string restorePath = null)
        {
            ValidateStartupList(AsDict(Parse(proposed)));
            using (ToolboxWriteLock.Profile(ProfileDir))
            {
                RejectLink(ManifestPath);
                RejectLink(SafeModePath);
                CheckBackupDirectory();
                CheckProcess(force);
                byte[] before = File.ReadAllBytes(ManifestPath);
                if (Decode(before) != original)
                    throw new IOException(L.IsEnglish ? "Profile changed. Review again." : "配置已变化，请重新核对。");
                if (restorePath != null && Decode(File.ReadAllBytes(CheckedBackupPath(restorePath))) != proposed)
                    throw new IOException(L.IsEnglish ? "Backup changed. Review again." : "备份已变化，请重新核对。");

                // Restoring a backup must preserve an outstanding recovery record.
                byte[] record = File.Exists(SafeModePath) ? File.ReadAllBytes(SafeModePath) : null;
                if (restorePath == null && (record == null ? null : Decode(record)) != expectedRecord)
                    throw new InvalidOperationException(L.IsEnglish ? "Check safe mode and retry." : "请检查安全模式或排查记录后重试。");

                byte[] after = Utf8NoBom.GetBytes(proposed);
                byte[] next = nextRecord == null ? null : Utf8NoBom.GetBytes(nextRecord);
                string backup = BackupLocked(before, reason);
                byte[] wantedRecord = (record == null && next != null) || expectedRecord != null ? next : record;
                var journal = ProfilePairJournal.Begin(ProfileDir, before, after, record, wantedRecord);
                try
                {
                    CheckProcess(force);
                    // Save the recovery list before disabling plugins. Never discard it on a failed exit.
                    if (record == null && next != null)
                    {
                        ReplaceLocked(SafeModePath, next, null);
                    }
                    ReplaceLocked(ManifestPath, after, before);
                    RequireBytes(ManifestPath, after);
                    if (expectedRecord != null)
                    {
                        if (next != null) ReplaceLocked(SafeModePath, next, record);
                        else
                        {
                            RequireBytes(SafeModePath, record);
                            File.Move(SafeModePath, Path.Combine(BackupDir, "safe-mode-" +
                                DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N") + ".json"));
                        }
                    }
                    journal.MarkCommitted();
                }
                catch (Exception failure)
                {
                    try
                    {
                        CheckProcess(force);
                        if (ProfilePairJournal.Resolve(ProfileDir)) return backup;
                    }
                    catch (Exception rollback)
                    {
                        throw new IOException((L.IsEnglish ? "Rollback incomplete. Backup: " : "回滚未完成，备份：") +
                            backup, new AggregateException(failure, rollback));
                    }
                    throw;
                }
                if (!ProfilePairJournal.Resolve(ProfileDir))
                    throw new IOException("配置操作未提交，已恢复原状态。");
                PruneBackups(backup);
                return backup;
            }
        }

        internal bool HasPendingManifestEdit
        {
            get { return ProfilePairJournal.HasPending(ProfileDir); }
        }

        internal bool RecoverPendingManifestEdit()
        {
            using (ToolboxWriteLock.Profile(ProfileDir, allowPendingManifest: true))
            {
                CheckProcess(false);
                return ProfilePairJournal.Resolve(ProfileDir);
            }
        }

        private static void CheckProcess(bool force)
        {
            if (!force && DshProcessCount() != 0)
                throw new InvalidOperationException(L.IsEnglish ? "Close DSH first." : "请先完全退出 DSH。");
        }

        private static string Decode(byte[] bytes)
        {
            using (var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, true))
                return reader.ReadToEnd().TrimStart('\uFEFF');
        }

        private static void RequireBytes(string path, byte[] expected)
        {
            RejectLink(path);
            if (!File.ReadAllBytes(path).SequenceEqual(expected))
                throw new IOException((L.IsEnglish ? "File changed. Check again: " : "文件已变化，请重新检查：") + path);
        }

        // A null expected value requires a new file. The caller holds the profile lock.
        private static void ReplaceLocked(string path, byte[] content, byte[] expected)
        {
            string temp = path + ".dshx-" + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                {
                    stream.Write(content, 0, content.Length);
                    stream.Flush(true);
                }
                if (expected == null) File.Move(temp, path);
                else
                {
                    RequireBytes(path, expected);
                    File.Replace(temp, path, null);
                }
            }
            finally
            {
                try { File.Delete(temp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
