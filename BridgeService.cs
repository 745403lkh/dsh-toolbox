using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;

namespace WpfShell
{
    /// <summary>
    /// App-wide bridge connection: polls the bridge plugin whenever the toolbox process runs
    /// (main window open or hidden in the tray, HUD open or closed).
    /// Also owns the notification dispatch (completion / approval toasts).
    /// </summary>
    public static class BridgeService
    {
        private static BridgeClient client;
        private static bool started;
        private static readonly System.Collections.Generic.Dictionary<string, BridgeEvent> pending = new();
        private static bool reviewing;
        internal static event Action ApprovalsChanged;
        internal static BridgeEvent NextApproval()
        {
            BridgeEvent next = null;
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            foreach (var item in pending.Values)
                if (item.ApprovalReady && item.ExpiresAt > now && (next == null || item.ExpiresAt < next.ExpiresAt)) next = item;
            return next;
        }

        private static void RemoveApproval(string id)
        {
            if (!pending.Remove(id)) return;
            NativeNotifications.DismissApproval(id);
            ApprovalsChanged?.Invoke();
        }

        public static BridgeClient Client
        {
            get { if (client == null) client = new BridgeClient(); return client; }
        }

        public static void EnsureStarted()
        {
            if (started) return;
            started = true;
            try
            {
                client = Client;
                client.EventReceived += OnEventThread;
                client.ConnectionChanged += OnConnectionChanged;
                HudPrefs.Saved += OnPrefsSaved;
                NativeNotifications.ApprovalChoice += OnApprovalChoice;
                client.Start();
            }
            catch (Exception error) { NativeNotifications.Log("app: EnsureStarted error " + error.Message); }
        }

        private static void OnConnectionChanged()
        {
            try
            {
                if (Client.Connected) { var sync = Client.SetNotificationsAsync(HudPrefs.Load().Notify); }
                else RunOnUi(ClearApprovals);
            }
            catch { }
        }

        private static void OnPrefsSaved()
        {
            try
            {
                bool enabled = HudPrefs.Load().Notify;
                if (!enabled) RunOnUi(ClearApprovals);
                var sync = Client.SetNotificationsAsync(enabled);
            }
            catch { }
        }

        private static void ClearApprovals()
        {
            foreach (string id in pending.Keys) NativeNotifications.DismissApproval(id);
            pending.Clear();
            ApprovalsChanged?.Invoke();
        }

        private static void OnEventThread(BridgeEvent ev)
        {
            try
            {
                Application app = Application.Current;
                if (app == null) { HandleEvent(ev); return; }
                app.Dispatcher.BeginInvoke(new Action(delegate { HandleEvent(ev); }));
            }
            catch { }
        }

        private static void HandleEvent(BridgeEvent ev)
        {
            try
            {
                if (ev.Type == "toolbox-open-session")
                {
                    if (Application.Current?.MainWindow is MainWindow window && client?.Connected == true &&
                        DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - ev.T is >= 0 and <= 8000)
                        window.OpenLinkedSession(ev.SessionId);
                    return;
                }
                if (ev.Type != "turn-end" && ev.Type != "approval" && ev.Type != "approval-ended") return;
                var prefs = HudPrefs.Load();
                if (ev.Type == "turn-end")
                {
                    string reason = string.IsNullOrEmpty(ev.Reason) ? "completed" : ev.Reason;
                    // Any conversation in DSH: every completed turn notifies, not only the one streaming into the HUD.
                    if (reason == "completed" && prefs.NotifyCompletion(ev.SessionId, DateTimeOffset.Now))
                    {
                        string sessionId = ev.SessionId;
                        Task.Run(delegate
                        {
                            string name = ResolveSessionName(sessionId);
                            RunOnUi(delegate
                            {
                                NativeNotifications.Show(string.IsNullOrEmpty(name) ? "任务完成" : "任务完成 · " + name,
                                    "DSH 已处理完这一轮，点击回到 DSH。");
                            });
                        });
                    }
                }
                else if (ev.Type == "approval")
                {
                    if (!prefs.Notify) return;
                    if (string.IsNullOrWhiteSpace(ev.SessionId) || string.IsNullOrWhiteSpace(ev.Command) || string.IsNullOrWhiteSpace(ev.ToolName) ||
                        string.IsNullOrEmpty(ev.ApprovalId) || ev.ExpiresAt <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) return;
                    if (!pending.TryAdd(ev.ApprovalId, ev)) return;
                    ExpireApproval(ev);
                    string sessionId = ev.SessionId;
                    BridgeEvent captured = ev;
                    NativeNotifications.Log("app: approval toast " + ev.ApprovalId + " tool=" + ev.ToolName + " session=" + (sessionId ?? ""));
                    Task.Run(delegate
                    {
                        string name = ResolveSessionName(sessionId);
                        RunOnUi(delegate
                        {
                            if (!pending.TryGetValue(captured.ApprovalId, out var current) || current != captured ||
                                captured.ExpiresAt <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) return;
                            captured.ApprovalSource = name;
                            captured.ApprovalReady = true;
                            ApprovalsChanged?.Invoke();
                            NativeNotifications.ShowApproval(captured.ApprovalId, captured.ToolName, captured.Reason, captured.ExpiresAt, name);
                        });
                    });
                }
                else if (ev.Type == "approval-ended")
                {
                    RemoveApproval(ev.ApprovalId);
                }
            }
            catch (Exception error) { NativeNotifications.Log("app: HandleEvent error " + error.Message); }
        }

