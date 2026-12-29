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
    internal static class SafetyPage
    {
        internal static FrameworkElement Create(DesktopController controller, Action refresh)
        {
            bool safe = controller.Snapshot != null && controller.Snapshot.SafeMode;
            StackPanel page = Page();
            var lease = new PageLease();
            page.Unloaded += (_, _) => lease.End();
            var gate = new MaintenanceCommandGate(lease, controller.Store?.ProfileDir, () => controller.Store?.ProfileDir);
            void Run(Action action) => gate.TryRun(action);
            Func<bool> current = () => gate.IsCurrent;
            if (controller.Store != null && controller.Store.HasPendingManifestEdit)
            {
                var pending = new StackPanel();
                pending.Children.Add(Hint(T("上次配置或安全模式操作未完成。请先退出 DSH，再核对恢复记录。",
                    "A profile or safe-mode edit was interrupted. Close DSH and verify its recovery record.")));
                var store = controller.Store;
                pending.Children.Add(Btn(T("检查并恢复上次配置操作", "Verify and recover previous profile edit"), () => Run(delegate
                {
                    if (MessageBox.Show(T("恢复会检查两份配置文件，不覆盖其他程序的修改。继续吗？",
                        "Recovery checks both configuration files and preserves other changes. Continue?"),
                        T("配置恢复", "Profile recovery"), MessageBoxButton.YesNo, MessageBoxImage.Question,
                        MessageBoxResult.No) != MessageBoxResult.Yes || !gate.IsCurrent) return;
                    try
                    {
                        bool committed = store.RecoverPendingManifestEdit();
                        MainWindow.Notify(committed ? T("上次配置操作已提交并核实。", "Previous profile edit was verified.")
                            : T("已恢复配置操作前的状态。", "Previous profile edit was rolled back."));
                        controller.RefreshState();
                        refresh();
                    }
                    catch (Exception error) { MessageBox.Show(error.Message); }
                }), true));
                page.Children.Add(Card(pending));
                return page;
            }
            StackPanel safeCard = new StackPanel();
            safeCard.Children.Add(Heading(T("安全模式", "Safe mode")));
            safeCard.Children.Add(Hint(T("保留当前配置中受保护的组件，暂时停用其他插件。无法识别核心组件时停止写入。", "Keep protected components in this profile and temporarily disable other bundles. Unknown profiles are left unchanged.")));
            safeCard.Children.Add(new TextBlock { Text = safe ? T("安全模式已开启", "Safe mode is on") : T("正常", "Normal"), FontWeight = FontWeights.SemiBold, Foreground = safe ? Danger : Success, Margin = new Thickness(0, 0, 0, 8) });
            var safeButtons = new WrapPanel();
            safeCard.Children.Add(safeButtons);
            safeButtons.Children.Add(Btn(safe ? T("退出安全模式", "Exit safe mode") : T("进入安全模式", "Enter safe mode"), () => Run(delegate { try { controller.ToggleSafeMode(false, current); refresh(); } catch (Exception e) { MessageBox.Show(e.Message); } }), true));
            safeButtons.Children.Add(Btn(safe ? T("退出并启动", "Exit and start") : T("安全模式并启动", "Enter and start"), () => Run(delegate { try { controller.ToggleSafeMode(true, current); refresh(); } catch (Exception e) { MessageBox.Show(e.Message); } })));
            safeCard.Children.Add(Hint(safe ? T("下一步 · 重启 DSH 验证，再用二分排查缩小范围。", "Next · Restart DSH to verify, then narrow down the cause with bisect.") :
                T("排查流程   ① 进入安全模式    ② 重启验证    ③ 逐轮排查    ④ 恢复配置", "Enter safe mode   →   Restart   →   Bisect plugins   →   Restore")));
            page.Children.Add(Card(safeCard));
            if (safe && controller.Store != null)
            {
                var bisect = new StackPanel();
                bisect.Children.Add(Heading(T("插件二分排查", "Plugin bisect")));
                try
                {
                    var test = new PluginBisect(controller.Store);
                    if (test.Candidates.Length == 1)
                        bisect.Children.Add(Hint(T("疑似插件（需单独验证）：", "Suspect (verify individually): ") + test.Candidates[0]));
                    else
                    {
                        void Step(bool? failed)
                        {
                            Run(delegate { try { test.Advance(failed); controller.RefreshState(); refresh(); }
                                catch (Exception ex) { MessageBox.Show(ex.Message); } });
                        }
                        bisect.Children.Add(Hint(test.Started
                            ? T("启动 DSH 复测，退出 DSH 后反馈本轮结果。本轮启用：", "Test DSH, close it, then report the outcome. Enabled this round: ")
                            : T("确认安全模式下故障消失后开始。首轮将启用：", "Start only if safe mode fixed the problem. First trial: ")));
                        bisect.Children.Add(Hint(string.Join(", ", test.Trial)));
                        var buttons = new WrapPanel();
                        if (!test.Started) buttons.Children.Add(Btn(T("开始排查", "Start bisect"), () => Step(null), true));
                        else
                        {
                            buttons.Children.Add(Btn(T("故障复现", "Issue reproduced"), () => Step(true)));
                            buttons.Children.Add(Btn(T("运行正常", "Working normally"), () => Step(false)));
                        }
                        bisect.Children.Add(buttons);
                    }
                    bisect.Children.Add(Hint(T("适用于单个插件引起的稳定故障。退出安全模式可恢复原启动列表中仍已安装的插件。",
                        "For a reproducible, single-plugin fault. Exit safe mode to restore previously enabled plugins that are still installed.")));
                }
                catch (Exception ex) { bisect.Children.Add(Hint(ex.Message)); }
                page.Children.Add(Card(bisect));
            }

            StackPanel config = new StackPanel();
            config.Children.Add(Heading(T("配置文件", "Configuration")));
            config.Children.Add(Hint(T("cordis.patch.yml 损坏时，先备份再重置为 []。不会删除 bundle。", "Reset cordis.patch.yml to [] after a backup. Bundles are not deleted.")));
            StackPanel configButtons = new StackPanel { Orientation = Orientation.Horizontal };
            configButtons.Children.Add(Btn(T("编辑启动配置…", "Edit profile…"), () => Run(delegate
            {
                try
                {
                    if (controller.Store == null) throw new InvalidOperationException(T("请先选择配置目录。", "Select a profile first."));
                    EditProfile(controller.Store, current);
                    controller.RefreshState();
                    refresh();
                }
                catch (Exception ex) { MessageBox.Show(ex.Message); }
            })));
            configButtons.Children.Add(Btn(T("重置 cordis.patch.yml", "Reset cordis.patch.yml"), () => Run(delegate { try { controller.ResetPatch(current); refresh(); } catch (Exception e) { MessageBox.Show(e.Message); } })));
            configButtons.Children.Add(Btn(T("打开配置目录", "Open config folder"), delegate { if (gate.IsCurrent && controller.Store != null) controller.OpenFolder(controller.Store.ProfileDir); }));
            configButtons.Children.Add(Btn(T("打开日志目录", "Open log folder"), delegate { if (gate.IsCurrent) controller.OpenLogFolder(null); }));
            config.Children.Add(configButtons);
            page.Children.Add(Card(config));

            StackPanel process = new StackPanel();
            process.Children.Add(Heading(T("进程", "Processes")));
            process.Children.Add(Hint(T("DSH 卡死或端口占用时，结束所有 DeepSeek Harness 进程后重开。", "If DSH hangs or the port is in use, end all DeepSeek Harness processes and start again.")));
            StackPanel processButtons = new StackPanel { Orientation = Orientation.Horizontal };
            processButtons.Children.Add(Btn(T("结束 DSH 进程", "End DSH"), () => Run(delegate { try { controller.KillDsh(current); refresh(); } catch (Exception e) { MessageBox.Show(e.Message); } })));
            processButtons.Children.Add(Btn(T("启动 DSH", "Start DSH"), () => Run(delegate { try { controller.StartDsh(); refresh(); } catch (Exception e) { MessageBox.Show(e.Message); } })));
            process.Children.Add(processButtons);
            page.Children.Add(Card(process));
            return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }
        private static void EditProfile(ManifestStore store, Func<bool> current)
        {
            string original = File.ReadAllText(store.ManifestPath);
            var dialog = new Window { Title = T("DSH 启动配置", "DSH startup profile"), Owner = Application.Current.MainWindow,
                Width = 760, Height = 610, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            Theme.StyleDialog(dialog);
            var panel = new DockPanel { Margin = new Thickness(16) };
            var file = Hint(store.ManifestPath + T("\n仅编辑本地 package.json。内容可能包含敏感信息。", "\nLocal package.json only. May contain sensitive information."));
            DockPanel.SetDock(file, Dock.Top);
            panel.Children.Add(file);
            var actions = new WrapPanel();
            DockPanel.SetDock(actions, Dock.Bottom);
            panel.Children.Add(actions);
            var editor = new TextBox { Text = original, AcceptsReturn = true, AcceptsTab = true,
                FontFamily = new FontFamily("Consolas"), FontSize = 14, Padding = new Thickness(8),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
            panel.Children.Add(editor);
            actions.Children.Add(Btn(T("语法高亮预览", "Syntax preview"), delegate
            {
                try
                {
                    var text = JsonSerializer.Serialize(JsonSerializer.Deserialize<JsonElement>(editor.Text),
                        new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
                    if (text.Length > 250000) throw new InvalidOperationException(T("配置过大，请使用文本编辑。", "Too large for highlighting."));
                    var block = new TextBlock { FontFamily = editor.FontFamily, FontSize = 14, Padding = new Thickness(12), Foreground = Ink };
                    var tokens = new System.Text.RegularExpressions.Regex("""("(?:\\.|[^"\\])*")(?=\s*:)|"(?:\\.|[^"\\])*"|[\w.+-]+|[^"\w.+-]+""");
                    foreach (System.Text.RegularExpressions.Match token in tokens.Matches(text))
                        block.Inlines.Add(new Run(token.Value) { Foreground = token.Groups[1].Success ? Accent :
                            token.Value.StartsWith('"') ? Success : Ink });
                    var preview = new Window { Owner = dialog, Title = dialog.Title, Width = 700, Height = 510,
                        WindowStartupLocation = WindowStartupLocation.CenterOwner,
                        Content = new ScrollViewer { Content = block, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto } };
                    Theme.StyleDialog(preview);
                    preview.ShowDialog();
                }
                catch (Exception error) { MessageBox.Show(dialog, error.Message); }
            }));
            actions.Children.Add(Btn(T("校验并预览", "Validate & preview"), delegate
            {
                try
                {
                    var change = new ProfileChange(store, original, editor.Text);
                    if (MessageBox.Show(dialog, change.Summary + T("\n\n将备份并替换整个文件。保存后重启 DSH 生效。", "\n\nBack up and replace the entire file? Restart DSH to apply."),
                        dialog.Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    if (!current()) return;
                    change.Apply();
                    dialog.Close();
                }
                catch (Exception ex) { MessageBox.Show(dialog, ex.Message); }
            }, true));
            actions.Children.Add(Btn(T("取消", "Cancel"), () => dialog.Close()));
            dialog.Content = panel;
            dialog.ShowDialog();
        }
    }
}
