using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DshExternalTools;

namespace WpfShell
{
    /// <summary>Repairs empty system/message nodes that make DSH auto-review throw.</summary>
    public class AutoReviewRepairWindow : Window
    {
        private static Brush Ink => (Brush)Application.Current.FindResource("InkBrush");
        private static Brush Muted => (Brush)Application.Current.FindResource("MutedBrush");
        private static Brush Accent => (Brush)Application.Current.FindResource("AccentInkBrush");

        private readonly string dshHome;
        private readonly ListBox issueList;
        private readonly TextBlock statusText;
        private readonly Button scanButton;
        private readonly Button repairButton;
        private List<SessionRepairService.AutoReviewIssue> issues = new List<SessionRepairService.AutoReviewIssue>();
        private int scanVersion;
        private bool writing;

        public AutoReviewRepairWindow(string dshHome)
        {
            this.dshHome = dshHome;
            Title = "自动审查修复";
            Width = 780;
            Height = 520;
            MinWidth = 620;
            MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Theme.StyleDialog(this);
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");

            Grid root = new Grid { Margin = new Thickness(18) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            StackPanel header = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            header.Children.Add(new TextBlock { Text = "自动审查修复", FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Ink });
            header.Children.Add(new TextBlock
            {
                Text = "DSH 0.4.1 的自动审查在压缩块里遇到空的 system/message 时会无法生成消息，之后每次工具调用都要人工授权。修复只给这些空系统消息补一个空白文本块，不删除对话、不改其他消息；写入前先备份原日志。修复前请退出 DSH。",
                FontSize = 11,
                Foreground = Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0)
            });
            root.Children.Add(header);

            statusText = new TextBlock { Text = "正在扫描会话…", FontSize = 11, Foreground = Muted, Margin = new Thickness(0, 0, 0, 6) };
            Grid.SetRow(statusText, 1);
            root.Children.Add(statusText);

            issueList = new ListBox { FontSize = 12, MinHeight = 180, Padding = new Thickness(4) };
            Grid.SetRow(issueList, 2);
            root.Children.Add(issueList);

            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            scanButton = new Button { Content = "重新扫描", Height = 32, MinWidth = 88, Margin = new Thickness(0, 0, 8, 0) };
            repairButton = new Button { Content = "修复全部", Height = 32, MinWidth = 96, Foreground = Accent, FontWeight = FontWeights.SemiBold };
            scanButton.Click += async delegate { await ScanAsync(); };
            repairButton.Click += async delegate { await RepairAsync(); };
            buttons.Children.Add(scanButton);
            buttons.Children.Add(repairButton);
            Grid.SetRow(buttons, 3);
            root.Children.Add(buttons);

            Content = root;
            Loaded += async delegate { await ScanAsync(); };
        }

        private async Task ScanAsync()
        {
            int ticket = ++scanVersion;
            scanButton.IsEnabled = false;
            repairButton.IsEnabled = false;
            statusText.Text = "正在扫描会话…";
            List<SessionRepairService.AutoReviewIssue> found = null;
            try { found = await Task.Run(() => SessionRepairService.ScanAutoReviewIssues(dshHome)); }
            catch (Exception error) { if (ticket == scanVersion) statusText.Text = "扫描失败：" + error.Message; return; }
            if (ticket != scanVersion || writing) return;
            issues = found ?? new List<SessionRepairService.AutoReviewIssue>();
            issueList.ItemsSource = issues.Select(x => x.Display).ToArray();
            statusText.Text = issues.Count == 0
                ? "没有发现空 system/message，自动审查不应受此问题影响。"
                : "发现 " + issues.Count + " 个会话，共 " + issues.Sum(x => x.EmptySystemMessages) + " 条空 system/message。";
            scanButton.IsEnabled = true;
            repairButton.IsEnabled = issues.Count > 0;
        }

        private async Task RepairAsync()
        {
            if (writing || issues.Count == 0) return;
            if (ManifestStore.DshProcessCount() > 0)
            {
                MessageBox.Show(this, "请先退出 DSH，再修复会话日志。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            int total = issues.Sum(x => x.EmptySystemMessages);
            if (MessageBox.Show(this, "将给 " + issues.Count + " 个会话中的 " + total + " 条空 system/message 补上空白文本块。写入前会备份原日志，是否继续？",
                Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            writing = true;
            scanButton.IsEnabled = false;
            repairButton.IsEnabled = false;
            statusText.Text = "正在修复…";
            List<SessionRepairService.AutoReviewIssue> snapshot = issues.ToList();
            var outcomes = await Task.Run(() => snapshot.Select(item => new { item.SessionId, Result = SessionRepairService.RepairAutoReview(item.LogPath) }).ToList());
            writing = false;
            List<string> failures = outcomes.Where(x => !x.Result.Success).Select(x => x.SessionId + "：" + x.Result.Error).ToList();
            int repaired = outcomes.Where(x => x.Result.Success).Sum(x => x.Result.Repaired);
            int ok = outcomes.Count(x => x.Result.Success);
            string body = "已修复 " + repaired + " 条空系统消息（" + ok + "/" + outcomes.Count + " 个会话）。\n原日志备份在会话目录（.bak-时间）。\n\n请重启 DSH，自动审查即可恢复。";
            if (failures.Count > 0) body += "\n\n失败：\n" + string.Join("\n", failures);
            MessageBox.Show(this, body, Title, MessageBoxButton.OK, MessageBoxImage.Information);
            await ScanAsync();
        }
    }
}
