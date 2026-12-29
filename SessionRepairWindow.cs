using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WpfShell
{
    /// <summary>
    /// The first entry in the repair list: fix developer/message ordering only.
    /// The picker and scanner are separate classes so future repairs can reuse them.
    /// </summary>
    public class SessionRepairWindow : Window
    {
        private static Brush Ink => (Brush)Application.Current.FindResource("InkBrush");
        private static Brush Muted => (Brush)Application.Current.FindResource("MutedBrush");
        private static Brush Accent => (Brush)Application.Current.FindResource("AccentInkBrush");
        private static Brush Line => (Brush)Application.Current.FindResource("LineBrush");
        private static readonly Brush Danger = new SolidColorBrush(Color.FromRgb(180, 35, 24));

        private readonly WorkspaceSessionPicker picker;
        private readonly string sessionStorageHome;
        private readonly TextBlock pathText;
        private readonly TextBlock statusText;
        private readonly ListBox issueList;
        private readonly Button scanButton;
        private readonly Button repairButton;
        private readonly Button folderButton;
        private readonly ComboBox backupList;
        private readonly Button restoreButton;
        private SessionScanResult currentScan;
        private int scanVersion;
        private bool writing;
        private string scannedPath;

        public SessionRepairWindow(string dshHome)
        {
            sessionStorageHome = new SessionStoragePaths(dshHome).Home;
            Title = "会话日志修复";
            Width = 980;
            Height = 650;
            MinWidth = 820;
            MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Theme.StyleDialog(this);
            Language = System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN");
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");

            Grid root = new Grid { Margin = new Thickness(18) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            StackPanel header = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
            header.Children.Add(Theme.DialogHeader(this, Theme.DialogTitle(Title, "repair")));
            header.Children.Add(new TextBlock
            {
                Text = "检查会话日志的 seq 连续性、投递记录和 turn/step；修复后重新编号并复验，也可以随时从备份恢复，不改对话内容。",
                FontSize = 11,
                Foreground = Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 5, 0, 0)
            });
            root.Children.Add(header);

            Grid body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(350) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            body.Margin = new Thickness(0, 0, 0, 0);

            Grid left = new Grid();
            left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            left.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            left.Children.Add(new TextBlock { Text = "工作区 / 会话", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Ink, Margin = new Thickness(0, 0, 0, 8) });
            picker = new WorkspaceSessionPicker(dshHome);
            picker.SelectionChanged += OnSessionChanged;
            Grid.SetRow(picker, 1);
            left.Children.Add(picker);
            Border leftCard = Card(left);
            Grid.SetColumn(leftCard, 0);
            body.Children.Add(leftCard);

            Grid right = new Grid { Margin = new Thickness(12, 0, 0, 0) };
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBlock heading = new TextBlock { Text = "检查与修复", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Ink, Margin = new Thickness(0, 0, 0, 8) };
            right.Children.Add(heading);

            pathText = new TextBlock { Text = "先选择一个会话。", FontSize = 11, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
            Grid.SetRow(pathText, 1);
            right.Children.Add(pathText);

            WrapPanel actions = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            scanButton = Btn("检查这个会话", delegate { _ = ScanAsync(); }, true);
            scanButton.IsEnabled = false;
            repairButton = Btn("修复并备份", delegate { _ = RepairAsync(); }, false);
            repairButton.IsEnabled = false;
            folderButton = Btn("打开会话目录", delegate { OpenFolder(); }, false);
            folderButton.IsEnabled = false;
            actions.Children.Add(scanButton);
            actions.Children.Add(repairButton);
            actions.Children.Add(folderButton);
            Grid.SetRow(actions, 2);
            right.Children.Add(actions);

            Grid restorePanel = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            restorePanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            restorePanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            restorePanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock backupLabel = new TextBlock
            {
                Text = "备份",
                FontSize = 11,
                Foreground = Muted,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            restorePanel.Children.Add(backupLabel);

            backupList = new ComboBox
            {
                Height = 30,
                FontSize = 11,
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            Grid.SetColumn(backupList, 1);
            restorePanel.Children.Add(backupList);

            restoreButton = Btn("从备份恢复", delegate { _ = RestoreAsync(); }, false);
            restoreButton.IsEnabled = false;
            Grid.SetColumn(restoreButton, 2);
            restorePanel.Children.Add(restoreButton);

            backupList.SelectionChanged += delegate { restoreButton.IsEnabled = CanRestore(); };

            Grid.SetRow(restorePanel, 3);
            right.Children.Add(restorePanel);

            statusText = new TextBlock { Text = "", FontSize = 11, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
            Grid.SetRow(statusText, 4);
            right.Children.Add(statusText);

            issueList = new ListBox
            {
                BorderBrush = Line,
                BorderThickness = new Thickness(1),
                FontSize = 11,
                MinHeight = 180
            };
            Grid.SetRow(issueList, 5);
            right.Children.Add(issueList);

            TextBlock note = new TextBlock
            {
                Text = "修复只调整 seq 编号、投递记录和无效的 turn/step；对话内容不变，可随时从下方备份恢复。",
                FontSize = 10,
                Foreground = Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0)
            };
            Grid.SetRow(note, 6);
            right.Children.Add(note);

            Border rightCard = Card(right);
            Grid.SetColumn(rightCard, 1);
            body.Children.Add(rightCard);

            Grid.SetRow(body, 1);
            root.Children.Add(body);
            Content = Theme.DialogFrame(root);

        }

        private static Border Card(UIElement child)
        {
            Border card = PageControls.Card(child);
            card.Margin = new Thickness(0);
            card.Padding = new Thickness(14);
            return card;
        }

        private static Button Btn(string text, Action click, bool primary)
        {
            Button button = new Button
            {
                Content = text,
                Height = 32,
                MinWidth = 92,
                Padding = new Thickness(12, 0, 12, 0),
                Margin = new Thickness(0, 0, 8, 8),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            if (primary)
            {
                button.SetResourceReference(Control.BackgroundProperty, "AccentBrush");
                button.SetResourceReference(Control.ForegroundProperty, "PrimaryTextBrush");
                button.SetResourceReference(Control.BorderBrushProperty, "AccentInkBrush");
            }
            button.Click += delegate { click(); };
            return button;
        }

        private void OnSessionChanged(SessionConversationInfo session)
        {
            scanVersion++;
            currentScan = null;
            scannedPath = null;
            issueList.ItemsSource = null;
            statusText.Text = "";
            repairButton.IsEnabled = false;
            scanButton.IsEnabled = session != null;
            if (session == null)
            {
                pathText.Text = "先选择一个会话。";
                folderButton.IsEnabled = false;
                RefreshBackups(null);
                return;
            }
            pathText.Text = session.LogPath + "\n" + session.Display;
            statusText.Text = "尚未扫描。扫描只读取日志，不写入。";
            folderButton.IsEnabled = true;
            RefreshBackups(session);
        }

        private void RefreshBackups(SessionConversationInfo session)
        {
            backupList.ItemsSource = null;
            if (session == null)
            {
                restoreButton.IsEnabled = false;
                return;
            }
            List<SessionBackupInfo> backups = SessionRepairService.ListBackups(session.LogPath);
            backupList.ItemsSource = backups;
            backupList.DisplayMemberPath = "Display";
            if (backups.Count > 0) backupList.SelectedIndex = 0;
            restoreButton.IsEnabled = CanRestore();
        }

        private bool CanRestore()
        {
            return !writing && picker.SelectedSession != null && backupList.SelectedItem is SessionBackupInfo;
        }

        private async Task ScanAsync()
        {
            SessionConversationInfo session = picker.SelectedSession;
            if (session == null || writing) return;
            int version = ++scanVersion;
            scanButton.IsEnabled = false;
            repairButton.IsEnabled = false;
            statusText.Foreground = Muted;
            statusText.Text = "正在扫描…";
            issueList.ItemsSource = null;
            try
            {
                SessionScanResult result = await Task.Run(() => SessionRepairService.Scan(session.LogPath));
                if (version != scanVersion || session.LogPath != picker.SelectedSession?.LogPath) return;
                scannedPath = session.LogPath;
                currentScan = result;
                ApplyScan(result);
            }
            catch (Exception error)
            {
                if (version != scanVersion) return;
                statusText.Foreground = Danger;
                statusText.Text = "扫描失败：" + error.Message;
            }
            finally
            {
                if (version == scanVersion) scanButton.IsEnabled = true;
            }
        }

        private void ApplyScan(SessionScanResult result)
        {
            if (result.Error != null)
            {
                statusText.Foreground = Danger;
                statusText.Text = "扫描失败：" + result.Error;
                issueList.ItemsSource = null;
                repairButton.IsEnabled = false;
                return;
            }

            List<string> lines = new List<string>();
            foreach (SessionIssue issue in result.Issues)
            {
                string prefix;
                switch (issue.Type)
                {
                    case "seq": prefix = "seq 编号"; break;
                    case "header": prefix = "会话头"; break;
                    case "delivery": prefix = "投递记录"; break;
                    case "reference": prefix = "引用序号"; break;
                    case "developer/message": prefix = "turn/step"; break;
                    default: prefix = issue.Type; break;
                }
                lines.Add("#" + issue.Seq + "  ·  " + prefix + "  ·  " + issue.Reason);
            }
            issueList.ItemsSource = lines;
            statusText.Foreground = result.HasIssues ? Danger : new SolidColorBrush(Color.FromRgb(22, 128, 60));
            if (!result.HasIssues)
            {
                statusText.Text = "未发现日志问题。共 " + result.Events + " 个事件，" + result.Frames + " 个 zstd 帧" +
                                  (result.Checksummed ? "（校验和正常）。" : "（缺少 zstd 校验和）。");
                repairButton.IsEnabled = false;
            }
            else if (!result.CanRepair)
            {
                statusText.Text = "发现 " + result.Issues.Count + " 个问题，但当前版本无法安全自动修复；原始日志未改动。";
                repairButton.IsEnabled = false;
            }
            else
            {
                statusText.Text = "发现 " + result.Issues.Count + " 个问题（共 " + result.Events +
                                  " 个事件）。修复会重写 seq 编号和投递记录，并保留备份。";
                repairButton.IsEnabled = true;
            }
        }

        private async Task RepairAsync()
        {
            SessionConversationInfo session = picker.SelectedSession;
            if (writing || session == null || session.LogPath != scannedPath || currentScan == null || !currentScan.HasIssues || !currentScan.CanRepair) return;
            MessageBoxResult confirm = MessageBox.Show(
                session.LogPath + "\n将修复 " + currentScan.Issues.Count + " 个问题（seq 连续性、投递记录、无效 turn/step）。\n\n" +
                "适用于会话打不开、对话在列表里消失、消息顺序错乱。原日志会备份为 .bak-时间；用户、助手和工具内容不改。继续吗？",
                "确认修复",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes || session.LogPath != picker.SelectedSession?.LogPath) return;
            scanVersion++;
            writing = true;
            picker.IsEnabled = backupList.IsEnabled = restoreButton.IsEnabled = false;

            scanButton.IsEnabled = false;
            repairButton.IsEnabled = false;
            statusText.Foreground = Muted;
            statusText.Text = "正在修复并复验…";
            try
            {
                SessionRepairResult result = await Task.Run(() =>
                {
                    using var workspace = DshExternalTools.ToolboxWriteLock.Workspace(sessionStorageHome);
                    return SessionRepairService.Repair(session.LogPath, true);
                });
                if (!result.Success)
                {
                    statusText.Foreground = Danger;
                    statusText.Text = "修复失败，原日志未替换：" + result.Error;
                    return;
                }

                SessionScanResult after = await Task.Run(() => SessionRepairService.Scan(session.LogPath));
                scannedPath = session.LogPath;
                currentScan = after;
                ApplyScan(after);
                if (result.Repaired == 0)
                {
                    statusText.Text = "没有需要修复的记录。";
                    return;
                }
                statusText.Text = "修复完成：处理 " + result.Repaired + " 个问题，复验通过。备份：" + result.BackupPath;
                MessageBox.Show("修复完成，复验通过。\n\n备份：\n" + result.BackupPath, "会话日志修复", MessageBoxButton.OK, MessageBoxImage.Information);
                RefreshBackups(session);
            }
            catch (Exception error)
            {
                statusText.Foreground = Danger;
                statusText.Text = "修复失败，原日志未替换：" + error.Message;
            }
            finally
            {
                writing = false;
                picker.IsEnabled = backupList.IsEnabled = true;
                restoreButton.IsEnabled = CanRestore();
                scanButton.IsEnabled = true;
                repairButton.IsEnabled = currentScan != null && currentScan.HasIssues && currentScan.CanRepair;
            }
        }

        private async Task RestoreAsync()
        {
            SessionConversationInfo session = picker.SelectedSession;
            SessionBackupInfo backup = backupList.SelectedItem as SessionBackupInfo;
            if (writing || session == null || backup == null) return;

            MessageBoxResult confirm = MessageBox.Show(
                session.LogPath + "\n将用这个备份覆盖当前会话日志：\n" + backup.FileName + "\n\n" +
                "当前日志会先另存为 .bak-时间 备份，所以恢复本身也可以撤回。继续吗？",
                "从备份恢复",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes || session.LogPath != picker.SelectedSession?.LogPath) return;
            scanVersion++;
            writing = true;
            picker.IsEnabled = backupList.IsEnabled = restoreButton.IsEnabled = false;

            scanButton.IsEnabled = false;
            repairButton.IsEnabled = false;
            restoreButton.IsEnabled = false;
            statusText.Foreground = Muted;
            statusText.Text = "正在从备份恢复…";
            try
            {
                SessionRepairResult result = await Task.Run(() =>
                {
                    using var workspace = DshExternalTools.ToolboxWriteLock.Workspace(sessionStorageHome);
                    return SessionRepairService.RestoreBackup(session.LogPath, backup.Path);
                });
                if (!result.Success)
                {
                    statusText.Foreground = Danger;
                    statusText.Text = "恢复失败，当前日志未替换：" + result.Error;
                    return;
                }

                SessionScanResult after = await Task.Run(() => SessionRepairService.Scan(session.LogPath));
                scannedPath = session.LogPath;
                currentScan = after;
                ApplyScan(after);
                statusText.Text = "已从备份恢复（" + result.Events + " 个事件）。当前日志另存为：" +
                                  (result.BackupPath ?? "（没有旧日志）");
                MessageBox.Show(
                    "已恢复。\n\n恢复来源：\n" + backup.FileName + "\n\n当前日志副本：\n" + (result.BackupPath ?? "（没有旧日志）"),
                    "从备份恢复", MessageBoxButton.OK, MessageBoxImage.Information);
                RefreshBackups(session);
            }
            catch (Exception error)
            {
                statusText.Foreground = Danger;
                statusText.Text = "恢复失败：" + error.Message;
            }
            finally
            {
                writing = false;
                picker.IsEnabled = backupList.IsEnabled = true;
                restoreButton.IsEnabled = CanRestore();
                scanButton.IsEnabled = true;
                repairButton.IsEnabled = currentScan != null && currentScan.HasIssues && currentScan.CanRepair;
            }
        }

        private void OpenFolder()
        {
            SessionConversationInfo session = picker.SelectedSession;
            if (session == null) return;
            try { Process.Start(new ProcessStartInfo(session.Path) { UseShellExecute = true }); }
            catch (Exception error) { MessageBox.Show(error.Message); }
        }
    }
}
