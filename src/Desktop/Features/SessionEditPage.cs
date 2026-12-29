using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using DshExternalTools;
using static WpfShell.PageControls;

namespace WpfShell
{
    internal sealed partial class SessionEditPage
    {
        private static readonly PageStates<SessionPageState> States = new();
        private readonly SessionPageState state;
        private readonly PageLease lease;
        private readonly string profileAtOpen;
        private Action updateSessionMode;
        private SessionEditPage(SessionPageState state, PageLease lease, string profile)
        { this.state = state; this.lease = lease; profileAtOpen = profile; }

        private bool CanCommit(DesktopController controller) =>
            FeaturePageRules.CanCommit(lease, profileAtOpen, controller.Store?.ProfileDir);

        private bool AllowCurrentWrite(DesktopController controller) =>
            CanCommit(controller) && controller.AllowWrite() && CanCommit(controller);

        private SessionWriteGate.Request BeginWrite(DesktopController controller)
        {
            if (!CanCommit(controller)) return null;
            var request = state.Writes.Begin(lease);
            if (request == null && CanCommit(controller))
                MessageBox.Show(T("上一次会话操作仍在进行。", "A previous session edit is still running."));
            return request;
        }

        private int sessionEditTab { get => state.Tab; set => state.Tab = value; }
        private SessionArchiveFilter sessionEditArchiveFilter { get => state.ArchiveFilter; set => state.ArchiveFilter = value; }
        private string sessionEditSourceId { get => state.SourceId; set => state.SourceId = value; }
        private string sessionEditTargetId { get => state.TargetId; set => state.TargetId = value; }
        private HashSet<string> sessionEditSelected { get => state.Selected; set => state.Selected = value; }
        private int sessionEditActiveSide { get => state.ActiveSide; set => state.ActiveSide = value; }
        private string sessionEditWsSourceId { get => state.WorkspaceSourceId; set => state.WorkspaceSourceId = value; }
        private string sessionEditWsTargetId { get => state.WorkspaceTargetId; set => state.WorkspaceTargetId = value; }
        private bool browseSessions { get => DisplayOptions.Reading; set => DisplayOptions.Reading = value; }

        private static SessionEditWorkspace PickSessionEditWorkspace(List<SessionEditWorkspace> workspaces, string id)
        {
            if (!string.IsNullOrEmpty(id))
                foreach (SessionEditWorkspace ws in workspaces)
                    if (ws.Id == id) return ws;
            return null;
        }

        internal static bool Busy(DesktopController controller) =>
            States.Current(controller) is { } current && (current.Writes.IsBusy || current.HasDraft?.Invoke() == true);

        internal static FrameworkElement Create(DesktopController controller, Action refresh, bool? workspace = null, SessionLink link = null)
        {
            var (state, lease) = States.Begin(controller, controller.Store?.ProfileDir);
            if (workspace.HasValue) state.Tab = workspace.Value ? 1 : 0;
            state.HasDraft = null;
            if (link != null)
            {
                state.Tab = state.ActiveSide = 0;
                DisplayOptions.Reading = true;
                state.Selected.Clear();
                state.SourceId = link.WorkspaceId;
                state.ArchiveFilter = SessionArchiveFilter.All;
            }
            var view = new SessionEditPage(state, lease, controller.Store?.ProfileDir).Build(controller, refresh, link);
            view.Unloaded += (_, _) => lease.End();
            return view;
        }

