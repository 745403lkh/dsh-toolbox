using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using ZstdSharp;

namespace WpfShell
{
    public static partial class SessionRepairService
    {

        public static SessionRepairResult Repair(string logPath, bool createBackup = true)
        {
            SessionRepairResult result = new SessionRepairResult { Success = false };
            string temporary = null;
            bool ownsTemporary = false;
            try
            {
                using var guard = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                byte[] original = ReadSnapshot(guard);
                SessionLogData log = Load(original);
                List<SessionIssue> issues = FindIssues(log.Events);
                if (issues.Count == 0)
                {
                    result.Success = true;
                    result.Events = log.Events.Count;
                    result.Repaired = 0;
                    return result;
                }

                if (issues.Any(i => !i.Repairable))
                    throw new InvalidDataException(issues.First(i => !i.Repairable).Reason + "，无法安全自动修复。");

                List<JsonObject> repaired = log.Events;
                FixDeveloperSteps(repaired);
                RenumberAndRemap(repaired);

                temporary = Path.Combine(Path.GetDirectoryName(logPath) ?? ".", ".session-repair-" + Guid.NewGuid().ToString("N") + ".tmp");
                using (var staged = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    ownsTemporary = true;
                    WriteFrames(staged, repaired);
                }

                Verify(temporary);

                if (createBackup)
                {
                    result.BackupPath = SaveSnapshotBackup(logPath, original, true);
                }

                CommitLog(temporary, logPath, original);
                temporary = null;
                result.Success = true;
                result.Repaired = issues.Count;
                result.Events = repaired.Count;
            }
            catch (Exception error)
            {
                result.Error = error.Message;
            }
            finally
            {
                if (ownsTemporary && temporary != null && File.Exists(temporary))
                {
                    try { File.Delete(temporary); } catch { }
                }
            }
            return result;
        }

        /// <summary>Lists the `.bak-时间` copies that sit next to a session log, newest first.</summary>
        public static List<SessionBackupInfo> ListBackups(string logPath)
        {
            List<SessionBackupInfo> result = new List<SessionBackupInfo>();
            string directory = Path.GetDirectoryName(logPath);
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) return result;

            string prefix = Path.GetFileName(logPath) + ".bak-";
            string[] files;
            try { files = Directory.GetFiles(directory, prefix + "*"); }
            catch { return result; }

            foreach (string file in files)
            {
                FileInfo info;
                try { info = new FileInfo(file); }
                catch { continue; }
                SessionBackupInfo backup = new SessionBackupInfo
                {
                    Path = file,
                    FileName = info.Name,
                    Modified = ParseBackupTime(info.Name, prefix) ?? info.LastWriteTime,
                    Bytes = info.Length
                };
                try
                {
                    SessionLogData data = Load(file);
                    backup.Valid = true;
                    backup.Events = data.Events.Count;
                }
                catch (Exception error)
                {
                    backup.Valid = false;
                    backup.Error = error.Message;
                }
                result.Add(backup);
            }
            result.Sort((a, b) => b.Modified.CompareTo(a.Modified));
            return result;
        }

        private static DateTime? ParseBackupTime(string name, string prefix)
        {
            if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
            string suffix = name.Substring(prefix.Length);
            DateTime parsed;
            if (DateTime.TryParseExact(suffix, "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out parsed))
                return parsed;
            return null;
        }

        /// <summary>
        /// Restores one backup over the session log. The current log is kept as another
        /// `.bak-时间` copy first, so a restore can itself be undone.
        /// </summary>
        public static SessionRepairResult RestoreBackup(string logPath, string backupPath)
        {
            SessionRepairResult result = new SessionRepairResult { Success = false };
            string temporary = null;
            bool ownsTemporary = false;
            try
            {
                string directory = Path.GetDirectoryName(Path.GetFullPath(logPath));
                string backupDirectory = Path.GetDirectoryName(Path.GetFullPath(backupPath));
                if (directory == null || !string.Equals(directory, backupDirectory, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("备份必须和当前日志在同一个会话目录里。");
                if (!File.Exists(backupPath))
                    throw new FileNotFoundException("备份文件不存在：" + backupPath);

                using var guard = File.Exists(logPath) ? new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete) : null;
                byte[] original = guard == null ? null : ReadSnapshot(guard);
                using var backupGuard = File.OpenRead(backupPath);
                temporary = Path.Combine(directory, ".session-restore-" + Guid.NewGuid().ToString("N") + ".tmp");
                using (var staged = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    ownsTemporary = true;
                    backupGuard.CopyTo(staged);
                }
                // Validate the staged bytes that will actually be installed.
                SessionScanResult check = Scan(temporary);
                if (check.Error != null)
                    throw new InvalidDataException("这个备份本身无法解析：" + check.Error);
                if (original != null) result.BackupPath = SaveSnapshotBackup(logPath, original, false);

                CommitLog(temporary, logPath, original);
                temporary = null;
                result.Success = true;
                result.RestoredFrom = backupPath;
                result.Events = check.Events;
                result.Repaired = check.Issues.Count;
            }
            catch (Exception error)
            {
                result.Error = error.Message;
            }
            finally
            {
                if (ownsTemporary && temporary != null && File.Exists(temporary))
                {
                    try { File.Delete(temporary); } catch { }
                }
            }
            return result;
        }

        private static byte[] ReadSnapshot(Stream stream)
        {
            var bytes = new byte[checked((int)stream.Length)];
            stream.ReadExactly(bytes);
            return bytes;
        }

        private static string SaveSnapshotBackup(string logPath, byte[] original, bool unique)
        {
            string prefix = logPath + ".bak-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            for (int index = 0; ; index++)
            {
                string path = prefix + (unique ? "-" + Guid.NewGuid().ToString("N") :
                    index == 0 ? "" : "-" + index.ToString(CultureInfo.InvariantCulture));
                FileStream backup;
                try { backup = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None); }
                catch (IOException) when (File.Exists(path)) { continue; }
                try
                {
                    using (backup) backup.Write(original, 0, original.Length);
                    return path;
                }
                catch
                {
                    try { File.Delete(path); } catch { }
                    throw;
                }
            }
        }

        private static void CommitLog(string temporary, string logPath, byte[] original)
        {
            if (original == null)
            {
                File.Move(temporary, logPath);
                return;
            }
            using var current = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (!SHA256.HashData(original).SequenceEqual(SHA256.HashData(current)))
                throw new IOException("会话已变化，请重新扫描。");
            File.Replace(temporary, logPath, null);
        }

    }
}
