using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DshExternalTools;

namespace WpfShell
{
    public partial class MainWindow
    {
        private void Search_Click(object sender, RoutedEventArgs e) => ShowCommands();

        private void ShowCommands()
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
                    if (id == "sessionedit") PageFactory.SelectSessionTab(false);
                    if (id == "home") ShowHome(); else OpenModule(id);
                }));
            }
            commands.Add((L.IsEnglish ? "Workspace editor" : "工作区编辑", "workspace 重命名 重新关联 路径 rename relink", () =>
            {
                PageFactory.SelectSessionTab(true);
                OpenModule("sessionedit");
            }));
            commands.Add((S("SettingsLabel"), "theme language 主题 语言 设置 通知 notifications", () => Settings_Click(this, new RoutedEventArgs())));
            commands.Add((L.IsEnglish ? "DSH live settings" : "DSH 在线设置", "model api mcp permission 模型 接口 权限 超时", () => new LiveSettingsWindow { Owner = this }.ShowDialog()));
            commands.Add((L.IsEnglish ? "Network settings" : "网络设置", "network proxy .env 代理 接口", () => NetworkOptions.ShowEditor(this)));
            var dialog = new Window { Owner = this, Title = S("QuickSearch"), Width = 480, Height = 420,
                ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Background };
            Theme.StyleDialog(dialog);
            var panel = new DockPanel { Margin = new Thickness(16) };
            var guide = new TextBlock { Text = L.IsEnglish ? "↑ ↓  Navigate      Enter  Open      Esc  Close" : "↑ ↓  选择功能      Enter  打开      Esc  关闭",
                FontSize = 12, Margin = new Thickness(0,12,0,0) };
            guide.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            DockPanel.SetDock(guide, Dock.Bottom);
            panel.Children.Add(guide);
            var query = new TextBox { FontSize = 16, Padding = new Thickness(10), Margin = new Thickness(0,0,0,10) };
            var searchRow = new DockPanel { Background = System.Windows.Media.Brushes.Transparent };
            var close = Theme.FramelessClose(dialog);
            close.Margin = new Thickness(16,0,0,10);
            DockPanel.SetDock(close, Dock.Right);
            searchRow.Children.Add(close);
            searchRow.Children.Add(query);
            searchRow.MouseLeftButtonDown += (_, e) => { if (e.OriginalSource == searchRow) dialog.DragMove(); };
            DockPanel.SetDock(searchRow, Dock.Top);
            panel.Children.Add(searchRow);
            var results = new ListBox { FontSize = 15, Padding = new Thickness(4) };
            var listArea = new Grid();
            listArea.Children.Add(results);
            var empty = new TextBlock { Text = L.IsEnglish ? "No matches. Try another keyword." : "没有匹配的功能，换个关键词试试。",
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            listArea.Children.Add(empty);
            panel.Children.Add(listArea);
            dialog.Content = Theme.DialogFrame(panel);
            var matches = commands.ToArray();
            void Filter()
            {
                var words = query.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                matches = commands.Where(c => words.All(word =>
                    (c.Label + " " + c.Keywords).Contains(word, StringComparison.OrdinalIgnoreCase))).ToArray();
                results.ItemsSource = matches.Select(x => x.Label).ToArray();
                empty.Visibility = matches.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                results.SelectedIndex = matches.Length == 0 ? -1 : 0;
                dialog.Title = matches.Length == 0 ? (L.IsEnglish ? "No matches" : "没有匹配的功能") : S("QuickSearch");
            }
            query.TextChanged += delegate { Filter(); };
            dialog.PreviewKeyDown += (s, e) =>
            {
                if (close.IsKeyboardFocused) return;
                if (e.Key == Key.Escape) dialog.Close();
                else if (e.Key == Key.Enter && results.SelectedIndex >= 0) dialog.DialogResult = true;
                else if ((e.Key == Key.Down || e.Key == Key.Up) && matches.Length > 0)
                {
                    results.SelectedIndex = Math.Clamp(results.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, matches.Length - 1);
                    results.ScrollIntoView(results.SelectedItem);
                }
                else return;
                e.Handled = true;
            };
            results.MouseDoubleClick += (s, e) =>
            {
                if (ItemsControl.ContainerFromElement(results, e.OriginalSource as DependencyObject) is ListBoxItem)
                    dialog.DialogResult = true;
            };
            dialog.Loaded += delegate { query.Focus(); };
            Filter();
            if (dialog.ShowDialog() == true) matches[results.SelectedIndex].Run();
        }
    }
}
