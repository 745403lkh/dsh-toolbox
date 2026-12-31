using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace WpfShell
{
    internal readonly record struct SessionPaneLayout(double Rail, double Height)
    {
        internal static SessionPaneLayout For(bool reading, double width, double availableHeight)
        {
            double rail = reading && width >= 750 ? Math.Clamp(width * .21, 152, 222) : 0;
            double controls = reading ? 324 : 337;
            return new(rail, Math.Clamp(availableHeight - controls, 164, 960));
        }

        internal static (bool FromRight, int Count) Batch(int left, int right) =>
            left > 0 && right == 0 ? (false, left) : right > 0 && left == 0 ? (true, right) : (false, 0);

        internal static bool RestoreSelection(bool reading, int activeSide, int count) =>
            !reading || (activeSide == 0 && count == 1);
    }

    internal enum SessionCommandKind
    {
        CopySelected, MoveSelected, DeleteSelected, CopyWorkspace, MergeWorkspace, DeleteWorkspace
    }

    internal enum SessionPlanError { None, MissingWorkspace, EmptySelection, SameWorkspace, InvalidCommand }

    // A dialog approves one immutable plan, not whatever happens to be selected
    // when its worker eventually runs. The service still checks ownership under
    // its own write lock; this is the UI/application boundary.
    internal sealed class SessionCommandPlan
    {
        private readonly SessionEditWorkspace source, target;
        private readonly string[] selected;
        private int consumed;
        internal SessionCommandKind Kind { get; }
        internal string SourceId => source.Id;
        internal string TargetId => target?.Id;
        internal SessionEditWorkspace SourceSnapshot => Snapshot(source);
        internal string SourceName => string.IsNullOrEmpty(source.Title) ? source.Path : source.Title;
        internal string TargetName => target == null ? "" : string.IsNullOrEmpty(target.Title) ? target.Path : target.Title;
        internal int Count => selected?.Length ?? source.SessionCount;
        internal IReadOnlyList<string> SelectedIds => selected == null ? Array.Empty<string>() : Array.AsReadOnly(selected);
        internal bool Copy => Kind is SessionCommandKind.CopySelected or SessionCommandKind.CopyWorkspace;
        internal bool WholeWorkspace => selected == null;

        private SessionCommandPlan(SessionCommandKind kind, SessionEditWorkspace from, SessionEditWorkspace to, string[] ids)
        {
            Kind = kind;
            source = Snapshot(from);
            target = to == null ? null : Snapshot(to);
            selected = ids;
        }

        internal static SessionEditWorkspace Snapshot(SessionEditWorkspace original) => new()
        {
            Id = original.Id, Path = original.Path, Title = original.Title,
            SessionCount = original.SessionCount, Directories = original.Directories?.ToArray(), IndexedIds = (string[])(original.IndexedIds ?? Array.Empty<string>()).Clone()
        };

        internal static SessionPlanError TryCreate(SessionCommandKind kind, SessionEditWorkspace from,
            SessionEditWorkspace to, IEnumerable<string> sessionIds, out SessionCommandPlan plan)
        {
            plan = null;
            if (!Enum.IsDefined(kind)) return SessionPlanError.InvalidCommand;
            bool delete = kind is SessionCommandKind.DeleteSelected or SessionCommandKind.DeleteWorkspace;
            bool whole = kind is SessionCommandKind.CopyWorkspace or SessionCommandKind.MergeWorkspace or SessionCommandKind.DeleteWorkspace;
            if (from == null || string.IsNullOrEmpty(from.Id) || !delete && (to == null || string.IsNullOrEmpty(to.Id)))
                return SessionPlanError.MissingWorkspace;
            if (!delete && string.Equals(from.Id, to.Id, StringComparison.OrdinalIgnoreCase))
                return SessionPlanError.SameWorkspace;
            string[] ids = whole ? null : (sessionIds ?? Array.Empty<string>())
                .Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToArray();
            if (!whole && ids.Length == 0) return SessionPlanError.EmptySelection;
            plan = new SessionCommandPlan(kind, from, delete ? null : to, ids);
            return SessionPlanError.None;
        }

        internal SessionEditResult Execute(Func<SessionEditWorkspace, SessionEditWorkspace,
            IEnumerable<string>, bool, Action<int, int>, Func<int, string[], bool>, SessionEditResult> execute,
            Action<int, int> progress = null, Func<int, string[], bool> confirmSkip = null)
        {
            if (Interlocked.Exchange(ref consumed, 1) != 0)
                throw new InvalidOperationException("已确认的会话操作不能重复执行，请重新确认。");
            return execute(Snapshot(source), target == null ? null : Snapshot(target),
                selected == null ? null : (string[])selected.Clone(), Copy, progress,
                Kind == SessionCommandKind.CopyWorkspace ? confirmSkip : null);
        }
    }

    internal enum WorkspaceChangeKind { Rename, Duplicate, Relink, Migrate }

    internal sealed class WorkspaceChangePlan
    {
        private readonly SessionEditWorkspace source;
        private int consumed;
        internal WorkspaceChangeKind Kind { get; }
        internal string SourcePath => source.Path;
        internal string SourceTitle => source.Title;
        internal int SourceCount => source.SessionCount;
        internal string Destination { get; }
        internal string NewTitle { get; }
        internal SessionEditWorkspace SourceSnapshot => SessionCommandPlan.Snapshot(source);

        internal static bool InsideInstallation(string target, string executable)
        {
            if (!Path.IsPathFullyQualified(executable ?? "") || !Path.IsPathFullyQualified(target ?? "")) return false;
            var root = Path.GetDirectoryName(executable);
            if (string.IsNullOrEmpty(root)) return false;
            var relative = Path.GetRelativePath(root, target);
            return !Path.IsPathRooted(relative) && relative != ".." &&
                !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
        }

        internal WorkspaceChangePlan(WorkspaceChangeKind kind, SessionEditWorkspace workspace,
            string destination = null, string title = null)
        {
            if (!Enum.IsDefined(kind)) throw new ArgumentException("Invalid workspace operation.");
            if (workspace == null || string.IsNullOrWhiteSpace(workspace.Id))
                throw new ArgumentException("Missing workspace.");
            if ((kind == WorkspaceChangeKind.Rename || kind == WorkspaceChangeKind.Duplicate) && string.IsNullOrWhiteSpace(title))
                throw new ArgumentException("Missing workspace title.");
            if (kind != WorkspaceChangeKind.Rename && string.IsNullOrWhiteSpace(destination))
                throw new ArgumentException("Missing workspace destination.");
            source = SessionCommandPlan.Snapshot(workspace);
            Kind = kind;
            Destination = destination;
            NewTitle = title?.Trim();
        }

        internal T Execute<T>(WorkspaceChangeKind expected, Func<SessionEditWorkspace, string, string, T> execute)
        {
            if (expected != Kind) throw new InvalidOperationException("Workspace operation differs from the confirmation.");
            if (Interlocked.Exchange(ref consumed, 1) != 0)
                throw new InvalidOperationException("已确认的工作区操作不能重复执行，请重新确认。");
            return execute(SessionCommandPlan.Snapshot(source), Destination, NewTitle);
        }
    }

    // Shared per session-editor/profile state. A confirmed write may finish off
    // screen. A refreshed page cannot start a second write or publish the old
    // page's progress. This gate is separate from PageLease read cancellation.
    internal sealed class SessionWriteGate
    {
        private Request current;

        internal bool IsBusy => Volatile.Read(ref current) != null;

        internal Request Begin(PageLease view)
        {
            if (view == null || !view.IsCurrent) return null;
            var request = new Request(this, view);
            if (Interlocked.CompareExchange(ref current, request, null) != null) return null;
            if (view.IsCurrent) return request;
            request.Dispose();
            return null;
        }

        internal sealed class Request : IDisposable
        {
            private readonly SessionWriteGate gate;
            private readonly PageLease view;
            private int ended;
            internal Request(SessionWriteGate gate, PageLease view) { this.gate = gate; this.view = view; }

            internal bool CanPublish => Volatile.Read(ref ended) == 0 && view.IsCurrent &&
                ReferenceEquals(Volatile.Read(ref gate.current), this);

            public void Dispose()
            {
                if (Interlocked.Exchange(ref ended, 1) == 0)
                    Interlocked.CompareExchange(ref gate.current, null, this);
            }
        }
    }
}
