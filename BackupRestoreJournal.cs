using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using DshExternalTools;

namespace WpfShell
{
    public partial class FullBackupService
    {
        internal Action<string> RestoreJournalCheckpoint { get; set; }

        private sealed class RestoreJournalData
        {
            public int Version { get; set; } = 1;
            public string Id { get; set; }
            public string Profile { get; set; }
            public string Home { get; set; }
            public string BackupRoot { get; set; }
            public string BackupPath { get; set; }
            public string Manifest { get; set; }
            public bool Committed { get; set; }
            public List<RestoreJournalEntry> Entries { get; set; } = new();
        }

        private sealed class RestoreJournalEntry
        {
            public string Target { get; set; }
            public string Before { get; set; }
            public string After { get; set; }
        }

        private string ProfileRestoreMarker => ToolboxWriteLock.ProfileRestoreJournal(profileDir);
        private string WorkspaceRestoreMarker => ToolboxWriteLock.WorkspaceRestoreJournal(dshHome);
        private string RestoreSafetyPath(string id) => Path.Combine(profileDir, ".dsh-external-tools", "restore-safety", id);
        internal bool HasPendingRestore => Path.Exists(ProfileRestoreMarker) || Path.Exists(WorkspaceRestoreMarker);

        private static bool ValidRestoreHash(string hash) => hash?.Length == 64 && hash.All(Uri.IsHexDigit);

        private void ValidateRestoreScope(RestoreJournalData journal)
        {
            if (journal == null || journal.Version != 1 || !Guid.TryParseExact(journal.Id, "N", out _) ||
                string.IsNullOrEmpty(journal.Profile) || string.IsNullOrEmpty(journal.Home) ||
                string.IsNullOrEmpty(journal.BackupRoot) || string.IsNullOrEmpty(journal.BackupPath) ||
                !Same(journal.Profile, profileDir) || !Same(journal.Home, dshHome) || !Same(journal.BackupRoot, backupRoot) ||
                !Same(Path.GetDirectoryName(journal.BackupPath), backupRoot) ||
                !ValidRestoreHash(journal.Manifest) || journal.Entries == null)
                throw new IOException("全量恢复记录与当前配置不匹配；请切回原配置并检查备份。");
            CheckPath(journal.BackupPath);
            CheckPath(RestoreSafetyPath(journal.Id));
            string manifestPath = Path.Combine(journal.BackupPath, "manifest.json");
            CheckPath(manifestPath);
            if (Hash(manifestPath) != journal.Manifest)
                throw new IOException("恢复使用的原备份清单已变化，保留恢复记录及安全副本。");
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in journal.Entries)
                if (entry == null || string.IsNullOrEmpty(entry.Target) || !Path.IsPathFullyQualified(entry.Target) ||
                    !Same(Full(entry.Target), entry.Target) || !paths.Add(entry.Target) ||
                    !ValidRestoreHash(entry.After) || (entry.Before != null && !ValidRestoreHash(entry.Before)))
                    throw new InvalidDataException("全量恢复记录含无效文件路径或哈希。");
        }