        private FrameworkElement Build(DesktopController controller, Action refresh, SessionLink link)
        {
            StackPanel page = Page();
            string profile = controller.Store == null ? null : controller.Store.ProfileDir;
            if (string.IsNullOrWhiteSpace(profile))
            {
                page.Children.Add(Card(Hint(T("未选择可读取的配置目录。", "No readable profile selected."))));
                return page;
            }
            string dshHome = FullBackupService.DetectDshHome(profile);
            SessionEditorService service = new SessionEditorService(dshHome);
            if (service.HasPendingSessionEdit)
            {
                var pending = new StackPanel();
                pending.Children.Add(Hint(T(
                    "检测到上次会话操作未完整结束。请先关闭 DSH；恢复时会核对索引及目录，发生冲突会保留现场。已阻止其他工作区写入。",
                    "An interrupted session edit is pending. Close DSH first. Recovery verifies the index and folders and preserves any conflicting data. Workspace writes are blocked.")));
                Button recover = null;
                recover = Btn(T("检查并恢复上次操作", "Verify and recover previous edit"), async delegate
                {
                    if (ManifestStore.DshProcessCount() != 0)
                    {
                        MessageBox.Show(T("请先退出 DSH。", "Close DSH first."));
                        return;
                    }
                    if (MessageBox.Show(T("恢复上次中断的操作？只在索引和目录状态一致时恢复，不会覆盖冲突文件。",
                        "Recover the interrupted edit? Recovery only proceeds when the index and folders match; conflicting data is preserved."),
                        T("会话恢复", "Session recovery"), MessageBoxButton.YesNo, MessageBoxImage.Question,
                        MessageBoxResult.No) != MessageBoxResult.Yes || !CanCommit(controller)) return;
                    using var write = BeginWrite(controller);
                    if (write == null) return;
                    recover.IsEnabled = false;
                    try
                    {
                        bool committed = await Task.Run(service.RecoverPendingSessionEdit);
                        if (!lease.IsCurrent) return;
                        MainWindow.Notify(committed ? T("上次操作已提交，已核实。", "Previous edit was committed and verified.")
                            : T("已恢复上次操作前的状态。", "Previous edit was rolled back."));
                        write.Dispose();
                        refresh();
                    }
                    catch (Exception error)
                    {
                        if (write.CanPublish) MessageBox.Show(error.Message, T("请检查恢复记录", "Check recovery record"));
                    }
                    finally { if (lease.IsCurrent) recover.IsEnabled = true; }
                }, true);
                pending.Children.Add(recover);
                page.Children.Add(Card(pending));
                return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            }

            List<SessionEditWorkspace> workspaces;
            try { workspaces = service.ListWorkspaces(includeAvailability: link == null); }
            catch (Exception error)
            {
                StackPanel failed = new StackPanel();
                failed.Children.Add(Hint(T("读取工作区失败：", "Failed to read workspaces: ") + error.Message));
                page.Children.Add(Card(failed));
                return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            }
            if (link != null && !link.Matches(workspaces))
            {
                page.Children.Add(Card(Hint(T("会话位置已变化，请重新搜索。", "Session location changed. Search again."))));
                return page;
            }
            var dock = new StackPanel { Orientation = Orientation.Horizontal };
            void Tab(string label, int tab, bool reading)
            {
                var button = Btn(label, delegate { });
                button.Margin = new Thickness(0, 0, 6, 0);
                button.MinWidth = 102;
                button.Tag = (tab, reading);
                button.Click += delegate
                {
                    if (!CanCommit(controller) || state.Writes.IsBusy) return;
                    if (tab == sessionEditTab && (tab == 1 || reading == browseSessions)) return;
                    if (state.HasDraft?.Invoke() == true)
                    {
                        MainWindow.Notify(T("请先处理当前草稿，再切换视图。", "Finish your draft before switching views."));
                        return;
                    }
                    if (tab == 0) browseSessions = reading;
                    if (tab != sessionEditTab) { sessionEditTab = tab; refresh(); return; }
                    updateSessionMode?.Invoke();
                    StyleTabs();
                };
                dock.Children.Add(button);
            }
            void StyleTabs()
            {
                foreach (Button button in dock.Children)
                {
                    var (tab, reading) = ((int, bool))button.Tag;
                    bool active = tab == sessionEditTab && (tab == 1 || reading == browseSessions);
                    button.SetResourceReference(Control.BackgroundProperty, active ? "AccentBrush" : "SurfaceBrush");
                    button.SetResourceReference(Control.ForegroundProperty, active ? "PrimaryTextBrush" : "InkBrush");
                    button.SetResourceReference(Control.BorderBrushProperty, active ? "AccentBrush" : "LineBrush");
                }
            }
            Tab(T("阅读", "Read"), 0, true);
            Tab(T("批量整理", "Organize"), 0, false);
            Tab(T("工作区", "Workspaces"), 1, false);
            StyleTabs();
            var utilities = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            utilities.Children.Add(Btn(T("检查未分组", "Ungrouped"), () => ReviewGroups(service, refresh, () => CanCommit(controller), () => BeginWrite(controller))));
            utilities.Children.Add(Btn(T("会话回收站", "Deleted sessions"), delegate
            {
                var dialog = new Window { Title = T("会话回收站", "Deleted sessions"), Width = 620, Height = 400,
                    Owner = Application.Current.MainWindow, WindowStartupLocation = WindowStartupLocation.CenterOwner };
                Theme.StyleDialog(dialog);
                var panel = new DockPanel { Margin = new Thickness(16) };
                var list = new ListBox();
                var restore = Btn(T("恢复到原工作区", "Restore to original workspace"), async delegate
                {
                    if (list.SelectedItem is not string entry || !CanCommit(controller)) return;
                    if (ManifestStore.DshProcessCount() != 0) { MessageBox.Show(T("请先退出 DSH。", "Close DSH first.")); return; }
                    if (!CanCommit(controller)) return;
                    using var write = BeginWrite(controller);
                    if (write == null) return;
                    dialog.IsEnabled = false;
                    try
                    {
                        await Task.Run(() => service.RestoreDeleted(entry));
                        if (write.CanPublish && CanCommit(controller)) { write.Dispose(); dialog.Close(); refresh(); }
                    }
                    catch (Exception ex) { if (write.CanPublish) MessageBox.Show(ex.Message); }
                    finally { if (dialog.IsVisible) dialog.IsEnabled = true; }
                });
                var purge = Btn(T("永久删除", "Delete permanently"), async delegate
                {
                    if (list.SelectedItem is not string item || MessageBox.Show(dialog,
                        T("永久删除此备份及会话？无法撤销。", "Permanently delete this backup and session? This cannot be undone.") + Environment.NewLine + item,
                        dialog.Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes || !CanCommit(controller)) return;
                    using var write = BeginWrite(controller);
                    if (write == null) return;
                    dialog.IsEnabled = false;
                    try { await Task.Run(() => service.PurgeDeleted(item)); if (write.CanPublish && CanCommit(controller)) list.ItemsSource = service.DeletedSessions(); }
                    catch (Exception ex) { MessageBox.Show(ex.Message); }
                    finally { dialog.IsEnabled = true; }
                });
                var actions = new WrapPanel();
                actions.Children.Add(restore);
                actions.Children.Add(purge);
                DockPanel.SetDock(actions, Dock.Bottom);
                panel.Children.Add(actions);
                panel.Children.Add(list);
                dialog.Content = panel;
                try { list.ItemsSource = service.DeletedSessions(); }
                catch (Exception ex) { MessageBox.Show(ex.Message); return; }
                if (list.Items.Count == 0) { MessageBox.Show(T("没有已删除的会话。", "No deleted sessions.")); return; }
                dialog.ShowDialog();
            }));
            utilities.Children.Add(Btn(T("操作历史", "History"), delegate
            {
                var dialog = new Window { Title = T("工作区操作历史", "Workspace history"), Width = 600, Height = 400,
                    Owner = Application.Current.MainWindow, WindowStartupLocation = WindowStartupLocation.CenterOwner };
                Theme.StyleDialog(dialog);
                var panel = new DockPanel { Margin = new Thickness(16) };
                var list = new ListBox();
                var undo = Btn(T("撤销重命名", "Undo rename"), delegate
                {
                    if (list.SelectedItem is not string entry || !AllowCurrentWrite(controller)) return;
                    using var write = BeginWrite(controller);
                    if (write == null) return;
                    try { service.UndoRename(entry); if (write.CanPublish && CanCommit(controller)) { write.Dispose(); dialog.Close(); refresh(); } }
                    catch (Exception ex) { MessageBox.Show(ex.Message); }
                });
                undo.IsEnabled = false;
                list.SelectionChanged += delegate { undo.IsEnabled = list.SelectedItem is string name && name.EndsWith("-rename-workspace") &&
                    File.Exists(Path.Combine(service.BackupRoot, name, "rename.json")); };
                DockPanel.SetDock(undo, Dock.Bottom);
                panel.Children.Add(undo);
                panel.Children.Add(list);
                dialog.Content = panel;
                try { list.ItemsSource = service.History(); dialog.ShowDialog(); }
                catch (Exception ex) { MessageBox.Show(ex.Message); }
            }));
            if (workspaces.Count == 0)
            {
                var empty = new StackPanel();
                bool hasIndex = File.Exists(service.WorkspaceJsonPath);
                empty.Children.Add(Hint(hasIndex
                    ? T("没有找到工作区。可从回收站恢复会话，或在 DSH 中打开会话。",
                        "No workspaces found. Restore a deleted session or open a session in DSH.")
                    : T("没有找到工作区索引。请先在 DSH 中打开会话。", "No workspace index found. Open a session in DSH first.")));
                if (hasIndex) empty.Children.Add(utilities);
                page.Children.Add(Card(empty));
                return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            }
            page.Children.Add(new Border { Child = dock, BorderBrush = Line, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 0, 0, 8), Margin = new Thickness(0, 0, 0, 10) });

            page.Children.Add(sessionEditTab == 1
                ? BuildWorkspaceEditTab(controller, refresh, service, workspaces, utilities)
                : BuildSessionEditTab(controller, refresh, service, workspaces, utilities, link));
            return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        private static FrameworkElement EditorFooter(WrapPanel actions, WrapPanel utilities)
        {
            var footer = new DockPanel { Margin = actions.Margin };
            actions.Margin = new Thickness(0);
            DockPanel.SetDock(utilities, Dock.Right);
            footer.Children.Add(utilities);
            footer.Children.Add(actions);
            return footer;
        }

        private FrameworkElement BuildSessionEditTab(DesktopController controller, Action refresh, SessionEditorService service, List<SessionEditWorkspace> workspaces, WrapPanel utilities, SessionLink link)
        {
            SessionEditWorkspace initLeft = PickSessionEditWorkspace(workspaces, sessionEditSourceId) ?? workspaces[0];
            if (sessionEditSourceId != initLeft.Id) { sessionEditSelected.Clear(); sessionEditActiveSide = 0; }
            sessionEditSourceId = initLeft.Id;
            SessionEditWorkspace initRight = PickSessionEditWorkspace(workspaces, sessionEditTargetId);
            if (initRight == null || initRight.Id == initLeft.Id)
                initRight = workspaces.FirstOrDefault(w => w.Id != initLeft.Id) ?? initLeft;
            sessionEditTargetId = initRight.Id;

            StackPanel body = new StackPanel();
            Grid panes = new Grid();
            panes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            panes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            panes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            ComboBox leftCombo = new ComboBox { Height = 30, DisplayMemberPath = "Display", VerticalContentAlignment = VerticalAlignment.Center };
            leftCombo.ItemsSource = workspaces;
            leftCombo.SelectedItem = initLeft;
            ListBox leftList = new ListBox
            {
                Height = 340, DisplayMemberPath = "Display",
                BorderBrush = Line, BorderThickness = new Thickness(1), SelectionMode = SelectionMode.Multiple
            };
            ScrollViewer.SetVerticalScrollBarVisibility(leftList, ScrollBarVisibility.Auto);
            TextBlock leftCount = new TextBlock { Text = "", FontSize = 11, Foreground = Muted, TextWrapping = TextWrapping.Wrap };
            Button leftSelectAll = Btn(T("全选", "Select all"), delegate { });
            Button leftClear = Btn(T("清空", "Clear"), delegate { });
            StackPanel left = new StackPanel();
            left.Children.Add(leftCombo);
            left.Children.Add(new Border { Height = 6 });
            left.Children.Add(leftList);
            WrapPanel leftTools = new WrapPanel { Orientation = Orientation.Horizontal };
            leftTools.Children.Add(leftSelectAll);
            leftTools.Children.Add(leftClear);
            left.Children.Add(leftTools);
            left.Children.Add(leftCount);
            Grid.SetColumn(left, 0);
            panes.Children.Add(left);

            ComboBox rightCombo = new ComboBox { Height = 30, DisplayMemberPath = "Display", VerticalContentAlignment = VerticalAlignment.Center };
            rightCombo.ItemsSource = workspaces;
            rightCombo.SelectedItem = initRight;
            ListBox rightList = new ListBox
            {
                Height = 340, DisplayMemberPath = "Display",
                BorderBrush = Line, BorderThickness = new Thickness(1), SelectionMode = SelectionMode.Multiple
            };
            ScrollViewer.SetVerticalScrollBarVisibility(rightList, ScrollBarVisibility.Auto);
            TextBlock rightCount = new TextBlock { Text = "", FontSize = 11, Foreground = Muted, TextWrapping = TextWrapping.Wrap };
            Button rightSelectAll = Btn(T("全选", "Select all"), delegate { });
            Button rightClear = Btn(T("清空", "Clear"), delegate { });
            StackPanel right = new StackPanel();
            right.Children.Add(rightCombo);
            right.Children.Add(new Border { Height = 6 });
            right.Children.Add(rightList);
            WrapPanel rightTools = new WrapPanel { Orientation = Orientation.Horizontal };
            rightTools.Children.Add(rightSelectAll);
            rightTools.Children.Add(rightClear);
            right.Children.Add(rightTools);
            right.Children.Add(rightCount);
            Grid.SetColumn(right, 2);
            panes.Children.Add(right);
            var workspaceList = new ListBox { ItemsSource = workspaces, SelectedItem = initLeft,
                ToolTip = T("会话数显示为可列出数 / 索引登记数，数量相同时只显示一个数字。", "Available / indexed sessions. Equal counts are shown once."),
                Margin = new Thickness(0,0,10,0), VerticalAlignment = VerticalAlignment.Top, Height = 340 };
            panes.ColumnDefinitions.Insert(0, new ColumnDefinition { Width = new GridLength(0) });
            void Split(double share)
            {
                DisplayOptions.LeftShare = Math.Clamp(share, .32, .68);
                panes.ColumnDefinitions[1].Width = new GridLength(DisplayOptions.LeftShare, GridUnitType.Star);
                panes.ColumnDefinitions[3].Width = new GridLength(1 - DisplayOptions.LeftShare, GridUnitType.Star);
            }
            Split(DisplayOptions.LeftShare);
            var splitter = new GridSplitter { Width = 4, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Stretch, Background = Line, ShowsPreview = true,
                ResizeDirection = GridResizeDirection.Columns, ResizeBehavior = GridResizeBehavior.PreviousAndNext,
                ToolTip = T("拖动调整宽度，双击均分", "Drag to resize. Double-click to reset.") };
            Grid.SetColumn(splitter, 2);
            panes.Children.Add(splitter);
            splitter.DragCompleted += delegate {
                double first = panes.ColumnDefinitions[1].ActualWidth;
                double total = first + panes.ColumnDefinitions[3].ActualWidth;
                if (total > 0) Split(first / total);
            };
            splitter.MouseDoubleClick += delegate { Split(.5); };
            Grid.SetColumn(left, 1);
            Grid.SetColumn(right, 3);
            workspaceList.SetResourceReference(ItemsControl.ItemTemplateProperty, "WorkspaceRow");
            panes.Children.Add(workspaceList);
            ScrollViewer.SetHorizontalScrollBarVisibility(workspaceList, ScrollBarVisibility.Disabled);
            workspaceList.SetBinding(ToolTipService.ToolTipProperty, new System.Windows.Data.Binding("SelectedItem.Display") { Source = workspaceList });
            workspaceList.Margin = new Thickness(0,6,10,0);
            workspaceList.SelectionChanged += delegate { if (workspaceList.SelectedItem != null) leftCombo.SelectedItem = workspaceList.SelectedItem; };
            leftCombo.SelectionChanged += delegate { workspaceList.SelectedItem = leftCombo.SelectedItem; };
            body.Children.Add(panes);
            var reader = new SessionReader();
            Grid.SetColumn(reader, 3);
            panes.Children.Add(reader);
            var compose = new SessionComposer { SteerByDefault = HudPrefs.Load().SteerByDefault };
            var recipient = new TextBlock { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 6, 0, 0) };
            body.Children.Add(recipient);
            var composerRef = new WeakReference<SessionComposer>(compose);
            state.HasDraft = () => composerRef.TryGetTarget(out var current) && current.HasAnyDraft;
            body.Children.Add(compose);
            var direction = new TextBlock { FontWeight = FontWeights.SemiBold, FontSize = 13,
                TextWrapping = TextWrapping.Wrap, Foreground = Accent };
            var summary = new Border { Child = direction, Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 6, 0, 2) };
            summary.SetResourceReference(Border.BackgroundProperty, "RowSelection");
            summary.SetResourceReference(Border.CornerRadiusProperty, "FieldRadius");
            body.Children.Add(summary);
            void UpdateDirection()
            {
                if (browseSessions) return;
                var (fromRight, count) = SessionPaneLayout.Batch(leftList.SelectedItems.Count, rightList.SelectedItems.Count);
                var source = (fromRight ? rightCombo : leftCombo).SelectedItem as SessionEditWorkspace;
                var target = (fromRight ? leftCombo : rightCombo).SelectedItem as SessionEditWorkspace;
                direction.Text = count == 0 || source == null || target == null
                    ? T("从任意一侧选择会话，再选择另一侧的目标工作区。", "Select sessions on one side and a destination on the other.")
                    : source.Id == target.Id
                        ? T($"已选 {count} 条 · 复制或移动前，请选择不同的目标工作区。", $"{count} selected · Choose a different destination before copying or moving.")
                        : T($"已选 {count} 条会话", $"{count} selected") + "     " + source.Label + "   →   " + target.Label;
            }
            leftCombo.SelectionChanged += delegate { UpdateDirection(); };
            rightCombo.SelectionChanged += delegate { UpdateDirection(); };
            void SyncRecipient()
            {
                if (!browseSessions)
                {
                    UpdateDirection();
                    return;
                }
                var selected = leftList.SelectedItem as SessionConversationInfo;
                compose.SelectSession(selected?.Id);
                recipient.Text = selected == null ? T("请选择一个会话发送消息", "Select one conversation to send a message")
                    : T("发送至 ", "Send to ") + selected.Title + "  ·  " + selected.Id;
                recipient.ToolTip = recipient.Text;
            }
            leftList.SelectionChanged += delegate { SyncRecipient(); };
            rightList.SelectionChanged += delegate { SyncRecipient(); };
            int reading = 0;
            async void ReadSelection()
            {
                int ticket = ++reading;
                if (!browseSessions) return;
                var item = leftList.SelectedItems.Count == 1 ? leftList.SelectedItem as SessionConversationInfo : null;
                reader.Select(item);
                if (item == null) return;
                try
                {
                    await Task.Delay(160, lease.Token);
                    if (!lease.IsCurrent || ticket != reading) return;
                    var messages = await Task.Run(() => SessionRepairService.ReadRecentMessages(item.LogPath, 30));
                    if (!lease.IsCurrent || ticket != reading) return;
                    reader.ShowMessages(messages);
                }
                catch (Exception ex) { if (lease.IsCurrent && ticket == reading) reader.Status(ex.Message); }
            }
            leftList.SelectionChanged += delegate { ReadSelection(); };
            compose.TurnEnded += ReadSelection;
            compose.Submitted += (_, text) => {
                if (!browseSessions) return;
                reader.Submitted(text);
            };
            var filters = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            var archiveFilter = new ComboBox { Width = 120, Height = 30, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(8,0,0,0), ItemsSource = new[] { T("全部会话", "All sessions"), T("未归档", "Unarchived"), T("已归档", "Archived") },
                SelectedIndex = (int)sessionEditArchiveFilter, ToolTip = T("按归档状态筛选", "Filter by archive status") };
            System.Windows.Automation.AutomationProperties.SetName(archiveFilter, T("归档状态", "Archive status"));
            var search = new TextBox { Width = 146, Height = 30, VerticalAlignment = VerticalAlignment.Top, Padding = new Thickness(5), Margin = new Thickness(6,0,12,0) };
            var since = new DatePicker { Width = 116, Height = 30, VerticalAlignment = VerticalAlignment.Top, Background = Brushes.White, Foreground = Brushes.Black };
            var until = new DatePicker { Width = 116, Height = 30, VerticalAlignment = VerticalAlignment.Top, Background = Brushes.White, Foreground = Brushes.Black };
            foreach (var picker in new[] { since, until })
            {
                picker.Language = System.Windows.Markup.XmlLanguage.GetLanguage(L.IsEnglish ? "en-US" : "zh-CN");
                picker.Resources[SystemColors.WindowBrushKey] = Brushes.White;
                picker.Resources[SystemColors.WindowTextBrushKey] = Brushes.Black;
                picker.Resources[SystemColors.ControlTextBrushKey] = Brushes.Black;
                picker.Resources[SystemColors.ControlBrushKey] = Brushes.WhiteSmoke;
                picker.ToolTip = picker == since ? T("起始日期", "Start date") : T("截止日期", "End date");
            }
            string searchLabel = T("搜索标题或 ID", "Search title or ID");
            search.Width = 216;
            search.Margin = new Thickness(0);
            search.VerticalContentAlignment = VerticalAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(search, searchLabel);
            var placeholder = new TextBlock { Text = searchLabel, IsHitTestVisible = false, Foreground = Muted,
                Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            search.TextChanged += (_, _) => placeholder.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            filters.Children.Add(new Grid { Children = { search, placeholder } });
            filters.Children.Add(archiveFilter);
            var dates = new WrapPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 10) };
            dates.Children.Add(Hint(T("修改时间", "Modified")));
            dates.Children.Add(since);
            dates.Children.Add(Hint(" – "));
            dates.Children.Add(until);
            var dateToggle = Btn(T("日期筛选", "Dates"), delegate { });
            dateToggle.Click += delegate
            {
                dates.Visibility = dates.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
                if (dates.Visibility == Visibility.Visible) Motion.Enter(dates);
            };
            void DateLabel(object sender, SelectionChangedEventArgs args) =>
                dateToggle.Content = since.SelectedDate != null || until.SelectedDate != null
                    ? T("日期筛选 · 已启用", "Dates · active") : T("日期筛选", "Dates");
            since.SelectedDateChanged += DateLabel;
            until.SelectedDateChanged += DateLabel;
            filters.Children.Add(dateToggle);
            var reset = Btn(T("重置", "Reset"), () => {
                search.Clear();
                since.SelectedDate = until.SelectedDate = null;
                archiveFilter.SelectedIndex = 0;
            });
            filters.Children.Add(reset);
            foreach (var button in new[] { dateToggle, reset })
            {
                button.Margin = new Thickness(8,0,0,0);
                button.MinWidth = 60;
                button.Height = 30;
            }
            body.Children.Insert(0, filters);
            body.Children.Insert(1, dates);
            foreach (var list in new[] { leftList, rightList })
            {
                list.DisplayMemberPath = "";
                list.SetResourceReference(ItemsControl.ItemTemplateProperty, "SessionRow");
                ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
                VirtualizingPanel.SetIsVirtualizing(list, true);
                VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
                ScrollViewer.SetCanContentScroll(list, true);
            }
            System.ComponentModel.ICollectionView leftView = null;
            System.ComponentModel.ICollectionView rightView = null;
            Button GapButton(ComboBox combo, ListBox list)
            {
                var button = Btn(T("查看差异", "Details"), delegate { });
                button.Visibility = Visibility.Collapsed;
                button.Click += async delegate {
                    if (combo.SelectedItem is not SessionEditWorkspace workspace ||
                        list.ItemsSource is not List<SessionConversationInfo> loaded) return;
                    button.IsEnabled = false;
                    try
                    {
                        var gaps = await Task.Run(() => service.InspectSessionGaps(workspace, loaded));
                        if (!lease.IsCurrent || combo.SelectedItem != workspace || list.ItemsSource != loaded) return;
                        var lines = new StringBuilder();
                        lines.AppendLine(T("预期日志目录", "Expected log folder")).AppendLine(Path.Combine(
                            service.DshHome, "sessions", SessionEditorService.EncodeWorkspacePath(workspace.Path)));
                        foreach (var gap in gaps)
                        {
                            lines.AppendLine().AppendLine(gap.Id);
                            if (gap.Duplicate) lines.AppendLine(T("索引重复登记", "Duplicate index entry"));
                            else if (gap.OtherLogs.Length == 0) lines.AppendLine(T("未找到可访问的 v4 日志", "No accessible v4 log found"));
                            else lines.AppendLine(T("其他目录存在同 ID 日志，请核对归属", "Same ID in another folder. Verify ownership."))
                                .AppendLine(string.Join("\n", gap.OtherLogs));
                        }
                        var dialog = new Window { Owner = Window.GetWindow(list), Title = T("会话数量差异", "Session count details"),
                            Width = 620, Height = 420, MinWidth = 360, MinHeight = 250, WindowStartupLocation = WindowStartupLocation.CenterOwner };
                        Theme.StyleDialog(dialog);
                        var panel = new DockPanel { Margin = new Thickness(16) };
                        var header = Theme.DialogHeader(dialog, Theme.DialogTitle(dialog.Title, "repair"));
                        DockPanel.SetDock(header, Dock.Top);
                        panel.Children.Add(header);
                        panel.Children.Add(new TextBox { IsReadOnly = true, Text = lines.ToString(), TextWrapping = TextWrapping.Wrap,
                            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 10, 0, 0) });
                        dialog.Content = Theme.DialogFrame(panel);
                        dialog.ShowDialog();
                    }
                    catch (Exception ex) { MessageBox.Show(ex.Message); }
                    finally { button.IsEnabled = true; }
                };
                return button;
            }
            var leftGaps = GapButton(leftCombo, leftList);
            var rightGaps = GapButton(rightCombo, rightList);
            leftTools.Children.Add(leftGaps);
            rightTools.Children.Add(rightGaps);
            void UpdateCount(ListBox list)
            {
                bool first = list == leftList;
                var label = first ? leftCount : rightCount;
                var details = first ? leftGaps : rightGaps;
                var workspace = (first ? leftCombo : rightCombo).SelectedItem as SessionEditWorkspace;
                if (workspace == null || list.ItemsSource is not List<SessionConversationInfo> loaded) return;
                int shown = list.Items.Count, hidden = loaded.Count - shown;
                int missing = workspace.SessionCount - loaded.Count;
                label.Text = T($"{shown} 个会话", $"{shown} sessions");
                if (!browseSessions && list.SelectedItems.Count > 0)
                    label.Text += T($" · 已选 {list.SelectedItems.Count} 条", $" · {list.SelectedItems.Count} selected");
                if (hidden > 0) label.Text += T($" · 筛选隐藏 {hidden} 条", $" · {hidden} filtered out");
                if (missing > 0) label.Text += T($" · 索引中另有 {missing} 条未列出", $" · {missing} indexed entries unavailable");
                if (missing < 0) label.Text += T(" · 索引已变化，请刷新", " · Index changed, refresh");
                details.Visibility = missing > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            leftList.SelectionChanged += delegate { UpdateCount(leftList); };
            rightList.SelectionChanged += delegate { UpdateCount(rightList); };
            bool matches(SessionConversationInfo item) => SessionEditorPageModel.Matches(item, sessionEditArchiveFilter,
                since.SelectedDate, until.SelectedDate, search.Text);
            void filterLists()
            {
                sessionEditSelected.Clear();
                foreach (var list in new[] { leftList, rightList })
                {
                    list.UnselectAll();
                    if (list.ItemsSource == null) continue;
                    var view = list == leftList ? leftView : rightView;
                    if (view != null) view.Refresh();
                    UpdateCount(list);
                }
            }
            search.TextChanged += delegate { filterLists(); };
            since.SelectedDateChanged += delegate { filterLists(); };
            until.SelectedDateChanged += delegate { filterLists(); };
            archiveFilter.SelectionChanged += delegate
            {
                if (archiveFilter.SelectedIndex < 0) return;
                sessionEditArchiveFilter = (SessionArchiveFilter)archiveFilter.SelectedIndex;
                filterLists();
            };

            WrapPanel actions = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            Button copy = Btn(T("复制到另一侧", "Copy to other side"), delegate { }, true);
            Button move = Btn(T("移动到另一侧", "Move to other side"), delegate { });
            Button delete = Btn(T("删除选中", "Delete selected"), delegate { });
            actions.Children.Add(copy);
            actions.Children.Add(move);
            actions.Children.Add(delete);
            body.Children.Add(EditorFooter(actions, utilities));
            TextBlock status = new TextBlock { Text = "", FontSize = 11, Foreground = Muted, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
            body.Children.Add(status);

            Button[] actionButtons = new Button[] { copy, move, delete, leftSelectAll, leftClear, rightSelectAll, rightClear };
            Action<bool> setBusy = delegate(bool busy) { foreach (Button b in actionButtons) b.IsEnabled = !busy; };
            Func<SessionEditWorkspace, string> wsName = delegate(SessionEditWorkspace ws)
            {
                if (ws == null) return "";
                return string.IsNullOrEmpty(ws.Title) ? ws.Path : ws.Title;
            };

            bool guard = false;

            var model = new SessionEditorPageModel(lease);
            async void LoadSide(bool first)
            {
                // Both panes are independent; selecting another workspace cancels this
                // pane's obsolete read, while an unrelated pane can keep working.
                using var request = (first ? model.Left : model.Right).Begin();
                var combo = first ? leftCombo : rightCombo;
                var list = first ? leftList : rightList;
                var count = first ? leftCount : rightCount;
                (first ? leftGaps : rightGaps).Visibility = Visibility.Collapsed;
                SessionEditWorkspace ws = combo.SelectedItem as SessionEditWorkspace;
                list.ItemsSource = null;
                if (first) leftView = null; else rightView = null;
                if (ws == null) return;
                count.Text = T("正在加载…", "Loading…");
                try
                {
                    var target = first ? link : null;
                    if (first) link = null;
                    var loaded = await Task.Run(() =>
                    {
                        var rows = service.ListSessions(ws, request.Token);
                        if (target != null && !target.Matches(service.ListWorkspaces()))
                            throw new InvalidDataException(T("会话位置已变化，请重新搜索。", "Session location changed. Search again."));
                        return rows;
                    }, request.Token);
                    if (!request.IsCurrent || combo.SelectedItem != ws) return;
                    list.ItemsSource = loaded;
                    var view = System.Windows.Data.CollectionViewSource.GetDefaultView(loaded);
                    if (first) leftView = view; else rightView = view;
                    view.Filter = item => matches(item as SessionConversationInfo);
                    if (target != null)
                    {
                        var row = loaded.SingleOrDefault(item => item.Id == target.SessionId);
                        if (row == null || !view.Contains(row) || !CanCommit(controller))
                        {
                            count.Text = T("会话不存在或已被筛选隐藏。", "Session missing or hidden by a filter.");
                            return;
                        }
                        list.SelectedItem = row;
                        list.ScrollIntoView(row);
                    }
                    else if (sessionEditActiveSide == (first ? 0 : 1) &&
                        (first ? sessionEditSourceId : sessionEditTargetId) == ws.Id && sessionEditSelected.Count > 0)
                    {
                        guard = true;
                        try
                        {
                            foreach (SessionConversationInfo item in list.Items)
                                if (sessionEditSelected.Contains(item.Id))
                                {
                                    if (list.SelectionMode == SelectionMode.Single) { list.SelectedItem = item; break; }
                                    list.SelectedItems.Add(item);
                                }
                        }
                        finally { guard = false; }
                    }
                    UpdateCount(list);
                }
                catch (OperationCanceledException) when (request.Token.IsCancellationRequested) { }
                catch (Exception error)
                {
                    if (request.IsCurrent && combo.SelectedItem == ws)
                        count.Text = T("加载失败：", "Failed: ") + error.Message;
                }
            }
            Action loadLeft = () => LoadSide(true);
            Action loadRight = () => LoadSide(false);

            Action captureSelection = delegate
            {
                sessionEditSelected = new HashSet<string>();
                ListBox active = sessionEditActiveSide == 0 ? leftList : rightList;
                foreach (object o in active.SelectedItems)
                {
                    SessionConversationInfo ci = o as SessionConversationInfo;
                    if (ci != null) sessionEditSelected.Add(ci.Id);
                }
            };

            leftList.SelectionChanged += delegate
            {
                if (guard) return;
                if (leftList.SelectedItems.Count == 0)
                {
                    if (sessionEditActiveSide == 0) sessionEditSelected.Clear();
                    return;
                }
                guard = true; rightList.UnselectAll(); guard = false;
                sessionEditActiveSide = 0;
                captureSelection();
            };
            rightList.SelectionChanged += delegate
            {
                if (guard) return;
                if (rightList.SelectedItems.Count == 0)
                {
                    if (sessionEditActiveSide == 1) sessionEditSelected.Clear();
                    return;
                }
                guard = true; leftList.UnselectAll(); guard = false;
                sessionEditActiveSide = 1;
                captureSelection();
            };
            leftCombo.SelectionChanged += delegate
            {
                SessionEditWorkspace now = leftCombo.SelectedItem as SessionEditWorkspace;
                if (now == null) return;
                if (now.Id != sessionEditSourceId) { sessionEditSourceId = now.Id; sessionEditSelected.Clear(); sessionEditActiveSide = 0; }
                loadLeft();
            };
            rightCombo.SelectionChanged += delegate
            {
                SessionEditWorkspace now = rightCombo.SelectedItem as SessionEditWorkspace;
                if (now == null) return;
                if (now.Id != sessionEditTargetId) { sessionEditTargetId = now.Id; sessionEditSelected.Clear(); sessionEditActiveSide = 1; }
                loadRight();
            };
            leftSelectAll.Click += delegate { guard = true; foreach (object item in leftList.Items) leftList.SelectedItems.Add(item); guard = false; if (leftList.SelectedItems.Count > 0) { guard = true; rightList.UnselectAll(); guard = false; sessionEditActiveSide = 0; captureSelection(); } };
            rightSelectAll.Click += delegate { guard = true; foreach (object item in rightList.Items) rightList.SelectedItems.Add(item); guard = false; if (rightList.SelectedItems.Count > 0) { guard = true; leftList.UnselectAll(); guard = false; sessionEditActiveSide = 1; captureSelection(); } };
            leftClear.Click += delegate { guard = true; leftList.UnselectAll(); guard = false; if (sessionEditActiveSide == 0) sessionEditSelected.Clear(); };
            rightClear.Click += delegate { guard = true; rightList.UnselectAll(); guard = false; if (sessionEditActiveSide == 1) sessionEditSelected.Clear(); };

            Func<SessionEditWorkspace> fromWorkspace = delegate
            {
                return sessionEditActiveSide == 0 ? leftCombo.SelectedItem as SessionEditWorkspace : rightCombo.SelectedItem as SessionEditWorkspace;
            };
            Func<SessionEditWorkspace> toWorkspace = delegate
            {
                return sessionEditActiveSide == 0 ? rightCombo.SelectedItem as SessionEditWorkspace : leftCombo.SelectedItem as SessionEditWorkspace;
            };
            Func<List<SessionConversationInfo>> chosen = delegate
            {
                ListBox active = sessionEditActiveSide == 0 ? leftList : rightList;
                List<SessionConversationInfo> list = new List<SessionConversationInfo>();
                foreach (object o in active.SelectedItems) { SessionConversationInfo ci = o as SessionConversationInfo; if (ci != null) list.Add(ci); }
                return list;
            };

            var preview = Btn(T("预览与导出", "Preview & export"), delegate { });
            actions.Children.Add(preview);
            SearchShortcut(body, search);
            delete.SetResourceReference(Control.BackgroundProperty, "SurfaceBrush");
            delete.Foreground = Danger;
            var controls = setBusy;
            setBusy = busy => {
                controls(busy);
                filters.IsEnabled = dates.IsEnabled = panes.IsEnabled = preview.IsEnabled = !busy;
                compose.Visibility = busy || !browseSessions ? Visibility.Collapsed : Visibility.Visible;
            };
            void ArrangePanes()
            {
                var window = Window.GetWindow(body) as MainWindow;
                double available = window?.PageHost.ActualHeight ?? 540;
                var layout = SessionPaneLayout.For(browseSessions, panes.ActualWidth, available);
                bool wide = layout.Rail > 0;
                workspaceList.Visibility = wide ? Visibility.Visible : Visibility.Collapsed;
                panes.ColumnDefinitions[0].Width = new GridLength(layout.Rail);
                leftCombo.Visibility = wide ? Visibility.Collapsed : Visibility.Visible;
                reader.Margin = new Thickness(0, wide ? 6 : 36, 0, 0);
                reader.Height = leftList.Height = rightList.Height = workspaceList.Height = layout.Height;
            }
            Window parent = null;
            void ResizePanes(object sender, SizeChangedEventArgs e) => ArrangePanes();
            panes.SizeChanged += ResizePanes;
            body.Loaded += delegate
            {
                parent = Window.GetWindow(body);
                if (parent != null) parent.SizeChanged += ResizePanes;
                ArrangePanes();
            };
            body.Unloaded += delegate
            {
                if (parent != null) parent.SizeChanged -= ResizePanes;
                reading++;
            };
            void SetMode()
            {
                bool readingMode = browseSessions;
                if (!SessionPaneLayout.RestoreSelection(readingMode, sessionEditActiveSide, sessionEditSelected.Count))
                {
                    leftList.UnselectAll();
                    rightList.UnselectAll();
                    sessionEditActiveSide = 0;
                    sessionEditSelected.Clear();
                }
                leftList.SelectionMode = readingMode ? SelectionMode.Single : SelectionMode.Multiple;
                right.Visibility = copy.Visibility = move.Visibility = leftSelectAll.Visibility =
                    leftClear.Visibility = readingMode ? Visibility.Collapsed : Visibility.Visible;
                if (!readingMode) compose.SelectSession(null);
                summary.Visibility = readingMode ? Visibility.Collapsed : Visibility.Visible;
                reader.Visibility = recipient.Visibility = compose.Visibility = readingMode ? Visibility.Visible : Visibility.Collapsed;
                UpdateCount(leftList);
                UpdateCount(rightList);
                SyncRecipient();
                ArrangePanes();
                ReadSelection();
                Motion.Reveal(panes);
            }
            updateSessionMode = SetMode;
            SetMode();
            foreach (var list in new[] { leftList, rightList })
                list.PreviewKeyDown += (_, e) =>
                {
                    var button = e.Key == System.Windows.Input.Key.Delete ? delete : e.Key == System.Windows.Input.Key.Enter ? preview : null;
                    if (button == null || !button.IsEnabled || e.IsRepeat || list.SelectedItems.Count == 0) return;
                    e.Handled = true;
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                };
            preview.Click += async delegate
            {
                var selection = chosen();
                if (selection.Count != 1) { MessageBox.Show(T("请选择一个会话。", "Select one session.")); return; }
                var item = selection[0];
                var panel = new DockPanel { Margin = new Thickness(16) };
                var dialog = new Window { Title = item.Title ?? item.Id, Width = 740, Height = 560,
                    Owner = Application.Current.MainWindow, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = panel };
                Theme.StyleDialog(dialog);
                var export = Btn(T("导出…", "Export…"), delegate { });
                var tools = Btn(T("查看工具事件", "Tool events"), async delegate
                {
                    try
                    {
                        var output = await Task.Run(() => SessionTranscript.ToolPreview(item.LogPath));
                        var eventsWindow = new Window { Owner = dialog, Title = T("最近 100 条工具事件", "Last 100 tool events"), Width = 660, Height = 480,
                            WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = new TextBox { IsReadOnly = true,
                            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, TextWrapping = TextWrapping.Wrap, Padding = new Thickness(10),
                            Text = output.Length == 0 ? T("没有工具事件。", "No tool events.") : output } };
                        Theme.StyleDialog(eventsWindow);
                        eventsWindow.ShowDialog();
                    }
                    catch (Exception error) { MessageBox.Show(error.Message); }
                });
                DockPanel.SetDock(tools, Dock.Bottom);
                panel.Children.Add(tools);
                DockPanel.SetDock(export, Dock.Bottom);
                panel.Children.Add(export);
                var note = Hint(T("预览最近 100 条文本。Markdown 和 HTML 导出全部对话文本，JSON 包含完整事件，分享前请检查敏感信息。",
                    "Last 100 text messages. Markdown and HTML include all chat text. JSON includes full events. Check for secrets before sharing."));
                DockPanel.SetDock(note, Dock.Top);
                panel.Children.Add(note);
                var box = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
                panel.Children.Add(box);
                export.Click += async delegate
                {
                    var picker = new Microsoft.Win32.SaveFileDialog { Filter = "Markdown|*.md|HTML|*.html|JSON|*.json", FileName = "conversation", AddExtension = true };
                    if (picker.ShowDialog(dialog) != true) return;
                    export.IsEnabled = false;
                    try
                    {
                        string path = picker.FileName;
                        string format = new[] { ".md", ".html", ".json" }[picker.FilterIndex - 1];
                        if (!string.Equals(Path.GetExtension(path), format, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidOperationException(T("请选择匹配的扩展名。", "Choose the matching file extension."));
                        await Task.Run(() => File.WriteAllText(path, SessionTranscript.Format(item.LogPath, format)));
                        MessageBox.Show(T("已导出到 ", "Exported to ") + path);
                    }
                    catch (Exception ex) { MessageBox.Show(ex.Message); }
                    finally { export.IsEnabled = true; }
                };
                preview.IsEnabled = false;
                try
                {
                    var lines = await Task.Run(() => SessionRepairService.ReadRecentMessages(item.LogPath, 100));
                    box.Text = lines.Count == 0 ? T("无可读文本。", "No readable text.") :
                        string.Join("\n\n", lines.Select(m => m.Role + "\n" + m.Text));
                    if (CanCommit(controller)) dialog.ShowDialog();
                }
                finally { if (lease.IsCurrent) preview.IsEnabled = true; }
            };
            // Both selection direction and concrete IDs are frozen before the
            // dialog. A refreshed page cannot initiate another accepted write.
            async void RunSelected(SessionCommandKind kind)
            {
                if (state.Writes.IsBusy)
                {
                    MessageBox.Show(T("上一次会话写入仍在进行。", "A previous session edit is still running."));
                    return;
                }
                var planError = SessionCommandPlan.TryCreate(kind, fromWorkspace(), toWorkspace(),
                    chosen().Select(item => item.Id), out var plan);
                if (planError == SessionPlanError.MissingWorkspace || planError == SessionPlanError.EmptySelection)
                {
                    MessageBox.Show(T("请先选一个工作区，再多选至少一个会话（左边或右边都行）。",
                        "Choose a workspace and select at least one session (either side works)."));
                    return;
                }
                if (planError == SessionPlanError.SameWorkspace)
                {
                    MessageBox.Show(T("两边的工作区相同，不能复制或移动。", "Both sides show the same workspace."));
                    return;
                }
                if (!AllowCurrentWrite(controller)) return;
                bool copying = kind == SessionCommandKind.CopySelected;
                bool deleting = kind == SessionCommandKind.DeleteSelected;
                string title = copying ? T("复制会话", "Copy sessions") : deleting ?
                    T("删除会话", "Delete sessions") : T("移动会话", "Move sessions");
                string question = copying
                    ? T($"把选中的 {plan.Count} 个会话复制到工作区「{plan.TargetName}」？\n每个会话生成新 id，原会话保留。",
                        $"Copy {plan.Count} selected session(s) to \"{plan.TargetName}\"?\nEach gets a new id; the originals are kept.")
                    : deleting
                        ? T($"删除选中的 {plan.Count} 个会话？\n\n目录会移入备份目录（可以找回）：\n{service.BackupRoot}",
                            $"Delete {plan.Count} selected session(s)?\n\nTheir folders move to the backup folder (recoverable):\n{service.BackupRoot}")
                        : T($"把选中的 {plan.Count} 个会话移动到工作区「{plan.TargetName}」？",
                            $"Move {plan.Count} selected session(s) to \"{plan.TargetName}\"?");
                if (MessageBox.Show(question, title, MessageBoxButton.YesNo,
                    deleting ? MessageBoxImage.Warning : MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes ||
                    !CanCommit(controller)) return;
                using var write = BeginWrite(controller);
                if (write == null) return;
                setBusy(true);
                status.Text = (copying ? T("正在复制 ", "Copying ") : deleting ? T("正在删除 ", "Deleting ") :
                    T("正在移动 ", "Moving ")) + "0 / " + plan.Count + "…";
                IProgress<(int Done, int Total)> progress = new Progress<(int Done, int Total)>(p =>
                {
                    if (write.CanPublish && CanCommit(controller)) status.Text = $"{p.Done} / {p.Total}";
                });
                int completed = 0;
                string error = null;
                try
                {
                    completed = (await Task.Run(() => plan.Execute(service.EditConfirmedSessions,
                        (done, total) => progress.Report((done, total))))).Count;
                }
                catch (Exception ex) { error = ex.Message; }
                if (!write.CanPublish || !CanCommit(controller)) return;
                setBusy(false);
                if (error != null)
                    MessageBox.Show(T("会话操作未完成：", "Session edit did not complete: ") + error, title,
                        MessageBoxButton.OK, MessageBoxImage.Error);
                else MainWindow.Notify(copying ? T($"已复制 {completed} 个会话。", $"Copied {completed} sessions.") :
                    deleting ? T($"已删除 {completed} 个会话（移入备份目录）。", $"Deleted {completed} session(s) (moved to the backup folder).") :
                    T($"已移动 {completed} 个会话。", $"Moved {completed} sessions."));
                if (leftCombo.SelectedItem is SessionEditWorkspace leftWs) sessionEditSourceId = leftWs.Id;
                if (rightCombo.SelectedItem is SessionEditWorkspace rightWs) sessionEditTargetId = rightWs.Id;
                sessionEditSelected = copying && error == null ? new HashSet<string>(plan.SelectedIds) : new HashSet<string>();
                write.Dispose();
                if (CanCommit(controller)) refresh();
            }

            copy.Click += delegate { RunSelected(SessionCommandKind.CopySelected); };
            move.Click += delegate { RunSelected(SessionCommandKind.MoveSelected); };
            delete.Click += delegate { RunSelected(SessionCommandKind.DeleteSelected); };
            WireSessionDrag(leftList, rightList, move, copy);
            WireSessionDrag(rightList, leftList, move, copy);
            var dragHint = leftList.ToolTip;
            void UpdateDragHint() => leftList.ToolTip = browseSessions ? null : dragHint;
            UpdateDragHint();
            updateSessionMode += UpdateDragHint;

            loadLeft();
            loadRight();
            return Card(body);
        }

        private FrameworkElement BuildWorkspaceEditTab(DesktopController controller, Action refresh, SessionEditorService service, List<SessionEditWorkspace> workspaces, WrapPanel utilities)
        {
            if (PickSessionEditWorkspace(workspaces, sessionEditWsSourceId) == null) sessionEditWsSourceId = null;
            if (PickSessionEditWorkspace(workspaces, sessionEditWsTargetId) == null) sessionEditWsTargetId = null;

            StackPanel body = new StackPanel();
            body.Children.Add(Hint(T("单击选择，双击重命名，拖到另一张卡片选择目标。右键可收藏、迁移或重新关联目录。", "Select a card, double-click to rename, or drag to choose a target. Right-click to star, move or relink.")));

            WrapPanel cards = new WrapPanel { Orientation = Orientation.Horizontal };
            body.Children.Add(cards);

            TextBlock selectedText = new TextBlock { FontSize = 11, Foreground = Muted, Margin = new Thickness(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap };
            body.Children.Add(selectedText);

            WrapPanel actions = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            Button merge = Btn(T("合并（源 → 目标）", "Merge (source → target)"), delegate { }, true);
            Button copySessions = Btn(T("复制会话（源 → 目标）", "Copy sessions (source → target)"), delegate { });
            Button deleteWs = Btn(T("删除源工作区", "Delete source workspace"), delegate { });
            Button duplicate = Btn(T("复制工作区…", "Copy workspace…"), delegate { });
            actions.Children.Add(merge);
            actions.Children.Add(copySessions);
            actions.Children.Add(deleteWs);
            actions.Children.Add(duplicate);
            body.Children.Add(EditorFooter(actions, utilities));
            TextBlock status = new TextBlock { Text = "", FontSize = 11, Foreground = Muted, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
            body.Children.Add(status);
            body.Children.Add(new TextBlock { Text = T("工作区改变后需要重启 DSH 才会生效。复制工作区会把原目录整个复制到新目录（默认 <原目录> 副本）。", "Restart DSH after workspace changes. Copy workspace copies the whole directory to a new folder (default: <source> 副本)."), FontSize = 11, Foreground = Muted, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap });

            Button[] actionButtons = new Button[] { merge, copySessions, deleteWs, duplicate };
            Action<bool> setBusy = delegate(bool busy) { foreach (Button b in actionButtons) b.IsEnabled = !busy; };
            Func<SessionEditWorkspace, string> wsName = delegate(SessionEditWorkspace ws)
            {
                if (ws == null) return "";
                return string.IsNullOrEmpty(ws.Title) ? ws.Path : ws.Title;
            };
            Func<string, SessionEditWorkspace> find = delegate(string id) { return PickSessionEditWorkspace(workspaces, id); };
            Action updateSelectedText = delegate
            {
                SessionEditWorkspace s = find(sessionEditWsSourceId);
                SessionEditWorkspace t = find(sessionEditWsTargetId);
                selectedText.Text = T("源：", "Source: ") + (s == null ? T("未选择", "none") : wsName(s)) + "      " + T("目标：", "Target: ") + (t == null ? T("未选择", "none") : wsName(t));
            };
            updateSelectedText();

            Action<SessionEditWorkspace> rename = ws =>
            {
                var dialog = new Window {
                    Title = T("重命名工作区", "Rename workspace"), Width = 420,
                    Owner = Application.Current.MainWindow, SizeToContent = SizeToContent.Height,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false
                };
                Theme.StyleDialog(dialog);
                var panel = new StackPanel { Margin = new Thickness(18) };
                var input = new TextBox { Text = ws.Title, Margin = new Thickness(0, 12, 0, 12), Padding = new Thickness(6) };
                panel.Children.Add(Hint(T("仅修改显示名称，目录和会话保持不变。", "Only the display name changes. Files and sessions stay in place.")));
                panel.Children.Add(input);
                var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
                var save = Btn(T("保存", "Save"), () => dialog.DialogResult = true, true);
                save.IsDefault = true;
                save.IsEnabled = false;
                input.TextChanged += delegate { save.IsEnabled = input.Text.Trim().Length > 0 && input.Text.Trim() != ws.Title; };
                buttons.Children.Add(save);
                buttons.Children.Add(Btn(T("取消", "Cancel"), () => dialog.Close()));
                panel.Children.Add(buttons);
                dialog.Content = panel;
                dialog.Loaded += delegate { input.Focus(); input.SelectAll(); };
                if (dialog.ShowDialog() != true || !CanCommit(controller)) return;
                if (ManifestStore.DshProcessCount() > 0)
                {
                    MessageBox.Show(T("请先退出 DSH 再重命名。", "Close DSH before renaming."));
                    return;
                }
                using var write = BeginWrite(controller);
                if (write == null) return;
                try
                {
                    var plan = new WorkspaceChangePlan(WorkspaceChangeKind.Rename, ws, title: input.Text);
                    plan.Execute(WorkspaceChangeKind.Rename, (source, _, title) => { service.RenameWorkspace(source, title); return true; });
                }
                catch (Exception ex) { if (write.CanPublish) MessageBox.Show(ex.Message, dialog.Title); return; }
                write.Dispose();
                if (CanCommit(controller)) refresh();
            };
            async Task CheckJsonEncoding(string project, bool afterCopy)
            {
                var caption = T("检查 JSON 编码", "Check JSON encoding");
                try
                {
                    var files = await Task.Run(() => SessionEditorService.FindJsonBoms(project));
                    if (!CanCommit(controller)) return;
                    if (files.Count == 0)
                    {
                        if (!afterCopy) MessageBox.Show(T("未发现带 UTF-8 BOM 的项目 JSON。检查范围为 16 MiB 以内的 .json 文件，跳过链接、.git 和 node_modules。",
                            "No UTF-8 BOM found in project .json files up to 16 MiB. Links, .git and node_modules are excluded."), caption);
                        return;
                    }
                    var dialog = new Window { Title = caption, Width = 640, Height = 390, MinWidth = 420, MinHeight = 300,
                        Owner = Application.Current.MainWindow, WindowStartupLocation = WindowStartupLocation.CenterOwner };
                    Theme.StyleDialog(dialog);
                    var panel = new DockPanel { Margin = new Thickness(16) };
                    void DockItem(UIElement item, Dock side) { DockPanel.SetDock(item, side); panel.Children.Add(item); }
                    DockItem(Theme.DialogHeader(dialog, Theme.DialogTitle(caption, "repair")), Dock.Top);
                    DockItem(Hint(T($"发现 {files.Count} 个带 UTF-8 BOM 的 JSON 文件，可能导致 DSH 解析失败。请选择要修复的文件。移除 BOM 后仍无法解析的文件仅供查看。",
                        $"{files.Count} JSON files have a UTF-8 BOM that can prevent parsing. Select one to repair. Files that would still fail to parse are read-only.")), Dock.Top);
                    var list = new ListBox { Margin = new Thickness(0, 10, 0, 10) };
                    var repair = Btn(T("备份并移除 BOM", "Back up and remove BOM"), delegate { });
                    repair.IsEnabled = false;
                    DockItem(repair, Dock.Bottom);
                    foreach (var file in files)
                        list.Items.Add(new ListBoxItem { Tag = file, ToolTip = file.Path,
                            Content = (file.Hash == null ? T("[仅查看] ", "[Read only] ") : "") + Path.GetRelativePath(project, file.Path) });
                    list.SelectionChanged += delegate { repair.IsEnabled = (list.SelectedItem as ListBoxItem)?.Tag is JsonBomFile { Hash: not null }; };
                    repair.Click += delegate {
                        if (list.SelectedItem is not ListBoxItem { Tag: JsonBomFile file } row || !AllowCurrentWrite(controller)) return;
                        if (MessageBox.Show(dialog, file.Path + "\n\n" + T("备份此文件并只移除开头的 3 个 BOM 字节？",
                            "Back up this file and remove only the first three BOM bytes?"), caption, MessageBoxButton.YesNo,
                            MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes || !CanCommit(controller)) return;
                        using var write = BeginWrite(controller);
                        if (write == null) return;
                        try
                        {
                            var backup = service.RepairJsonBom(project, file);
                            list.Items.Remove(row);
                            MessageBox.Show(dialog, T("已移除 BOM。备份位置", "BOM removed. Backup saved in") + "\n" + backup, caption);
                            if (list.Items.Count == 0) dialog.Close();
                        }
                        catch (Exception ex) { MessageBox.Show(dialog, ex.Message, caption); }
                    };
                    panel.Children.Add(list);
                    dialog.Content = Theme.DialogFrame(panel);
                    dialog.ShowDialog();
                }
                catch (Exception ex) { MessageBox.Show(T("编码检查未完成。", "Encoding check incomplete. ") + ex.Message, caption); }
            }

            bool ConfirmPartialCopy(SessionEditWorkspace ws, int available, string[] issues)
            {
                return Application.Current.Dispatcher.Invoke(() => {
                    if (!lease.IsCurrent) return false;
                    var dialog = new Window { Title = T("部分会话无法复制", "Some sessions cannot be copied"),
                        Width = 640, Height = 410, MinWidth = 440, MinHeight = 310, Owner = Application.Current.MainWindow,
                        WindowStartupLocation = WindowStartupLocation.CenterOwner };
                    Theme.StyleDialog(dialog);
                    var panel = new DockPanel { Margin = new Thickness(16) };
                    void DockItem(UIElement item, Dock side) { DockPanel.SetDock(item, side); panel.Children.Add(item); }
                    DockItem(Theme.DialogHeader(dialog, Theme.DialogTitle(dialog.Title, "repair")), Dock.Top);
                    DockItem(Hint(T($"可复制 {available} 条，跳过 {issues.Length} 条。源工作区、索引记录和日志均保留。",
                        $"{available} available, {issues.Length} skipped. Source records and logs will be kept.")), Dock.Top);
                    var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
                    var cancel = Btn(T("取消", "Cancel"), () => dialog.DialogResult = false);
                    cancel.IsCancel = true;
                    cancel.IsDefault = true;
                    buttons.Children.Add(cancel);
                    buttons.Children.Add(Btn(available == 0 ? T("仅复制项目文件", "Copy project files only")
                        : T("跳过异常会话并复制", "Skip unavailable and copy"), () => dialog.DialogResult = true));
                    DockItem(buttons, Dock.Bottom);
                    panel.Children.Add(new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 10, 0, 10),
                        Text = Path.Combine(service.DshHome, "sessions", SessionEditorService.EncodeWorkspacePath(ws.Path)) +
                            "\n\n" + string.Join("\n", issues) });
                    dialog.Content = Theme.DialogFrame(panel);
                    return CanCommit(controller) && dialog.ShowDialog() == true && CanCommit(controller);
                });
            }
            bool ConfirmProjectDestination(string target)
            {
                if (!CanCommit(controller)) return false;
                if (!WorkspaceChangePlan.InsideInstallation(target, DshEnvironment.Executable)) return true;
                return MessageBox.Show(
                    T("目标位于 DSH 安装目录内。更新 DSH 时，整个目录可能被替换，项目文件可能丢失。建议选择其他位置。仍要继续吗？",
                      "DSH updates can replace the entire installation folder, including these project files. Choose another location if possible. Continue anyway?") +
                    "\n\n" + Path.GetFullPath(target), T("确认安装目录内的工作区", "Workspace inside DSH installation"),
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes && CanCommit(controller);
            }
            async void RunDuplicate(SessionEditWorkspace ws)
            {
                if (ws == null || !AllowCurrentWrite(controller)) return;
                if (!AskWorkspaceCopySettings(ws.Title, ws.Path, out string title, out string dir) || !CanCommit(controller)) return;
                var plan = new WorkspaceChangePlan(WorkspaceChangeKind.Duplicate, ws, dir, title);
                string name = string.IsNullOrEmpty(plan.SourceTitle) ? plan.SourcePath : plan.SourceTitle;
                if (MessageBox.Show(T($"把工作区「{name}」的整个目录复制到：\n{plan.Destination}\n\n然后新建工作区「{plan.NewTitle}」并把 {plan.SourceCount} 个会话全部复制过去（新 id，cwd 改为新目录）。\n目录可能很大，继续？",
                    $"Copy the whole directory of \"{name}\" to:\n{plan.Destination}\n\nThen create workspace \"{plan.NewTitle}\" and copy {plan.SourceCount} sessions (new ids, cwd = new folder). The directory can be large. Continue?"),
                    T("复制工作区", "Copy workspace"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes ||
                    !ConfirmProjectDestination(plan.Destination)) return;
                using var write = BeginWrite(controller);
                if (write == null) return;
                setBusy(true);
                status.Text = T("正在复制工作区…", "Copying workspace…");
                IProgress<(int Done, int Total)> progress = new Progress<(int Done, int Total)>(p =>
                {
                    if (write.CanPublish && CanCommit(controller))
                        status.Text = T("正在复制工作区 ", "Copying workspace ") + p.Done + " / " + p.Total + "…";
                });
                SessionEditResult result = null;
                string error = null;
                int skipped = 0;
                try
                {
                    result = await Task.Run(() => plan.Execute(WorkspaceChangeKind.Duplicate, (source, destination, newTitle) =>
                        service.DuplicateConfirmedWorkspace(source, newTitle, destination,
                            (done, total) => progress.Report((done, total)),
                            (count, issues) => { skipped = issues.Length; return ConfirmPartialCopy(plan.SourceSnapshot, count, issues); })));
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { error = ex.Message; }
                if (!write.CanPublish || !CanCommit(controller)) return;
                setBusy(false);
                if (error != null) { status.Text = T("复制工作区失败。", "Copy workspace failed."); MessageBox.Show(error, T("复制工作区失败", "Copy workspace failed"), MessageBoxButton.OK, MessageBoxImage.Error); return; }
                if (result == null) { status.Text = T("已取消复制。", "Copy cancelled."); return; }
                MessageBox.Show(T($"已复制工作区「{plan.NewTitle}」，会话 {result.Count} 条，跳过 {skipped} 条。\n新目录：{plan.Destination}",
                    $"Copied workspace \"{plan.NewTitle}\". {result.Count} sessions copied, {skipped} skipped.\nNew folder: {plan.Destination}"), T("复制完成", "Copy complete"));
                sessionEditWsSourceId = result.NewWorkspaceId;
                sessionEditWsTargetId = null;
                write.Dispose();
                // Keep the confirmed view alive for the optional BOM review;
                // the new view is created only once that separate action settles.
                if (CanCommit(controller)) await CheckJsonEncoding(plan.Destination, true);
                if (CanCommit(controller)) refresh();
            }
            Action<SessionEditWorkspace> startDuplicate = ws => RunDuplicate(ws);

            async void RunWorkspace(SessionCommandKind kind, SessionEditWorkspace from, SessionEditWorkspace to)
            {
                if (state.Writes.IsBusy) { MessageBox.Show(T("上一次会话写入仍在进行。", "A previous session edit is still running.")); return; }
                var issue = SessionCommandPlan.TryCreate(kind, from, to, null, out var plan);
                if (issue == SessionPlanError.MissingWorkspace)
                {
                    if (kind != SessionCommandKind.DeleteWorkspace)
                        MessageBox.Show(T("先选源工作区和目标工作区（点卡片；或把一个卡片拖到另一个上）。",
                            "Pick a source and target workspace (click a card, or drag one card onto another)."));
                    return;
                }
                if (issue == SessionPlanError.SameWorkspace)
                { MessageBox.Show(T("源和目标不能是同一个工作区。", "Source and target must differ.")); return; }
                if (!AllowCurrentWrite(controller)) return;
                bool deleting = kind == SessionCommandKind.DeleteWorkspace;
                bool copying = kind == SessionCommandKind.CopyWorkspace;
                string title = deleting ? T("删除工作区", "Delete workspace") :
                    copying ? T("复制会话", "Copy sessions") : T("合并工作区", "Merge workspace");
                string question = deleting
                    ? T($"删除工作区「{plan.SourceName}」及它的 {plan.Count} 个会话？\n\n会话目录会移入备份目录（可以找回），工作区记录和它的会话列表会被删掉。",
                        $"Delete workspace \"{plan.SourceName}\" and its {plan.Count} sessions?\n\nSession folders move to recoverable backup; the workspace record is removed.")
                    : copying
                        ? T($"把工作区「{plan.SourceName}」的全部 {plan.Count} 个会话复制到「{plan.TargetName}」？\n每个会话生成新的 id，源工作区保留。",
                            $"Copy all {plan.Count} sessions of \"{plan.SourceName}\" into \"{plan.TargetName}\"?\nEach gets a new id; the source workspace is kept.")
                        : T($"合并工作区「{plan.SourceName}」到「{plan.TargetName}」？\n\n源工作区的 {plan.Count} 个会话会全部移到目标工作区，然后删除源工作区（源工作区记录会被删掉）。",
                            $"Merge \"{plan.SourceName}\" into \"{plan.TargetName}\"?\n\nAll {plan.Count} sessions move and the source workspace record is removed.");
                if (MessageBox.Show(question, title, MessageBoxButton.YesNo, copying ? MessageBoxImage.Question :
                    MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes || !CanCommit(controller)) return;
                using var write = BeginWrite(controller);
                if (write == null) return;
                setBusy(true);
                status.Text = deleting ? T("正在删除工作区…", "Deleting workspace…") :
                    copying ? T("正在复制会话…", "Copying sessions…") : T("正在合并工作区…", "Merging workspace…");
                IProgress<(int Done, int Total)> progress = new Progress<(int Done, int Total)>(p =>
                {
                    if (write.CanPublish && CanCommit(controller))
                        status.Text = T("正在处理 ", "Working ") + p.Done + " / " + p.Total + "…";
                });
                int skipped = 0;
                SessionEditResult result = null;
                string error = null;
                try
                {
                    result = await Task.Run(() => plan.Execute(service.EditConfirmedSessions,
                        (done, total) => progress.Report((done, total)),
                        (available, issues) => { skipped = issues.Length; return ConfirmPartialCopy(plan.SourceSnapshot, available, issues); }));
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { error = ex.Message; }
                if (!write.CanPublish || !CanCommit(controller)) return;
                setBusy(false);
                if (error != null) { status.Text = T("操作失败。", "Workspace edit failed."); MessageBox.Show(error, title, MessageBoxButton.OK, MessageBoxImage.Error); return; }
                if (result == null) { status.Text = T("已取消操作。", "Workspace edit cancelled."); return; }
                string doneText = deleting
                    ? T($"工作区已删除，连同 {result.Count} 个会话（会话已移入备份）。", $"Workspace deleted with {result.Count} sessions (moved to backup).")
                    : copying
                        ? T($"已复制 {result.Count} 条会话到「{plan.TargetName}」，跳过 {skipped} 条。", $"Copied {result.Count} sessions to \"{plan.TargetName}\", skipped {skipped}.")
                        : T($"已合并 {result.Count} 个会话，「{plan.SourceName}」已删除。", $"Merged {result.Count} sessions; \"{plan.SourceName}\" removed.");
                MessageBox.Show(doneText, title);
                if (deleting)
                {
                    if (sessionEditWsSourceId == plan.SourceId) sessionEditWsSourceId = null;
                    if (sessionEditWsTargetId == plan.SourceId) sessionEditWsTargetId = null;
                }
                else if (!copying)
                {
                    sessionEditWsSourceId = plan.TargetId;
                    sessionEditWsTargetId = null;
                }
                write.Dispose();
                if (CanCommit(controller)) refresh();
            }

            Action<SessionEditWorkspace> deleteWorkspace = ws => RunWorkspace(SessionCommandKind.DeleteWorkspace, ws, null);
            merge.Click += delegate { RunWorkspace(SessionCommandKind.MergeWorkspace, find(sessionEditWsSourceId), find(sessionEditWsTargetId)); };
            copySessions.Click += delegate { RunWorkspace(SessionCommandKind.CopyWorkspace, find(sessionEditWsSourceId), find(sessionEditWsTargetId)); };

            deleteWs.Click += delegate { deleteWorkspace(find(sessionEditWsSourceId)); };
            duplicate.Click += delegate { startDuplicate(find(sessionEditWsSourceId)); };

            Action updateCards = updateSelectedText;
            string draggingWorkspace = null;
            DragPreview workspacePreview = null;
            cards.AllowDrop = true;
            var browser = new WorkspaceBrowser(body, cards, service, lease);
            foreach (SessionEditWorkspace ws in workspaces)
            {
                SessionEditWorkspace cardWs = ws;
                bool isSource = ws.Id == sessionEditWsSourceId;
                bool isTarget = ws.Id == sessionEditWsTargetId;
                Border card = new Border
                {
                    Width = 230,
                    Height = 94,
                    Margin = new Thickness(0, 0, 10, 10),
                    Padding = new Thickness(10, 8, 10, 8),
                    BorderBrush = Line,
                    BorderThickness = new Thickness(2),
                    CornerRadius = new CornerRadius(4),
                    Background = (Brush)Application.Current.FindResource("SurfaceBrush"),
                    AllowDrop = true,
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                void UpdateCardAppearance()
                {
                    bool selected = cardWs.Id == sessionEditWsSourceId || cardWs.Id == sessionEditWsTargetId;
                    card.SetResourceReference(Border.BorderBrushProperty,
                        selected || card.IsMouseOver || card.IsKeyboardFocusWithin ? "AccentInkBrush" : "LineBrush");
                    card.SetResourceReference(Border.BackgroundProperty, selected ? "RowSelection" : "SurfaceBrush");
                }
                card.MouseEnter += (_, _) => UpdateCardAppearance();
                card.MouseLeave += (_, _) => UpdateCardAppearance();
                card.IsKeyboardFocusWithinChanged += (_, _) => UpdateCardAppearance();
                UpdateCardAppearance();
                StackPanel content = new StackPanel();
                content.Children.Add(new TextBlock
                {
                    Text = (isSource ? "【源】" : "") + (isTarget ? "【目标】" : "") + (string.IsNullOrEmpty(ws.Title) ? "（无标题）" : ws.Title),
                    FontSize = 14,
                    FontWeight = FontWeights.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                content.Children.Add(new TextBlock
                {
                    Text = ws.SessionCount + T(" 个会话 · ", " sessions · ") + ws.Path,
                    FontSize = 10,
                    Foreground = Muted,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 3, 0, 0)
                });
                card.Focusable = true;
                updateCards += () =>
                {
                    bool source = cardWs.Id == sessionEditWsSourceId;
                    bool target = cardWs.Id == sessionEditWsTargetId;
                    UpdateCardAppearance();
                    ((TextBlock)content.Children[0]).Text = (source ? T("【源】", "[Source] ") : target ? T("【目标】", "[Target] ") : "")
                        + (string.IsNullOrEmpty(cardWs.Title) ? T("（无标题）", "(Untitled)") : cardWs.Title);
                };
                card.ToolTip = ws.Path;
                var pathLabel = (TextBlock)content.Children[1];
                if (string.IsNullOrWhiteSpace(ws.Path))
                    pathLabel.Text = T("未配置目录", "No directory configured");
                card.Child = content;

                Point dragStart = new Point(0, 0);
                bool mouseDown = false;
                bool dragStarted = false;
                card.MouseLeftButtonDown += delegate(object sender, System.Windows.Input.MouseButtonEventArgs e)
                {
                    card.Focus();
                    if (e.ClickCount == 2 && cardWs.Id == sessionEditWsSourceId)
                    {
                        mouseDown = false;
                        e.Handled = true;
                        rename(cardWs);
                        return;
                    }
                    dragStart = e.GetPosition(card); mouseDown = card.CaptureMouse(); dragStarted = false;
                    e.Handled = mouseDown;
                };
                card.MouseMove += delegate(object sender, System.Windows.Input.MouseEventArgs e)
                {
                    if (!mouseDown || e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) return;
                    Point now = e.GetPosition(card);
                    if (Math.Abs(now.X - dragStart.X) < 6 && Math.Abs(now.Y - dragStart.Y) < 6) return;
                    mouseDown = false;
                    dragStarted = true;
                    card.ReleaseMouseCapture();
                    draggingWorkspace = cardWs.Id;
                    workspacePreview = DragPreview.Create(card);
                    void Drag() => DragDrop.DoDragDrop(card, new DataObject("DSHToolbox.Workspace", cardWs.Id), DragDropEffects.Move);
                    try { if (workspacePreview != null) workspacePreview.Run(Drag, card); else Drag(); }
                    finally { draggingWorkspace = null; workspacePreview = null; }
                };
                card.MouseLeftButtonUp += delegate(object sender, System.Windows.Input.MouseButtonEventArgs e)
                {
                    if (dragStarted) { dragStarted = false; return; }
                    if (!mouseDown) return;
                    mouseDown = false;
                    card.ReleaseMouseCapture();
                    e.Handled = true;
                    if (!new Rect(card.RenderSize).Contains(e.GetPosition(card))) return;
                    sessionEditWsSourceId = cardWs.Id;
                    if (sessionEditWsTargetId == cardWs.Id) sessionEditWsTargetId = null;
                    updateCards();
                };
                card.LostMouseCapture += (_, _) => mouseDown = false;
                bool CanDrop(DragEventArgs e) => draggingWorkspace != null && draggingWorkspace != cardWs.Id
                    && Equals(e.Data.GetData("DSHToolbox.Workspace"), draggingWorkspace);
                card.DragOver += (_, e) =>
                {
                    e.Effects = CanDrop(e) ? DragDropEffects.Move : DragDropEffects.None;
                    if (e.Effects == DragDropEffects.Move) workspacePreview?.Highlight(card);
                    e.Handled = true;
                };
                card.Drop += (_, e) =>
                {
                    if (!CanDrop(e)) return;
                    sessionEditWsSourceId = draggingWorkspace;
                    sessionEditWsTargetId = cardWs.Id;
                    e.Handled = true;
                    updateCards();
                };

                ContextMenu menu = new ContextMenu();
                MenuItem miSource = new MenuItem { Header = T("设为源工作区", "Set as source") };
                miSource.Click += delegate { sessionEditWsSourceId = cardWs.Id; if (sessionEditWsTargetId == cardWs.Id) sessionEditWsTargetId = null; updateCards(); };
                MenuItem miTarget = new MenuItem { Header = T("设为目标工作区", "Set as target") };
                miTarget.Click += delegate { sessionEditWsTargetId = cardWs.Id; if (sessionEditWsSourceId == cardWs.Id) sessionEditWsSourceId = null; updateCards(); };
                MenuItem miDuplicate = new MenuItem { Header = T("复制工作区…", "Copy workspace…") };
                miDuplicate.Click += delegate { startDuplicate(cardWs); };
                MenuItem miDelete = new MenuItem { Header = T("删除工作区", "Delete workspace") };
                miDelete.Click += delegate { deleteWorkspace(cardWs); };
                var miRename = new MenuItem { Header = T("重命名…", "Rename…"), InputGestureText = "F2" };
                miRename.Click += delegate { rename(cardWs); };
                menu.Items.Add(miRename);
                var jsonCheck = new MenuItem { Header = T("检查 JSON 编码…", "Check JSON encoding…") };
                jsonCheck.Click += async delegate { await CheckJsonEncoding(cardWs.Path, false); };
                menu.Items.Add(jsonCheck);
                var relink = new MenuItem { Header = T("重新关联目录…", "Relink directory…") };
                relink.Click += async delegate
                {
                    if (ManifestStore.DshProcessCount() > 0) { MessageBox.Show(T("请先退出 DSH。", "Close DSH first.")); return; }
                    var picker = new Microsoft.Win32.OpenFolderDialog();
                    if (picker.ShowDialog() != true || !CanCommit(controller)) return;
                    string folder = picker.FolderName;
                    if (MessageBox.Show(cardWs.Path + "\n→ " + folder + "\n\n" + cardWs.SessionCount +
                        T(" 个会话将复制到新路径对应的存储位置。保留原会话，不移动项目文件。继续？",
                          " sessions will be copied to the new session store. Originals and project files stay in place. Continue?"),
                        relink.Header.ToString(), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes || !ConfirmProjectDestination(folder)) return;
                    var plan = new WorkspaceChangePlan(WorkspaceChangeKind.Relink, cardWs, folder);
                    using var write = BeginWrite(controller);
                    if (write == null) return;
                    setBusy(true);
                    cards.IsEnabled = false;
                    status.Text = T("正在重新关联…", "Relinking…");
                    try
                    {
                        string backup = await Task.Run(() => plan.Execute(WorkspaceChangeKind.Relink,
                            (source, destination, _) => service.RelinkWorkspace(source, destination)));
                        if (!write.CanPublish || !CanCommit(controller)) return;
                        MessageBox.Show(T("已重新关联。索引备份位于\n", "Relinked. Index backup at\n") + backup);
                        cards.IsEnabled = true; setBusy(false); status.Text = "";
                        write.Dispose();
                        refresh();
                    }
                    catch (Exception ex) { if (write.CanPublish && CanCommit(controller)) MessageBox.Show(ex.Message, relink.Header.ToString()); }
                    finally { if (write.CanPublish && CanCommit(controller)) { cards.IsEnabled = true; setBusy(false); status.Text = ""; } }
                };
                menu.Items.Add(relink);
                var migrate = new MenuItem { Header = T("迁移项目文件与会话…", "Move project and sessions…") };
                migrate.Click += async delegate
                {
                    if (!Directory.Exists(cardWs.Path)) { MessageBox.Show(T("目录不可访问，请用重新关联。", "Folder unavailable. Use Relink instead.")); return; }
                    var picker = new Microsoft.Win32.OpenFolderDialog { Title = T("选择新的父目录", "Choose a new parent folder") };
                    if (picker.ShowDialog() != true || !CanCommit(controller)) return;
                    string parent = picker.FolderName;
                    string target = Path.Combine(parent, Path.GetFileName(Path.TrimEndingDirectorySeparator(cardWs.Path)));
                    if (MessageBox.Show(cardWs.Path + "\n→ " + target + "\n\n" + cardWs.SessionCount +
                        T(" 个会话。请先关闭项目和 DSH。原目录将移到新位置，跨盘时保留原文件副本。继续？",
                        " sessions. Close the project and DSH first. The project folder will move. Cross-drive moves retain a copy. Continue?"),
                        migrate.Header.ToString(), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes || !ConfirmProjectDestination(target)) return;
                    var plan = new WorkspaceChangePlan(WorkspaceChangeKind.Migrate, cardWs, parent);
                    using var write = BeginWrite(controller);
                    if (write == null) return;
                    using var cancelMove = new CancellationTokenSource();
                    var stop = Btn(T("取消复制", "Cancel copy"), cancelMove.Cancel);
                    actions.Children.Add(stop);
                    cards.IsEnabled = false;
                    setBusy(true);
                    status.Text = T("迁移并校验中…", "Moving and verifying…");
                    try
                    {
                        var result = await Task.Run(() => plan.Execute(WorkspaceChangeKind.Migrate,
                            (source, destination, _) => service.MigrateWorkspace(source, destination, cancelMove.Token)));
                        if (!write.CanPublish || !CanCommit(controller)) return;
                        MessageBox.Show(T("迁移完成。索引备份位于\n", "Moved. Index backup at\n") + result.Backup +
                            (result.Archive == null ? "" : T("\n原项目副本\n", "\nOriginal project copy\n") + result.Archive));
                        actions.Children.Remove(stop); cards.IsEnabled = true; setBusy(false); status.Text = "";
                        write.Dispose();
                        refresh();
                    }
                    catch (OperationCanceledException) { if (write.CanPublish && CanCommit(controller)) MessageBox.Show(T("已取消迁移。", "Move cancelled.")); }
                    catch (Exception ex) { if (write.CanPublish && CanCommit(controller)) MessageBox.Show(ex.Message, migrate.Header.ToString()); }
                    finally { if (write.CanPublish && CanCommit(controller)) { actions.Children.Remove(stop); cards.IsEnabled = true; setBusy(false); status.Text = ""; } }
                };
                menu.Items.Add(migrate);
                menu.Items.Add(miSource);
                menu.Items.Add(miTarget);
                menu.Items.Add(new Separator());
                menu.Items.Add(miDuplicate);
                menu.Items.Add(miDelete);
                card.ContextMenu = menu;
                card.Focusable = true;
                card.KeyDown += (_, e) =>
                {
                    if (e.IsRepeat) return;
                    if (e.Key == System.Windows.Input.Key.F2) { e.Handled = true; rename(cardWs); }
                    if (e.Key == System.Windows.Input.Key.Delete) { e.Handled = true; deleteWorkspace(cardWs); }
                };
                browser.Register(cardWs, card, content, menu, pathLabel);
            }
            browser.Start();

            return Card(body);
        }

        private static bool AskWorkspaceCopySettings(string sourceTitle, string sourcePath, out string newTitle, out string newDir)
        {
            string path = (sourcePath ?? "").TrimEnd('\\', '/');
            string leaf = Path.GetFileName(path);
            string parent = Path.GetDirectoryName(path);
            string defaultTitle = string.IsNullOrEmpty(sourceTitle) ? leaf : sourceTitle;
            string defaultDir = Path.Combine(string.IsNullOrEmpty(parent) ? path : parent, leaf + " 副本");
            newTitle = defaultTitle + " 副本";
            newDir = defaultDir;
            string titleValue = newTitle;
            string dirValue = newDir;

            Window dialog = new Window
            {
                Title = T("复制工作区", "Copy workspace"),
                Width = 560,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                Background = (Brush)Application.Current.FindResource("SurfaceBrush"),
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI")
            };
            Theme.StyleDialog(dialog);
            if (Application.Current != null && Application.Current.MainWindow != null)
                dialog.Owner = Application.Current.MainWindow;

            StackPanel panel = new StackPanel { Margin = new Thickness(16) };
            panel.Children.Add(new TextBlock
            {
                Text = T("把原目录整个复制到新目录，再新建一条工作区记录（新路径）并复制全部会话。", "Copy the whole original folder to a new folder, create a new workspace record (new path) and copy all sessions."),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Foreground = Muted,
                Margin = new Thickness(0, 0, 0, 10)
            });
            panel.Children.Add(new TextBlock { Text = T("新工作区名称", "New workspace name"), FontSize = 11, Foreground = Muted, Margin = new Thickness(0, 0, 0, 2) });
            TextBox titleBox = new TextBox { Text = defaultTitle + " 副本", Height = 30, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(6, 0, 6, 0) };
            panel.Children.Add(titleBox);
            panel.Children.Add(new TextBlock { Text = T("新目录", "New folder"), FontSize = 11, Foreground = Muted, Margin = new Thickness(0, 8, 0, 2) });
            Grid dirRow = new Grid();
            dirRow.ColumnDefinitions.Add(new ColumnDefinition());
            dirRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBox dirBox = new TextBox { Text = defaultDir, Height = 30, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(6, 0, 6, 0) };
            Grid.SetColumn(dirBox, 0);
            dirRow.Children.Add(dirBox);
            Button browse = new Button { Content = T("浏览…", "Browse…"), Height = 30, MinWidth = 72, Margin = new Thickness(6, 0, 0, 0) };
            Grid.SetColumn(browse, 1);
            dirRow.Children.Add(browse);
            panel.Children.Add(dirRow);
            browse.Click += delegate
            {
                var picker = new Microsoft.Win32.OpenFolderDialog();
                picker.Title = T("选择父目录（会在里面创建新目录）", "Pick a parent folder (a new folder is created inside)");
                try { picker.InitialDirectory = Path.GetDirectoryName(dirBox.Text); } catch { }
                if (picker.ShowDialog(dialog) == true)
                {
                    string leafName = Path.GetFileName((dirBox.Text ?? "").TrimEnd('\\', '/'));
                    if (string.IsNullOrEmpty(leafName)) leafName = leaf + " 副本";
                    dirBox.Text = Path.Combine(picker.FolderName, leafName);
                }
            };
            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            Button ok = new Button { Content = T("复制", "Copy"), Width = 84, Height = 30, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
            Button cancel = new Button { Content = T("取消", "Cancel"), Width = 84, Height = 30, IsCancel = true };
            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);
            panel.Children.Add(buttons);
            ok.Click += delegate
            {
                string t = (titleBox.Text ?? "").Trim();
                string d = (dirBox.Text ?? "").Trim();
                if (t.Length == 0) { MessageBox.Show(dialog, T("请输入新工作区名称。", "Enter the new workspace name.")); return; }
                if (d.Length == 0) { MessageBox.Show(dialog, T("请输入新目录。", "Enter the new folder.")); return; }
                try { d = Path.GetFullPath(d); } catch (Exception error) { MessageBox.Show(dialog, error.Message); return; }
                titleValue = t;
                dirValue = d;
                dialog.DialogResult = true;
            };
            dialog.Content = panel;
            bool acknowledged = dialog.ShowDialog() == true;
            if (acknowledged) { newTitle = titleValue; newDir = dirValue; }
            return acknowledged;
        }
    }
}
