using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace WpfShell
{
    internal static class SessionDirectory
    {
        internal static SessionHit[] Recent(string profile, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var home = FullBackupService.DetectDshHome(profile);
            var paths = new SessionStoragePaths(home);
            var workspaces = new SessionEditorService(home).ListWorkspaceIndex(out var archived);
            if (archived == null) return Array.Empty<SessionHit>();

            var catalog = new SessionCatalog(home);
            var candidates = new List<SessionRecentCandidate>();
            foreach (var ws in workspaces)
            {
                token.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(ws.Path)) continue;
                var allowed = ws.IndexedIds.Where(SessionLink.Valid).ToHashSet(StringComparer.Ordinal);
                if (allowed.Count == 0) continue;
                foreach (var row in catalog.ListSessions(SessionEditorService.EncodeWorkspacePath(ws.Path), false, allowed, token))
                {
                    token.ThrowIfCancellationRequested();
                    var link = new SessionLink(ws.Id, ws.Path, row.Id);
                    var title = string.IsNullOrWhiteSpace(ws.Title) ? ws.Path : ws.Title;
                    candidates.Add(new SessionRecentCandidate(new SessionHit(link, null, title, row.Modified), archived.Contains(row.Id)));
                }
            }
            // Resolve titles only after selecting the three newest eligible logs.
            return SessionHit.Recent(workspaces, candidates, token).Select(hit =>
            {
                token.ThrowIfCancellationRequested();
                string log = Path.Combine(paths.WorkspaceDirectory(SessionEditorService.EncodeWorkspacePath(hit.Link.WorkspacePath)),
                    hit.Link.SessionId, SessionStoragePaths.LogFileName);
                string title = SessionRepairService.ReadExplicitTitle(log, token);
                return hit with { Title = SessionHit.DisplayTitle(hit.Link.SessionId, title) };
            }).ToArray();
        }

        // Load once per palette, on demand. Never search transcript contents or orphaned logs.
        internal static SessionHit[] Read(string profile, CancellationToken token)
        {
            var home = FullBackupService.DetectDshHome(profile);
            var workspaces = new SessionEditorService(home).ListWorkspaces();
            var catalog = new SessionCatalog(home);
            var unique = workspaces.SelectMany(w => w.IndexedIds).Where(SessionLink.Valid)
                .GroupBy(id => id, StringComparer.Ordinal).Where(group => group.Count() == 1)
                .Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
            var hits = new List<SessionHit>();
            foreach (var ws in workspaces)
            {
                token.ThrowIfCancellationRequested();
                var allowed = ws.IndexedIds.Where(unique.Contains).ToHashSet(StringComparer.Ordinal);
                if (allowed.Count == 0) continue;
                string title = string.IsNullOrWhiteSpace(ws.Title) ? ws.Path : ws.Title;
                foreach (var row in catalog.ListSessions(SessionEditorService.EncodeWorkspacePath(ws.Path), true, allowed, token))
                {
                    var link = new SessionLink(ws.Id, ws.Path, row.Id);
                    hits.Add(new SessionHit(link, string.IsNullOrWhiteSpace(row.Title) ? row.Id : row.Title, title, row.Modified));
                }
            }
            return hits.ToArray();
        }

        internal static SessionLink Locate(string profile, string id)
        {
            var home = FullBackupService.DetectDshHome(profile);
            var link = SessionLink.Resolve(new SessionEditorService(home).ListWorkspaces(), id);
            if (link == null) return null;
            var root = new SessionStoragePaths(home).WorkspaceDirectory(SessionEditorService.EncodeWorkspacePath(link.WorkspacePath));
            return File.Exists(Path.Combine(root, id, SessionStoragePaths.LogFileName)) ? link : null;
        }
    }
}