        private static void WriteRestoreMarker(string path, RestoreJournalData journal, bool first)
        {
            CheckPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            CheckPath(Path.GetDirectoryName(path));
            string temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(stream, journal);
                    stream.Flush(true);
                }
                if (first) File.Move(temp, path);
                else File.Replace(temp, path, null, true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        private RestoreJournalData BeginRestoreJournal(string id, BackupManifest manifest, string backupPath,
            Dictionary<string, (string source, string hash, string copy)> jobs, Dictionary<string, string> originals)
        {
            string manifestPath = Path.Combine(backupPath, "manifest.json");
            CheckPath(manifestPath);
            if (manifest.ManifestHash != null && manifest.ManifestHash != ManifestHash(File.ReadAllText(manifestPath, Encoding.UTF8)))
                throw new IOException("恢复使用的备份清单已变化，请重新预览。");
            var journal = new RestoreJournalData
            {
                Id = id, Profile = profileDir, Home = dshHome, BackupRoot = backupRoot, BackupPath = Full(backupPath),
                Manifest = Hash(manifestPath),
                Entries = jobs.Select(pair => new RestoreJournalEntry {
                    Target = pair.Key, Before = originals.GetValueOrDefault(pair.Key), After = pair.Value.hash
                }).ToList()
            };
            ValidateRestoreScope(journal);
            // Write the profile marker first. If the process stops between these
            // markers, no target file has yet been changed. The home marker is
            // authoritative after publication and blocks other workspace writers.
            WriteRestoreMarker(ProfileRestoreMarker, journal, true);
            if (!Same(ProfileRestoreMarker, WorkspaceRestoreMarker))
                WriteRestoreMarker(WorkspaceRestoreMarker, journal, true);
            RestoreJournalCheckpoint?.Invoke("restore-begin");
            return journal;
        }

        private static RestoreJournalData ReadMarker(string marker)
        {
            CheckPath(marker);
            return JsonSerializer.Deserialize<RestoreJournalData>(File.ReadAllBytes(marker));
        }

        private RestoreJournalData ReadRestoreJournal()
        {
            string marker = Path.Exists(WorkspaceRestoreMarker) ? WorkspaceRestoreMarker : ProfileRestoreMarker;
            var journal = ReadMarker(marker);
            ValidateRestoreScope(journal);
            if (Path.Exists(ProfileRestoreMarker) && !Same(marker, ProfileRestoreMarker))
            {
                var secondary = ReadMarker(ProfileRestoreMarker);
                if (secondary == null || secondary.Id != journal.Id ||
                    !string.Equals(secondary.Profile, journal.Profile, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("恢复记录的配置与工作区标记不一致，保留现场。");
            }
            return journal;
        }

        private static string ExistingRestoreHash(string path)
        {
            CheckPath(path);
            if (Directory.Exists(path)) throw new IOException("恢复目标变成了目录：" + path);
            return File.Exists(path) ? Hash(path) : null;
        }

        private bool ResolveRestoreJournal(RestoreJournalData journal,
            Dictionary<string, (string source, string hash, string copy)> knownJobs = null)
        {
            ValidateRestoreScope(journal);
            string safety = RestoreSafetyPath(journal.Id);
            var jobs = knownJobs;
            if (jobs == null)
            {
                string text = File.ReadAllText(Path.Combine(journal.BackupPath, "manifest.json"), Encoding.UTF8);
                var manifest = JsonSerializer.Deserialize<BackupManifest>(text, JsonOptions)
                    ?? throw new InvalidDataException("备份清单无法读取。");
                jobs = PrepareRestoreJobs(manifest, journal.BackupPath, safety, CancellationToken.None);
            }

            // All targets must be independently re-authorized by the backup plan,
            // and all old safety copies must still match before touching any file.
            foreach (var entry in journal.Entries)
            {
                if (!jobs.TryGetValue(entry.Target, out var job) || job.hash != entry.After)
                    throw new IOException("本配置已不再允许原恢复路径，保留记录：" + entry.Target);
                if (entry.Before != null && ExistingRestoreHash(job.copy) != entry.Before)
                    throw new IOException("恢复安全副本已变化，保留记录：" + job.copy);
                string current = ExistingRestoreHash(entry.Target);
                if (journal.Committed ? current != entry.After : current != entry.Before && current != entry.After)
                    throw new IOException("恢复目标含其他修改，保留所有文件：" + entry.Target);
            }

            if (!journal.Committed)
            {
                if (ManifestStore.DshProcessCount() != 0)
                    throw new InvalidOperationException("DSH 正在运行，恢复记录未清除。请先退出 DSH。");
                foreach (var entry in journal.Entries.AsEnumerable().Reverse())
                {
                    string current = ExistingRestoreHash(entry.Target);
                    if (current == entry.Before) continue;
                    if (current != entry.After)
                        throw new IOException("回滚过程中目标发生变化：" + entry.Target);
                    if (entry.Before != null)
                        Install(jobs[entry.Target].copy, entry.Target, entry.Before, entry.After);
                    else
                    {
                        // Only remove a file installed by this restore. Its exact
                        // bytes are retained in the verified source backup.
                        if (ExistingRestoreHash(entry.Target) != entry.After)
                            throw new IOException("回滚新增文件时发现其他修改：" + entry.Target);
                        File.Delete(entry.Target);
                    }
                }
                foreach (var entry in journal.Entries)
                    if (ExistingRestoreHash(entry.Target) != entry.Before)
                        throw new IOException("恢复前状态尚未核实，保留安全副本。");
            }

            // All target writes are settled. If power is lost between removing
            // the markers, the remaining marker is still a complete receipt.
            if (Path.Exists(ProfileRestoreMarker))
            {
                if (ReadMarker(ProfileRestoreMarker)?.Id != journal.Id) throw new IOException("配置恢复标记发生变化。");
                File.Delete(ProfileRestoreMarker);
            }
            if (Path.Exists(WorkspaceRestoreMarker))
            {
                if (ReadMarker(WorkspaceRestoreMarker)?.Id != journal.Id) throw new IOException("工作区恢复标记发生变化。");
                File.Delete(WorkspaceRestoreMarker);
            }
            return journal.Committed;
        }

        internal bool RecoverPendingRestore()
        {
            using var profileLock = ToolboxWriteLock.Profile(profileDir, allowPendingRestore: true);
            using var workspaceLock = ToolboxWriteLock.Workspace(dshHome, allowPendingRestore: true);
            if (ManifestStore.DshProcessCount() != 0)
                throw new InvalidOperationException("请先退出 DSH。");
            return ResolveRestoreJournal(ReadRestoreJournal());
        }
    }
}
