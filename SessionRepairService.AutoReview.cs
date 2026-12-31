using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;

namespace WpfShell
{
    public static partial class SessionRepairService
    {
        // A single blank text block is enough for DSH to derive a message from an empty
        // system/message node. DSH's auto-review then skips it instead of throwing on null.
        private const string AutoReviewPlaceholder = " ";

        public sealed class AutoReviewIssue
        {
            public string LogPath;
            public string SessionId;
            public int EmptySystemMessages;
            public List<int> Seqs = new List<int>();
            public DateTime Modified;

            public string Display
            {
                get
                {
                    string seqs = string.Join(", ", Seqs.Select(x => x.ToString()).Take(8));
                    if (Seqs.Count > 8) seqs += "…";
                    return SessionId + "  ·  " + EmptySystemMessages + " 条空 system/message  (seq " + seqs + ")";
                }
            }

            public override string ToString() { return Display; }
        }

        private static bool IsEmptySystemMessage(JsonObject evt)
        {
            if (GetType(evt) != "system/message") return false;
            return evt["data"] is JsonObject data && data["message"] is JsonObject message &&
                message["content"] is JsonArray content && content.Count == 0;
        }

        /// <summary>Finds session logs that hold an empty system/message node (the input that breaks DSH auto-review).</summary>
        public static List<AutoReviewIssue> ScanAutoReviewIssues(string dshHome, CancellationToken cancel = default)
        {
            List<AutoReviewIssue> issues = new List<AutoReviewIssue>();
            string root = Path.Combine(dshHome, "sessions");
            if (!Directory.Exists(root)) return issues;
            foreach (string log in Directory.EnumerateFiles(root, SessionStoragePaths.LogFileName, SearchOption.AllDirectories))
            {
                cancel.ThrowIfCancellationRequested();
                try
                {
                    List<JsonObject> events = ReadEventsForEdit(log);
                    List<int> seqs = new List<int>();
                    foreach (JsonObject evt in events)
                        if (IsEmptySystemMessage(evt)) seqs.Add(ReadInt(evt, "seq"));
                    if (seqs.Count == 0) continue;
                    issues.Add(new AutoReviewIssue
                    {
                        LogPath = log,
                        SessionId = Path.GetFileName(Path.GetDirectoryName(log)),
                        EmptySystemMessages = seqs.Count,
                        Seqs = seqs,
                        Modified = File.GetLastWriteTime(log)
                    });
                }
                catch (OperationCanceledException) { throw; }
                catch { }
            }
            return issues.OrderByDescending(x => x.Modified).ToList();
        }

        /// <summary>
        /// Rewrites an empty system/message with a blank text block so deriveEventMessage returns a
        /// message. Writes one checksummed frame per event, verifies the rewrite and keeps a
        /// .bak-时间 copy of the original log before replacing it. No other event content changes.
        /// </summary>
        public static SessionRepairResult RepairAutoReview(string logPath, bool createBackup = true)
        {
            SessionRepairResult result = new SessionRepairResult { Success = false };
            string temporary = null;
            bool ownsTemporary = false;
            try
            {
                using var guard = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                byte[] original = ReadSnapshot(guard);
                SessionLogData log = Load(original);
                int repaired = 0;
                foreach (JsonObject evt in log.Events)
                {
                    if (!IsEmptySystemMessage(evt)) continue;
                    JsonObject message = (JsonObject)evt["data"]["message"];
                    message["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = AutoReviewPlaceholder });
                    repaired++;
                }
                if (repaired == 0)
                {
                    result.Success = true;
                    result.Events = log.Events.Count;
                    return result;
                }

                temporary = Path.Combine(Path.GetDirectoryName(logPath) ?? ".", ".autoreview-repair-" + Guid.NewGuid().ToString("N") + ".tmp");
                using (var staged = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    ownsTemporary = true;
                    WriteFrames(staged, log.Events);
                }

                SessionLogData check = Load(temporary);
                if (!check.Checksummed) throw new InvalidDataException("修复后的日志帧缺少 zstd 校验和。");
                if (check.Events.Count != log.Events.Count) throw new InvalidDataException("修复后的事件数量发生了变化。");
                if (check.Events.Any(IsEmptySystemMessage)) throw new InvalidDataException("修复后仍有空系统消息。");

                if (createBackup) result.BackupPath = SaveSnapshotBackup(logPath, original, true);
                CommitLog(temporary, logPath, original);
                temporary = null;
                result.Success = true;
                result.Repaired = repaired;
                result.Events = log.Events.Count;
            }
            catch (Exception error) { result.Error = error.Message; }
            finally
            {
                if (ownsTemporary && temporary != null && File.Exists(temporary))
                {
                    try { File.Delete(temporary); } catch { }
                }
            }
            return result;
        }
    }
}
