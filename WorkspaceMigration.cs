using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using DshExternalTools;

namespace WpfShell
{
    public partial class SessionEditorService
    {
        private static bool ContainsDirectory(string parent, string child)
        {
            string rel = Path.GetRelativePath(parent, child);
            return !Path.IsPathRooted(rel) && rel != ".." && !rel.StartsWith(".." + Path.DirectorySeparatorChar);
        }

        private static void RejectLinkedDirectory(string path, bool allowMissing = false)
        {
            for (var dir = new DirectoryInfo(path); dir != null; dir = dir.Parent)
            {
                try
                {
                    if ((File.GetAttributes(dir.FullName) & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("迁移路径中包含链接或目录联接：" + dir.FullName);
                }
                catch (FileNotFoundException) when (allowMissing) { }
                catch (DirectoryNotFoundException) when (allowMissing) { }
            }
        }

        private static Dictionary<string, string> InventoryProject(string path, CancellationToken token)
        {
            var inventory = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var pending = new Stack<string>();
            pending.Push(path);
            while (pending.Count > 0)
            {
                foreach (string entry in Directory.EnumerateFileSystemEntries(pending.Pop()))
                {
                    token.ThrowIfCancellationRequested();
                    var flags = File.GetAttributes(entry);
                    if ((flags & FileAttributes.ReparsePoint) != 0) throw new IOException("跨盘迁移不支持链接：" + entry);
                    string rel = Path.GetRelativePath(path, entry);
                    if ((flags & FileAttributes.Directory) != 0)
                    {
                        inventory.Add(rel, "");
                        pending.Push(entry);
                    }
                    else
                    {
                        using var stream = File.OpenRead(entry);
                        inventory.Add(rel, Convert.ToHexString(SHA256.HashData(stream)));
                    }
                }
            }
            return inventory;
        }

        public (string Backup, string Archive) MigrateWorkspace(SessionEditWorkspace workspace, string newParent, CancellationToken token)
        {
            using var lease = LockWorkspace();
            if (ManifestStore.DshProcessCount() > 0) throw new InvalidOperationException("请先退出 DSH。");
            if (!Path.IsPathFullyQualified(workspace.Path) || !Path.IsPathFullyQualified(newParent))
                throw new InvalidDataException("请选择本地绝对路径。");
            var source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(workspace.Path));
            var parent = Path.GetFullPath(newParent);
            if (!Directory.Exists(source) || !Directory.Exists(parent) || new DirectoryInfo(source).Parent == null)
                throw new IOException("请指定有效的项目目录和目标父目录。");
            RejectLinkedDirectory(source);
            RejectLinkedDirectory(parent);
            var target = Path.Combine(parent, Path.GetFileName(source));
            if (Path.Exists(target) || ContainsDirectory(source, parent) ||
                ContainsDirectory(dshHome, target) || ContainsDirectory(dshHome, source) ||
                new[] { dshHome, backupRoot, AppContext.BaseDirectory, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    Environment.GetFolderPath(Environment.SpecialFolder.Windows) }.Any(p => !string.IsNullOrEmpty(p) && ContainsDirectory(source, p)))
                throw new IOException("目标已存在，或路径与受保护目录重叠。");
            var catalog = ListWorkspaces();
            if (!catalog.Any(x => x.Id == workspace.Id && x.Path == workspace.Path && x.Title == workspace.Title) ||
                catalog.Any(x => x.Id != workspace.Id && Path.IsPathFullyQualified(x.Path) &&
                    (ContainsDirectory(source, x.Path) || ContainsDirectory(target, x.Path))))
                throw new IOException("工作区已改变，或存在嵌套工作区。");
            token.ThrowIfCancellationRequested();
            if (string.Equals(Path.GetPathRoot(source), Path.GetPathRoot(parent), StringComparison.OrdinalIgnoreCase))
            {
                Directory.Move(source, target);
                try { return (RelinkCore(workspace, target, token), null); }
                catch { Directory.Move(target, source); throw; }
            }

            string suffix = Guid.NewGuid().ToString("N");
            string stage = target + ".staging-" + suffix;
            string archive = source + ".before-move-" + suffix;
            bool archived = false, published = false;
            try
            {
                var original = InventoryProject(source, token);
                CopyTree(source, stage, original.Count, null, token);
                void Verify(string dir)
                {
                    var check = InventoryProject(dir, token);
                    if (original.Count != check.Count || original.Except(check).Any())
                        throw new IOException("复制期间项目内容发生变化，停止迁移。");
                }
                Verify(stage);
                token.ThrowIfCancellationRequested();
                Directory.Move(source, archive);
                archived = true;
                Verify(archive);
                token.ThrowIfCancellationRequested();
                Directory.Move(stage, target);
                published = true;
                return (RelinkCore(workspace, target, token), archive);
            }
            catch
            {
                if (archived) Directory.Move(archive, source);
                if (published) Directory.Move(target, stage);
                if (Directory.Exists(stage)) DeleteTree(stage);
                throw;
            }
        }
    }
}
