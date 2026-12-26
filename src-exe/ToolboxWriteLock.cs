using System.IO;

namespace DshExternalTools
{
    // Keep the empty sidecar. Deleting it on close can let a third process lock a different file.
    // The OS releases FileShare.None even if the holder terminates unexpectedly.
    internal static class ToolboxWriteLock
    {
        internal static FileStream Profile(string profile)
        {
            return Acquire(Path.Combine(profile, ".dsh-external-tools"), "profile.lock");
        }

        internal static FileStream Workspace(string home)
        {
            return Acquire(Path.Combine(home, ".dsh-external-tools"), "workspace.lock");
        }

        internal static FileStream Acquire(string directory, string name)
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, name);
            if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("锁目录不能是链接：" + directory);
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
