using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using DshExternalTools;

namespace WpfShell
{
    // Input history stays in memory, scoped to the recipient.
    public sealed class ReplyHistory
    {
        private readonly Dictionary<string, List<string>> lines = new();
        private string selected, draft, last;
        private int index;

        public void Record(string id, string text)
        {
            if (!lines.TryGetValue(id, out var history)) lines[id] = history = new();
            if (history.LastOrDefault() != text) history.Add(text);
            if (history.Count > 20) history.RemoveAt(0);
            selected = null;
        }

        public string Browse(string id, string text, bool older)
        {
            if (!lines.TryGetValue(id, out var history)) return text;
            if (selected != id || text != last)
            {
                selected = id;
                draft = text;
                index = history.Count;
            }
            index = Math.Clamp(index + (older ? -1 : 1), 0, history.Count);
            return last = index == history.Count ? draft : history[index];
        }
    }

    public partial class HudWindow
    {
        private readonly List<(string Id, string State)> activity = new();
        private readonly ListBox activityList = new ListBox { Visibility = Visibility.Collapsed, FontSize = 12 };
        private string[] displayedActivityIds = Array.Empty<string>();
        private string[] displayedActivityText = Array.Empty<string>();
        private Button moreButton;
        private StackPanel timelineContainer;
        private bool compact, monitor;
        private double expandedHeight;
        private static string HudLabel(string zh, string en) => L.IsEnglish ? en : zh;

        private void AttachMonitor(Grid grid, StackPanel timeline)
        {
            timelineContainer = timeline;
            Grid.SetRow(activityList, 4);
            grid.Children.Add(activityList);
            activityList.MouseDoubleClick += delegate
            {
                int i = activityList.SelectedIndex;
                if (i < 0 || i >= displayedActivityIds.Length) return;
                var item = sessionItems.Find(s => s.Id == displayedActivityIds[i]);
                if (item == null) { LoadSessions(); return; }
                manualSession = true;
                currentSessionId = item.Id;
                monitor = false;
                ApplyView();
                UpdateSessionLabel();
                ShowSession(item.LogPath);
                RequestTimelineForCurrent();
            };
        }

        private void TrackActivity(BridgeEvent ev)
        {
            if (string.IsNullOrEmpty(ev.SessionId)) return;
            string state = ev.Type switch
            {
                "reasoning-delta" => HudLabel("思考中", "Thinking"),
                "assistant-delta" => HudLabel("回复中", "Replying"),
                "tool-call" => HudLabel("调用工具", "Tool") + " " + ev.Name,
                "tool-result" or "user-sent" => HudLabel("处理中", "Working"),
                "approval" => HudLabel("等待授权", "Approval"),
                "turn-end" => ev.Reason == "completed" ? HudLabel("已完成", "Complete") : ev.Reason,
                _ => null
            };
            if (state == null) return;
            int i = activity.FindIndex(a => a.Id == ev.SessionId);
            if (i >= 0 && activity[i].State == state) return;
            if (i >= 0) activity.RemoveAt(i);
            activity.Insert(0, (ev.SessionId, state));
            if (activity.Count > 20) activity.RemoveAt(20);
            if (monitor || compact) UpdateActivity();
        }

        private void UpdateActivity()
        {
            if (compact)
            {
                var item = activity.Find(a => a.Id == currentSessionId);
                if (item.State != null) statusText.Text = item.State;
            }
            if (!monitor) return;
            string[] ids = activity.Select(a => a.Id).ToArray();
            string[] labels = activity.Count == 0
                ? new[] { HudLabel("等待会话活动…", "Waiting for activity…") }
                : activity.Select(a => a.State + "   ·   " + (sessionItems.Find(s => s.Id == a.Id)?.Title ?? a.Id)).ToArray();
            if (displayedActivityIds.SequenceEqual(ids) && displayedActivityText.SequenceEqual(labels)) return;
            int selected = activityList.SelectedIndex;
            string selectedId = selected >= 0 && selected < displayedActivityIds.Length ? displayedActivityIds[selected] : null;
            displayedActivityIds = ids;
            displayedActivityText = labels;
            activityList.ItemsSource = labels;
            if (selectedId != null) activityList.SelectedIndex = Array.IndexOf(ids, selectedId);
        }

        private void ApplyView()
        {
            timelineContainer.Visibility = scroll.Visibility = compact || monitor ? Visibility.Collapsed : Visibility.Visible;
            composer.Visibility = scroll.Visibility;
            activityList.Visibility = monitor ? Visibility.Visible : Visibility.Collapsed;
            if (!compact && DisplayOptions.Effects.Transitions) Motion.Enter(monitor ? activityList : scroll, 4);
            UpdateActivity();
        }

        private void ToggleCompact()
        {
            if (WindowState == WindowState.Maximized) WindowState = WindowState.Normal;
            compact = !compact;
            monitor = false;
            if (compact) expandedHeight = Height;
            MinHeight = compact ? 76 : 150;
            Height = compact ? 76 : expandedHeight;
            ApplyView();
        }

        private void ShowHudActions()
        {
            var menu = new ContextMenu { PlacementTarget = moreButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            void Add(string label, Action run)
            {
                var item = new MenuItem { Header = label };
                item.Click += delegate { run(); };
                menu.Items.Add(item);
            }
            Add(compact ? HudLabel("展开窗口", "Expand") : HudLabel("迷你状态条", "Compact view"), ToggleCompact);
            Add(monitor ? HudLabel("返回当前会话", "Back to chat") : HudLabel("多会话动态 · 双击查看", "Session activity · double-click to view"), () =>
            {
                if (compact) ToggleCompact();
                monitor = !monitor;
                ApplyView();
            });
            string id = currentSessionId;
            if (!string.IsNullOrEmpty(id))
            {
                bool muted = HudPrefs.Load().MutedSessions?.Contains(id) == true;
                Add(muted ? HudLabel("恢复此会话完成提醒", "Unmute this session") : HudLabel("静音此会话完成提醒", "Mute this session's completion alerts"), () =>
                {
                    var prefs = HudPrefs.Load();
                    prefs.MutedSessions ??= new List<string>();
                    prefs.MutedSessions.RemoveAll(x => x == id);
                    if (!muted) prefs.MutedSessions.Add(id);
                    prefs.Save();
                });
            }
            menu.Items.Add(new Separator());
            foreach (string text in new[] { HudLabel("请继续。", "Please continue."), HudLabel("请总结当前进度。", "Summarize the current progress."), HudLabel("请运行测试并汇报结果。", "Run the tests and report the results.") })
                Add(text, () =>
                {
                    if (compact) ToggleCompact();
                    monitor = false;
                    ApplyView();
                    inputBox.AppendText(text);
                    inputBox.CaretIndex = inputBox.Text.Length;
                    inputBox.Focus();
                });
            menu.IsOpen = true;
        }
    }
}
