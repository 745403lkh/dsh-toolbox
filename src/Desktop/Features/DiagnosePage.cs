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
    internal static partial class DiagnosePage
    {
        private static readonly PageStates<object> Views = new();
        internal static FrameworkElement Create(DesktopController controller, Action refresh)
        {
            var (_, lease) = Views.Begin(controller, controller.Store?.ProfileDir);
            var model = new DiagnosticPageModel(lease);
            StackPanel page = Page();
            page.Unloaded += (_, _) => lease.End();
            TextBox report = new TextBox { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Consolas"), FontSize = 12, Height = 460, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = (Brush)Application.Current.FindResource("SurfaceBrush"), BorderBrush = Line };
            WrapPanel toolbar = new WrapPanel { Orientation = Orientation.Horizontal };
            var issues = Page();
            var reportPanel = new Expander { Header = T("完整报告", "Full report"), Content = report, Foreground = Ink };
            void DisplayFindings(List<DiagItem> items)
            {
                issues.Children.Clear();
                if (items.Count == 0)
                {
                    issues.Children.Add(DiagnosticCard(Heading(T("未获得诊断数据，请检查配置目录。", "No diagnostic data. Check the profile."))));
                    return;
                }
                var summary = new DiagnosisSummary(items);
                var checks = items.OrderBy(i => i.Level == "ERROR" ? 0 : i.Level == "WARN" ? 1 : 2).ToArray();
                var rows = Page();
                var filters = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Margin = new Thickness(0, 0, -8, 4) };
                filters.SizeChanged += (_, _) => filters.Columns = filters.ActualWidth < 570 ? 2 : 4;
                var options = new List<Button>();
                void Select(int index)
                {
                    for (int i = 0; i < options.Count; i++)
                    {
                        var option = options[i];
                        option.SetResourceReference(Control.BackgroundProperty, i == index ? "RowSelection" : "SurfaceBrush");
                        option.SetResourceReference(Control.BorderBrushProperty, i == index ? "AccentInkBrush" : "LineBrush");
                        option.SetResourceReference(Control.ForegroundProperty, i == index ? "AccentInkBrush" : "MutedBrush");
                        option.FontWeight = i == index ? FontWeights.Bold : FontWeights.Normal;
                    }
                    rows.Children.Clear();
                    foreach (var item in checks)
                    {
                        int type = item.Level == "ERROR" ? 1 : item.Level == "WARN" ? 2 : 3;
                        if (index == 0 ? type == 3 : type != index) continue;
                        rows.Children.Add(FindingCard(item, page));
                    }
                    Motion.Enter(rows);
                    if (rows.Children.Count == 0)
                        rows.Children.Add(DiagnosticCard(Heading(T("未发现错误或警告", "No errors or warnings"))));
                }
                void AddFilter(string label, int count)
                {
                    int key = options.Count;
                    var option = Btn(label, () => Select(key));
                    option.HorizontalAlignment = HorizontalAlignment.Stretch;
                    option.Height = 72;
                    var summaryTile = new StackPanel();
                    summaryTile.Children.Add(new TextBlock { Text = count.ToString("N0"), FontSize = 21,
                        Foreground = count > 0 && key == 1 ? Danger : Ink, HorizontalAlignment = HorizontalAlignment.Center });
                    summaryTile.Children.Add(new TextBlock { Text = label, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center });
                    option.Content = summaryTile;
                    System.Windows.Automation.AutomationProperties.SetName(option, label + " " + count);
                    option.IsEnabled = count > 0 || key == 0;
                    options.Add(option);
                    filters.Children.Add(option);
                }
                AddFilter(T("全部问题", "All issues"), summary.Errors + summary.Warnings);
                AddFilter(T("错误", "Errors"), summary.Errors);
                AddFilter(T("警告", "Warnings"), summary.Warnings);
                AddFilter(T("其他检查", "Other checks"), items.Count - summary.Errors - summary.Warnings);
                issues.Children.Add(filters);
                issues.Children.Add(rows);
                Select(0);
            }
            async Task RunDiagnosis()
            {
                if (!lease.IsCurrent) return;
                using var request = model.Reads.Begin();
                toolbar.IsEnabled = false;
                issues.Children.Clear();
                var loading = Page();
                loading.Children.Add(Heading(T("正在检查配置和依赖…", "Checking configuration…"), 14));
                var progress = new ProgressBar { Height = 4, IsIndeterminate = Motion.Enabled, Value = 50 };
                progress.SetResourceReference(Control.ForegroundProperty, "AccentBrush");
                loading.Children.Add(progress);
                issues.Children.Add(DiagnosticCard(loading));
                while (toolbar.Children.Count > 3) toolbar.Children.RemoveAt(3);
                report.Text = T("正在检查配置和依赖…", "Checking profile and dependencies…");
                ManifestStore store = controller.Store;
                try
                {
                    var items = await Task.Run(() => { request.Token.ThrowIfCancellationRequested(); return store?.Diagnose() ?? new List<DiagItem>(); }, request.Token);
                    if (!request.IsCurrent) return;
                    var text = await Task.Run(() => { request.Token.ThrowIfCancellationRequested(); return BuildDiagnosis(store, items); }, request.Token);
                    if (!model.Publish(request, items, text)) return;
                    report.Text = model.Report;
                    var bom = items.FirstOrDefault(i => i.BomRepair != null)?.BomRepair;
                    if (bom != null)
                    {
                        bool stopped = ManifestStore.DshProcessCount() == 0;
                        var fix = Btn(stopped ? T("移除启动配置 BOM", "Remove profile BOM") :
                            T("请退出 DSH 后重新诊断", "Exit DSH and run again"), async delegate {
                            if (controller.Store?.ManifestPath != store.ManifestPath) { await RunDiagnosis(); return; }
                            if (MessageBox.Show(store.ManifestPath + "\n\n" + T(
                                "备份当前 package.json 并仅移除开头 3 个 BOM 字节？依赖路径和启动顺序保持不变。",
                                "Back up the current package.json and remove only the three BOM bytes? Dependency paths and bundle order will be preserved."),
                                T("确认修复", "Confirm repair"), MessageBoxButton.YesNo, MessageBoxImage.Question,
                                MessageBoxResult.No) != MessageBoxResult.Yes) return;
                            toolbar.IsEnabled = false;
                            try
                            {
                                string backup = await Task.Run(bom.Repair);
                                if (lease.IsCurrent) MessageBox.Show(T("已移除 BOM，写后校验通过。备份位置", "BOM removed and verified. Backup saved in") + "\n" + backup);
                            }
                            catch (Exception error) { if (lease.IsCurrent) MessageBox.Show(error.Message); }
                            finally { if (lease.IsCurrent) await RunDiagnosis(); }
                        }, true);
                        fix.IsEnabled = stopped;
                        toolbar.Children.Add(fix);
                    }
                    else if (store != null && File.Exists(store.ManifestPath))
                    {
                        try
                        {
                            var repair = ProfileChange.Deduplicate(store, out var duplicates);
                            if (repair != null)
                            {
                                report.Text = T("重复启动项", "Duplicate bundles") + " · " + string.Join(", ", duplicates) + Environment.NewLine + report.Text;
                                toolbar.Children.Add(Btn(T("去重并复检", "Deduplicate & recheck"), async delegate
                                {
                                    if (MessageBox.Show(T("备份配置，保留每个启动项的首次出现并移除重复项？", "Back up and keep only the first occurrence of each bundle?") +
                                        Environment.NewLine + string.Join(Environment.NewLine, duplicates), T("确认修复", "Confirm repair"),
                                        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                                    toolbar.IsEnabled = false;
                                    try { await Task.Run(() => repair.Apply()); if (lease.IsCurrent) await RunDiagnosis(); }
                                    catch (Exception error) { if (lease.IsCurrent) MessageBox.Show(error.Message); }
                                    finally { if (lease.IsCurrent) toolbar.IsEnabled = true; }
                                }));
                            }
                        }
                        catch (Exception error) { report.Text += Environment.NewLine + error.Message; }
                    }
                    DisplayFindings(items);
                    Motion.Enter(issues);
                }
                catch (OperationCanceledException) when (!request.IsCurrent) { }
                catch (Exception ex)
                {
                    if (!request.IsCurrent) return;
                    report.Text = ex.Message;
                    issues.Children.Clear();
                    issues.Children.Add(DiagnosticCard(Hint(ex.Message)));
                }
                finally { if (request.IsCurrent) toolbar.IsEnabled = true; }
            }
            toolbar.Children.Add(Btn(T("重新诊断", "Run again"), async delegate { await RunDiagnosis(); }, true));
            toolbar.Children.Add(Btn(T("复制脱敏报告", "Copy redacted report"), delegate
            {
                try { Clipboard.SetText(DiagnosticPrivacy.Redact(report.Text)); MainWindow.Notify(T("已复制脱敏报告", "Redacted report copied")); }
                catch (Exception ex) { MessageBox.Show(ex.Message); }
            }));
            toolbar.Children.Add(Btn(T("导出诊断报告", "Export report"), delegate
            {
                Microsoft.Win32.SaveFileDialog dialog = new Microsoft.Win32.SaveFileDialog { Filter = "Text (*.txt)|*.txt", FileName = "dsh-diagnose.txt" };
                if (dialog.ShowDialog() == true)
                {
                    try { File.WriteAllText(dialog.FileName, DiagnosticPrivacy.Redact(report.Text), new UTF8Encoding(false)); }
                    catch (Exception ex) { MessageBox.Show(ex.Message); }
                }
            }));
            page.Children.Add(toolbar);
            page.Children.Add(Hint(T("复制和导出会隐藏常见凭据及用户主目录。分享前仍请检查内容。", "Copy and export mask common secrets and your home folder. Review before sharing.")));
            page.Children.Add(issues);
            page.Children.Add(DiagnosticCard(reportPanel));
            _ = RunDiagnosis();
            return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        private static string BuildDiagnosis(ManifestStore store, List<DiagItem> items)
        {
            StringBuilder builder = new StringBuilder();
            builder.AppendLine("DSH 工具箱 " + Program.DisplayVersion);
            builder.AppendLine(T("时间: ", "Time: ") + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            builder.AppendLine("profile: " + (store == null ? "" : store.ProfileDir));
            builder.AppendLine("manifest: " + (store == null ? "" : store.ManifestPath));
            builder.AppendLine(T("DSH 进程: ", "DSH processes: ") + ManifestStore.DshProcessCount());
            if (store == null)
            {
                builder.AppendLine(T("还没有找到 profile。请在“修复工具”中选择包含 package.json 的目录。", "No profile found. Select a folder containing package.json in Repair tools."));
                return builder.ToString();
            }
            int errors = 0, warnings = 0;
            builder.AppendLine();
            foreach (DiagItem item in items.OrderBy(i => i.Level == "ERROR" ? 0 : i.Level == "WARN" ? 1 : 2))
            {
                builder.AppendLine("[" + item.Level + "] " + L.T(item.Title) + ": " + item.Detail);
                if (item.Level == "ERROR") errors++; else if (item.Level == "WARN") warnings++;
            }
            builder.AppendLine();
            builder.AppendLine(T("汇总: ", "Summary: ") + errors + T(" 个错误, ", " errors, ") + warnings + T(" 个警告", " warnings"));
            return builder.ToString();
        }
    }
}