        private static async void ExpireApproval(BridgeEvent request)
        {
            long remaining;
            while ((remaining = request.ExpiresAt - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) > 0)
                await Task.Delay((int)Math.Min(remaining, 60000));
            if (pending.TryGetValue(request.ApprovalId, out var current) && current == request)
                RemoveApproval(request.ApprovalId);
        }

        private static void RunOnUi(Action action)
        {
            try
            {
                Application app = Application.Current;
                if (app != null && !app.Dispatcher.CheckAccess()) app.Dispatcher.BeginInvoke(action);
                else action();
            }
            catch { }
        }

        /// <summary>
        /// Resolves the conversation title from the session log (same naming rules as the HUD session list):
        /// sessions root, any workspace folder, session folder named by the id, session.v4.jsonl.zstd.
        /// </summary>
        private static string ResolveSessionName(string sessionId)
        {
            if (string.IsNullOrEmpty(sessionId) || sessionId == "." || sessionId == ".." ||
                sessionId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
            try
            {
                string root = Path.Combine(DshExternalTools.DshEnvironment.HomeDir, "sessions");
                if (!Directory.Exists(root)) return null;
                string bare = sessionId.StartsWith("session-", StringComparison.Ordinal) ? sessionId.Substring(8) : sessionId;
                string[] names = new string[] { sessionId, "session-" + bare, bare };
                foreach (string workspace in Directory.GetDirectories(root))
                {
                    foreach (string name in names)
                    {
                        string log = Path.Combine(workspace, name, SessionStoragePaths.LogFileName);
                        if (!File.Exists(log)) continue;
                        string title = SessionRepairService.ReadTitle(log);
                        return Path.GetFileName(workspace) + " / " + (string.IsNullOrWhiteSpace(title) ? sessionId : title.Trim());
                    }
                }
            }
            catch { }
            return null;
        }

        private static bool Confirm(BridgeEvent request, string source)
        {
            var dialog = new Window { Title = "确认一次授权", Width = 600, Height = 390,
                WindowStartupLocation = WindowStartupLocation.CenterScreen };
            var body = new System.Windows.Controls.DockPanel { Margin = new Thickness(16) };
            var allow = new System.Windows.Controls.Button { Content = "仅允许本次操作", Height = 36 };
            allow.Click += delegate { dialog.DialogResult = true; };
            System.Windows.Controls.DockPanel.SetDock(allow, System.Windows.Controls.Dock.Bottom);
            body.Children.Add(allow);
            body.Children.Add(new System.Windows.Controls.TextBox {
                IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto,
                Text = "工作区 / 会话：" + source + "\n会话 ID：" + request.SessionId + "\n工具：" +
                    request.ToolName + "\n完整操作：\n" + request.Command + "\n\n说明：" + request.Reason
            });
            Theme.StyleDialog(dialog);
            dialog.Content = body;
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            timer.Tick += delegate {
                if (!pending.ContainsKey(request.ApprovalId) || !Client.Connected ||
                    request.ExpiresAt <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) dialog.Close();
            };
            timer.Start();
            try { return dialog.ShowDialog() == true; }
            finally { timer.Stop(); }
        }

        private static void OnApprovalChoice(string id, string outcome)
        {
            NativeNotifications.Log("app: ApprovalChoice " + id + " outcome=" + outcome);
            if (string.IsNullOrEmpty(id)) return;
            if (!Application.Current.Dispatcher.CheckAccess())
            {
                RunOnUi(() => OnApprovalChoice(id, outcome));
                return;
            }
            if (!pending.TryGetValue(id, out var request) || !Client.Connected ||
                request.ExpiresAt <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) return;
            if (outcome == "allowed-once")
            {
                if (reviewing) return;
                string source = ResolveSessionName(request.SessionId);
                if (source == null) { HudLauncher.FocusDsh(); return; }
                reviewing = true;
                try
                {
                    if (!Confirm(request, source)) return;
                }
                finally { reviewing = false; }
            }
            SubmitApproval(request, outcome);
        }

        internal static void AnswerFromHud(BridgeEvent request, bool allow)
        {
            if (request == null || (allow && request.ApprovalSource == null)) return;
            SubmitApproval(request, allow ? "allowed-once" : "rejected");
        }

        private static async void SubmitApproval(BridgeEvent request, string outcome)
        {
            string id = request.ApprovalId;
            if (!pending.TryGetValue(id, out var current) || current != request || !Client.Connected ||
                request.ExpiresAt <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) return;
            RemoveApproval(id);
            try
            {
                string error = await Client.RespondApprovalAsync(id, outcome);
                NativeNotifications.Log("app: approval response -> " + (error ?? "ok"));
                if (error != null) NativeNotifications.Show("授权未送达", "请回到 DSH 检查操作状态。");
            }
            catch (Exception error) { NativeNotifications.Log("app: approval response error " + error.Message); }
        }
    }
}
