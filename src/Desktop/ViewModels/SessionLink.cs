using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace WpfShell
{
    // A menu request carries only a session ID. Paths always come from the local index.
    internal sealed record SessionLink(string WorkspaceId, string WorkspacePath, string SessionId)
    {
        internal static bool Valid(string id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 512 &&
            id != "." && id != ".." && id == id.Trim() && !id.Any(c => char.IsControl(c) || c is '/' or '\\' or ':');

        internal static SessionLink Resolve(IEnumerable<SessionEditWorkspace> workspaces, string id)
        {
            if (!Valid(id)) return null;
            SessionLink match = null;
            foreach (var ws in workspaces)
                foreach (var indexed in ws.IndexedIds)
                    if (indexed == id)
                    {
                        if (match != null || string.IsNullOrWhiteSpace(ws.Path)) return null;
                        match = new SessionLink(ws.Id, ws.Path, id);
                    }
            return match;
        }

        internal bool Matches(IEnumerable<SessionEditWorkspace> workspaces) => Resolve(workspaces, SessionId) == this;
    }

    internal sealed record SessionRecentCandidate(SessionHit Hit, bool? Archived);

    internal sealed record SessionHit(SessionLink Link, string Title, string Workspace, DateTime Modified)
    {
        internal static string DisplayTitle(string id, string title) => string.IsNullOrWhiteSpace(title) ? id : title;

        internal static SessionHit[] Recent(IEnumerable<SessionEditWorkspace> workspaces,
            IEnumerable<SessionRecentCandidate> candidates, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var owners = new Dictionary<string, SessionLink>(StringComparer.Ordinal);
            foreach (var ws in workspaces)
            {
                token.ThrowIfCancellationRequested();
                foreach (string id in ws.IndexedIds)
                {
                    token.ThrowIfCancellationRequested();
                    if (!SessionLink.Valid(id)) continue;
                    if (owners.ContainsKey(id)) owners[id] = null;
                    else owners[id] = string.IsNullOrWhiteSpace(ws.Path) ? null : new SessionLink(ws.Id, ws.Path, id);
                }
            }
            var hits = new List<SessionHit>();
            foreach (var candidate in candidates)
            {
                token.ThrowIfCancellationRequested();
                var link = candidate.Hit.Link;
                if (candidate.Archived == false && owners.TryGetValue(link.SessionId, out var owner) && owner == link)
                    hits.Add(candidate.Hit);
            }
            return hits.OrderByDescending(hit => hit.Modified).ThenBy(hit => hit.Link.SessionId, StringComparer.Ordinal)
                .Take(3).ToArray();
        }

        internal static SessionHit[] Search(IEnumerable<SessionHit> source, string query)
        {
            var terms = query.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return source.Where(item => terms.All(word =>
                item.Link.SessionId.Contains(word, StringComparison.OrdinalIgnoreCase) ||
                item.Title.Contains(word, StringComparison.OrdinalIgnoreCase) ||
                item.Workspace.Contains(word, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(item => item.Link.SessionId == query.Trim())
                .ThenByDescending(item => item.Modified).Take(60).ToArray();
        }
    }
}
