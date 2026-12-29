using System;
using System.Collections.Generic;
using System.Threading;
using DshExternalTools;

namespace WpfShell
{
    // A lane owns only reads. Starting another read cancels its predecessor.
    internal sealed class PageReadRequests
    {
        private readonly PageLease lease;
        private Request current;

        internal PageReadRequests(PageLease lease) { this.lease = lease; }

        internal Request Begin()
        {
            current?.Cancel();
            current = new Request(this, lease);
            return current;
        }

        private void Release(Request request)
        {
            if (ReferenceEquals(current, request)) current = null;
        }

        internal sealed class Request : IDisposable
        {
            private readonly PageReadRequests owner;
            private readonly PageLease lease;
            private readonly CancellationTokenSource source;
            private bool disposed;
            internal CancellationToken Token { get; }
            internal bool IsCurrent => !disposed && lease.IsCurrent &&
                !Token.IsCancellationRequested && ReferenceEquals(owner.current, this);

            internal Request(PageReadRequests owner, PageLease lease)
            {
                this.owner = owner;
                this.lease = lease;
                source = CancellationTokenSource.CreateLinkedTokenSource(lease.Token);
                Token = source.Token;
            }

            internal void Cancel() { if (!disposed) source.Cancel(); }
            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                owner.Release(this);
                source.Dispose();
            }
        }
    }

    internal sealed class DiagnosticPageModel
    {
        internal readonly PageReadRequests Reads;
        internal List<DiagItem> Items { get; private set; } = new();
        internal string Report { get; private set; } = "";
        internal DiagnosticPageModel(PageLease lease) { Reads = new(lease); }
        internal bool Publish(PageReadRequests.Request request, List<DiagItem> items, string report)
        {
            if (!request.IsCurrent) return false;
            Items = items;
            Report = report;
            return true;
        }
    }

    internal sealed class LogPageModel
    {
        internal readonly PageReadRequests Tails;
        internal readonly PageReadRequests Analyses;
        internal string[] Tail { get; private set; } = Array.Empty<string>();
        internal List<LogFinding> Findings { get; private set; } = new();
        internal LogPageModel(PageLease lease) { Tails = new(lease); Analyses = new(lease); }
        internal void ClearTail() { Tail = Array.Empty<string>(); }
        internal bool PublishTail(PageReadRequests.Request request, string[] tail)
        {
            if (!request.IsCurrent) return false;
            Tail = tail;
            return true;
        }
        internal bool PublishFindings(PageReadRequests.Request request, List<LogFinding> findings)
        {
            if (!request.IsCurrent) return false;
            Findings = findings;
            return true;
        }
    }

    internal sealed class BackupPageModel
    {
        internal readonly PageReadRequests Estimates;
        internal readonly PageReadRequests Previews;
        internal BackupPageModel(PageLease lease) { Estimates = new(lease); Previews = new(lease); }
    }
    /// <summary>Two independently cancellable session reads for one editor view.</summary>
    internal sealed class SessionEditorPageModel
    {
        internal PageReadRequests Left { get; }
        internal PageReadRequests Right { get; }

        internal SessionEditorPageModel(PageLease lease) { Left = new(lease); Right = new(lease); }

        internal static bool Matches(SessionConversationInfo item, SessionArchiveFilter archive,
            DateTime? since, DateTime? until, string search) =>
            item != null && item.MatchesArchiveFilter(archive) &&
            (!since.HasValue || item.Modified.Date >= since.Value.Date) &&
            (!until.HasValue || item.Modified.Date <= until.Value.Date) &&
            ((item.Title ?? "") + " " + item.Id).Contains((search ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
    }

}
