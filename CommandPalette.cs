using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DshExternalTools;

namespace WpfShell
{
    public partial class MainWindow
    {
        private void Search_Click(object sender, RoutedEventArgs e) => ShowCommands();

        private void FindSession_Click(object sender, RoutedEventArgs e) => ShowCommands(true);

        private void ShowCommands(bool sessions = false)
        {
            var commands = new List<(string Label, string Keywords, Action Run)>();
            foreach (var button in Navigation.Children.OfType<Button>())
            {
                if (button.Tag is not string id || button.Content is not StackPanel row) continue;
                var label = row.Children.OfType<TextBlock>().FirstOrDefault()?.Text;
                if (string.IsNullOrWhiteSpace(label)) continue;
                string aliases = id switch
                {
                    "safety" => "启动配置 package.json patch 二分排查 bisect profile",
                    "backup" => "历史 快照 还原 restore history",
                    "sessionedit" => "回收站 对话 导出 trash deleted export",
                    "hud" => "悬浮窗 快捷键 overlay hotkey",
                    _ => ""
                };
                commands.Add((label, id + " " + aliases, () =>
                {
                    if (id == "home") ShowHome(); else OpenModule(id, workspace: false);
                }));
            }
            commands.Add((L.IsEnglish ? "Workspace editor" : "工作区编辑", "workspace 重命名 重新关联 路径 rename relink", () =>
            {
                OpenModule("sessionedit", workspace: true);
            }));
            commands.Add((S("SettingsLabel"), "theme language 主题 语言 设置 通知 notifications", () => Settings_Click(this, new RoutedEventArgs())));
            commands.Add((L.IsEnglish ? "DSH live settings" : "DSH 在线设置", "model api mcp permission 模型 接口 权限 超时", () => new LiveSettingsWindow { Owner = this }.ShowDialog()));
            commands.Add((L.IsEnglish ? "Network settings" : "网络设置", "network proxy .env 代理 接口", () => NetworkOptions.ShowEditor(this)));
            string T(string zh, string en) => L.IsEnglish ? en : zh;
            string profile = controller.Store?.ProfileDir;
            var dialog = new Window { Owner = this, Title = S("QuickSearch"), Width = 580, Height = 480,
                ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Background };
            Theme.StyleDialog(dialog);
            using var cancel = new CancellationTokenSource();
            var panel = new DockPanel { Margin = new Thickness(18) };
            dialog.Content = Theme.DialogFrame(panel);
            var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 14), Background = Brushes.Transparent };
            bar.MouseLeftButtonDown += (_, e) => { if (e.OriginalSource == bar) dialog.DragMove(); };
            var close = Theme.FramelessClose(dialog);
            DockPanel.SetDock(close, Dock.Right);
            bar.Children.Add(close);
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
            bar.Children.Add(tabs);
            var tools = new Button { Content = T("功能", "Tools"), MinWidth = 84, Height = 32 };
            var chats = new Button { Content = T("会话", "Sessions"), MinWidth = 84, Height = 32, Margin = new Thickness(6,0,0,0) };
            tabs.Children.Add(tools);
            tabs.Children.Add(chats);
            DockPanel.SetDock(bar, Dock.Top);
            panel.Children.Add(bar);

