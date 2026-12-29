using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using DshExternalTools;

namespace WpfShell
{
    // State belongs to a controller and profile. New views invalidate old callbacks.
    internal sealed class PageStates<T> where T : class, new()
    {
        private sealed class Entry
        {
            internal string Profile;
            internal T State = new T();
            internal PageLease Lease;
        }

        private readonly ConditionalWeakTable<object, Entry> entries = new();

        internal T Current(object owner) =>
            entries.TryGetValue(owner, out var entry) && entry.Lease?.IsCurrent == true ? entry.State : null;

        internal (T State, PageLease Lease) Begin(object owner, string profile)
        {
            var entry = entries.GetValue(owner, _ => new Entry());
            entry.Lease?.End();
            if (!string.Equals(entry.Profile, profile, StringComparison.OrdinalIgnoreCase))
            {
                entry.State = new T();
                entry.Profile = profile;
            }
            entry.Lease = new PageLease();
            return (entry.State, entry.Lease);
        }
    }

    internal sealed class PageLease
    {
        private readonly CancellationTokenSource source = new();
        internal CancellationToken Token => source.Token;
        internal bool IsCurrent => !source.IsCancellationRequested;
        internal void End() { if (IsCurrent) source.Cancel(); }
    }

    // Tracks read requests within a single dialog.
    internal sealed class PageLoads
    {
        private int version;
        private bool closed;
        internal int Begin() => ++version;
        internal bool IsCurrent(int ticket) => !closed && ticket == version;
        internal void Close() { closed = true; version++; }
    }

    internal sealed class SessionPageState
    {
        public SessionPageState() { }
        internal int Tab;
        internal SessionArchiveFilter ArchiveFilter;
        internal string SourceId, TargetId, WorkspaceSourceId, WorkspaceTargetId;
        internal HashSet<string> Selected = new();
        internal int ActiveSide;
        internal Func<bool> HasDraft;
        internal readonly SessionWriteGate Writes = new();
    }


    internal sealed class PluginPageState
    {
        public PluginPageState() { }
        internal string Query = "";
        internal int Scope;
        internal string Selected;
        internal bool Updating;
        internal readonly Dictionary<string, PluginUpdateState> Updates = new(StringComparer.OrdinalIgnoreCase);
    }
}
