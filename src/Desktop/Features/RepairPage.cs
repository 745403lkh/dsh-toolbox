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
    internal static class RepairPage
    {
        internal static FrameworkElement Create(DesktopController controller, Action refresh)
        {
            StackPanel page = Page();

            var lease = new PageLease();
            page.Unloaded += (_, _) => lease.End();
            var gate = new MaintenanceCommandGate(lease, controller.Store?.ProfileDir, () => controller.Store?.ProfileDir);
            var entries = new[]
            {
                new RepairItem("session", T("会话打不开 / 对话消失 / 顺序错乱", "Conversation won’t open / disappeared / order error"), T("检查丢失、打不开或消息乱序的会话。", "Check missing, unreadable or out-of-order conversations.")),
                new RepairItem("autoreview", T("自动审查每次都要求授权", "Auto review asks for approval every time"), T("扫描会话里导致自动审查失败的空系统消息并修复。", "Scan sessions for empty system messages that break auto review and repair them.")),
                new RepairItem("safety", T("插件启用后无法启动", "Startup failure after enabling plugins"), T("保留核心组件，临时停用第三方插件并分组验证。", "Keep core bundles and isolate third-party plugins.")),
                new RepairItem("backup", T("配置损坏或需要回退", "Damaged configuration or rollback"), T("打开备份恢复页，在配置历史中预览旧版本。", "Open backups and review a previous profile.")),
                new RepairItem("workspace", T("工作区路径失效", "Missing workspace folder"), T("右键选择重新关联，已移动的项目无需再复制。", "Right-click a workspace to relink its project directory."))
            };
            void Open(RepairItem item) => gate.TryRun(() =>
            {
                if (item.Id == "session") OpenSessionRepair(controller);
                else if (item.Id == "autoreview") OpenAutoReviewRepair(controller);
                else if (item.Id == "workspace") (Window.GetWindow(page) as MainWindow)?.NavigateToTool("sessionedit", workspace: true);
                else (Window.GetWindow(page) as MainWindow)?.NavigateToTool(item.Id);
            });

            StackPanel list = new StackPanel();
            list.Children.Add(Heading(T("可修复的问题", "Repairable issues")));
            Grid searchBox = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            TextBox search = new TextBox
            {
                Height = 30,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(8, 0, 8, 0)
            };
            TextBlock watermark = new TextBlock
            {
                Text = T("搜索修复项…", "Search repair items…"),
                Foreground = Muted,
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            searchBox.Children.Add(search);
            searchBox.Children.Add(watermark);
            list.Children.Add(searchBox);
            SearchShortcut(page, search);
            TextBlock count = new TextBlock { FontSize = 10, Foreground = Muted, Margin = new Thickness(0, 0, 0, 6) };
            StackPanel items = new StackPanel();
            list.Children.Add(count);
            list.Children.Add(items);

            Action render = delegate
            {
                items.Children.Clear();
                int shown = 0;
                foreach (RepairItem entry in RepairPageModel.Filter(entries, search.Text))
                {
                    shown++;
                    Button button = new Button
                    {
                        HorizontalContentAlignment = HorizontalAlignment.Left,
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        Background = (Brush)Application.Current.FindResource("SurfaceBrush"),
                        BorderBrush = Line,
                        BorderThickness = new Thickness(1),
                        Padding = new Thickness(12),
                        Margin = new Thickness(0, 0, 0, 8)
                    };
                    StackPanel body = new StackPanel();
                    body.Children.Add(new TextBlock { Text = entry.Title, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Ink });
                    body.Children.Add(new TextBlock { Text = entry.Description, FontSize = 12, FontWeight = FontWeights.Normal, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0) });
                    button.Content = body;
                    Motion.Attach(button, true);
                    RepairItem captured = entry;
                    button.Click += delegate { Open(captured); };
                    items.Children.Add(button);
                }
                count.Text = shown == 0 ? T("没有匹配的修复项。", "No matching repair items.") : T("显示 " + shown + " 个修复项", "Showing " + shown + " repair items");
            };
            search.TextChanged += delegate
            {
                watermark.Visibility = string.IsNullOrWhiteSpace(search.Text) ? Visibility.Visible : Visibility.Collapsed;
                render();
            };
            render();
            page.Children.Add(Card(list));

            StackPanel deps = new StackPanel();
            deps.Children.Add(Heading(T("依赖修复", "Dependency repair")));
            deps.Children.Add(Hint(T("插件目录缺失或 node_modules 损坏时，在 profile 目录执行 pnpm install；会打开终端。", "Run pnpm install in the profile folder when plugins or node_modules are broken; a terminal opens.")));
            deps.Children.Add(Btn(T("打开终端修依赖", "Open terminal"), () => gate.TryRun(() => controller.OpenPnpmTerminal(() => gate.IsCurrent)), true));
            page.Children.Add(Card(deps));

            StackPanel dirs = new StackPanel();
            dirs.Children.Add(Heading(T("目录", "Folders")));
            StackPanel dirButtons = new StackPanel { Orientation = Orientation.Horizontal };
            dirButtons.Children.Add(Btn(T("配置目录", "Config"), delegate { if (gate.IsCurrent && controller.Store != null) controller.OpenFolder(controller.Store.ProfileDir); }));
            dirButtons.Children.Add(Btn(T("日志目录", "Logs"), delegate { if (gate.IsCurrent) controller.OpenLogFolder(null); }));
            dirButtons.Children.Add(Btn(T("工具目录", "Tools"), delegate { controller.OpenFolder(AppContext.BaseDirectory); }));
            dirButtons.Children.Add(Btn("README", delegate { controller.OpenReadme(); }));
            dirs.Children.Add(dirButtons);
            page.Children.Add(Card(dirs));

            StackPanel profile = new StackPanel();
            profile.Children.Add(Heading("profile"));
            profile.Children.Add(Hint(controller.Store == null ? T("未找到 profile", "No profile found") : controller.Store.ManifestPath));
            profile.Children.Add(Btn(T("选择 profile 目录…", "Select profile folder…"), () => gate.TryRun(() => { controller.ChooseProfile(() => gate.IsCurrent); refresh(); })));
            page.Children.Add(Card(profile));
            return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        private static void OpenSessionRepair(DesktopController controller)
        {
            string profile = controller.Store == null ? null : controller.Store.ProfileDir;
            if (string.IsNullOrWhiteSpace(profile))
            {
                MessageBox.Show(T("请先选择可读取的配置目录。", "Select a readable profile first."));
                return;
            }
            string dshHome = FullBackupService.DetectDshHome(profile);
            SessionRepairWindow window = new SessionRepairWindow(dshHome);
            if (Application.Current != null && Application.Current.MainWindow != null)
                window.Owner = Application.Current.MainWindow;
            window.ShowDialog();
        }

        private static void OpenAutoReviewRepair(DesktopController controller)
        {
            string profile = controller.Store == null ? null : controller.Store.ProfileDir;
            if (string.IsNullOrWhiteSpace(profile))
            {
                MessageBox.Show(T("请先选择可读取的配置目录。", "Select a readable profile first."));
                return;
            }
            string dshHome = FullBackupService.DetectDshHome(profile);
            AutoReviewRepairWindow window = new AutoReviewRepairWindow(dshHome);
            if (Application.Current != null && Application.Current.MainWindow != null)
                window.Owner = Application.Current.MainWindow;
            window.ShowDialog();
        }
    }
}
