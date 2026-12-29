namespace WpfShell
{
    // UI-thread state. A ticket identifies the selection incarnation, not just its ID.
    internal sealed class HudViewModel
    {
        internal string SessionId { get; private set; }
        private long selection, history, catalog;
        internal bool Closed { get; private set; }
        internal void Select(string id)
        {
            if (id == SessionId) return;
            SessionId = id;
            selection++;
            history++;
        }
        internal long Selection => selection;
        internal bool IsCurrent(long ticket) => !Closed && ticket == selection;
        internal long History => history;
        internal long BeginHistory() => ++history;
        internal bool CanApplyHistory(long ticket) => !Closed && ticket == history;
        internal void CurrentLiveEvent() => history++;
        internal long BeginCatalog() => ++catalog;
        internal bool CanApplyCatalog(long ticket) => !Closed && ticket == catalog;
        internal bool IsCurrentSession(string id) => !Closed && !string.IsNullOrEmpty(id) && id == SessionId;
        internal void Close() { Closed = true; }
        internal static bool CanUseLiveActions(bool connected, bool closed) => connected && !closed;
        internal static bool CanAnswer(object shown, object reviewed, long remaining, long elapsed, bool allow, bool sourceVerified)
            => reviewed != null && object.ReferenceEquals(shown, reviewed) && remaining > 0 && elapsed >= 500 && (!allow || sourceVerified);
    }
}
