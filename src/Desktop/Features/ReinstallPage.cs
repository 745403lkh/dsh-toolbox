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
    internal static class ReinstallPage
    {
        internal static FrameworkElement Create(DesktopController controller, Action refresh)
        {
            DshEnvironment.Refresh();
            StackPanel page = Page();
            var lease = new PageLease();
            page.Unloaded += (_, _) => lease.End();
            var gate = new MaintenanceCommandGate(lease, null, () => null);
            InstallerIdentity Identity() => new InstallerIdentity(DshEnvironment.InstalledVersion, DshEnvironment.Executable, DshEnvironment.ReinstallAllowed);
            var shown = Identity();
            static InstallerFile ReadInstaller(string path)
            {
                var file = new FileInfo(path);
                return new InstallerFile(file.FullName, file.Length, file.LastWriteTimeUtc);
            }
            StackPanel current = new StackPanel();
            current.Children.Add(Heading(T("当前安装", "Current install")));
            current.Children.Add(new TextBlock { Text = T("版本: ", "Version: ") + (DshEnvironment.InstalledVersion ?? T("未找到", "not found")), Foreground = Ink, Margin = new Thickness(0, 2, 0, 0) });
            current.Children.Add(new TextBlock { Text = L.T(DshEnvironment.StateText) + "  ·  " + L.T("兼容目标") + " " + DshEnvironment.SupportedLabel, Foreground = DshEnvironment.InstalledIsNewer ? Muted : DshEnvironment.State == DshVersionState.Matched ? Success : Danger, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 0) });
            current.Children.Add(Hint(DshEnvironment.ReinstallAllowed ? L.T("可打开安装包，请先核对来源和版本。") : T("当前 DSH 版本不在兼容范围内，重装入口已禁用，避免装错版本。", "This version is outside the supported range. Reinstall is disabled.")));
            page.Children.Add(Card(current));

            StackPanel action = new StackPanel();
            action.Children.Add(Heading(T("打开安装包覆盖安装", "Open installer to reinstall")));
            action.Children.Add(Hint(T("不会自动卸载；安装器可能要求管理员权限。", "Nothing is uninstalled automatically; the installer may require administrator rights.")));
            string found = DshEnvironment.FindInstaller();
            action.Children.Add(new TextBlock { Text = T("自动查找: ", "Auto-detect: ") + (found ?? T("未找到", "not found")), Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal };
            Button open = Btn(found == null ? T("选择安装包…", "Select installer…") : T("打开安装包", "Open installer"), () => gate.TryRun(delegate
            {
                DshEnvironment.Refresh();
                if (!shown.Matches(Identity())) { MessageBox.Show(T("当前版本已变化，请重新检测。", "Installation changed; check version again.")); return; }
                if (!DshEnvironment.ReinstallAllowed) { MessageBox.Show(T("版本不匹配，重装入口已禁用。", "Version mismatch; reinstall is disabled.")); return; }
                // The auto-detected file displayed on this page is the one approved.
                string installer = found;
                if (string.IsNullOrEmpty(installer))
                {
                    Microsoft.Win32.OpenFileDialog dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Installer (*.exe)|*.exe|All files (*.*)|*.*", CheckFileExists = true };
                    if (dialog.ShowDialog() != true) return;
                    installer = dialog.FileName;
                }
                if (!DshEnvironment.LooksLikeInstaller(installer)) { MessageBox.Show(T("这个文件看起来不是 DSH 安装包。", "This file does not look like a DSH installer.")); return; }
                try
                {
                    InstallerFile reviewed = ReadInstaller(installer);
                    bool runningConfirmed = ManifestStore.DshProcessCount() > 0;
                    if (runningConfirmed && MessageBox.Show(T("DSH 正在运行。安装器通常要求先退出 DSH。仍要打开吗？", "DSH is running. The installer usually requires it to be closed. Open anyway?"), T("DSH 正在运行", "DSH is running"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                    if (!gate.IsCurrent) return;
                    DshEnvironment.Refresh();
                    if (!shown.Matches(Identity()) || !reviewed.Matches(ReadInstaller(installer)) ||
                        (!runningConfirmed && ManifestStore.DshProcessCount() > 0))
                    { MessageBox.Show(T("安装状态或文件已变化，请重新确认。", "Installation or file changed; review again.")); return; }
                    Process.Start(new ProcessStartInfo(installer) { UseShellExecute = true });
                }
                catch (Exception error) { MessageBox.Show(error.Message); }
            }), true);
            open.IsEnabled = DshEnvironment.ReinstallAllowed;
            buttons.Children.Add(open);
            buttons.Children.Add(Btn(T("重新检测版本", "Check version again"), delegate { DshEnvironment.Refresh(); refresh(); }));
            buttons.Children.Add(Btn(T("打开安装目录", "Open install folder"), delegate { try { string exe = ManifestStore.FindDshExecutable(); if (!string.IsNullOrEmpty(exe)) Process.Start(new ProcessStartInfo(Path.GetDirectoryName(exe)) { UseShellExecute = true }); } catch { } }));
            action.Children.Add(buttons);
            page.Children.Add(Card(action));
            return page;
        }
    }
}
