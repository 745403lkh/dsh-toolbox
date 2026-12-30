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
    internal static class BackupPage
    {
        private static readonly PageStates<object> Views = new();
        internal static FrameworkElement Create(DesktopController controller, Action refresh)
        {
            var (_, lease) = Views.Begin(controller, controller.Store?.ProfileDir);
            var model = new BackupPageModel(lease);
            StackPanel page = Page();
            page.Unloaded += (_, _) => lease.End();
            string profile = controller.Store == null ? null : controller.Store.ProfileDir;
            if (string.IsNullOrEmpty(profile))
            {
                page.Children.Add(Card(new TextBlock { Text = T("未找到 profile，无法备份。", "Profile not found; cannot back up."), Foreground = Danger }));
                return page;
            }

            FullBackupService service = new FullBackupService(profile, FullBackupService.DetectDshHome(profile));
            if (service.HasPendingRestore)
            {
                var pending = new StackPanel();
                pending.Children.Add(Hint(T("检测到上次全量备份恢复未结束。请切回原配置并退出 DSH，核对恢复记录。本配置和工作区写入已暂停。",
                    "An interrupted full-backup restore is pending. Return to the original profile and close DSH. Writes to this profile and workspace data are paused.")));
                Button recover = null;
                recover = Btn(T("检查并恢复上次操作", "Verify and recover previous restore"), async delegate
                {
                    if (!FeaturePageRules.CanCommit(lease, profile, controller.Store?.ProfileDir)) return;
                    if (ManifestStore.DshProcessCount() != 0) { MessageBox.Show(T("请先退出 DSH。", "Close DSH first.")); return; }
                    if (MessageBox.Show(T("只在文件与恢复记录一致时恢复，冲突文件及安全副本会保留。继续吗？",
                        "Recover only matching files and retain conflicting files and safety copies. Continue?"),
                        T("恢复记录", "Restore recovery"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes ||
                        !FeaturePageRules.CanCommit(lease, profile, controller.Store?.ProfileDir)) return;
                    recover.IsEnabled = false;
                    try
                    {
                        bool committed = await Task.Run(service.RecoverPendingRestore);
                        if (!lease.IsCurrent) return;
                        MainWindow.Notify(committed ? T("已核实上次恢复完成。", "Previous restore was verified.")
                            : T("已恢复操作前的文件状态。", "Files were rolled back to their previous state."));
                        refresh();
                    }
                    catch (Exception error)
                    {
                        if (lease.IsCurrent) MessageBox.Show(error.Message, T("请检查恢复记录", "Check recovery record"));
                    }
                    finally { if (lease.IsCurrent) recover.IsEnabled = true; }
                }, true);
                pending.Children.Add(recover);
                page.Children.Add(Card(pending));
                return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            }
            var workspaces = new List<WorkspaceEntry>();
            StackPanel head = new StackPanel();
            try { workspaces = FullBackupService.ReadWorkspaces(profile); }
            catch (InvalidDataException error)
            {
                head.Children.Add(Hint(T("工作区索引损坏，仍可恢复配置。", "Invalid workspace index. Configuration recovery remains available.") + " " + error.Message));
            }
            head.Children.Add(Heading(T("DSH 全量备份", "DSH full backup")));
            head.Children.Add(Hint(T("配置、会话、附件、插件数据和可选工作区。默认不包含 node_modules、runtime、浏览器 engine 和缓存。", "Configuration, sessions, attachments, plugin data and optional workspaces. node_modules, runtime, browser engine and caches are excluded by default.")));
            head.Children.Add(new TextBlock { Text = T("不包含凭据文件 .credentials.yaml。", ".credentials.yaml is not included in this release."), Foreground = Muted, FontSize = 12, Margin = new Thickness(0, 2, 0, 0) });
            head.Children.Add(new TextBlock { Text = T("备份位置：", "Backup location: ") + service.BackupRoot, ToolTip = service.BackupRoot, Foreground = Muted, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 4, 0, 10) });
            BackupSchedule schedule;
            try { schedule = BackupSchedule.Load(); }
            catch (Exception error) { schedule = new BackupSchedule(); head.Children.Add(Hint(error.Message)); }
            head.Children.Add(Btn(T("定时配置快照…", "Schedule snapshots…"), delegate
            {
                if (!FeaturePageRules.CanCommit(lease, profile, controller.Store?.ProfileDir)) return;
                try { BackupSchedule.Configure(profile); refresh(); }
                catch (Exception error) { MessageBox.Show(error.Message); }
            }));
            if (schedule.Hours > 0)
                head.Children.Add(Hint(T($"每 {schedule.Hours} 小时 · DSH 关闭后执行 · ", $"Every {schedule.Hours} hours · when DSH is closed · ") + schedule.Profile + " → " + schedule.Folder));
            if (BackupSchedule.LastError != null) head.Children.Add(Hint(BackupSchedule.LastError));
            var overview = new WrapPanel();
            page.Children.Add(overview);
            var backupInfo = Card(head);
            backupInfo.SetResourceReference(Border.BackgroundProperty, "RowSelection");
            page.Children.Add(backupInfo);

            StackPanel modeCard = new StackPanel();
            WrapPanel modeRow = new WrapPanel { Orientation = Orientation.Horizontal };
            modeRow.Children.Add(new TextBlock { Text = T("档位", "Mode"), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            ComboBox modeCombo = new ComboBox { Width = 220, Height = 30, Margin = new Thickness(0, 0, 10, 8) };
            modeCombo.Items.Add(new ComboBoxItem { Content = T("配置快照（最小）", "Config snapshot (smallest)"), Tag = "Config" });
            modeCombo.Items.Add(new ComboBoxItem { Content = T("标准全量", "Standard full"), Tag = "Standard" });
            modeCombo.Items.Add(new ComboBoxItem { Content = T("完整全量（含工作区）", "Complete (with workspaces)"), Tag = "Full" });
            modeCombo.Items.Add(new ComboBoxItem { Content = T("仓鼠模式（全部）", "Hamster (everything)"), Tag = "Hamster" });
            modeCombo.Items.Add(new ComboBoxItem { Content = T("自定义", "Custom"), Tag = "Custom" });
            modeRow.Children.Add(modeCombo);
            modeCard.Children.Add(modeRow);
            TextBlock modeDesc = new TextBlock { Foreground = Muted, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
            modeCard.Children.Add(modeDesc);

            CheckBox optConfig = Cb(T("Profile 配置", "Profile config"), true);
            CheckBox optSettings = Cb(T("DSH 全局设置", "DSH settings"), true);
            CheckBox optSessions = Cb(T("会话记录", "Sessions"), true);
            CheckBox optAttachments = Cb(T("会话附件", "Attachments"), true);
            CheckBox optPluginData = Cb(T("插件用户数据", "Plugin data"), true);
            CheckBox optIndex = Cb(T("工作区索引", "Workspace index"), true);
            CheckBox optLinked = Cb(T("link: 插件源码", "link: plugin sources"), false);
            CheckBox optWorkspaces = Cb(T("工作区项目文件", "Workspace project files"), false);
            CheckBox optNodeModules = Cb("node_modules", false);
            CheckBox optEngine = Cb(T("浏览器 engine", "Browser engine"), false);
            CheckBox optRuntime = Cb("DSH runtime", false);
            CheckBox optCache = Cb(T("缓存 / 日志", "Cache / logs"), false);

            WrapPanel customBlocks = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
            foreach (CheckBox cb in new[] { optConfig, optSettings, optSessions, optAttachments, optPluginData, optIndex, optLinked, optWorkspaces, optNodeModules, optEngine, optRuntime, optCache })
            {
                cb.Margin = new Thickness(0, 0, 14, 6);
                customBlocks.Children.Add(cb);
            }

            StackPanel workspacePanel = new StackPanel { Margin = new Thickness(0, 2, 0, 6) };
            workspacePanel.Children.Add(new TextBlock { Text = T("工作区", "Workspaces"), FontWeight = FontWeights.SemiBold, FontSize = 11, Margin = new Thickness(0, 2, 0, 4) });
            List<CheckBox> workspaceChecks = new List<CheckBox>();
            foreach (WorkspaceEntry workspace in workspaces)
            {
                CheckBox cb = new CheckBox { Content = workspace.Title + "   " + workspace.Path, IsChecked = true, FontSize = 10, Margin = new Thickness(0, 1, 0, 1), ToolTip = workspace.Path, Tag = workspace.Path };
                workspaceChecks.Add(cb);
                workspacePanel.Children.Add(cb);
            }
            if (workspaces.Count == 0) workspacePanel.Children.Add(Hint(T("没有登记的工作区。", "No registered workspaces.")));
            ScrollViewer workspaceScroll = new ScrollViewer { Content = workspacePanel, MaxHeight = 130, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            TextBlock workspaceHint = new TextBlock { Text = T("完整全量/仓鼠模式会包含全部已登记工作区。", "Complete and Hamster modes include all registered workspaces."), Foreground = Muted, FontSize = 10, TextWrapping = TextWrapping.Wrap };
            TextBox excludes = new TextBox { Height = 52, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Consolas"), FontSize = 11, Margin = new Thickness(0, 4, 0, 4), ToolTip = T("每行一个 glob，例如 **/node_modules/**", "One glob per line, e.g. **/node_modules/**") };

            StackPanel customPanel = new StackPanel();
            customPanel.Children.Add(new TextBlock { Text = T("自定义块", "Custom blocks"), FontWeight = FontWeights.SemiBold, FontSize = 11, Margin = new Thickness(0, 4, 0, 0) });
            customPanel.Children.Add(customBlocks);
            customPanel.Children.Add(workspaceScroll);
            customPanel.Children.Add(new TextBlock { Text = T("排除规则（每行一个 glob）", "Exclude rules (one glob per line)"), Foreground = Muted, FontSize = 10, Margin = new Thickness(0, 4, 0, 0) });
            customPanel.Children.Add(excludes);
            customPanel.Visibility = Visibility.Collapsed;
            modeCard.Children.Add(customPanel);
            modeCard.Children.Add(workspaceHint);
            var backupMode = Card(modeCard);
            page.Children.Add(backupMode);

            StackPanel actionCard = new StackPanel();
            WrapPanel actions = new WrapPanel { Orientation = Orientation.Horizontal };
            Button estimate = Btn(T("估算大小", "Estimate"), delegate { });
            Button start = Btn(T("开始备份", "Start backup"), delegate { }, true);
            Button cancel = Btn(T("取消", "Cancel"), delegate { });
            Button openFolder = Btn(T("打开备份目录", "Open backup folder"), delegate
            {
                Directory.CreateDirectory(service.BackupRoot);
                Process.Start(new ProcessStartInfo(service.BackupRoot) { UseShellExecute = true });
            });
            Button refreshList = Btn(T("刷新", "Refresh"), delegate { refresh(); });
            cancel.IsEnabled = false;
            foreach (Button button in new[] { estimate, cancel, openFolder, refreshList }) actions.Children.Add(button);
            actions.Children.Add(start);
            actionCard.Children.Add(actions);
            ProgressBar bar = new ProgressBar { Visibility = Visibility.Collapsed, Height = 6, Margin = new Thickness(0, 8, 0, 4), Minimum = 0, Maximum = 100 };
            TextBlock status = new TextBlock { Text = T("选择档位后先估算，再开始备份。", "Choose a mode, estimate, then start."), Foreground = Muted, FontSize = 10, TextWrapping = TextWrapping.Wrap };
            actionCard.Children.Add(bar);
            actionCard.Children.Add(status);
            page.Children.Add(Card(actionCard));

            StackPanel history = new StackPanel();
            StackPanel legacy = new StackPanel();
            CancellationTokenSource cts = null;
            Action<BackupProgress> onProgress = delegate (BackupProgress p)
            {
                if (!lease.IsCurrent || p == null || cts == null || cts.IsCancellationRequested) return;
                if (p.Phase == "restore")
                {
                    bar.IsIndeterminate = false;
                    bar.Value = 100.0 * p.FilesDone / Math.Max(1, p.FilesTotal);
                    status.Text = T("正在恢复：", "Restoring: ") + p.FilesDone + " / " + p.FilesTotal + "  " + p.Current;
                    return;
                }
                bar.IsIndeterminate = p.Phase == "estimate";
                if (p.BytesTotal > 0) bar.Value = Math.Min(100, (double)p.BytesDone * 100 / p.BytesTotal);
                status.Text = (p.Phase == "estimate" ? T("估算中：", "Estimating: ") : T("备份中：", "Backing up: ")) + (p.Current ?? "") + "  " + FormatBytes(p.BytesDone) + (p.BytesTotal > 0 ? " / " + FormatBytes(p.BytesTotal) : "");
            };
            IProgress<BackupProgress> ProgressFor(CancellationTokenSource operation) =>
                new Progress<BackupProgress>(p => { if (ReferenceEquals(cts, operation)) onProgress(p); });

            Action<bool> setBusy = delegate (bool busy)
            {
                if (!busy)
                {
                    cts?.Dispose();
                    cts = null;
                }
                if (!lease.IsCurrent) return;
                history.IsEnabled = legacy.IsEnabled = refreshList.IsEnabled = backupInfo.IsEnabled = !busy;
                estimate.IsEnabled = !busy;
                start.IsEnabled = !busy;
                cancel.IsEnabled = busy;
                modeCombo.IsEnabled = !busy;
                bar.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
                bar.IsIndeterminate = busy;
                if (!busy) bar.Value = 0;
            };

            Func<BackupOptions> collect = delegate
            {
                BackupMode selected = BackupMode.Standard;
                ComboBoxItem item = modeCombo.SelectedItem as ComboBoxItem;
                if (item != null) Enum.TryParse<BackupMode>(Convert.ToString(item.Tag), out selected);
                BackupOptions options = FeaturePageRules.Preset(selected, workspaces.Select(w => w.Path));
                if (selected == BackupMode.Custom)
                {
                    options.IncludeConfig = optConfig.IsChecked == true;
                    options.IncludeSettings = optSettings.IsChecked == true;
                    options.IncludeSessions = optSessions.IsChecked == true;
                    options.IncludeAttachments = optAttachments.IsChecked == true;
                    options.IncludePluginData = optPluginData.IsChecked == true;
                    options.IncludeWorkspaceIndex = optIndex.IsChecked == true;
                    options.IncludeLinkedSources = optLinked.IsChecked == true;
                    options.IncludeWorkspaces = optWorkspaces.IsChecked == true;
                    options.IncludeNodeModules = optNodeModules.IsChecked == true;
                    options.IncludeBrowserEngine = optEngine.IsChecked == true;
                    options.IncludeRuntime = optRuntime.IsChecked == true;
                    options.IncludeCache = optCache.IsChecked == true;
                    options.IncludeLogs = optCache.IsChecked == true;
                    options.Workspaces = workspaceChecks.Where(delegate (CheckBox c) { return c.IsChecked == true; }).Select(delegate (CheckBox c) { return Convert.ToString(c.Tag); }).ToList();
                    options.ExcludeGlobs = (excludes.Text ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(delegate (string s) { return s.Trim(); }).Where(delegate (string s) { return s.Length > 0; }).ToList();
                }
                return options;
            };

            Action syncMode = delegate
            {
                ComboBoxItem item = modeCombo.SelectedItem as ComboBoxItem;
                string tag = item == null ? "Standard" : Convert.ToString(item.Tag);
                bool custom = tag == "Custom";
                customPanel.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
                if (custom) Motion.Enter(customPanel, 4);
                workspaceHint.Visibility = (tag == "Full" || tag == "Hamster") ? Visibility.Visible : Visibility.Collapsed;
                if (!custom)
                {
                    if (!Enum.TryParse<BackupMode>(tag, out var selected)) selected = BackupMode.Standard;
                    var defaults = FeaturePageRules.Preset(selected, workspaces.Select(w => w.Path));
                    optConfig.IsChecked = defaults.IncludeConfig;
                    optSettings.IsChecked = defaults.IncludeSettings;
                    optSessions.IsChecked = defaults.IncludeSessions;
                    optAttachments.IsChecked = defaults.IncludeAttachments;
                    optPluginData.IsChecked = defaults.IncludePluginData;
                    optIndex.IsChecked = defaults.IncludeWorkspaceIndex;
                    optLinked.IsChecked = defaults.IncludeLinkedSources;
                    optWorkspaces.IsChecked = defaults.IncludeWorkspaces;
                    optNodeModules.IsChecked = defaults.IncludeNodeModules;
                    optEngine.IsChecked = defaults.IncludeBrowserEngine;
                    optRuntime.IsChecked = defaults.IncludeRuntime;
                    optCache.IsChecked = defaults.IncludeCache;
                }
                workspaceScroll.Visibility = (custom && optWorkspaces.IsChecked == true) ? Visibility.Visible : Visibility.Collapsed;
                if (tag == "Config") modeDesc.Text = T("只备份 profile 配置和 DSH 设置，最小、最快。", "Only profile configuration and DSH settings; smallest and fastest.");
                else if (tag == "Standard") modeDesc.Text = T("配置 + 设置 + 会话 + 附件 + 插件数据；不含工作区、插件源码和依赖。", "Config + settings + sessions + attachments + plugin data; no workspaces, linked sources or dependencies.");
                else if (tag == "Full") modeDesc.Text = T("标准全量 + link 插件源码 + 全部已登记工作区。", "Standard + linked plugin sources + all registered workspaces.");
                else if (tag == "Hamster") modeDesc.Text = T("完整全量 + node_modules、浏览器 engine、runtime、缓存日志。体积可能非常大。", "Complete + node_modules, browser engine, runtime and caches. Can be very large.");
                else modeDesc.Text = T("自己选择块、工作区和排除规则。", "Choose blocks, workspaces and exclude rules.");
            };
            modeCombo.SelectionChanged += delegate { syncMode(); };
            optWorkspaces.Click += delegate { workspaceScroll.Visibility = (optWorkspaces.IsChecked == true) ? Visibility.Visible : Visibility.Collapsed; };
            modeCombo.SelectedIndex = 1;
            syncMode();

            estimate.Click += async delegate
            {
                if (cts != null || !lease.IsCurrent) return;
                BackupOptions options = collect();
                using var request = model.Estimates.Begin();
                cts = CancellationTokenSource.CreateLinkedTokenSource(request.Token);
                var operation = cts;
                var token = operation.Token;
                var progress = ProgressFor(operation);
                setBusy(true);
                status.Text = T("正在估算…", "Estimating…");
                try
                {
                    var plan = await Task.Run(() => service.BuildPlan(options, token, progress), token);
                    if (!request.IsCurrent) return;
                    long free = GetFreeSpace(service.BackupRoot);
                    status.Text = T("预计：", "Estimated: ") + FormatBytes(plan.TotalBytes) + " · " + plan.FileCount + T(" 个文件", " files") + T("；可用空间 ", "; free ") + FormatBytes(free) + (plan.TotalBytes > free ? T("（空间不足）", " (not enough space)") : "");
                    if (plan.Warnings.Count > 0) status.Text += " · " + plan.Warnings.Count + T(" 条警告", " warnings");
                }
                catch (OperationCanceledException) { if (lease.IsCurrent) status.Text = T("已取消估算。", "Estimate cancelled."); }
                catch (Exception error) { if (lease.IsCurrent) MessageBox.Show(error.Message); }
                finally { setBusy(false); }
            };

            start.Click += delegate
            {
                if (cts != null || !FeaturePageRules.CanCommit(lease, profile, controller.Store?.ProfileDir)) return;
                BackupOptions options = collect();
                bool liveData = FeaturePageRules.RequiresLiveDataWarning(options);
                if (liveData && ManifestStore.DshProcessCount() > 0)
                {
                    if (MessageBox.Show(T("DSH 正在运行。会话/工作区文件可能不一致，建议先退出 DSH。仍要备份吗？", "DSH is running. Sessions/workspaces may be inconsistent; close DSH first. Back up anyway?"), T("DSH 正在运行", "DSH is running"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                }
                if (!FeaturePageRules.CanCommit(lease, profile, controller.Store?.ProfileDir) || cts != null) return;
                cts = new CancellationTokenSource();
                var operation = cts;
                var token = operation.Token;
                var progress = ProgressFor(operation);
                setBusy(true);
                status.Text = T("准备备份…", "Preparing backup…");
                Task.Run(delegate
                {
                    try
                    {
                        BackupResult result = service.CreateBackup(options, token, progress);
                        Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            setBusy(false);
                            if (!lease.IsCurrent) return;
                            bool partial = result.Warnings.Count > 0;
                            string message = (partial ? T("备份有警告：", "Backup with warnings: ") : T("备份完成：", "Backup complete: ")) + result.Path + "\n" + FormatBytes(result.Manifest.TotalBytes) + " · " + result.Manifest.FileCount + T(" 个文件", " files");
                            if (result.Warnings.Count > 0) message += "\n\n" + T("警告：", "Warnings: ") + string.Join("\n", result.Warnings.Take(10));
                            MessageBox.Show(message, partial ? T("请检查备份警告", "Check backup warnings") : T("备份完成", "Backup complete"), MessageBoxButton.OK, partial ? MessageBoxImage.Warning : MessageBoxImage.Information);
                            refresh();
                        }));
                    }
                    catch (OperationCanceledException) { Application.Current.Dispatcher.BeginInvoke(new Action(delegate { setBusy(false); if (lease.IsCurrent) status.Text = T("已取消备份。", "Backup cancelled."); })); }
                    catch (Exception error) { Application.Current.Dispatcher.BeginInvoke(new Action(delegate { setBusy(false); if (lease.IsCurrent) MessageBox.Show(error.Message, T("备份失败", "Backup failed"), MessageBoxButton.OK, MessageBoxImage.Error); })); }
                });
            };

            cancel.Click += delegate { if (cts != null) { cts.Cancel(); status.Text = T("正在取消…", "Cancelling…"); } };

            history.Children.Add(Heading(T("备份时间线", "Backup history")));
            var manifests = new List<BackupManifest>();
            foreach (string location in schedule.Locations.Append(service.BackupRoot).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try { manifests.AddRange(FullBackupService.ListBackups(profile, location)); }
                catch (Exception error) { history.Children.Add(Hint(error.Message)); }
            }
            manifests = manifests.OrderByDescending(m => m.CreatedAt).ToList();
            string lastDay = null;
            if (manifests.Count == 0) history.Children.Add(Hint(T("还没有全量备份。", "No full backups yet.")));
            Border TimelineEntry(Grid row)
            {
                var entry = new Border { Child = row, Padding = new Thickness(14, 6, 3, 2), BorderBrush = Line,
                    BorderThickness = new Thickness(2, 0, 0, 0), Margin = new Thickness(0, 0, 0, 4) };
                entry.MouseEnter += (_, _) => { entry.BorderBrush = Accent; entry.SetResourceReference(Border.BackgroundProperty, "RowSelection"); };
                entry.MouseLeave += (_, _) => { entry.BorderBrush = Line; entry.ClearValue(Border.BackgroundProperty); };
                return entry;
            }
            foreach (BackupManifest manifest in manifests)
            {
                var restoreService = new FullBackupService(profile, FullBackupService.DetectDshHome(profile), Path.GetDirectoryName(manifest.BackupFolder));
                bool dated = DateTimeOffset.TryParse(manifest.CreatedAt, out var created);
                string day = dated ? created.ToLocalTime().ToString("yyyy-MM-dd") : T("日期未知", "Undated");
                if (day != lastDay) { history.Children.Add(Heading(day, 13)); lastDay = day; }
                Grid row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                StackPanel info = new StackPanel();
                info.Children.Add(new TextBlock { Text = (dated ? created.ToLocalTime().ToString("HH:mm:ss") : "") + "   " + (schedule.Automatic.Contains(manifest.BackupFolder) ? T("定时快照", "Scheduled") : manifest.Mode) + " · " + manifest.ProfileDir, Foreground = Ink, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = manifest.ProfileDir });
                info.Children.Add(new TextBlock { Text = FormatBytes(manifest.TotalBytes) + " · " + manifest.FileCount + T(" 个文件", " files"), Foreground = Muted, FontSize = 10 });
                StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                string backupPath = Path.Combine(service.BackupRoot, string.IsNullOrEmpty(manifest.BackupFolder) ? SafeFolderName(manifest.CreatedAt) : manifest.BackupFolder);
                buttons.Children.Add(Btn(T("打开", "Open"), delegate { if (Directory.Exists(backupPath)) Process.Start(new ProcessStartInfo(backupPath) { UseShellExecute = true }); }));
                buttons.Children.Add(Btn(T("查看差异", "Compare"), async delegate
                {
                    if (cts != null || !FeaturePageRules.CanCommit(lease, profile, controller.Store?.ProfileDir)) return;
                    RestorePreview preview; RestoreReviewModel review;
                    using (var request = model.Previews.Begin())
                    {
                        cts = CancellationTokenSource.CreateLinkedTokenSource(request.Token);
                        var previewToken = cts.Token;
                        setBusy(true);
                        status.Text = T("正在校验备份并对比文件…", "Verifying backup and comparing files…");
                        try
                        {
                            (preview, review) = await Task.Run(() =>
                            {
                                var snapshot = restoreService.PreviewRestore(manifest, backupPath, previewToken);
                                previewToken.ThrowIfCancellationRequested();
                                return (snapshot, RestoreReviewWindow.Prepare(snapshot));
                            }, previewToken);
                            if (!request.IsCurrent) return;
                        }
                        catch (OperationCanceledException) { return; }
                        catch (Exception error) { if (lease.IsCurrent) MessageBox.Show(error.Message); return; }
                        finally { setBusy(false); if (lease.IsCurrent) status.Text = T("选择备份，核对文件差异后恢复。", "Compare a snapshot before restoring."); }
                    }
                    if (!lease.IsCurrent || !page.IsLoaded) return;
                    var dialog = RestoreReviewWindow.Full(Window.GetWindow(page), preview, review, manifest);
                    if (dialog.ShowDialog() != true || cts != null ||
                        !FeaturePageRules.CanCommit(lease, profile, controller.Store?.ProfileDir)) return;
                    if (ManifestStore.DshProcessCount() != 0) { MessageBox.Show(T("请退出 DSH 后恢复。", "Close DSH before restoring.")); return; }
                    if (!FeaturePageRules.CanCommit(lease, profile, controller.Store?.ProfileDir)) return;
                    cts = new CancellationTokenSource();
                    var operation = cts;
                    var token = operation.Token;
                    var progress = ProgressFor(operation);
                    setBusy(true);
                    status.Text = T("正在恢复…", "Restoring…");
                    await Task.Run(delegate
                    {
                        try
                        {
                            RestoreResult result = restoreService.Restore(manifest, backupPath, token, progress, preview);
                            Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                            {
                                setBusy(false);
                                if (!lease.IsCurrent) return;
                                MessageBox.Show(T("恢复完成：", "Restore complete: ") + result.Files + T(" 个文件", " files") + (result.Warnings.Count > 0 ? "\n" + result.Warnings.Count + T(" 条警告", " warnings") : "") + "\n" + T("恢复前安全副本：", "Safety copy: ") + result.SafetyPath, T("恢复完成", "Restore complete"));
                                refresh();
                            }));
                        }
                        catch (OperationCanceledException) { Application.Current.Dispatcher.BeginInvoke(new Action(delegate { setBusy(false); if (lease.IsCurrent) status.Text = T("已取消恢复。", "Restore cancelled."); })); }
                        catch (Exception error) { Application.Current.Dispatcher.BeginInvoke(new Action(delegate { setBusy(false); if (lease.IsCurrent) MessageBox.Show(error.Message, T("恢复失败", "Restore failed"), MessageBoxButton.OK, MessageBoxImage.Error); })); }
                    });
                }, true));
                buttons.Children.Add(Btn(T("删除", "Delete"), delegate
                {
                    if (MessageBox.Show(T("删除这个全量备份？", "Delete this full backup?") + "\n" + backupPath + "\n\n" + T("会连同该备份目录一起删除，无法恢复。", "The backup folder and its contents will be removed."), T("删除备份", "Delete backup"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                    try
                    {
                        if (!FeaturePageRules.CanCommit(lease, profile, controller.Store?.ProfileDir) || cts != null) return;
                        restoreService.RemoveSnapshot(manifest);
                        refresh();
                    }
                    catch (Exception error) { MessageBox.Show(error.Message); }
                }));
                Grid.SetColumn(info, 0); Grid.SetColumn(buttons, 1);
                row.Children.Add(info); row.Children.Add(buttons);
                history.Children.Add(TimelineEntry(row));
            }
            var timeline = Card(history);
            page.Children.Add(timeline);

            legacy.Children.Add(Heading(T("启动配置历史 · package.json", "Startup profile history · package.json"), 13));
            legacy.Children.Add(Hint(T("目录：", "Folder: ") + controller.Store.BackupDir));
            List<BackupInfo> backups = controller.Store.ListBackups();
            if (backups.Count == 0) legacy.Children.Add(Hint(T("还没有配置快照。工具箱修改启动配置前会自动备份。", "No snapshots yet. The toolbox backs up the startup profile before edits.")));
            foreach (BackupInfo backup in backups)
            {
                Grid row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                StackPanel info = new StackPanel();
                info.Children.Add(new TextBlock { Text = backup.Name + "  " + FormatBytes(backup.Bytes), Foreground = Muted, TextTrimming = TextTrimming.CharacterEllipsis });
                info.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrEmpty(backup.Reason)
                        ? T("来源：未记录（旧版本创建的备份）", "Reason: not recorded (backup made by an older version)")
                        : T("来源：", "Reason: ") + backup.Reason,
                    FontSize = 10,
                    Foreground = Muted,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                info.ToolTip = backup.Path;
                StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                buttons.Children.Add(Btn(T("查看差异", "Compare"), delegate
                {
                    if (!FeaturePageRules.CanCommit(lease, profile, controller.Store?.ProfileDir) || cts != null) return;
                    try { if (controller.RestoreBackup(backup, () => FeaturePageRules.CanCommit(lease, profile, controller.Store?.ProfileDir)) && lease.IsCurrent) refresh(); }
                    catch (Exception error) { MessageBox.Show(error.Message); }
                }));
                buttons.Children.Add(Btn(T("删除", "Delete"), delegate
                {
                    try
                    {
                        var store = controller.Store;
                        var path = store.CheckedBackupPath(backup.Path);
                        var reviewed = File.ReadAllBytes(path);
                        if (MessageBox.Show(T("删除这个旧的 package.json 备份？", "Delete this legacy package.json backup?") + "\n" + path,
                            T("删除备份", "Delete backup"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                        if (!FeaturePageRules.CanCommit(lease, profile, controller.Store?.ProfileDir) || cts != null) return;
                        store.DeleteBackup(path, reviewed);
                        refresh();
                    }
                    catch (Exception error) { MessageBox.Show(error.Message); }
                }));
                Grid.SetColumn(info, 0); Grid.SetColumn(buttons, 1);
                row.Children.Add(info); row.Children.Add(buttons);
                legacy.Children.Add(TimelineEntry(row));
            }
            var snapshots = Card(legacy);
            page.Children.Add(snapshots);
            var createTab = Btn(T("新建备份", "New backup"), delegate { });
            var historyTab = Btn(T($"时间线  {manifests.Count}", $"Timeline  {manifests.Count}"), delegate { });
            var configTab = Btn(T("配置历史", "Profile history"), delegate { });
            void Choose(Button chosen)
            {
                if (cts != null) return;
                foreach (var button in new[] { createTab, historyTab, configTab })
                {
                    button.SetResourceReference(Control.BackgroundProperty, button == chosen ? "AccentBrush" : "SurfaceBrush");
                    button.SetResourceReference(Control.ForegroundProperty, button == chosen ? "PrimaryTextBrush" : "InkBrush");
                }
                backupMode.Visibility = backupInfo.Visibility = chosen == createTab ? Visibility.Visible : Visibility.Collapsed;
                timeline.Visibility = chosen == historyTab ? Visibility.Visible : Visibility.Collapsed;
                snapshots.Visibility = chosen == configTab ? Visibility.Visible : Visibility.Collapsed;
                Motion.Enter(chosen == createTab ? backupMode : chosen == historyTab ? timeline : snapshots);
                start.Visibility = estimate.Visibility = chosen == createTab ? Visibility.Visible : Visibility.Collapsed;
                status.Text = chosen == createTab ? T("先估算容量，再开始备份。","Estimate size before backing up.") :
                    chosen == historyTab ? T("选择备份，核对文件差异后恢复。","Review file differences before restoring.") :
                    T("仅恢复启动配置。","Restore the startup profile only.");
            }
            foreach (var button in new[] { createTab, historyTab, configTab })
            {
                button.Click += delegate { Choose(button); };
                overview.Children.Add(button);
            }
            overview.Children.Add(new TextBlock { Text = T("备份占用  ", "Backup size  ") + FormatBytes(manifests.Sum(m => m.TotalBytes)),
                Foreground = Ink, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12,0,0,8) });
            Choose(createTab);
            return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        private static CheckBox Cb(string text, bool value)
        {
            return new CheckBox { Content = text, IsChecked = value, FontSize = 11 };
        }

        private static long GetFreeSpace(string path)
        {
            try
            {
                string root = Path.GetPathRoot(Path.GetFullPath(path));
                return string.IsNullOrEmpty(root) ? 0 : new DriveInfo(root).AvailableFreeSpace;
            }
            catch { return 0; }
        }

        private static string SafeFolderName(string createdAt)
        {
            try { return DateTime.Parse(createdAt).ToString("yyyyMMdd-HHmmss"); }
            catch { return createdAt.Replace(":", "-").Replace("T", "-").Replace(".", "-"); }
        }
    }
}
