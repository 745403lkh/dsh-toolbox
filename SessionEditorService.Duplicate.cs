using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using DshExternalTools;

namespace WpfShell
{
    public partial class SessionEditorService
    {
        /// <summary>
        /// Full workspace copy: copies the workspace directory to newDir, creates a new
        /// environment + workspace record pointing there, and copies every session with a
        /// new id (cwd = newDir). The original workspace / directory is untouched.
        /// </summary>
        public SessionEditResult DuplicateWorkspace(string sourceWorkspaceId, string newTitle, string newDir, Action<int, int> progress,
            Func<int, string[], bool> confirmSkip = null) =>
            DuplicateWorkspaceCore(sourceWorkspaceId, newTitle, newDir, progress, confirmSkip, null);

        internal SessionEditResult DuplicateConfirmedWorkspace(SessionEditWorkspace source, string newTitle, string newDir,
            Action<int, int> progress, Func<int, string[], bool> confirmSkip = null) =>
            DuplicateWorkspaceCore(source.Id, newTitle, newDir, progress, confirmSkip, source);

        private SessionEditResult DuplicateWorkspaceCore(string sourceWorkspaceId, string newTitle, string newDir,
            Action<int, int> progress, Func<int, string[], bool> confirmSkip, SessionEditWorkspace confirmed)
        {
            using var lease = LockWorkspace();
            JsonObject root = LoadIndex();
            JsonObject workspaces = GetWorkspacesTable(root);
            JsonObject sourceWs = RequireWorkspace(workspaces, sourceWorkspaceId);
            string sourcePath = WorkspacePath(root, sourceWs);
            if (confirmed != null && (sourcePath != confirmed.Path || ReadString(sourceWs, "title") != confirmed.Title ||
                !ReadStringList(sourceWs["sessionIds"]).SequenceEqual(confirmed.IndexedIds)))
                throw new InvalidOperationException("已确认的工作区已变化，请刷新后重新确认。");
            if (string.IsNullOrEmpty(sourcePath) || !Directory.Exists(sourcePath))
                throw new InvalidOperationException("找不到工作区目录：" + sourcePath);

            if (WorkspaceFormat.Directories(root, sourceWs).Count() != 1)
                throw new InvalidOperationException("多目录环境暂不支持整体复制，避免遗漏关联目录。");
            RejectLinkedDirectory(sourcePath);
            string fullNew = Path.GetFullPath(newDir.Trim());
            string fullSource = Path.GetFullPath(sourcePath).TrimEnd('\\', '/');
            string cmpNew = fullNew.TrimEnd('\\', '/');
            if (string.Equals(cmpNew, fullSource, StringComparison.OrdinalIgnoreCase) ||
                cmpNew.StartsWith(fullSource + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                fullSource.StartsWith(cmpNew + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("新目录不能和原目录相同，也不能互相包含。");
            fullNew = cmpNew;
            string finalSessions = Path.Combine(sessionsRoot, EncodeWorkspacePath(fullNew));
            if (Path.Exists(fullNew) || Path.Exists(finalSessions))
                throw new InvalidOperationException("目标目录或会话存储已存在，请指定新目录：" + fullNew);

            string title = string.IsNullOrWhiteSpace(newTitle)
                ? (ReadString(sourceWs, "title") + " 副本")
                : newTitle.Trim();
            List<string> sourceIds = ReadStringList(sourceWs["sessionIds"]);
            string sourceFold = Path.Combine(sessionsRoot, EncodeWorkspacePath(sourcePath));
            sourceIds = CheckCopySources(sourceFold, sourceIds, true, confirmSkip);

            string backup = BackupIndex("copy-workspace", root);
            CheckIndexUnchanged(root);
            var journal = BeginSessionJournal(root, backup, "duplicate", fullSource, fullNew, sourceWorkspaceId);
            int copied = 0;
            string newWsId = Guid.NewGuid().ToString();
            string newEnvId = Guid.NewGuid().ToString();
            string now = Now();
            try
            {
                var projectPublication = BeginPublish(journal, fullNew, "project-publish");
                string stage = projectPublication.Source;
                RejectLinkedDirectory(Path.GetDirectoryName(stage), allowMissing: true);
                var sessionPublication = sourceIds.Count == 0 ? null : BeginPublish(journal, finalSessions, "session-store");
                string sessionStage = sessionPublication?.Source;
                if (sessionPublication != null)
                {
                    RejectLinkedDirectory(Path.GetDirectoryName(sessionStage), allowMissing: true);
                    Directory.CreateDirectory(sessionStage);
                    RejectLinkedDirectory(sessionStage);
                }
                var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
                int totalFiles = 0;
                foreach (string file in Directory.EnumerateFiles(sourcePath, "*", options)) totalFiles++;
                CopyTree(sourcePath, stage, totalFiles, progress);
                SealPublication(journal, projectPublication);
                JsonObject root2 = root;
                JsonObject w2 = GetWorkspacesTable(root2);
                JsonObject tables2 = root2["tables"] as JsonObject;
                JsonObject envs = tables2 == null ? null : tables2["environments"] as JsonObject;
                if (envs == null) throw new InvalidDataException("workspace.json 里没有 tables.environments。");
                envs[newEnvId] = new JsonObject
                {
                    ["resources"] = new JsonArray(new JsonObject { ["kind"] = "dir", ["path"] = fullNew }),
                    ["createdAt"] = now,
                    ["updatedAt"] = now
                };
                w2[newWsId] = new JsonObject
                {
                    ["title"] = title,
                    ["defaultEnvironmentId"] = newEnvId,
                    ["sessionIds"] = new JsonArray(),
                    ["createdAt"] = now,
                    ["updatedAt"] = now
                };
                JsonObject global = root2["global"] as JsonObject;
                if (global != null)
                {
                    List<string> wids = ReadStringList(global["workspaceIds"]);
                    wids.Add(newWsId);
                    global["workspaceIds"] = ToStringArray(wids);
                }
                foreach (string id in sourceIds)
                {
                    if (string.IsNullOrWhiteSpace(id) || id.EndsWith('.') || id.Trim() != id || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                        throw new InvalidDataException("无效会话 ID。");
                    string newId = "session-" + Guid.NewGuid().ToString();
                    string source = Path.Combine(sourceFold, id);
                    string output = Path.Combine(sessionStage, newId);
                    RejectLinkedDirectory(source);
                    InventoryProject(source, default);
                    CopyTree(source, output, 0, null);
                    string log = Path.Combine(output, SessionStoragePaths.LogFileName);
                    File.Delete(log);
                    WriteEditedLog(Path.Combine(source, Path.GetFileName(log)), log, id, newId, fullNew);
                    w2[newWsId]["sessionIds"].AsArray().Add(newId);
                    copied++;
                    if (progress != null) progress(copied, sourceIds.Count);
                }
                using var guard = new FileStream(workspaceJsonPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                CheckIndexUnchanged(root);
                if (ManifestStore.DshProcessCount() != 0) throw new InvalidOperationException("请先退出 DSH。");
                if (sessionPublication != null) SealPublication(journal, sessionPublication);
                PublishJournaled(journal, projectPublication);
                if (sessionPublication != null) PublishJournaled(journal, sessionPublication);
                PrepareCommit(journal, root2);
                SaveIndex(root2);
                SessionJournalCheckpoint?.Invoke("index-committed");
            }
            catch (Exception failure)
            {
                try { if (ResolveJournal(journal, ordinaryFailure: true))
                    return new SessionEditResult { Count = copied, NewWorkspaceId = newWsId, BackupDir = backup }; }
                catch (Exception recovery) { throw new AggregateException("项目复制未完成，请检查恢复记录：" + JournalPath, failure, recovery); }
                throw;
            }
            if (!ResolveJournal(journal)) throw new IOException("项目复制未提交，已恢复。");
            return new SessionEditResult { Count = copied, NewWorkspaceId = newWsId, BackupDir = backup };
        }

        private static void CopyTree(string source, string target, int totalFiles, Action<int, int> progress, CancellationToken token = default)
        {
            Directory.CreateDirectory(target);
            Stack<string> pending = new Stack<string>();
            pending.Push(source);
            int done = 0;
            while (pending.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                string dir = pending.Pop();
                string rel = Path.GetRelativePath(source, dir);
                string outDir = rel == "." ? target : Path.Combine(target, rel);
                Directory.CreateDirectory(outDir);
                foreach (string file in Directory.GetFiles(dir))
                {
                    token.ThrowIfCancellationRequested();
                    if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) continue;
                    File.Copy(file, Path.Combine(outDir, Path.GetFileName(file)), false);
                    done++;
                    if (progress != null && (done % 20 == 0 || done == totalFiles))
                        progress(done, Math.Max(totalFiles, 1));
                }
                foreach (string sub in Directory.GetDirectories(dir))
                {
                    // Do not follow junctions / symlinks (node_modules often has them).
                    if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0) continue;
                    pending.Push(sub);
                }
            }
            if (progress != null) progress(Math.Max(totalFiles, 1), Math.Max(totalFiles, 1));
        }

    }
}