            var query = new TextBox { FontSize = 15, Padding = new Thickness(12, 9, 12, 9) };
            var placeholder = new TextBlock { Margin = new Thickness(14,0,0,0), VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false, Foreground = PageControls.Muted };
            var field = new Grid { Margin = new Thickness(0,0,0,10), Children = { query, placeholder } };
            DockPanel.SetDock(field, Dock.Top);
            panel.Children.Add(field);
            var footer = new DockPanel { Margin = new Thickness(0,12,0,0) };
            var open = new Button { Content = T("打开  ↵", "Open  ↵"), MinWidth = 86, Height = 32, IsEnabled = false };
            open.SetResourceReference(BackgroundProperty, "AccentBrush");
            open.SetResourceReference(ForegroundProperty, "PrimaryTextBrush");
            Motion.Attach(open);
            DockPanel.SetDock(open, Dock.Right);
            footer.Children.Add(open);
            var guide = new TextBlock { Foreground = PageControls.Muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            footer.Children.Add(guide);
            DockPanel.SetDock(footer, Dock.Bottom);
            panel.Children.Add(footer);
            var results = new ListBox { FontSize = 14, BorderThickness = new Thickness(0),
                Background = Brushes.Transparent, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            ScrollViewer.SetHorizontalScrollBarVisibility(results, ScrollBarVisibility.Disabled);
            var empty = new TextBlock { Foreground = PageControls.Muted, TextWrapping = TextWrapping.Wrap,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var area = new Grid { Children = { results, empty } };
            panel.Children.Add(area);
            SessionHit[] catalog = null;
            bool loading = false;
            string error = null;
            Action accepted = null;
            void Add(string title, string detail, Action action, string date = null)
            {
                var body = new DockPanel { Margin = new Thickness(8,7,8,7), ToolTip = detail };
                if (date != null)
                {
                    var mark = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(9),
                        Margin = new Thickness(0,0,11,0), VerticalAlignment = VerticalAlignment.Center,
                        Child = new TextBlock { FontFamily = new FontFamily("Segoe MDL2 Assets"), Text = "\uE8F2",
                            FontSize = 16, Foreground = PageControls.Accent, HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center } };
                    mark.SetResourceReference(Border.BackgroundProperty, "RowSelection");
                    body.Children.Add(mark);
                    var time = new TextBlock { Text = date, Margin = new Thickness(12,1,2,0), FontSize = 11.5,
                        Opacity = .8, VerticalAlignment = VerticalAlignment.Center };
                    DockPanel.SetDock(time, Dock.Right);
                    body.Children.Add(time);
                }
                var row = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                body.Children.Add(row);
                row.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                if (detail != null) row.Children.Add(new TextBlock { Text = detail, FontSize = 12, Opacity = .78,
                    Margin = new Thickness(0,3,0,0), TextTrimming = TextTrimming.CharacterEllipsis });
                var item = new ListBoxItem { Content = body, Tag = action, HorizontalContentAlignment = HorizontalAlignment.Stretch };
                System.Windows.Automation.AutomationProperties.SetName(item, title + " " + detail);
                results.Items.Add(item);
            }
            void Filter()
            {
                results.Items.Clear();
                placeholder.Visibility = query.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
                if (sessions && catalog != null)
                {
                    foreach (var hit in SessionHit.Search(catalog, query.Text))
                        Add(hit.Title, hit.Workspace + "   ·   " + hit.Link.SessionId,
                            () => OpenLinkedSession(hit.Link.SessionId, hit.Link, profile), hit.Modified.ToString("yyyy-MM-dd HH:mm"));
                }
                else if (!sessions)
                {
                    var words = query.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    foreach (var command in commands.Where(c => words.All(word =>
                        (c.Label + " " + c.Keywords).Contains(word, StringComparison.OrdinalIgnoreCase))))
                        Add(command.Label, null, command.Run);
                }
                empty.Text = sessions && loading ? T("正在读取本地会话…", "Reading local sessions…")
                    : sessions && error != null ? error
                    : sessions && catalog?.Length == 0 ? T("当前配置没有可读取的工作区会话。", "No local workspace sessions in this profile.")
                    : T("没有匹配项，换个关键词试试。", "No matches. Try another keyword.");
                empty.Visibility = results.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                if (results.Items.Count != 0)
                {
                    results.SelectedIndex = 0;
                    results.ScrollIntoView(results.SelectedItem);
                }
                guide.Text = (sessions ? T("本地会话 · 最多 60 条", "Local · up to 60") : T("功能搜索", "Tools")) +
                    T("     ↑ ↓  选择     Ctrl+Tab  切换     Esc  关闭", "     ↑ ↓  Navigate     Ctrl+Tab  Switch     Esc  Close");
            }
            async void Scope(bool useSessions)
            {
                sessions = useSessions;
                foreach (var tab in new[] { tools, chats })
                {
                    bool active = (tab == chats) == sessions;
                    tab.SetResourceReference(BackgroundProperty, active ? "AccentBrush" : "SurfaceBrush");
                    tab.SetResourceReference(ForegroundProperty, active ? "PrimaryTextBrush" : "InkBrush");
                }
                placeholder.Text = sessions ? T("搜索会话标题、工作区或 Session ID", "Search by title, workspace or session ID")
                    : T("搜索功能或设置", "Search tools and settings");
                System.Windows.Automation.AutomationProperties.SetName(query, placeholder.Text);
                query.Focus();
                Filter();
                Motion.Reveal(area);
                if (!sessions || loading || catalog != null) return;
                loading = true;
                Filter();
                var token = cancel.Token;
                try { catalog = await Task.Run(() => SessionDirectory.Read(profile, token), token); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
                catch (Exception) { error = T("无法读取会话，请检查当前配置和工作区索引。", "Could not read sessions. Check the profile and workspace index."); }
                if (token.IsCancellationRequested) return;
                loading = false;
                if (sessions) Filter();
            }
            void Accept()
            {
                if (results.SelectedItem is not ListBoxItem { Tag: Action action }) return;
                accepted = action;
                dialog.DialogResult = true;
            }
            results.SelectionChanged += (_, _) => open.IsEnabled = results.SelectedIndex >= 0;
            open.Click += (_, _) => Accept();
            tools.Click += (_, _) => Scope(false);
            chats.Click += (_, _) => Scope(true);
            query.TextChanged += (_, _) => Filter();
            dialog.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) dialog.Close();
                else if (e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.Control) Scope(!sessions);
                else if (e.Key == Key.Enter && (query.IsKeyboardFocused || results.IsKeyboardFocusWithin)) Accept();
                else if ((e.Key == Key.Down || e.Key == Key.Up) && results.Items.Count > 0)
                {
                    results.SelectedIndex = Math.Clamp(results.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, results.Items.Count - 1);
                    results.ScrollIntoView(results.SelectedItem);
                }
                else return;
                e.Handled = true;
            };
            results.MouseDoubleClick += (_, e) =>
            {
                if (ItemsControl.ContainerFromElement(results, e.OriginalSource as DependencyObject) is ListBoxItem item)
                {
                    results.SelectedItem = item;
                    Accept();
                }
            };
            dialog.Loaded += (_, _) => Scope(sessions);
            dialog.Closed += (_, _) => cancel.Cancel();
            if (dialog.ShowDialog() == true) accepted?.Invoke();
        }
    }
}
