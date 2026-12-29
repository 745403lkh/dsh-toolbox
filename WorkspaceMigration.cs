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
            RejectLinkedDirectory(path);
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

        private static void VerifyProjectInventory(string path, Dictionary<string, string> expected, CancellationToken token)
        {
            var actual = InventoryProject(path, token);
            if (expected.Count != actual.Count || expected.Except(actual).Any())
                throw new IOException("复制期间项目内容发生变化，停止迁移：" + path);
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
            if (!catalog.Any(x => x.Id == workspace.Id && x.Path == workspace.Path && x.Title == workspace.Title &&
                    x.IndexedIds.SequenceEqual(workspace.IndexedIds)) ||
                catalog.Any(x => x.Id != workspace.Id && Path.IsPathFullyQualified(x.Path) &&
                    (ContainsDirectory(source, x.Path) || ContainsDirectory(target, x.Path))))
                throw new IOException("工作区已改变，或存在嵌套工作区。");
            token.ThrowIfCancellationRequested();
            if (string.Equals(WorkspaceFormat.VolumeRoot(source), WorkspaceFormat.VolumeRoot(parent), StringComparison.OrdinalIgnoreCase))
                return (RelinkCore(workspace, target, token, source), null);

            var root = LoadIndex();
            string backup = BackupIndex("relink", root);
            var journal = BeginSessionJournal(root, backup, "move", source, target, workspace.Id);
            string archive = ProjectArchive(journal);
            try
            {
                var publication = BeginPublish(journal, target, "project-publish");
                var original = InventoryProject(source, token);
                CopyTree(source, publication.Source, original.Count, null, token);
                VerifyProjectInventory(publication.Source, original, token);
                // Seal before the first archive/move; if cancellation interrupts a
                // half-written copy, recovery keeps its unsealed bytes as evidence.
                SealPublication(journal, publication);
                token.ThrowIfCancellationRequested();
                StashJournaled(journal, source, archive, kind: "project-archive");
                VerifyProjectInventory(archive, original, token);
                token.ThrowIfCancellationRequested();
                PublishJournaled(journal, publication);
                RelinkCore(workspace, target, token, supplied: journal);
            }
            catch (Exception failure)
            {
                try { if (ResolveJournal(journal, ordinaryFailure: true)) return (backup, archive); }
                catch (Exception recovery) { throw new AggregateException("迁移未完成，请检查恢复记录：" + JournalPath, failure, recovery); }
                throw;
            }
            if (!ResolveJournal(journal)) throw new IOException("跨盘迁移未提交，已恢复。");
            return (backup, archive);
        }
    }
}
