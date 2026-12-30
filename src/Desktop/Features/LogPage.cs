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
    internal static class LogPage
    {
        private static readonly PageStates<object> Views = new();
        internal static FrameworkElement Create(DesktopController controller, Action refresh)
        {
            var (_, lease) = Views.Begin(controller, controller.Store?.ProfileDir);
            var model = new LogPageModel(lease);
            StackPanel page = Page();
            page.Unloaded += (_, _) => lease.End();
            ComboBox files = new ComboBox { Height = 30, Margin = new Thickness(0, 0, 8, 8), MinWidth = 260, MaxWidth = 420 };
            TextBox content = new TextBox { IsReadOnly = true, AcceptsReturn = true, FontFamily = new FontFamily("Consolas"), FontSize = 11, Height = 360, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Background = (Brush)Application.Current.FindResource("SurfaceBrush"), BorderBrush = Line };
            ListBox findings = new ListBox { Height = 120, Background = (Brush)Application.Current.FindResource("SurfaceBrush"), BorderBrush = Line };
            List<string> paths = controller.Store == null ? new List<string>() : ManifestStore.FindLogFiles(controller.Store.ProfileDir);
            foreach (string path in paths) files.Items.Add(path);

            var severity = new ComboBox { ItemsSource = new[] { T("所有级别", "All levels"), "ERROR", "WARN", "INFO", "DEBUG" },
                SelectedIndex = 0, MinWidth = 112, Height = 30, Margin = new Thickness(0,0,8,8) };
            var query = new TextBox { Width = 160, Height = 30, Padding = new Thickness(4), Margin = new Thickness(0,0,8,8),
                ToolTip = T("筛选日志文本", "Filter log text") };
            SearchShortcut(page, query);
            var follow = new CheckBox { Content = T("自动滚动", "Follow tail"), IsChecked = true, Margin = new Thickness(6,6,8,6) };
            var styled = new CheckBox { Content = T("高亮", "Highlight"), IsChecked = true, Margin = new Thickness(6,6,8,6) };
            var logView = new ListBox { Height = 360, FontFamily = new FontFamily("Consolas"), FontSize = 12 };
            var item = new FrameworkElementFactory(typeof(LogLineView));
            logView.ItemTemplate = new DataTemplate { VisualTree = item };
            var matches = Hint("");
            void FilterLog()
            {
                var lines = model.Tail.Where(line =>
                    (severity.SelectedIndex <= 0 || line.Contains((string)severity.SelectedItem, StringComparison.OrdinalIgnoreCase)) &&
                    line.Contains(query.Text, StringComparison.OrdinalIgnoreCase)).ToArray();
                content.Text = string.Join(Environment.NewLine, lines);
                matches.Text = T($"显示 {lines.Length:N0} 行 · 最多读取末尾 2 MiB 内的 2,000 行", $"Showing {lines.Length:N0} lines · Up to 2,000 lines from the last 2 MiB");
                bool highlight = styled.IsChecked == true;
                content.Visibility = highlight ? Visibility.Collapsed : Visibility.Visible;
                logView.Visibility = highlight ? Visibility.Visible : Visibility.Collapsed;
                logView.ItemsSource = highlight ? lines.Select(line => new LogLineView.Entry(line, query.Text)).ToList() : null;
                if (follow.IsChecked == true)
                {
                    if (highlight && lines.Length > 0) logView.ScrollIntoView(logView.Items[lines.Length - 1]);
                    else content.ScrollToEnd();
                }
            }
            styled.Click += delegate { FilterLog(); };
            follow.Click += delegate { FilterLog(); };
            logView.Visibility = Visibility.Collapsed;
            query.TextChanged += delegate { FilterLog(); };
            severity.SelectionChanged += delegate { FilterLog(); };
            async Task LoadTail()
            {
                if (!lease.IsCurrent) return;
                using var request = model.Tails.Begin();
                if (files.SelectedItem is not string path) return;
                model.ClearTail();
                matches.Text = "";
                content.Visibility = Visibility.Visible;
                logView.Visibility = Visibility.Collapsed;
                content.Text = T("读取中…", "Loading…");
                try
                {
                    var preview = await Task.Run(() => { request.Token.ThrowIfCancellationRequested(); return ManifestStore.ReadTail(path, 2000).ToArray(); }, request.Token);
                    if (model.PublishTail(request, preview)) { FilterLog(); Motion.Enter(logView.Visibility == Visibility.Visible ? logView : content, 4); }
                }
                catch (OperationCanceledException) when (!request.IsCurrent) { }
                catch (Exception error) { if (request.IsCurrent) content.Text = error.Message; }
            }
            Task loadingTail = Task.CompletedTask;
            files.SelectionChanged += delegate { loadingTail = LoadTail(); };

            WrapPanel toolbar = new WrapPanel { Orientation = Orientation.Horizontal };
            if (files.Items.Count > 0) files.SelectedIndex = 0;
            else
            {
                files.IsEnabled = false;

            }
            toolbar.Children.Add(files);
            toolbar.Children.Add(severity);
            toolbar.Children.Add(query);
            toolbar.Children.Add(styled);
            toolbar.Children.Add(follow);
            toolbar.Children.Add(Btn(T("刷新", "Refresh"), delegate { refresh(); }));
            toolbar.Children.Add(Btn(T("分析", "Analyze"), async delegate
            {
                if (!lease.IsCurrent) return;
                using var request = model.Analyses.Begin();
                toolbar.IsEnabled = false;
                try
                {
                    var analyzed = await Task.Run(() => { request.Token.ThrowIfCancellationRequested(); return LogAnalyzer.Analyze(paths); }, request.Token);
                    if (!model.PublishFindings(request, analyzed)) return;
                }
                catch (OperationCanceledException) when (!request.IsCurrent) { return; }
                catch (Exception ex) { if (request.IsCurrent) MessageBox.Show(ex.Message); return; }
                finally { if (request.IsCurrent) toolbar.IsEnabled = true; }
                List<string> labels = new List<string>();
                foreach (LogFinding finding in model.Findings)
                    labels.Add("[" + finding.Severity + "] " + L.T(finding.Title) + " ×" + finding.Count);
                findings.ItemsSource = labels;
                if (labels.Count == 0) findings.ItemsSource = new[] { T("没有匹配到常见错误。", "No common errors matched.") };
            }, true));
            toolbar.Children.Add(Btn(T("复制脱敏预览", "Copy redacted preview"), delegate { if (!string.IsNullOrEmpty(content.Text)) Clipboard.SetText(DiagnosticPrivacy.Redact(content.Text)); }));
            toolbar.Children.Add(Btn(T("打开日志目录", "Open log folder"), delegate { controller.OpenLogFolder(files.SelectedItem as string); }));
            page.Children.Add(Card(toolbar));
            if (files.Items.Count == 0)
            {
                page.Children.Clear();
                var empty = new StackPanel { Margin = new Thickness(20, 48, 20, 48), HorizontalAlignment = HorizontalAlignment.Center };
                empty.Children.Add(new Image { Source = (ImageSource)Application.Current.FindResource("TitleIcon.log"),
                    Width = 52, Height = 52, Margin = new Thickness(0, 0, 0, 16) });
                var title = Heading(T("还没有日志", "No logs yet"), 21);
                title.HorizontalAlignment = HorizontalAlignment.Center;
                empty.Children.Add(title);
                empty.Children.Add(Hint(T("先在 DSH 中重现问题，再刷新列表查看最新日志。", "Reproduce the issue in DSH, then refresh to see the latest logs.")));
                var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
                actions.Children.Add(Btn(T("刷新列表","Refresh logs"), refresh, true));
                actions.Children.Add(Btn(T("打开日志目录","Open log folder"), delegate { controller.OpenLogFolder(null); }));
                empty.Children.Add(actions);
                page.Children.Add(Card(empty));
                return page;
            }
            page.Children.Add(matches);
            var previewGrid = new Grid();
            var monitor = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            DateTime observed = DateTime.MinValue;
            monitor.Tick += delegate
            {
                if (!loadingTail.IsCompleted || follow.IsChecked != true || files.SelectedItem is not string path) return;
                var modified = File.GetLastWriteTimeUtc(path);
                if (modified == observed) return;
                observed = modified;
                loadingTail = LoadTail();
            };
            page.Loaded += delegate { monitor.Start(); };
            page.Unloaded += delegate { monitor.Stop(); };
            previewGrid.Children.Add(content);
            previewGrid.Children.Add(logView);
            page.Children.Add(Card(previewGrid));
            page.Children.Add(Heading(T("分析", "Analysis"), 13));
            page.Children.Add(Card(findings));
            findings.MouseDoubleClick += async delegate
            {
                if (findings.SelectedIndex < 0 || findings.SelectedIndex >= model.Findings.Count) return;
                LogFinding finding = model.Findings[findings.SelectedIndex];
                styled.IsChecked = false;
                FilterLog();
                severity.SelectedIndex = 0;
                query.Clear();
                files.SelectedItem = finding.File;
                await loadingTail;
                if (!lease.IsCurrent || !Equals(files.SelectedItem, finding.File)) return;
                int offset = content.Text.IndexOf(finding.Sample, StringComparison.Ordinal);
                if (offset >= 0)
                {
                    content.Select(offset, finding.Sample.Length);
                    content.ScrollToLine(content.GetLineIndexFromCharacterIndex(offset));
                    content.Focus();
                }
                MessageBox.Show(L.T(finding.Suggestion) + "\n\n" + T("样本：", "Sample: ") + "\n" + finding.Sample, L.T(finding.Title));
            };
            return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }
    }
}
