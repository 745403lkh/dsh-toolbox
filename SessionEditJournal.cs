using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DshExternalTools;

namespace WpfShell
{
    public partial class SessionEditorService
    {
        internal Action<string> SessionJournalCheckpoint { get; set; }

        private sealed class SessionJournal
        {
            public int Version { get; set; } = 1;
            public string Id { get; set; }
            public string BackupRoot { get; set; }
            public string BackupDir { get; set; }
            public string Before { get; set; }
            public string After { get; set; }
            public string ProjectMode { get; set; }
            public string ProjectSource { get; set; }
            public string ProjectTarget { get; set; }
            public string ProjectWorkspaceId { get; set; }
            public List<JournalStep> Steps { get; set; } = new();
        }

        private sealed class JournalStep
        {
            public string Kind { get; set; }
            public string Source { get; set; }
            public string Target { get; set; }
            public string Fingerprint { get; set; }
            public bool Abandoned { get; set; }
        }

        internal bool HasPendingSessionEdit => Path.Exists(ToolboxWriteLock.WorkspaceJournal(dshHome));
        private string JournalPath => ToolboxWriteLock.WorkspaceJournal(dshHome);
        private string JournalStageRoot(SessionJournal journal) =>
            Path.Combine(Path.GetDirectoryName(JournalPath), "session-stage-" + journal.Id);
        private static bool ValidHash(string hash) => hash?.Length == 64 && hash.All(Uri.IsHexDigit);
        private static string HashBytes(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
        private static string TreeFingerprint(string directory) => HashBytes(JsonSerializer.SerializeToUtf8Bytes(
            InventoryProject(directory, default).OrderBy(pair => pair.Key, StringComparer.Ordinal).ToArray()));

        private static bool SamePath(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        // Strict leaf validation prevents a modified journal from resolving arbitrary
        // paths, even when its serialized fields originally came from an application.
        private static bool Below(string root, string path, int depth)
        {
            if (string.IsNullOrEmpty(path) || !Path.IsPathFullyQualified(path) ||
                !SamePath(Path.GetFullPath(path), path)) return false;
            string relative = Path.GetRelativePath(root, path);
            string[] parts = relative.Split(Path.DirectorySeparatorChar);
            return !Path.IsPathRooted(relative) && parts.Length == depth &&
                parts.All(part => part.Length > 0 && part != "." && part != ".." &&
                    part.IndexOfAny(Path.GetInvalidFileNameChars()) < 0);
        }

        private static bool IsPublication(JournalStep step) =>
            step.Kind is "publish" or "session-store" or "project-publish";
        private static bool IsProjectTransfer(JournalStep step) => step.Kind is "project-move" or "project-archive";
        private static string ProjectStage(SessionJournal journal) => journal.ProjectTarget + ".staging-" + journal.Id;
        private static string ProjectArchive(SessionJournal journal) => journal.ProjectSource + ".before-move-" + journal.Id;

        private void ValidateProjectPlan(SessionJournal journal)
        {
            if (journal.ProjectMode == null) return;
            if (journal.ProjectMode is not ("move" or "relink" or "duplicate") ||
                string.IsNullOrWhiteSpace(journal.ProjectWorkspaceId) ||
                !Path.IsPathFullyQualified(journal.ProjectSource) || !Path.IsPathFullyQualified(journal.ProjectTarget) ||
                !SamePath(Path.GetFullPath(journal.ProjectSource), journal.ProjectSource) ||
                !SamePath(Path.GetFullPath(journal.ProjectTarget), journal.ProjectTarget) ||
                SamePath(journal.ProjectSource, journal.ProjectTarget))
                throw new InvalidDataException("无效项目恢复计划。");
            var original = (JsonObject)ReadIndexNode(File.ReadAllBytes(Path.Combine(journal.BackupDir, "workspace.json")));
            string indexed = WorkspacePath(original, RequireWorkspace(GetWorkspacesTable(original), journal.ProjectWorkspaceId));
            if (!Path.IsPathFullyQualified(indexed) ||
                !SamePath(Path.TrimEndingDirectorySeparator(Path.GetFullPath(indexed)), journal.ProjectSource))
                throw new InvalidDataException("项目路径与原始索引不匹配。");
            if (journal.ProjectMode != "relink")
            {
                string source = journal.ProjectSource, target = journal.ProjectTarget;
                if (new DirectoryInfo(source).Parent == null || new DirectoryInfo(target).Parent == null ||
                    ContainsDirectory(source, target) || ContainsDirectory(target, source) ||
                    ContainsDirectory(dshHome, target) || ContainsDirectory(dshHome, source) ||
                    new[] { dshHome, backupRoot, AppContext.BaseDirectory,
                        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                        Environment.GetFolderPath(Environment.SpecialFolder.Windows) }.Any(p =>
                        !string.IsNullOrEmpty(p) && (ContainsDirectory(source, p) || ContainsDirectory(target, p))))
                    throw new IOException("项目恢复路径与受保护目录重叠。");
            }
        }

        private void ValidateJournal(SessionJournal journal)
        {
            if (journal == null || journal.Version != 1 || !Guid.TryParseExact(journal.Id, "N", out _) ||
                !SamePath(journal.BackupRoot, backupRoot) || !Below(backupRoot, journal.BackupDir, 1) ||
                journal.Steps == null || !ValidHash(journal.Before) ||
                (journal.After != null && !ValidHash(journal.After)))
                throw new InvalidDataException("工作区恢复记录不匹配。");
            RejectLinkedDirectory(journal.BackupDir);
            if ((File.GetAttributes(Path.Combine(journal.BackupDir, "workspace.json")) & FileAttributes.ReparsePoint) != 0 ||
                HashBytes(File.ReadAllBytes(Path.Combine(journal.BackupDir, "workspace.json"))) != journal.Before)
                throw new InvalidDataException("恢复记录的原始索引备份不匹配。");
            ValidateProjectPlan(journal);
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var step in journal.Steps)
            {
                if (step == null || !paths.Add(step.Source) || !paths.Add(step.Target))
                    throw new InvalidDataException("无效的工作区恢复步骤。");
                bool valid = step.Kind switch
                {
                    "publish" => Below(JournalStageRoot(journal), step.Source, 1) &&
                        Below(sessionsRoot, step.Target, 2),
                    "stash" => Below(sessionsRoot, step.Source, 2) && Below(backupRoot, step.Target, 2) &&
                        Path.GetFileName(step.Source) == Path.GetFileName(step.Target) && ValidHash(step.Fingerprint),
                    "session-store" => journal.ProjectMode != null &&
                        Below(JournalStageRoot(journal), step.Source, 1) &&
                        SamePath(step.Target, Path.Combine(sessionsRoot, EncodeWorkspacePath(journal.ProjectTarget))),
                    "project-move" => journal.ProjectMode == "move" &&
                        SamePath(step.Source, journal.ProjectSource) && SamePath(step.Target, journal.ProjectTarget),
                    "project-archive" => journal.ProjectMode == "move" &&
                        SamePath(step.Source, journal.ProjectSource) && SamePath(step.Target, ProjectArchive(journal)),
                    "project-publish" => journal.ProjectMode is "move" or "duplicate" &&
                        SamePath(step.Source, ProjectStage(journal)) && SamePath(step.Target, journal.ProjectTarget),
                    "restore" => Below(backupRoot, step.Source, 2) && Below(sessionsRoot, step.Target, 2) &&
                        Path.GetFileName(step.Source) == Path.GetFileName(step.Target) && ValidHash(step.Fingerprint) &&
                        Path.GetFileName(Path.GetDirectoryName(step.Source)).EndsWith("-delete-" + Path.GetFileName(step.Source), StringComparison.Ordinal),
                    _ => false
                };
                if (!valid || (step.Fingerprint != null && !ValidHash(step.Fingerprint)) ||
                    (!IsPublication(step) && (step.Abandoned || step.Fingerprint == null)))
                    throw new InvalidDataException("恢复记录含有不支持的路径。");
                if (step.Kind == "stash")
                {
                    string parent = Path.GetDirectoryName(step.Target);
                    if (!SamePath(parent, journal.BackupDir) &&
                        !Path.GetFileName(parent).EndsWith("-delete-" + Path.GetFileName(step.Source), StringComparison.Ordinal))
                        throw new InvalidDataException("无法核对转存记录的备份位置。");
                    RejectLinkedDirectory(parent);
                    string backupIndex = Path.Combine(parent, "workspace.json");
                    if ((File.GetAttributes(backupIndex) & FileAttributes.ReparsePoint) != 0 ||
                        HashBytes(File.ReadAllBytes(backupIndex)) != journal.Before)
                        throw new InvalidDataException("转存记录的原始索引备份不匹配。");
                }
            }
        }

        private void WriteJournal(SessionJournal journal, bool first = false)
        {
            string path = JournalPath;
            RejectLinkedDirectory(Path.GetDirectoryName(path));
            if (!first && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("恢复记录不能是链接。");
            string temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(file, journal);
                    file.Flush(true);
                }
                if (first) File.Move(temp, path);
                else File.Replace(temp, path, null, true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        private SessionJournal BeginSessionJournal(JsonObject root, string backup, string projectMode = null,
            string projectSource = null, string projectTarget = null, string workspaceId = null)
        {
            var journal = new SessionJournal
            {
                Id = Guid.NewGuid().ToString("N"),
                BackupRoot = backupRoot,
                BackupDir = backup,
                Before = HashBytes(RequireOriginalIndex(root)),
                ProjectMode = projectMode, ProjectSource = projectSource, ProjectTarget = projectTarget,
                ProjectWorkspaceId = workspaceId
            };
            ValidateJournal(journal);
            WriteJournal(journal, first: true);
            SessionJournalCheckpoint?.Invoke("begin");
            return journal;
        }

        private JournalStep BeginPublish(SessionJournal journal, string target, string kind = "publish")
        {
            if (Path.Exists(target)) throw new IOException("目标已存在：" + target);
            var step = new JournalStep
            {
                Kind = kind,
                Source = kind == "project-publish" ? ProjectStage(journal) :
                    Path.Combine(JournalStageRoot(journal), Guid.NewGuid().ToString("N")),
                Target = target
            };
            if (Path.Exists(step.Source)) throw new IOException("暂存目录已存在：" + step.Source);
            journal.Steps.Add(step);
            ValidateJournal(journal);
            WriteJournal(journal);
            return step;
        }

        private void SealPublication(SessionJournal journal, JournalStep step)
        {
            step.Fingerprint = TreeFingerprint(step.Source);
            WriteJournal(journal);
        }

        private void PublishJournaled(SessionJournal journal, JournalStep step)
        {
            if (step.Fingerprint == null) SealPublication(journal, step);
            else if (!ExistingTree(step.Source, step.Fingerprint)) throw new IOException("暂存目录不可用。");
            SessionJournalCheckpoint?.Invoke("publish-intent");
            try { Directory.Move(step.Source, step.Target); }
            catch (IOException)
            {
                // A same-volume directory rename that leaves both paths in place
                // did not publish our stage. Preserve the competing target.
                if (Path.Exists(step.Source) && Path.Exists(step.Target) && ExistingTree(step.Source, step.Fingerprint))
                {
                    step.Abandoned = true;
                    WriteJournal(journal);
                }
                throw;
            }
            SessionJournalCheckpoint?.Invoke(step.Kind == "project-publish" ? "project-published" : "published");
        }

        private void StashJournaled(SessionJournal journal, string source, string target, bool restore = false, string kind = null)
        {
            if (Path.Exists(target)) throw new IOException("目标已存在：" + target);
            var step = new JournalStep { Kind = kind ?? (restore ? "restore" : "stash"), Source = source, Target = target,
                Fingerprint = TreeFingerprint(source) };
            journal.Steps.Add(step);
            ValidateJournal(journal);
            WriteJournal(journal);
            SessionJournalCheckpoint?.Invoke(restore ? "restore-intent" : "stash-intent");
            MoveDirectory(source, target, SessionJournalCheckpoint);
            SessionJournalCheckpoint?.Invoke(kind ?? (restore ? "restored" : "stashed"));
        }

        private void PrepareCommit(SessionJournal journal, JsonObject root, bool keepIndex = false)
        {
            WorkspaceFormat.Validate(root);
            journal.After = keepIndex ? journal.Before : HashBytes(Encoding.UTF8.GetBytes(root.ToJsonString(IndexWriteOptions)));
            WriteJournal(journal);
            SessionJournalCheckpoint?.Invoke("index-intent");
        }

        private static bool ExistingTree(string path, string expected)
        {
            if (!Path.Exists(path)) return false;
            RejectLinkedDirectory(path);
            if (!Directory.Exists(path) || expected == null || TreeFingerprint(path) != expected)
                throw new IOException("恢复目录内容已变化，保留现场：" + path);
            return true;
        }

        private static JsonNode ReadIndexNode(byte[] bytes)
        {
            using var reader = new StreamReader(new MemoryStream(bytes, false), Encoding.UTF8, true);
            return JsonNode.Parse(reader.ReadToEnd());
        }

        private bool ResolveJournal(SessionJournal journal, bool ordinaryFailure = false)
        {
            ValidateJournal(journal);
            RejectLinkedDirectory(Path.GetDirectoryName(workspaceJsonPath));
            if ((File.GetAttributes(workspaceJsonPath) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("工作区索引不能是链接。");
            byte[] current = File.ReadAllBytes(workspaceJsonPath);
            string currentHash = HashBytes(current);
            bool committed = journal.After != null && currentHash == journal.After;
            bool before = currentHash == journal.Before;
            // Preserve existing behavior on a live failure if only byte formatting
            // changed; restart recovery still requires authoritative exact bytes.
            if (!before && !committed && ordinaryFailure)
                before = JsonNode.DeepEquals(ReadIndexNode(current),
                    ReadIndexNode(File.ReadAllBytes(Path.Combine(journal.BackupDir, "workspace.json"))));
            if (!before && !committed) throw new IOException("工作区索引已被其他程序修改；保留现场：" + JournalPath);

            // Validate every step first; a conflict must not partially modify a
            // previously verified sibling's directory during restart recovery.
            foreach (var step in journal.Steps)
            {
                RejectLinkedDirectory(Path.GetDirectoryName(step.Source), allowMissing: true);
                RejectLinkedDirectory(Path.GetDirectoryName(step.Target), allowMissing: true);
                if (step.Fingerprint == null || step.Abandoned)
                {
                    if (committed) throw new IOException("未发布的暂存步骤出现已提交索引，保留现场。");
                    continue; // the competing target is not ours; preserve it
                }
                bool src = ExistingTree(step.Source, step.Fingerprint);
                bool dst = ExistingTree(step.Target, step.Fingerprint);
                if (committed ? src || !dst :
                    IsPublication(step) ? src && dst : IsProjectTransfer(step) ? src == dst : !src && !dst)
                    throw new IOException("恢复步骤状态不明确，保留现场：" + step.Source + " / " + step.Target);
            }

            if (!committed)
                foreach (var step in journal.Steps.AsEnumerable().Reverse())
                {
                    if (step.Fingerprint == null || step.Abandoned) continue;
                    if (IsPublication(step))
                    {
                        if (ExistingTree(step.Target, step.Fingerprint))
                        {
                            // Rename back into private staging; a crash in cleanup
                            // cannot destroy the only copy of a user's source.
                            if (Path.Exists(step.Source)) throw new IOException("暂存目标已存在。");
                            Directory.CreateDirectory(Path.GetDirectoryName(step.Source));
                            Directory.Move(step.Target, step.Source);
                        }
                    }
                    else if (ExistingTree(step.Target, step.Fingerprint))
                    {
                        if (!ExistingTree(step.Source, step.Fingerprint))
                            MoveDirectory(step.Target, step.Source);
                        else
                        {
                            // Cross-volume copy may have finished before deletion.
                            // Retain the verified duplicate, but remove its live
                            // trash entry via a same-directory rename.
                            string preserved = step.Kind == "restore"
                                ? Path.Combine(JournalStageRoot(journal), "restored-duplicate-" + Path.GetFileName(step.Target))
                                : step.Target + ".recovered-" + journal.Id;
                            if (step.Kind == "restore") Directory.CreateDirectory(Path.GetDirectoryName(preserved));
                            RejectLinkedDirectory(Path.GetDirectoryName(preserved));
                            Directory.Move(step.Target, preserved);
                        }
                    }
                }

            if (!committed)
                foreach (var step in journal.Steps.Where(x => x.Fingerprint != null && !x.Abandoned))
                {
                    if (Path.Exists(step.Target) || (!IsPublication(step) && !ExistingTree(step.Source, step.Fingerprint)))
                        throw new IOException("回滚结果尚未核实；保留恢复记录。");
                }

            if (!File.ReadAllBytes(workspaceJsonPath).SequenceEqual(current))
                throw new IOException("恢复期间工作区索引发生变化；保留恢复记录。");
            // Clear the active marker only after completion/rollback is verified.
            // Staged copies are non-authoritative; interrupted cleanup is harmless.
            File.Delete(JournalPath);
            foreach (var step in journal.Steps.Where(x => IsPublication(x) && x.Fingerprint != null))
                try { if (ExistingTree(step.Source, step.Fingerprint)) DeleteTree(step.Source); }
                catch (IOException) { /* preserve unexpected content */ }
                catch (UnauthorizedAccessException) { }
            string stageRoot = JournalStageRoot(journal);
            try
            {
                if (Directory.Exists(stageRoot))
                {
                    RejectLinkedDirectory(stageRoot);
                    if (!Directory.EnumerateFileSystemEntries(stageRoot).Any()) Directory.Delete(stageRoot);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return committed;
        }

        internal bool RecoverPendingSessionEdit() => RecoverPendingSessionEditCore(null);

        private bool RecoverPendingSessionEditCore(string singleTrashEntry)
        {
            using var workspace = LockWorkspace(allowPendingRecovery: true);
            using var trash = LockTrash();
            if (ManifestStore.DshProcessCount() != 0) throw new InvalidOperationException("请先退出 DSH。");
            string path = JournalPath;
            RejectLinkedDirectory(Path.GetDirectoryName(path));
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("工作区恢复记录不能是链接。");
            var journal = JsonSerializer.Deserialize<SessionJournal>(File.ReadAllBytes(path));
            ValidateJournal(journal);
            // Compatibility for the historical recovery-by-trash entry: only a
            // single matching deletion may be resolved here. A multi-session
            // interrupted operation requires the new explicit whole-operation UI.
            if (singleTrashEntry != null &&
                (journal.Steps.Count != 1 || journal.Steps[0].Kind != "stash" ||
                 Path.GetFileName(Path.GetDirectoryName(journal.Steps[0].Target)) != singleTrashEntry))
                throw new InvalidOperationException("请先恢复完整的中断会话操作。");
            return ResolveJournal(journal);
        }
    }
}
