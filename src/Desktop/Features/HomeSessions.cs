using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using static WpfShell.PageControls;

namespace WpfShell
{
    public partial class MainWindow
    {
        private CancellationTokenSource recentRead;

        private void ClearRecentSessions()
        {
            recentRead?.Cancel();
            recentRead = null;
            RecentSessions.Children.Clear();
            RecentHint.Text = "";
            RecentHint.Visibility = Visibility.Collapsed;
        }

        private void RecentToggle_Click(object sender, RoutedEventArgs e)
        {
            DisplayOptions.HideRecentSessions = !DisplayOptions.HideRecentSessions;
            DisplayOptions.Save(this);
            LoadRecentSessions();
        }

        private void UpdateRecentToggle()
        {
            bool hidden = DisplayOptions.HideRecentSessions;
            RecentToggle.Content = hidden ? "\uE890" : "\uED1A";
            string caption = hidden ? T("显示最近会话", "Show recent sessions") : T("隐藏最近会话", "Hide recent sessions");
            RecentToggle.ToolTip = caption;
            AutomationProperties.SetName(RecentToggle, caption);
        }

        private async void LoadRecentSessions()
        {
            ClearRecentSessions();
            UpdateRecentToggle();
            if (DisplayOptions.HideRecentSessions || controller?.Snapshot == null || !HomeView.IsVisible) return;
            var profile = controller.Store.ProfileDir;
            using var read = new CancellationTokenSource();
            recentRead = read;
            bool Current() => recentRead == read && HomeView.IsVisible && controller.Store?.ProfileDir == profile;
            try
            {
                var hits = await Task.Run(() => SessionDirectory.Recent(profile, read.Token), read.Token);
                if (!Current()) return;
                if (hits.Length == 0)
                {
                    RecentHint.Text = T("暂无未归档会话。可在「查找会话」中搜索归档记录。", "No recent sessions. Find session also searches archived conversations.");
                    RecentHint.Visibility = Visibility.Visible;
                }
                foreach (var hit in hits)
                {
                    var title = new TextBlock { Text = hit.Title, FontWeight = FontWeights.SemiBold, FontSize = 14,
                        TextTrimming = TextTrimming.CharacterEllipsis };
                    var line = new DockPanel { Margin = new Thickness(0,5,0,0) };
                    var time = new TextBlock { Text = hit.Modified.ToString(hit.Modified.Date == DateTime.Today ? "HH:mm" : "MM-dd"),
                        Foreground = Muted, FontSize = 11, Margin = new Thickness(6,0,0,0) };
                    DockPanel.SetDock(time, Dock.Right);
                    line.Children.Add(time);
                    line.Children.Add(new TextBlock { Text = hit.Workspace, FontSize = 11, Foreground = Muted,
                        TextTrimming = TextTrimming.CharacterEllipsis });
                    var content = new DockPanel();
                    var mark = new TextBlock { Text = "\uE8F2", FontFamily = new FontFamily("Segoe MDL2 Assets"),
                        Foreground = Accent, FontSize = 17, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,0,11,0) };
                    content.Children.Add(mark);
                    content.Children.Add(new StackPanel { Children = { title, line } });
                    var card = new Button { Content = content, Tag = hit.Link, Padding = new Thickness(13,10,13,10),
                        HorizontalContentAlignment = HorizontalAlignment.Stretch, FontWeight = FontWeights.Normal,
                        Margin = new Thickness(0,0,10,0), ToolTip = hit.Title + Environment.NewLine + hit.Workspace };
                    AutomationProperties.SetName(card, hit.Title + " · " + hit.Workspace);
                    card.Click += (_, _) => OpenLinkedSession(hit.Link.SessionId, hit.Link, profile);
                    Motion.Attach(card, true);
                    var tile = new Grid { Children = { card } };
                    RecentSessions.Children.Add(tile);
                    Motion.Reveal(tile, RecentSessions.Children.Count, true);
                }
            }
            catch (OperationCanceledException) when (read.IsCancellationRequested) { }
            catch (Exception)
            {
                if (!Current()) return;
                RecentHint.Text = T("无法读取最近会话，请检查工作区索引。", "Could not load recent sessions. Check the workspace index.");
                RecentHint.Visibility = Visibility.Visible;
            }
            finally { if (recentRead == read) recentRead = null; }
        }
    }
}
