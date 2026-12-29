using System.IO;

namespace DshExternalTools
{
    // Keep the empty sidecar. Deleting it on close can let a third process lock a different file.
    // The OS releases FileShare.None even if the holder terminates unexpectedly.
    internal static class ToolboxWriteLock
    {
        internal static string ProfileRestoreJournal(string profile)
        {
            return Path.Combine(profile, ".dsh-external-tools", "pending-backup-restore.json");
        }

        internal static string WorkspaceRestoreJournal(string home)
        {
            return Path.Combine(home, ".dsh-external-tools", "pending-backup-restore.json");
        }

        internal static string WorkspaceJournal(string home)
        {
            return Path.Combine(home, ".dsh-external-tools", "pending-session-edit.json");
        }

        private static void RequireNoJournal(string path, string message)
        {
            try { File.GetAttributes(path); }
            catch (FileNotFoundException) { return; }
            catch (DirectoryNotFoundException) { return; }
            throw new IOException(message);
        }

        internal static string ProfileManifestJournal(string profile)
        {
            return Path.Combine(profile, ".dsh-external-tools", "pending-manifest-edit.bin");
        }

        internal static FileStream Profile(string profile, bool allowPendingRestore = false, bool allowPendingManifest = false)
        {
            FileStream lease = Acquire(Path.Combine(profile, ".dsh-external-tools"), "profile.lock");
            try
            {
                if (!allowPendingRestore)
                    RequireNoJournal(ProfileRestoreJournal(profile), "上次全量备份恢复未完成，请先检查恢复记录。");
                if (!allowPendingManifest)
                    RequireNoJournal(ProfileManifestJournal(profile), "上次配置操作未完成，请先恢复配置事务。");
                return lease;
            }
            catch { lease.Dispose(); throw; }
        }

        internal static FileStream Workspace(string home, bool allowPendingRecovery = false, bool allowPendingRestore = false)
        {
            FileStream lease = Acquire(Path.Combine(home, ".dsh-external-tools"), "workspace.lock");
            try
            {
                if (!allowPendingRecovery)
                    RequireNoJournal(WorkspaceJournal(home), "上次会话操作未完成，请先在工具箱中恢复。");
                if (!allowPendingRestore)
                    RequireNoJournal(WorkspaceRestoreJournal(home), "上次全量备份恢复未完成，请先检查恢复记录。");
                return lease;
            }
            catch { lease.Dispose(); throw; }
        }

        private static void RejectLinkedAncestors(string directory)
        {
            for (string current = Path.GetFullPath(directory); current != null; current = Path.GetDirectoryName(current))
            {
                try
                {
                    if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("锁目录不能包含链接：" + current);
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
            }
        }

        internal static FileStream Acquire(string directory, string name)
        {
            RejectLinkedAncestors(directory);
            Directory.CreateDirectory(directory);
            RejectLinkedAncestors(directory);
            string path = Path.Combine(directory, name);
            try
            {
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("锁文件不能是链接：" + path);
            }
            catch (FileNotFoundException) { }
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
    }
}
