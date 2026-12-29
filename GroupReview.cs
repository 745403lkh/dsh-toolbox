using static WpfShell.PageControls;
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace WpfShell
{
    internal sealed partial class SessionEditPage
    {
        private static void ReviewGroups(SessionEditorService service, Action refresh, Func<bool> canCommit,
            Func<SessionWriteGate.Request> beginWrite)
        {
            var dialog = new Window { Owner = Application.Current.MainWindow, Title = T("检查未分组会话", "Review ungrouped sessions"),
                WindowStartupLocation = WindowStartupLocation.CenterOwner, Width = 720, Height = 540, MinWidth = 490, MinHeight = 370 };
            Theme.StyleDialog(dialog);
            var panel = new DockPanel { Margin = new Thickness(18) };
            void DockItem(UIElement view, Dock side) { DockPanel.SetDock(view, side); panel.Children.Add(view); }
            DockItem(Theme.DialogHeader(dialog, Theme.DialogTitle(dialog.Title, "repair")), Dock.Top);
            DockItem(Hint(T("原目录不可用或归属不明确的会话仅供查看。退出 DSH 后可恢复勾选项，保留日志和归档状态。",
                "Sessions with missing folders or uncertain ownership are read-only. Exit DSH to restore selected sessions. Logs and archive status are preserved.")), Dock.Top);
            var search = new TextBox { ToolTip = T("搜索标题、路径或会话 ID", "Search title, path or session ID"), Margin = new Thickness(0, 6, 0, 0) };
            var toolbar = new DockPanel();
            var toggle = Btn(T("读取 DSH 未分组", "Read DSH ungrouped"), delegate { });
            DockPanel.SetDock(toggle, Dock.Right);
            toolbar.Children.Add(toggle);
            toolbar.Children.Add(search);
            DockItem(toolbar, Dock.Top);
            var list = new ListBox { SelectionMode = SelectionMode.Multiple, Margin = new Thickness(0, 10, 0, 10) };
            var status = new TextBlock { Text = T("正在检查…", "Checking…"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            var apply = Btn(T("恢复选中归属", "Restore selected"), delegate { });
            apply.IsEnabled = false;
            var footer = new DockPanel();
            DockPanel.SetDock(apply, Dock.Right);
            footer.Children.Add(apply);
            footer.Children.Add(status);
            DockItem(footer, Dock.Bottom);
            panel.Children.Add(list);
            dialog.Content = Theme.DialogFrame(panel);
            var loads = new PageLoads();
            bool saving = false, desktop = false;
            dialog.Closed += (_, _) => loads.Close();
            dialog.Closing += (_, e) => e.Cancel = saving;
            void Counts()
            {
                int count = list.Items.Count, active = list.Items.Cast<ListBoxItem>().Count(i => i.Tag != null);
                int selected = list.SelectedItems.Cast<ListBoxItem>().Count(i => i.Tag != null);
                apply.IsEnabled = selected > 0;
                status.Text = T($"找到 {count} 条，可恢复 {active} 条，已选 {selected} 条", $"{count} found, {active} recoverable, {selected} selected");
                if (desktop) status.Text = T($"DSH 未分组 · {count} 条，仅供查看", $"DSH ungrouped · {count} read-only");
            }
            list.SelectionChanged += delegate { Counts(); };
            search.TextChanged += delegate {
                list.UnselectAll();
                list.Items.Filter = o => ((ListBoxItem)o).ToolTip.ToString().Contains(search.Text.Trim(), StringComparison.OrdinalIgnoreCase);
                Counts();
            };
            async Task Load(bool fromDesktop)
            {
                int ticket = loads.Begin();
                toggle.IsEnabled = false;
                search.IsEnabled = false;
                apply.IsEnabled = false;
                list.IsEnabled = false;
                status.Text = T("正在检查…", "Checking…");
                try
                {
                    if (fromDesktop)
                    {
                        if (!BridgeService.Client.Connected)
                            throw new InvalidOperationException(T("请启动 DSH 并连接桥接插件。", "Start DSH and connect the bridge."));
                        var response = await BridgeService.Client.ComposeAsync(new { action = "ungrouped" });
                        if (!loads.IsCurrent(ticket)) return;
                        var items = response["sessions"].AsArray();
                        list.Items.Clear();
                        desktop = true;
                        foreach (var item in items)
                        {
                            string title = item["title"]?.ToString();
                            if (string.IsNullOrWhiteSpace(title)) title = T("暂无标题", "No title");
                            string text = title + "   ·   " + item["id"] + "\n" + item["cwd"];
                            list.Items.Add(new ListBoxItem { Content = text, ToolTip = text });
                        }
                        toggle.Content = T("返回本地检查", "Local scan");
                        apply.Visibility = Visibility.Collapsed;
                        Counts();
                        return;
                    }
                    var sessions = await Task.Run(() => service.ListUngroupedSessions(true));
                    string warning = null;
                    var rows = new System.Collections.Generic.List<GroupCandidate>();
                    try { rows = await Task.Run(service.FindUngrouped); }
                    catch (Exception ex) { warning = ex.Message; }
                    if (!loads.IsCurrent(ticket)) return;
                    list.Items.Clear();
                    desktop = false;
                    toggle.Content = T("读取 DSH 未分组", "Read DSH ungrouped");
                    apply.Visibility = Visibility.Visible;
                    foreach (var row in rows)
                    {
                        var choice = new ListBoxItem { Tag = row, ToolTip = row.Display };
                        var check = new CheckBox { Content = (row.WorkspaceId == null ? T("[重建工作区] ", "[Recreate workspace] ") : "") +
                            (row.Archived ? T("[已归档] ", "[Archived] ") : "") + row.Display,
                            IsHitTestVisible = false, Focusable = false };
                        check.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,
                            new System.Windows.Data.Binding("IsSelected") { Source = choice, Mode = System.Windows.Data.BindingMode.OneWay });
                        choice.Content = check;
                        list.Items.Add(choice);
                    }
                    var ids = rows.Select(c => c.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    foreach (var item in sessions.Where(s => !ids.Contains(s.Id)))
                    {
                        string text = T("[仅查看] ", "[Read only] ") + (item.IsArchived == true ? T("[已归档] ", "[Archived] ") : "") +
                            item.TitleDisplay + "   ·   " + item.Id + "\n" + item.WorkspaceName;
                        list.Items.Add(new ListBoxItem { Content = text, ToolTip = text, Focusable = false, IsHitTestVisible = false });
                    }
                    Counts();
                    if (warning != null) status.Text = warning;
                }
                catch (Exception ex) {
                    if (!loads.IsCurrent(ticket)) return;
                    status.Text = fromDesktop && (ex is NotSupportedException || ex.Message is "invalid-session" or "unknown-action")
                        ? T("请更新桥接插件并重启 DSH。", "Update the bridge and restart DSH.") : ex.Message;
                }
                finally {
                    if (loads.IsCurrent(ticket)) {
                    toggle.IsEnabled = search.IsEnabled = list.IsEnabled = true;
                    apply.IsEnabled = !desktop && list.SelectedItems.Cast<ListBoxItem>().Any(i => i.Tag is GroupCandidate);
                    }
                }
            }
            dialog.Loaded += async delegate { await Load(false); };
            toggle.Click += async delegate { await Load(!desktop); };
            apply.Click += async delegate {
                if (!canCommit()) return;
                var selected = list.SelectedItems.Cast<ListBoxItem>().Select(i => i.Tag).OfType<GroupCandidate>().ToArray();
                if (selected.Length == 0) return;
                var missing = selected.Where(row => row.WorkspaceId == null).Select(row => row.Directory).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                string extra = missing.Length == 0 ? "" : T($"\n将重建 {missing.Length} 个工作区的索引，不创建文件夹。", $"\nRecreate {missing.Length} workspace records without creating folders.");
                if (MessageBox.Show(dialog, T($"将在备份后把 {selected.Length} 条会话加入所示工作区。继续吗？",
                    $"Back up the index and add {selected.Length} sessions to the listed workspaces?") + extra, dialog.Title,
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes || !canCommit()) return;
                using var write = beginWrite();
                if (write == null) return;
                saving = true;
                panel.IsEnabled = false;
                try
                {
                    var backup = await Task.Run(() => service.RestoreGroups(selected));
                    if (!write.CanPublish || !canCommit()) return;
                    MessageBox.Show(dialog, T("已恢复会话归属。索引备份位于", "Membership restored. Backup saved in") + "\n" + backup, dialog.Title);
                    saving = false;
                    dialog.DialogResult = true;
                }
                catch (Exception ex) { status.Text = ex.Message; }
                finally { saving = false; panel.IsEnabled = true; }
            };
            if (dialog.ShowDialog() == true && canCommit()) refresh();
        }
    }
}
